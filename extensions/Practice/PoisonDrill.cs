using System.Collections.Generic;
using HarmonyLib;
using RatLab.Advanced;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.Practice;

// 只补一瓶一饵，计时和药量验证仍走同一份 PoisonGuard 与原版交互。
[HarmonyPatch]
internal static class PoisonDrill
{
    internal static readonly bool Requested = Room.HasArg("-ratlab-poison") || Room.HasArg("-ratlab-poison-check");
    internal static RatPoison Bottle { get; private set; }
    internal static PickUpInteractable Cheese { get; private set; }
    internal static Poisonable Target { get; private set; }
    internal static NetworkObject Mark { get; private set; }

    [HarmonyPrepare]
    private static bool Prepare() => Requested;

    internal static void Stage()
    {
        var chef = Exercises.Chef;
        var assets = PrefabManager.instance;
        if (!Plugin.FastPoison || !Isolation.LocalProfile || !GameManager.instance.InTestModeVar.Value ||
            !chef || !chef.IsServer || !chef.IsControlled || Bottle || Cheese || !assets ||
            !assets.PoisonBottlePrefab || !assets.PoisonBottlePrefab.TryGetComponent<RatPoison>(out var bottle) ||
            !assets.CheeseTrianglePrefab || !assets.CheeseTrianglePrefab.GetComponent<Poisonable>() ||
            !assets.CheeseTrianglePrefab.GetComponent<RatEatable>() || !assets.PoisonDecalPrefab)
        {
            Room.Trace("Poison practice could not place the bottle and cheese.");
            return;
        }
        var body = chef.CharacterController;
        var point = body.bounds.center + body.transform.forward * .72f;
        point.y = body.bounds.min.y + .14f;
        var side = body.transform.right * .43f;
        try
        {
            Bottle = Object.Instantiate(bottle, point - side, Quaternion.identity);
            Cheese = Object.Instantiate(assets.CheeseTrianglePrefab, point + side, Quaternion.identity);
            Target = Cheese.GetComponent<Poisonable>();
            Bottle.NetworkObject.Spawn(destroyWithScene: true);
            Cheese.NetworkObject.Spawn(destroyWithScene: true);
            Physics.SyncTransforms();
        }
        catch (System.Exception error)
        {
            Clear();
            Room.Trace("Poison practice could not spawn its pair. " + error);
        }
    }

    // 练习瓶只给这块奶酪用，餐厅原有的瓶和食物仍可互相搭配。
    [HarmonyPostfix, HarmonyPatch(typeof(Poisonable), nameof(Poisonable.CanBeInteractedBy))]
    private static void Pair(Poisonable __instance, PlayerController po, ref bool __result)
    {
        if (__result && Target && Bottle)
            __result = (__instance == Target) == (po.HeldObject == Bottle);
    }

    [HarmonyPrefix, HarmonyPatch(typeof(Poisonable), nameof(Poisonable.PoisonFoodServerRpc))]
    private static bool Before(Poisonable __instance, NetworkBehaviourReference poisonReference, out HashSet<ulong> __state)
    {
        __state = null;
        if (!Bottle || !Target)
            return true;
        bool ours = poisonReference.TryGet(out RatPoison bottle) && bottle == Bottle;
        if (__instance != Target)
            return !ours;
        if (ours && !Mark)
            __state = new HashSet<ulong>(__instance.NetworkManager.SpawnManager.SpawnedObjects.Keys);
        return ours;
    }

    // 房主的原版 RPC 同步生成贴花。仅登记这次新增、在本块奶酪位置的那一张。
    [HarmonyPostfix, HarmonyPatch(typeof(Poisonable), nameof(Poisonable.PoisonFoodServerRpc))]
    private static void After(Poisonable __instance, HashSet<ulong> __state)
    {
        if (__state == null || Mark || !Target || Target != __instance || !Target.IsSpawned)
            return;
        uint prefab = PrefabManager.instance.PoisonDecalPrefab.GetComponent<NetworkObject>().PrefabIdHash;
        foreach (var obj in Target.NetworkManager.SpawnManager.SpawnedObjects.Values)
            if (obj && obj.IsSpawned && obj.PrefabIdHash == prefab && !__state.Contains(obj.NetworkObjectId) &&
                (obj.transform.position - Target.transform.position).sqrMagnitude < .0001f)
            {
                Mark = obj;
                return;
            }
    }

    internal static void Clear()
    {
        if (!Requested)
            return;
        var chef = Exercises.Chef;
        if (Target && Target.IsSpawned && Target.IsServer && Target.IsTimingVar.Value && Target.NetworkManager &&
            Target.NetworkManager.IsListening && !Target.NetworkManager.ShutdownInProgress)
            Target.StopTimedInteractionServerRpc();
        foreach (var action in new Interactable[] { Target, Bottle, Cheese })
            if (chef && action)
            {
                chef.PossibleInteractables.Remove(action);
                chef.LastInteractedInteractables.Remove(action);
            }
        Remove(Mark);
        Remove(Cheese ? Cheese.NetworkObject : null);
        Remove(Bottle ? Bottle.NetworkObject : null);
        Mark = null;
        Target = null;
        Cheese = Bottle = null;
    }

    private static void Remove(NetworkObject obj)
    {
        if (!obj)
            return;
        if (!obj.IsSpawned)
        {
            Object.Destroy(obj.gameObject);
            return;
        }
        if (!obj.NetworkManager || !obj.NetworkManager.IsServer || !obj.NetworkManager.IsListening ||
            obj.NetworkManager.ShutdownInProgress)
            return;
        if (obj.TryGetComponent<PickUpInteractable>(out var item) && item.HeldBy is PlayerController holder &&
            holder && holder.IsSpawned && holder.HeldObject == item)
            item.Drop(holder);
        obj.Despawn();
    }
}
