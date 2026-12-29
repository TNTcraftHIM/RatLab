using HarmonyLib;
using RatLab.API;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.Advanced;

/// <summary>本局只可能有一名傀儡师。两个原生身体保持各自身份，房主只维护它们的配对。</summary>
[HarmonyPatch]
internal static class Puppet
{
    public static RatController Actor { get; private set; }
    public static RatController Shell { get; private set; }
    private static bool _caught;
    public static bool Active => !_caught && Actor && Actor.IsSpawned && Shell && Shell.IsSpawned &&
        !Actor.IsStunnedOrDead() && !Actor.IsHeldByChef && !Shell.IsHeldByChef &&
        (Plugin.Active || LocalView.InMatch);
    public static bool IsActor(RatController rat) => Active && Actor == rat;
    public static bool IsShell(RatController rat) => Active && Shell == rat;

    private static float Cost => Tuning.Current.PuppetCost / 100f;
    public static bool CanPay(float hunger) => hunger > Cost;

    // 原版死亡鼠进入停放状态后，真正的玩家已经在操作幽灵。练习房另有无人陪练。
    private static bool Available(RatController rat, bool shell)
    {
        if (!rat || !rat.IsSpawned || Shepherd.IsMole(Plugin.Seat(rat)) ||
            !RatStatus.Free(rat) || rat.IsInCage() ||
            rat.TeleporterFadeProgress > .05f || rat.GetCurrentDeathZone())
            return false;
        bool dead = rat.RatStateVar.Value == RatController.RatState.Dead;
        if (dead ? !shell || rat.HeldObject : rat.IsStunnedOrDead())
            return false;
        ulong control = rat.ControllingClientIdVar.Value;
        if (GameManager.instance.InTestModeVar.Value && control == 1200)
            return true;
        return dead ? control == RatStatus.Parked : Round.ControlledPlayer(rat.OwnerClientId) == rat;
    }

    public static bool TryStart(RatController rat)
    {
        if (!ReferenceEquals(Actor, null) || !rat || !rat.IsServer || !CanPay(rat.HungerAmountVar.Value) ||
            !Available(rat, false) || rat.HeldObject)
            return false;

        var game = GameManager.instance;
        var origin = rat.CharacterController.transform.position;
        RatController nearest = null;
        Interactable[] actions = null;
        float best = RatStatus.Reach * RatStatus.Reach;
        foreach (var other in game.RatControllers)
        {
            if (!other || other == rat || !other.IsSpawned ||
                (!game.InTestModeVar.Value && other.OwnerClientId == rat.OwnerClientId))
                continue;
            float distance = (other.CharacterController.transform.position - origin).sqrMagnitude;
            if (!(distance <= best) || (nearest && distance == best && other.NetworkObjectId > nearest.NetworkObjectId) ||
                !Available(other, true) || !RatStatus.CanDropForMove(other) || !RatStatus.ClearPath(rat, other))
                continue;
            if (actions == null)
            {
                actions = Object.FindObjectsByType<Interactable>(FindObjectsSortMode.None);
                if (RatStatus.Interacting(rat, actions))
                    return false;
            }
            if (RatStatus.Interacting(other, actions))
                continue;
            nearest = other;
            best = distance;
        }
        if (!nearest || !RatStatus.DropForMove(nearest))
            return false;

        rat.HungerAmountVar.Value -= Cost;
        Actor = rat;
        Shell = nearest;
        Shell.HeldByVar.OnValueChanged += Grabbed;
        Follow();
        return true;
    }

    // 厨师可能在下一轮 Tick 前遭雷击、松手。一次成功抓持仍须解除套身。
    private static void Grabbed(NetworkBehaviourReference previous, NetworkBehaviourReference current) =>
        _caught |= Shell && Shell.IsHeldByChef;

    // 自然饥饿仍由原版结算。只有房主追加消耗，客机从原版饱食条读取。
    public static bool Tick()
    {
        if (ReferenceEquals(Actor, null))
            return false;
        if (_caught || !Available(Actor, false) || !Available(Shell, true))
            return Release();
        float left = Actor.HungerAmountVar.Value - Tuning.Current.PuppetDrainTenths / 1000f * Time.deltaTime;
        Actor.HungerAmountVar.Value = Mathf.Max(0f, left);
        return left <= 0f && Release();
    }

    public static bool Release()
    {
        if (ReferenceEquals(Actor, null))
            return false;
        Shell.HeldByVar.OnValueChanged -= Grabbed;
        _caught = false;
        Actor = Shell = null;
        PuppetLook.Reset();
        return true;
    }

    // 客机只从当前局次的房主帧恢复关系。晚于帧生成的身体会在下一帧补齐。
    public static void Receive(in Frame state)
    {
        var game = GameManager.instance;
        if (game && game.IsHost)
            return;
        if (!game || state.PuppetActor == state.PuppetShell)
        {
            Release();
            return;
        }
        if (Active && Actor.NetworkObjectId == state.PuppetActor && Shell.NetworkObjectId == state.PuppetShell)
            return;
        Release();
        RatController actor = null, shell = null;
        foreach (var rat in game.RatControllers)
        {
            if (!rat || !rat.IsSpawned)
                continue;
            if (rat.NetworkObjectId == state.PuppetActor)
                actor = rat;
            if (rat.NetworkObjectId == state.PuppetShell)
                shell = rat;
        }
        if (actor && shell)
        {
            Actor = actor;
            Shell = shell;
        }
    }

    public static void Follow()
    {
        if (!Active)
            return;
        Shell.CharacterController.transform.position = Actor.CharacterController.transform.position;
    }

    // 两个碰撞体都可能被准星选中。选中外层直接走原版，选中内层只转给外层自己的抓取器。
    // 这次原生调用仍须通过普通禁抓、空手、隐身和身体校验。失败时不能退而抓走内层。
    [HarmonyPrefix, HarmonyPriority(Priority.Last)]
    [HarmonyPatch(typeof(RatPickupInteractable), nameof(RatPickupInteractable.PickUpRatServerRpc))]
    private static bool TryCatch(RatPickupInteractable __instance, NetworkBehaviourReference rat,
        NetworkBehaviourReference chef, bool __runOriginal)
    {
        if (!__runOriginal || !__instance.IsServer || !IsActor(__instance.Rat))
            return __runOriginal;
        if (rat.TryGet(out RatController target) && target == Actor &&
            chef.TryGet(out ChefController cook) && cook && cook.IsSpawned && !cook.IsHoldingItem)
        {
            var pickup = Shell.GetComponentInChildren<RatPickupInteractable>();
            if (pickup && pickup.IsSpawned && pickup.Rat == Shell)
                pickup.PickUpRatServerRpc(new NetworkBehaviourReference(Shell), chef);
        }
        return false;
    }
}
