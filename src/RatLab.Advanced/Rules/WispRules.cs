using System;

namespace RatLab.Advanced;

internal static class WispRules
{
    public const float MinOpacity = .1f;
    public const float FullSpeed = 1.5f;
    public const float RevealSeconds = .15f;
    public const float FadeSeconds = .4f;

    // 使用原版同步的实际移速。异常值与冲刺一样，显示原身。
    public static float Opacity(float speed) => speed is >= 0f and < FullSpeed
        ? MinOpacity + (1f - MinOpacity) * (speed / FullSpeed)
        : 1f;

    // 两段时长均指走完整个可见度区间。中途改变方向时从当前显示值继续。
    public static float Step(float current, float target, float elapsed)
    {
        if (!(elapsed > 0f))
            return current;
        float duration = target > current ? RevealSeconds : FadeSeconds;
        float change = (1f - MinOpacity) * (elapsed / duration);
        return target > current ? Math.Min(target, current + change) : Math.Max(target, current - change);
    }
}
