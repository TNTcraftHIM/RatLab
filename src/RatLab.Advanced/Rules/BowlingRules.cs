using System;

namespace RatLab.Advanced;

/// <summary>速度用米/秒。预览、真实运动与命中共用同一条抛物线和终止条件。</summary>
internal static class BowlingRules
{
    public const float Speed = 9f;
    public const float Range = 6f;
    public const float Flight = .90f;
    public const int DefaultStunTenths = 35;
    public const float RatMargin = .10f;
    public const float BottleMargin = .02f;
    public const float Splash = .40f;

    public static float StunSeconds(int tenths) => tenths / 10f;

    // 药瓶握持半径是最长轴的四分之一，横向命中半径取真实盒体的世界短边。
    public static float BottleRadius(float width, float depth, float scaleX, float scaleZ) =>
        Math.Min(Math.Abs(width * scaleX), Math.Abs(depth * scaleZ)) * .5f;

    public static float ItemRadius(float x, float y, float z) =>
        Math.Min(.12f, Math.Max(.025f, Math.Min(x, Math.Min(y, z))));

    public static float ContactRadius(float projectile, float target, bool item) =>
        projectile + target + (item ? BottleMargin : RatMargin);

    public static bool CanSplash(bool bottle, float normalY) => bottle && normalY > .65f;

    public static float TravelTime(float distance) => Math.Max(.12f, distance / Speed);

    // 每一物理步取区间中点的速度，物理频率不会改变斜抛轨迹。
    public static float Midpoint(float elapsed, float dt) => elapsed + .5f * dt;

    // 沿本步运动线段求首次接触点而非圆心投影。墙先到或同时到都算遮挡。
    public static float Contact(float along, float squaredDistance, float radius, float length, float wall)
    {
        float delta = radius * radius - Math.Max(0, squaredDistance - along * along);
        if (!(delta >= 0))
            return float.PositiveInfinity;
        float reach = (float)Math.Sqrt(delta);
        float first = Math.Max(0, along - reach);
        return along + reach >= 0 && first <= length && first < wall ? first : float.PositiveInfinity;
    }

    // 不能把换位、传送或重生时的一次坐标跳变当作投掷经过的路径。
    public static bool OnArc(float age, float distance, float deviation) =>
        age >= 0 && age <= Flight && distance <= Range + 2f && deviation <= .40f;

    public static bool Newer(double start, double previous, double now, float until) =>
        start >= 0 && start > previous && now >= start - .25 && now < start + until;
}
