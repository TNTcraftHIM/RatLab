using HarmonyLib;
using UnityEngine;

namespace RatLab.Advanced;

[HarmonyPatch(typeof(ChefController), "FixedUpdate")]
internal static class ChefMovement
{
    [HarmonyPrefix]
    private static void Before(ChefController __instance, out (float Walk, float Crouch, Vector3 Pull)? __state)
    {
        __state = null;
        var chef = __instance;
        if (!chef.IsOwner || !chef.IsSpawned)
            return;
        int boost;
        if (LocalView.TryGetState(chef, out var state) && state.Cloak != CloakPhase.None &&
            state.CloakActor == chef.NetworkObjectId)
        {
            var phase = CloakRules.AtTime(state.Cloak, chef.NetworkManager.ServerTime.Time - state.CloakAt);
            boost = CloakRules.SpeedPercent(phase);
        }
        else
            boost = chef.IsHoldingItem ? LocalView.CarryBoost(chef) : Hunt.Boost(chef);
        var pull = Tug.Before(chef);
        if (boost == 0 && pull == Vector3.zero)
            return;
        // 原版先给水平速度乘 Drag 再调用 Move。后缀只扣掉本步临时施加的分量。
        __state = (chef.Acceleration, chef.CrouchAcceleration, pull * chef.Drag);
        chef.Velocity += pull;
        chef.Acceleration *= 1f + boost * .01f;
        chef.CrouchAcceleration *= 1f + boost * .01f;
    }

    [HarmonyPostfix]
    private static void After(ChefController __instance, (float Walk, float Crouch, Vector3 Pull)? __state)
    {
        if (__state is { } saved)
        {
            __instance.Acceleration = saved.Walk;
            __instance.CrouchAcceleration = saved.Crouch;
            __instance.Velocity -= saved.Pull;
        }
        StrongRush.Move(__instance);
    }
}
