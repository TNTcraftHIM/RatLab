using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace RatLab.Advanced;

[HarmonyPatch(typeof(ChefController), "FixedUpdate")]
internal static class ChefMovement
{
    private static readonly List<(AlertMessageElement Marker, ulong Chef, double Until, ulong Actor, double Deadline)> Reports = new();
    private static readonly List<(float Dx, float Dy, float Dz, ulong Actor)> ReportCandidates = new();
    private static readonly List<AlertMessageElement> ActiveReportMarkers = new();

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
            Reports.Add((marker, chef.NetworkObjectId, System.Math.Min(cast.Start, now + marker.MaxTime), cast.Actor, cast.Start));
    }

    // 同一批里可能有多只鼠。只查报点时的位置，最近处无落脚空间就试下一处。
    internal static bool NearestReport(ChefController chef, double now, out AlertMessageElement marker)
    {
        marker = null;
        if (!chef || !chef.IsSpawned || !chef.IsOwner || !chef.IsControlled || !chef.CharacterController || Reports.Count == 0)
            return false;
        double until = chef.IsServer ? ShepherdJump.Until(chef) :
            LocalView.TryGetState(chef, out var state) ? state.BoostUntil : 0;
        if (until <= now || !ShepherdJump.Revealing(chef, until))
            return false;

        var origin = chef.CharacterController.transform.position;
        foreach (var report in Reports)
        {
            if (!report.Marker || !report.Marker.isActiveAndEnabled || now >= report.Until ||
                report.Chef != chef.NetworkObjectId || !HudCueRules.SameReportWindow(report.Deadline, until,
                    ShepherdJump.MarkerSeconds, ShepherdJump.Seconds))
                continue;
            var delta = report.Marker.WorldPos - origin;
            ReportCandidates.Add((delta.x, delta.y, delta.z, report.Actor));
            ActiveReportMarkers.Add(report.Marker);
        }
        while (ReportCandidates.Count != 0)
        {
            int index = HudCueRules.SelectNearestReportIndex(ReportCandidates);
            if (index < 0)
                break;
            var candidate = ActiveReportMarkers[index];
            if (ShepherdLanding.Try(chef, candidate.WorldPos, out _))
            {
                marker = candidate;
                break;
            }
            ReportCandidates.RemoveAt(index);
            ActiveReportMarkers.RemoveAt(index);
        }
        ReportCandidates.Clear();
        ActiveReportMarkers.Clear();
        return marker;
    }

    internal static void ClearReports()
    {
        foreach (var report in Reports)
            HudArt.DestroyOwned(report.Marker);
        Reports.Clear();
    }

    // 原版在靠近标记三秒后会提前收起。持物、停步时也保留静态报点，到房主给的截止时间再撤。
    private static void TickReports(ChefController chef)
    {
        double now = chef.NetworkManager.ServerTime.Time;
        for (int i = Reports.Count - 1; i >= 0; i--)
        {
            var report = Reports[i];
            if (!report.Marker || now >= report.Until || report.Chef != chef.NetworkObjectId)
            {
                HudArt.DestroyOwned(report.Marker);
                Reports.RemoveAt(i);
            }
            else
                report.Marker.ResetTime();
        }
    }

    private static int ReportBoost(ChefController chef)
    {
        var body = chef.CharacterController;
        if (Reports.Count == 0 || !body || !body.enabled || !body.isGrounded ||
            !InputController.instance || !chef.CanControlCharacter())
            return 0;
        var move = InputController.instance.GetMove().normalized;
        var forward = body.transform.forward;
        var input = forward * move.y + body.transform.right * move.x;
        var velocity = body.velocity;
        velocity.y = 0;
        var position = body.transform.position;
        foreach (var report in Reports)
        {
            if (!report.Marker.isActiveAndEnabled || move.y <= 0)
                continue;
            var direction = report.Marker.WorldPos - position;
            direction.y = 0;
            direction = direction.normalized;
            if (TrailRules.TowardReport(Vector3.Dot(forward, direction), Vector3.Dot(input, direction),
                Vector3.Dot(velocity, direction), velocity.sqrMagnitude))
                return Tuning.Current.MoleBoost;
        }
        return 0;
    }

    [HarmonyPrefix]
    private static void Before(ChefController __instance, out (float Walk, float Crouch, Vector3 Pull)? __state)
    {
        __state = null;
        var chef = __instance;
        if (!chef.IsOwner || !chef.IsSpawned)
            return;
        if (Gamble.Contains(chef))
        {
            // 入场时清除水平惯性，开局后靠原版移动接近碗和追鼠。
            if (Gamble.Phase == GambleResult.Preparing)
                chef.Velocity.x = chef.Velocity.z = 0f;
            return;
        }
        bool current = LocalView.TryGetState(chef, out var state);
        if (Reports.Count > 0 && current && state.Style == ChefStyle.Shepherd)
            TickReports(chef);
        float boost = !current ? 0 : RoleRuntime.Boost != 0f ? RoleRuntime.Boost * 100f :
            CloakRules.SpeedPercent(state, chef.NetworkManager.ServerTime.Time);
        if (boost == 0)
        {
            if (chef.IsHoldingItem)
                boost = LocalView.CarryBoost(chef);
            else if (current && state.Style == ChefStyle.Shepherd && state.MoleOwnerPlusOne != 0)
                boost = ReportBoost(chef);
            else
                boost = Hunt.Boost(chef);
        }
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
    }
}
