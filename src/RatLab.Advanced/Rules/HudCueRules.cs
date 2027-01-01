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

    // 一次落雷可能有几个结果，只说最要紧的那一个。
    internal string Describe(Func<string, string> lookup, Func<string, int, string> format) =>
        ChefDropped ? lookup("shaman.dropped") :
        RobotDropped ? lookup("shaman.robot") :
        Freed > 0 ? Freed == 1 ? lookup("shaman.freed-one") : format("shaman.freed", Freed) :
        Woken > 0 ? Woken == 1 ? lookup("shaman.woke-one") : format("shaman.woke", Woken) :
        lookup("shaman.empty");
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
    // 机器厨师的轮廓只给派出它的守望者本人看，隔着墙也看得到。别的厨师、鼠和幽灵不画，机器退场就撤。房主 #16022。
    internal static bool SeesWarden(bool chef, ulong viewer, ulong? owner) => chef && owner == viewer;

    // 轮廓只在机器被挡住时画。「被挡住」和「看得见」来回变时，新状态要连续保持这么久才切，走到墙角不闪。待试玩。
    internal const float WardenOutlineHold = .15f;

    // 想换的状态连续保持满 hold 秒才换。since 记这次想换是从哪一刻开始的，没在等就是负数。
    internal static bool Settle(bool current, bool wanted, float now, ref float since, float hold)
    {
        if (wanted == current)
        {
            since = -1;
            return current;
        }
        if (since < 0)
            since = now;
        if (now - since < hold)
            return current;
        since = -1;
        return wanted;
    }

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

    // 技能条上写的是爆发，挣脱还要等多久只能写在这一行。
    internal static string FighterHintKey(bool active, bool escapeCooling) =>
        !active && escapeCooling ? "fighter.escape-only" : null;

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

    // 搬笼条和准星在两次广播之间一起倒计时。负数表示房主禁用搬笼。
    internal static float CageMoveRemaining(float moveWait, float age) =>
        moveWait < 0f ? moveWait : Math.Max(0f, moveWait - Math.Max(0f, age));

    internal static CageMoveBarState CageMoveBar(bool playing, bool chef, float moveWait, float age,
        float cooldown, bool holding, bool cloaked, bool keyBound = true)
    {
        float rest = CageMoveRemaining(moveWait, age);
        if (!playing || !chef || rest < 0f)
            return default;
        if (rest > 0f)
        {
            float fill = cooldown > 0f ? Math.Max(0f, Math.Min(1f, 1f - rest / cooldown)) : 0f;
            return new CageMoveBarState(true, false, fill, "meter.cooldown", Math.Max(1, (int)Math.Ceiling(rest)));
        }
        if (cloaked)
            return new CageMoveBarState(true, false, 0f, "blocked.unavailable");
        if (holding)
            return new CageMoveBarState(true, false, 0f, "blocked.hands");
        return new CageMoveBarState(true, keyBound, keyBound ? 1f : 0f, "cage.ready");
    }
}

internal readonly struct CageMoveBarState
{
    public readonly bool Visible;
    public readonly bool Ready;
    public readonly float Fill;
    public readonly string StatusKey;
    public readonly int CooldownSeconds;

    public CageMoveBarState(bool visible, bool ready, float fill, string statusKey, int cooldownSeconds = 0)
    {
        Visible = visible;
        Ready = ready;
        Fill = fill;
        StatusKey = statusKey;
        CooldownSeconds = cooldownSeconds;
    }
}
