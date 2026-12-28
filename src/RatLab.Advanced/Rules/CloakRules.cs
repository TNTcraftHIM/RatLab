using System;

namespace RatLab.Advanced;

/// <summary>进出过渡都不接受连按。完全隐身后只由本人再次发动才开始显形。</summary>
internal struct CloakRules
{
    public const float Beat = .6f;
    public const int Cooldown = 8;
    public const float EnterSeconds = 1.2f;
    public const float ExitSeconds = 1.8f;
    public CloakPhase Phase { get; private set; }
    public double At { get; private set; }
    private double _readyAt;
    public float Remaining(double now) => Phase == CloakPhase.None ? (float)Math.Max(0, _readyAt - now) : 0;

    // 用同一个时钟决定外观、抓取和移速。完全显形后不保留突进加成。
    public static int SpeedPercent(CloakPhase phase) => phase switch
    {
        CloakPhase.Hidden => 30,
        CloakPhase.Entering or CloakPhase.Leaving => -80,
        _ => 0
    };

    public bool Toggle(double now)
    {
        // 输入可能先于本帧的状态更新到达。以显形结束时刻算冷却，不依赖下一帧到达时间。
        Tick(now);
        if (Phase is not (CloakPhase.None or CloakPhase.Hidden) || Remaining(now) > 0)
            return false;
        Phase = Phase == CloakPhase.None ? CloakPhase.Entering : CloakPhase.Leaving;
        At = now;
        return true;
    }

    // 各端无需等下一份状态帧，在同一服务器时刻解除交互和视听限制。
    public static CloakPhase AtTime(CloakPhase phase, double elapsed) => phase switch
    {
        CloakPhase.Entering when elapsed + 1e-6 >= EnterSeconds => CloakPhase.Hidden,
        CloakPhase.Leaving when elapsed + 1e-6 >= ExitSeconds => CloakPhase.None,
        _ => phase
    };

    public static bool Active(CloakPhase phase, double elapsed) => AtTime(phase, elapsed) != CloakPhase.None;

    public bool Tick(double now)
    {
        var next = AtTime(Phase, now - At);
        if (Phase == next)
            return false;
        Phase = next;
        if (next == CloakPhase.None)
        {
            _readyAt = At + ExitSeconds + Cooldown;
            At = 0;
        }
        return true;
    }

    public static float Opacity(CloakPhase phase, double elapsed) => phase switch
    {
        CloakPhase.Entering => 1f - Progress(elapsed, EnterSeconds),
        CloakPhase.Hidden => 0f,
        CloakPhase.Leaving => Progress(elapsed, ExitSeconds),
        _ => 1f
    };

    private static float Progress(double elapsed, float duration) =>
        (float)Math.Min(1, Math.Max(0, elapsed / duration));
}
