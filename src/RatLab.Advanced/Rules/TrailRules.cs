using System;

namespace RatLab.Advanced;

internal static class TrailRules
{
    public const int History = 8;
    public const int SamplesPerSecond = 16;
    public const float Stride = .32f;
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
