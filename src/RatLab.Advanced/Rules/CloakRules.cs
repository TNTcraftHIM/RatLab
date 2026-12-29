using System;

namespace RatLab.Advanced;

/// <summary>进出过渡都不接受连按。完全隐身后只由本人再次发动才开始显形。</summary>
internal struct CloakRules
{
    private const double Epsilon = 1e-6;
    public const double BurstSeconds = 1d;
    public const int BurstSpeed = 50;
    public static int Cooldown => Tuning.Current.CloakCd;
    public static double EnterSeconds => Tuning.Current.CloakEnterTenths / 10d;
    public static double ExitSeconds => Tuning.Current.CloakExitTenths / 10d;
    public CloakPhase Phase { get; private set; }
    public double At { get; private set; }
    private double _readyAt;
    public float Remaining(double now) =>
        now + Epsilon < _readyAt && !Active(Phase, now - At) ? (float)(_readyAt - now) : 0f;

    // 显形起点晚于首次渐隐，必定大于零。身体编号则可以为零，不能拿来区分空帧。
    private static bool InBurst(double at, double elapsed) =>
        at > 0 && elapsed + Epsilon >= ExitSeconds && elapsed + Epsilon < ExitSeconds + BurstSeconds;

    public bool Bursting(double now) =>
        Phase is CloakPhase.None or CloakPhase.Leaving && InBurst(At, now - At);

    // HUD 与移动共享同一条曲线。显形后，迟到的 Leaving 帧和新的 None 帧使用同一个显形起点。
    public static float SpeedPercent(in Frame state, double now)
    {
        if (state.Job != Job.Chef || state.Style != ChefStyle.Cloak || state.CloakActor != state.Actor)
            return 0;

        double elapsed = now - state.CloakAt;
        switch (AtTime(state.Cloak, elapsed))
        {
            case CloakPhase.Hidden:
                return Tuning.Current.CloakSpeed;
            case CloakPhase.Leaving:
                double progress = Math.Max(0, elapsed / ExitSeconds);
                int minimum = -Tuning.Current.CloakSlow;
                if (progress < .3)
                    return Ease(Tuning.Current.CloakSpeed, minimum, progress / .3);
                return progress <= .9 ? minimum : Ease(minimum, 0, (progress - .9) / .1);
            case CloakPhase.None when InBurst(state.CloakAt, elapsed):
                double burst = Math.Max(0, (elapsed - ExitSeconds) / BurstSeconds);
                if (burst < .3)
                    return Ease(0, BurstSpeed, burst / .3);
                return burst <= .85 ? BurstSpeed : Ease(BurstSpeed, 0, (burst - .85) / .15);
            default:
                return 0;
        }
    }

    private static float Ease(int start, int end, double t) => (float)(start + (end - start) * t * t * (3 - 2 * t));

    public bool Toggle(double now)
    {
        // 输入可能先于本帧的状态更新到达。以显形结束时刻算冷却，不依赖下一帧到达时间。
        Tick(now);
        if (Phase is not (CloakPhase.None or CloakPhase.Hidden) || Remaining(now) > 0)
            return false;
        Phase = Phase == CloakPhase.None ? CloakPhase.Entering : CloakPhase.Leaving;
        At = now;
        if (Phase == CloakPhase.Leaving)
            _readyAt = At + ExitSeconds + Cooldown;
        return true;
    }

    // 各端无需等下一份状态帧，在同一服务器时刻解除交互和视听限制。
    public static CloakPhase AtTime(CloakPhase phase, double elapsed) => phase switch
    {
        CloakPhase.Entering when elapsed + Epsilon >= EnterSeconds => CloakPhase.Hidden,
        CloakPhase.Leaving when elapsed + Epsilon >= ExitSeconds => CloakPhase.None,
        _ => phase
    };

    public static bool Active(CloakPhase phase, double elapsed) => AtTime(phase, elapsed) != CloakPhase.None;

    public bool Tick(double now)
    {
        var next = AtTime(Phase, now - At);
        bool changed = Phase != next;
        Phase = next;
        if (Phase == CloakPhase.None && At > 0 && !Bursting(now))
        {
            At = 0;
            return true;
        }
        return changed;
    }

    // 每段从起点响铃，迟到时只响当前一拍。和阶段切换共用余量，结束时不多响一声。
    public static bool TakeBeat(CloakPhase phase, double elapsed, ref int played)
    {
        if (elapsed < 0 || AtTime(phase, elapsed) != phase)
            return false;
        int beat = phase switch
        {
            CloakPhase.Entering => 1 + (int)((elapsed + Epsilon) * 2 / EnterSeconds),
            CloakPhase.Leaving => 1 + (int)((elapsed + Epsilon) * 3 / ExitSeconds),
            _ => 0
        };
        if (beat <= played)
            return false;
        played = beat;
        return true;
    }

    public static float Opacity(CloakPhase phase, double elapsed) => AtTime(phase, elapsed) switch
    {
        CloakPhase.Entering => 1f - Progress(elapsed, EnterSeconds),
        CloakPhase.Hidden => 0f,
        CloakPhase.Leaving => Progress(elapsed, ExitSeconds),
        _ => 1f
    };

    private static float Progress(double elapsed, double duration) => (float)Math.Max(0, elapsed / duration);
}
