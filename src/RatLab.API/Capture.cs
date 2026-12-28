using System.Collections.Generic;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.API;

/// <summary>只在调用方明确启用的对抗局中校验抓取。API 单独安装时不改变规则。</summary>
[HarmonyPatch(typeof(RatPickupInteractable))]
public static class Capture
{
    private static readonly Dictionary<ulong, float> ProtectedUntil = new();
    private static readonly Dictionary<ulong, double> BlockedUntil = new();
    private static bool _guarded;
    private static bool Guarded => _guarded && Round.Active;

    internal static void Reset()
    {
        _guarded = false;
        ProtectedUntil.Clear();
        BlockedUntil.Clear();
    }

    public static void GuardThisRound() => _guarded = Round.Active;

    public static float BlockSecondsLeft(ulong chefId) => Guarded ? Remaining(chefId) : 0f;

    private static float Remaining(ulong chefId) =>
        BlockedUntil.TryGetValue(chefId, out double until) ? (float)System.Math.Max(0, until - NetworkManager.Singleton.ServerTime.Time) : 0f;

    public static void BlockGrabs(ChefController chef, float seconds)
    {
        if (Guarded && chef && chef.IsSpawned && seconds > Remaining(chef.OwnerClientId))
            BlockedUntil[chef.OwnerClientId] = chef.NetworkManager.ServerTime.Time + seconds;
    }

    public static bool TryEscape(RatController rat, float disarmSeconds, float safeSeconds)
    {
        if (!Round.Active || !rat || !rat.IsSpawned || rat.IsStunnedOrDead()
            || !rat.HeldByVar.Value.TryGet(out ChefController cook) || !cook || !cook.IsSpawned || cook.HeldRat != rat)
            return false;

        var action = rat.GetComponentInChildren<RatPickupInteractable>();
        if (!action || !action.IsSpawned || action.Rat != rat)
            return false;

        // 原版解绑会同步通知持有关系的订阅者，返回时可能已换局。
        int round = Round.Id;
        action.DropRatServerRpc(new NetworkBehaviourReference(rat), new NetworkBehaviourReference(cook));
        if (Round.Id != round || !Round.Active || rat.IsHeldByChef || cook.HeldRat == rat)
            return false;

        GuardThisRound();
        BlockGrabs(cook, disarmSeconds);
        ProtectedUntil[rat.OwnerClientId] = Time.time + safeSeconds;
        return true;
    }

    [HarmonyPrefix, HarmonyPatch(nameof(RatPickupInteractable.PickUpRatServerRpc))]
    private static bool PickUp(RatPickupInteractable __instance, NetworkBehaviourReference rat,
        NetworkBehaviourReference chef)
    {
        if (!Guarded)
            return true;

        if (!rat.TryGet(out RatController mouse) || !mouse || !mouse.IsSpawned || mouse != __instance.Rat || mouse.IsHeldByChef
            || !chef.TryGet(out ChefController cook) || !cook || !cook.IsSpawned || cook.IsHoldingItem)
            return false;

        if (ProtectedUntil.TryGetValue(mouse.OwnerClientId, out float until) && until > Time.time)
            return false;

        return Remaining(cook.OwnerClientId) <= 0f;
    }

    // 放下和送笼都要验双方的引用，迟到的请求不能把已挣脱的老鼠送回笼里。
    [HarmonyPrefix, HarmonyPatch(nameof(RatPickupInteractable.DropRatServerRpc))]
    private static bool Drop(RatPickupInteractable __instance, NetworkBehaviourReference rat,
        NetworkBehaviourReference chef)
    {
        if (!Guarded)
            return true;

        return rat.TryGet(out RatController mouse) && mouse && mouse.IsSpawned && mouse == __instance.Rat
            && chef.TryGet(out ChefController cook) && cook && cook.IsSpawned && cook.HeldRat == mouse
            && mouse.HeldByVar.Value.Equals(chef);
    }

    [HarmonyPrefix, HarmonyPatch(nameof(RatPickupInteractable.DropRatAndTeleportServerRpc))]
    private static bool Cage(RatPickupInteractable __instance, NetworkBehaviourReference rat,
        NetworkBehaviourReference chef) => Drop(__instance, rat, chef);
}
