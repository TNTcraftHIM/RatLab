using System;

namespace RatLab.Advanced;

internal static class BowlRules
{
    // 与原版跑动动画同一水平速度门槛。同步速度来自拥有端，只取方向，不让异常值放大推力。
    public static bool TrySlide(float x, float z, out float slideX, out float slideZ)
    {
        slideX = slideZ = 0f;
        float squared = x * x + z * z;
        if (squared is not (> .25f and < float.PositiveInfinity))
            return false;
        float scale = 3f / (float)Math.Sqrt(squared);
        slideX = x * scale;
        slideZ = z * scale;
        return true;
    }
}
