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
    private static readonly Dictionary<ulong, float> BlockedUntil = new();
    private static bool _guarded;

    internal static void Reset()
    {
        _guarded = false;
        ProtectedUntil.Clear();
        BlockedUntil.Clear();
    }

    public static void GuardThisRound() => _guarded = Round.Active;

    public static float BlockSecondsLeft(ulong chefId, float extraSeconds = 0f) =>
        BlockedUntil.TryGetValue(chefId, out float until) ? Mathf.Max(0f, until + extraSeconds - Time.time) : 0f;

    public static void BlockGrabs(ChefController chef, float seconds)
    {
        if (_guarded && Round.Active && chef && chef.IsSpawned && seconds > BlockSecondsLeft(chef.OwnerClientId))
            BlockedUntil[chef.OwnerClientId] = Time.time + seconds;
    }

    public static bool TryEscape(RatController rat, float disarmSeconds, float safeSeconds)
    {
        if (!Round.Active || !rat || !rat.IsSpawned || rat.IsStunnedOrDead()
            || !rat.HeldByVar.Value.TryGet(out ChefController cook) || !cook || cook.HeldRat != rat)
            return false;

        var action = rat.GetComponentInChildren<RatPickupInteractable>();
        if (!action || !action.CanDropVar.Value)
            return false;

        // 复用游戏双向解绑和掉落音效，确认成功后才记冷却。
        GuardThisRound();
        action.DropRatServerRpc(new NetworkBehaviourReference(rat), new NetworkBehaviourReference(cook));
        if (rat.IsHeldByChef)
            return false;

        BlockGrabs(cook, disarmSeconds);
        ProtectedUntil[rat.OwnerClientId] = Time.time + safeSeconds;
        return true;
    }

    [HarmonyPrefix, HarmonyPatch(nameof(RatPickupInteractable.PickUpRatServerRpc))]
    private static bool PickUp(RatPickupInteractable __instance, NetworkBehaviourReference rat,
        NetworkBehaviourReference chef)
    {
        if (!_guarded || !Round.Active)
            return true;

        if (!rat.TryGet(out RatController mouse) || !mouse || mouse != __instance.Rat || mouse.IsHeldByChef
            || !chef.TryGet(out ChefController cook) || !cook || cook.IsHoldingItem)
            return false;

        if (ProtectedUntil.TryGetValue(mouse.OwnerClientId, out float until) && until > Time.time)
            return false;

        return BlockSecondsLeft(cook.OwnerClientId) <= 0f;
    }

    // 放下和送笼都要验双方的引用，迟到的请求不能把已挣脱的老鼠送回笼里。
    [HarmonyPrefix, HarmonyPatch(nameof(RatPickupInteractable.DropRatServerRpc))]
    private static bool Drop(RatPickupInteractable __instance, NetworkBehaviourReference rat,
        NetworkBehaviourReference chef)
    {
        if (!_guarded || !Round.Active)
            return true;

        return rat.TryGet(out RatController mouse) && mouse && mouse == __instance.Rat
            && chef.TryGet(out ChefController cook) && cook && cook.HeldRat == mouse
            && mouse.HeldByVar.Value.Equals(chef);
    }

    [HarmonyPrefix, HarmonyPatch(nameof(RatPickupInteractable.DropRatAndTeleportServerRpc))]
    private static bool Cage(RatPickupInteractable __instance, NetworkBehaviourReference rat,
        NetworkBehaviourReference chef) => Drop(__instance, rat, chef);
}
