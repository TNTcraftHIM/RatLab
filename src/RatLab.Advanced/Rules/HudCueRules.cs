using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace RatLab.Advanced;

[StructLayout(LayoutKind.Sequential, Pack = 1)]
internal readonly struct ThunderOutcome
{
    private const byte ChefBit = 1, RobotBit = 2;
    public readonly byte Flags;
    public readonly byte Woken;
    public readonly byte Freed;

    internal ThunderOutcome(bool chefDropped, bool robotDropped, int woken, int freed)
    {
        Flags = (byte)((chefDropped ? ChefBit : 0) | (robotDropped ? RobotBit : 0));
        Woken = (byte)Math.Min(byte.MaxValue, Math.Max(0, woken));
        Freed = (byte)Math.Min(byte.MaxValue, Math.Max(0, freed));
    }

    internal bool ChefDropped => (Flags & ChefBit) != 0;
    internal bool RobotDropped => (Flags & RobotBit) != 0;
    internal bool Empty => Flags == 0 && Woken == 0 && Freed == 0;

    internal string Describe(Func<string, string> lookup, Func<string, int, string> format)
    {
        if (Empty)
            return lookup("shaman.empty");
        var parts = new List<string>(4);
        if (ChefDropped)
            parts.Add(lookup("shaman.dropped"));
        if (RobotDropped)
            parts.Add(lookup("shaman.robot"));
        if (Woken > 0)
            parts.Add(Woken == 1 ? lookup("shaman.woke-one") : format("shaman.woke", Woken));
        if (Freed > 0)
            parts.Add(Freed == 1 ? lookup("shaman.freed-one") : format("shaman.freed", Freed));
        return string.Join(" · ", parts);
    }
}

internal struct WildcardCueState
{
    public uint Epoch;
    public double SeenRotationAt;
    public double WarnedRotationAt;
    public bool Initialized;
}

internal static class HudCueRules
{
    // 百变鼠换招前 3 秒响一声，换完正中短报新技能名。来源：评审定稿。
    internal const double WildcardWarnSeconds = 3d;

    // 提示停留按字数算：中文每秒最多 9 字，英文每秒最多 20 字符，再短不少于六分之五秒（见 docs/standards.md）。
    internal static float ReadSeconds(string text, float minimum = 1.4f)
    {
        float floor = Math.Max(minimum, 5f / 6f);
        if (string.IsNullOrEmpty(text))
            return floor;
        bool cjk = false;
        for (int i = 0; i < text.Length; i++)
            if (text[i] >= '\u3400')
            {
                cjk = true;
                break;
            }
        return Math.Max(floor, text.Length / (cjk ? 9f : 20f));
    }

    // 同时只有一条正中提示，危险优先。非紧急横幅不能顶掉仍在显示的紧急提醒。
    internal static bool CanShowBanner(bool incomingUrgent, float now, bool currentUrgent, float currentUntil) =>
        incomingUrgent || !currentUrgent || now >= currentUntil;

    internal static string SwappedKey(bool spirit, bool held) =>
        spirit ? held ? "swap.body-held" : "swap.body" : held ? "swap.held" : "swap.other";

    internal static string FighterHintKey(bool active, bool burstCooling, bool escapeCooling) =>
        active ? null :
        burstCooling ? (escapeCooling ? "fighter.escape-only" : "fighter.shared") :
        escapeCooling ? "fighter.escape-wait" : "fighter.ready";

    // 保留自有读数条的被动职业没有显式提示时，退回到真实受阻原因。
    internal static string OwnBarFallbackKey(bool isShell, bool stunned, string situationHint, string situationStatus) =>
        isShell ? "puppet.carried" :
        stunned ? "blocked.stunned" :
        situationHint ?? situationStatus;

    internal static (bool Warn, bool Rotated) ObserveWildcard(uint epoch, bool active,
        double rotationAt, double serverTime, ref WildcardCueState state)
    {
        if (epoch == 0)
        {
            state = default;
            return default;
        }
        if (state.Epoch != epoch)
            state = new WildcardCueState { Epoch = epoch };
        if (!active || rotationAt <= 0d)
            return default;
        if (!state.Initialized)
        {
            state.Initialized = true;
            state.SeenRotationAt = rotationAt;
            double initialLeft = rotationAt - serverTime;
            if (initialLeft > 0d && initialLeft <= WildcardWarnSeconds)
            {
                state.WarnedRotationAt = rotationAt;
                return (true, false);
            }
            return default;
        }
        if (rotationAt > state.SeenRotationAt)
        {
            state.SeenRotationAt = rotationAt;
            double nextLeft = rotationAt - serverTime;
            if (nextLeft > 0d && nextLeft <= WildcardWarnSeconds)
                state.WarnedRotationAt = rotationAt;
            return (false, true);
        }
        double left = rotationAt - serverTime;
        if (left > 0d && left <= WildcardWarnSeconds && state.WarnedRotationAt != rotationAt)
        {
            state.WarnedRotationAt = rotationAt;
            return (true, false);
        }
        return default;
    }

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
