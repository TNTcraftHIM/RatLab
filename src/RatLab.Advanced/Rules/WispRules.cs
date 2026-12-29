using System;

namespace RatLab.Advanced;

internal static class WispRules
{
    public static float MinOpacity => Tuning.Current.WispOpacity / 100f;
    public static float FullSpeed => Tuning.Current.WispFullTenths / 10f;
    public const float RevealSeconds = .15f;
    public const float FadeSeconds = .4f;

    // 落地后容许控制器留下的微小速度。腾空、移动和体力耗尽仍走原三维速度曲线。
    public static float Opacity(float speed, bool grounded, bool sprinting, float stamina)
    {
        if (!(speed >= 0f && speed < FullSpeed))
            return 1f;
        if (grounded && speed <= .05f && sprinting && stamina is > 0f and <= 1f)
            return 0f;
        return MinOpacity + (1f - MinOpacity) * (speed / FullSpeed);
    }

    // 开笼和救人按进度的平方根设置下限，读到四分之一时至少半显。异常进度沿用普通长按的完全显形。
    public static float WithProgress(float opacity, float progress) =>
        progress is >= 0f and <= 1f ? Math.Max(opacity, (float)Math.Sqrt(progress)) : 1f;

    // 两段时长指静止可见度到 100% 的区间。按住冲刺隐到 0% 时也沿用相同速率。
    public static float Step(float current, float target, float elapsed)
    {
        if (!(elapsed > 0f))
            return current;
        float duration = target > current ? RevealSeconds : FadeSeconds;
        float change = (1f - MinOpacity) * (elapsed / duration);
        return target > current ? Math.Min(target, current + change) : Math.Max(target, current - change);
    }
}
