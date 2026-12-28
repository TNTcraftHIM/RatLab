using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace RatLab.Advanced;

[HarmonyPatch(typeof(ChefController), "FixedUpdate")]
internal static class ChefMovement
{
    private static readonly List<(AlertMessageElement Marker, ulong Chef, double Until)> Reports = new();

    // 标记可能先于个人帧到达。先保留原位置和房主给的截止时间，生效时再核对身份。
    internal static void Report(AlertMessageElement marker, Cast cast)
    {
        var game = GameManager.instance;
        if (!marker || !game || game.GetControlledPlayerController() is not ChefController chef ||
            !chef.IsSpawned || !chef.IsOwner ||
            (LocalView.TryGetState(chef, out var state) && state.Style != ChefStyle.Shepherd))
            return;
        double now = game.NetworkManager.ServerTime.Time;
        if (cast.Start > now && marker.MaxTime > 0)
            Reports.Add((marker, chef.NetworkObjectId, System.Math.Min(cast.Start, now + marker.MaxTime)));
    }

    internal static void ClearReports() => Reports.Clear();

    private static int ReportBoost(ChefController chef)
    {
        var body = chef.CharacterController;
        if (Reports.Count == 0 || !body || !body.enabled || !body.isGrounded ||
            !InputController.instance || !chef.CanControlCharacter())
            return 0;
        double now = chef.NetworkManager.ServerTime.Time;
        var move = InputController.instance.GetMove().normalized;
        var forward = body.transform.forward;
        var input = forward * move.y + body.transform.right * move.x;
        var velocity = body.velocity;
        velocity.y = 0;
        var position = body.transform.position;
        int boost = 0;
        for (int i = Reports.Count - 1; i >= 0; i--)
        {
            var report = Reports[i];
            if (!report.Marker || now >= report.Until || report.Chef != chef.NetworkObjectId)
            {
                Reports.RemoveAt(i);
                continue;
            }
            if (boost != 0 || !report.Marker.isActiveAndEnabled || move.y <= 0)
                continue;
            var direction = report.Marker.WorldPos - position;
            direction.y = 0;
            direction = direction.normalized;
            if (TrailRules.TowardReport(Vector3.Dot(forward, direction), Vector3.Dot(input, direction),
                Vector3.Dot(velocity, direction), velocity.sqrMagnitude))
                boost = 25;
        }
        return boost;
    }

    [HarmonyPrefix]
    private static void Before(ChefController __instance, out (float Walk, float Crouch, Vector3 Pull)? __state)
    {
        __state = null;
        var chef = __instance;
        if (!chef.IsOwner || !chef.IsSpawned)
            return;
        if (ChefStun.Active(chef))
        {
            // 清掉原有水平惯性并阻止本步加速。保留重力、镜头、手里已有的鼠和后缀的正常击退。
            __state = (chef.Acceleration, chef.CrouchAcceleration, Vector3.zero);
            chef.Acceleration = chef.CrouchAcceleration = 0;
            chef.Velocity.x = chef.Velocity.z = 0;
            return;
        }
        int boost;
        bool current = LocalView.TryGetState(chef, out var state);
        if (current && state.Cloak != CloakPhase.None && state.CloakActor == chef.NetworkObjectId)
        {
            var phase = CloakRules.AtTime(state.Cloak, chef.NetworkManager.ServerTime.Time - state.CloakAt);
            boost = CloakRules.SpeedPercent(phase);
        }
        else if (chef.IsHoldingItem)
            boost = LocalView.CarryBoost(chef);
        else if (current && state.Style == ChefStyle.Shepherd && state.MoleOwnerPlusOne != 0)
            boost = ReportBoost(chef);
        else
            boost = Hunt.Boost(chef);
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
