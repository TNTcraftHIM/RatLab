using System;

namespace RatLab.Advanced;

/// <summary>进出过渡都不接受连按。完全隐身后只由本人再次发动才开始显形。冷却由职业时钟单独管。</summary>
internal struct CloakRules
{
    private const double Epsilon = 1e-6;
    public const double BurstSeconds = 1d;
    public const int BurstSpeed = 50;

    public CloakPhase Phase { get; private set; }
    public double At { get; private set; }

    // 显形起点晚于首次渐隐，必定大于零。身体编号则可以为零，不能拿来区分空帧。
    private static bool InBurst(double at, double elapsed, double exit) =>
        at > 0 && elapsed + Epsilon >= exit && elapsed + Epsilon < exit + BurstSeconds;

    public readonly bool Bursting(double now, double exit) =>
        Phase is CloakPhase.None or CloakPhase.Leaving && InBurst(At, now - At, exit);

    // HUD 与移动共享同一条曲线。显形后，迟到的 Leaving 帧和新的 None 帧使用同一个显形起点。
    public static float SpeedPercent(in Frame state, double now, double enter, double exit, float slow, float speed)
    {
        if (state.Job != Job.Chef || state.Style != ChefStyle.Cloak || state.CloakActor != state.Actor)
            return 0;

        double elapsed = now - state.CloakAt;
        switch (AtTime(state.Cloak, elapsed, enter, exit))
        {
            case CloakPhase.Hidden:
                return speed;
            case CloakPhase.Leaving:
                double progress = Math.Max(0, elapsed / exit);
                float minimum = -slow;
                if (progress < .3)
                    return Ease(speed, minimum, progress / .3);
                return progress <= .9 ? minimum : Ease(minimum, 0, (progress - .9) / .1);
            case CloakPhase.None when InBurst(state.CloakAt, elapsed, exit):
                double burst = Math.Max(0, (elapsed - exit) / BurstSeconds);
                if (burst < .3)
                    return Ease(0, BurstSpeed, burst / .3);
                return burst <= .85 ? BurstSpeed : Ease(BurstSpeed, 0, (burst - .85) / .15);
            default:
                return 0;
        }
    }

    private static float Ease(float start, float end, double t) => (float)(start + (end - start) * t * t * (3 - 2 * t));

    public bool Enter(double now, double enter, double exit)
    {
        // 输入可能先于本帧的状态更新到达。
        Tick(now, enter, exit);
        if (Phase != CloakPhase.None)
            return false;
        Phase = CloakPhase.Entering;
        At = now;
        return true;
    }

    public bool Leave(double now, double enter, double exit)
    {
        Tick(now, enter, exit);
        if (Phase != CloakPhase.Hidden)
            return false;
        Phase = CloakPhase.Leaving;
        At = now;
        return true;
    }

    // 各端无需等下一份状态帧，在同一服务器时刻解除交互和视听限制。
    public static CloakPhase AtTime(CloakPhase phase, double elapsed, double enter, double exit) => phase switch
    {
        CloakPhase.Entering when elapsed + Epsilon >= enter => CloakPhase.Hidden,
        CloakPhase.Leaving when elapsed + Epsilon >= exit => CloakPhase.None,
        _ => phase
    };

    public static bool Active(CloakPhase phase, double elapsed, double enter, double exit) =>
        AtTime(phase, elapsed, enter, exit) != CloakPhase.None;

    public bool Tick(double now, double enter, double exit)
    {
        var next = AtTime(Phase, now - At, enter, exit);
        bool changed = Phase != next;
        Phase = next;
        if (Phase == CloakPhase.None && At > 0 && !Bursting(now, exit))
        {
            At = 0;
            return true;
        }
        return changed;
    }

    // 每段从起点响铃，迟到时只响当前一拍。和阶段切换共用余量，结束时不多响一声。
    public static bool TakeBeat(CloakPhase phase, double elapsed, double enter, double exit, ref int played)
    {
        if (elapsed < 0 || AtTime(phase, elapsed, enter, exit) != phase)
            return false;
        int beat = phase switch
        {
            CloakPhase.Entering => 1 + (int)((elapsed + Epsilon) * 2 / enter),
            CloakPhase.Leaving => 1 + (int)((elapsed + Epsilon) * 3 / exit),
            _ => 0
        };
        if (beat <= played)
            return false;
        played = beat;
        return true;
    }

    public static float Opacity(CloakPhase phase, double elapsed, double enter, double exit) =>
        AtTime(phase, elapsed, enter, exit) switch
        {
            CloakPhase.Entering => 1f - Progress(elapsed, enter),
            CloakPhase.Hidden => 0f,
            CloakPhase.Leaving => Progress(elapsed, exit),
            _ => 1f
        };

    private static float Progress(double elapsed, double duration) => (float)Math.Max(0, elapsed / duration);
}
