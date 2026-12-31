using System;
using System.Collections.Generic;

namespace RatLab.Advanced;

internal static class HudCueRules
{
    // 爪印统一用蓝色（#246BE0）：浅色地板与暗面下 WCAG 对比度均 ≥ 3:1，和黄色叹号明确区分。
    internal static readonly (byte R, byte G, byte B) PawColor = (36, 107, 224);

    // 同一次报点的图标和传送从同一服务器时刻起算，但图标可能留得更久。
    internal static bool SameReportWindow(double markerUntil, double jumpUntil, double markerSeconds, double jumpSeconds) =>
        jumpUntil > 0 && Math.Abs((markerUntil - markerSeconds) - (jumpUntil - jumpSeconds)) < .000001d;

    internal static int SelectNearestReportIndex(IReadOnlyList<(float Dx, float Dy, float Dz, ulong Actor)> candidates)
    {
        if (candidates == null)
            return -1;
        int best = -1;
        float shortest = float.PositiveInfinity;
        for (int i = 0; i < candidates.Count; i++)
        {
            var item = candidates[i];
            // 与 ShepherdJump.Try 的 Vector3.sqrMagnitude 保持相同的单精度和等距顺序。
            float distance = item.Dx * item.Dx + item.Dy * item.Dy + item.Dz * item.Dz;
            if (distance < shortest || (best >= 0 && distance == shortest && item.Actor < candidates[best].Actor))
            {
                best = i;
                shortest = distance;
            }
        }
        return best;
    }

    internal static (string Key, bool Urgent) ShepherdCalloutKey(bool canJump, bool holdingItem, bool sprintBound,
        bool hasLanding = true)
    {
        if (!sprintBound)
            return ("shepherd.callout-unbound", true);
        if (holdingItem)
            return ("shepherd.callout-hands", false);
        if (!canJump)
            return ("shepherd.callout-busy", true);
        return hasLanding ? ("shepherd.callout-ready", false) : ("shepherd.callout-blocked", true);
    }

    internal static int CageMultiplier(in Frame frame, bool playing) =>
        playing && frame.Phase == Phase.Match && frame.Job is not (Job.Chef or Job.Ghost) &&
        frame.CageMultiplier is 2 or 4 or 6 ? frame.CageMultiplier : 0;

    internal static bool ShouldAnnounceCageHunger(uint currentEpoch, int multiplier,
        ref (uint Epoch, int Multiplier) announced)
    {
        if (multiplier <= 0 || currentEpoch == 0)
        {
            announced = default;
            return false;
        }
        if (announced == (currentEpoch, multiplier))
            return false;
        announced = (currentEpoch, multiplier);
        return true;
    }
}
