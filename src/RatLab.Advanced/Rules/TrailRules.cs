using System;

namespace RatLab.Advanced;

internal static class TrailRules
{
    public const int History = 8;
    public const int SamplesPerSecond = 16;
    public const float Stride = .32f;
    public const float HalfWidth = .125f, HalfLength = .15f;
    public const int ReportCount = 3;
    public static double ReportInterval => Tuning.Current.HuntIntervalTenths / 10d;
    public static double MarkerSeconds => Tuning.Current.HuntMarkerTenths / 10d;
    private const float Alignment = .65f;

    // 位置和速度的同步可能相差几个物理步。给跑动留出余量，但静止换位也不能补出一对脚印。
    public static bool Continuous(double elapsed, float distanceSquared, float rise, float speedSquared)
    {
        double reach = Math.Min(.5, .045 + Math.Sqrt(speedSquared) * (elapsed + .04));
        return elapsed > 0 && elapsed <= .2 && Math.Abs(rise) <= .08f &&
            distanceSquared >= 0 && distanceSquared <= reach * reach;
    }

    // 实际保留时长可随关押数变化。过期只影响显示，不提前丢掉仍在采样窗口里的记录。
    public static bool Age(double elapsed, float seconds, out float age)
    {
        age = (float)(elapsed / Math.Min(History, seconds));
        return seconds > 0 && age >= 0 && age < 1;
    }

    // 先看准星附近的印，没瞄准时允许选身前最近的可见印。分数越小越优先。
    public static float AnalysisScore(float distanceSquared, float height, float aimSquared)
    {
        if (!(distanceSquared >= 0 && distanceSquared <= 2.6f * 2.6f && Math.Abs(height) <= .12f))
            return float.PositiveInfinity;
        if (aimSquared >= 0 && aimSquared <= .4f * .4f)
            return aimSquared;
        return distanceSquared <= 1.4f * 1.4f ? 1 + distanceSquared : float.PositiveInfinity;
    }

    // 三次取样都从分析时刻起算。标记时段可以重叠，迟帧只取最近一次到点的位置。
    public static bool TryReport(double start, double now, double huntUntil, ref int next, out double until)
    {
        until = 0;
        double interval = ReportInterval;
        while (next < ReportCount && now < huntUntil && now >= start + next * interval)
        {
            double end = start + next++ * interval + MarkerSeconds;
            if (now < end)
                until = Math.Min(end, huntUntil);
        }
        return until > 0;
    }

    // 在爪尖朝向的坐标系里量前后和横向距离。侧穿、逆行和站定时均不续速。
    public static bool Following(float ahead, float side, float height, float forwardSpeed, float speedSquared) =>
        ahead >= 0 && ahead <= 2.6f && Math.Abs(side) <= .65f && Math.Abs(height) <= .12f &&
        MovingAlong(forwardSpeed, speedSquared);

    // 牧羊人还须面向报点并继续往那里走。松键滑行、回头或撞墙时都不给加速。
    public static bool TowardReport(float facing, float input, float forwardSpeed, float speedSquared) =>
        facing >= Alignment && input >= Alignment && MovingAlong(forwardSpeed, speedSquared);

    private static bool MovingAlong(float forwardSpeed, float speedSquared) =>
        speedSquared >= .04f && forwardSpeed > 0 && forwardSpeed * forwardSpeed >= Alignment * Alignment * speedSquared;
}
