using System;

namespace RatLab.Advanced;

/// <summary>进出过渡都不接受连按。完全隐身后只由本人再次发动才开始显形。</summary>
internal struct CloakRules
{
    public const float Beat = .35f;
    public const float EnterSeconds = 2 * Beat;
    public const float ExitSeconds = 3 * Beat;
    public CloakPhase Phase { get; private set; }
    public double At { get; private set; }

    // 用同一个时钟决定外观、抓取和移速。完全显形后不保留突进加成。
    public static int SpeedPercent(CloakPhase phase) => phase switch
    {
        CloakPhase.Hidden => 30,
        CloakPhase.Entering or CloakPhase.Leaving => -30,
        _ => 0
    };

    public bool Toggle(double now)
    {
        // 输入可能先于本帧的状态更新到达。过渡一结束即可再次发动。
        Tick(now);
        if (Phase is not (CloakPhase.None or CloakPhase.Hidden))
            return false;
        Phase = Phase == CloakPhase.None ? CloakPhase.Entering : CloakPhase.Leaving;
        At = now;
        return true;
    }

    // 各端无需等下一份状态帧，在同一服务器时刻解除交互和视听限制。
    public static CloakPhase AtTime(CloakPhase phase, double elapsed) => phase switch
    {
        CloakPhase.Entering when elapsed >= EnterSeconds => CloakPhase.Hidden,
        CloakPhase.Leaving when elapsed >= ExitSeconds => CloakPhase.None,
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
            At = 0;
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
