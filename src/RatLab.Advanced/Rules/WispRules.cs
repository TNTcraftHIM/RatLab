using System;

namespace RatLab.Advanced;

internal static class WispRules
{
    public static float MinOpacity => Tuning.Current.WispOpacity / 100f;
    // 速度折成显形程度的次方。1 是直线，2 让慢走更淡。换手感只改这一处。
    public const double SpeedPower = 2;
    // 长按一开始就露出这么多，之后按读条补满。
    public const float ActionStart = .3f;
    public const float RevealSeconds = .15f;
    public const float FadeSeconds = .4f;
    public const float SettleSeconds = 1.5f;
    // 静步是原版走路的一半，取自黎明杀机的蹲走 1.13 对走路 2.26 米/秒。
    public const float QuietPace = .5f;

    /// <summary>显形程度，0 是停稳，1 是冲刺、下落或读完条。</summary>
    public static float Strength(float speed, float sprint, float? progress)
    {
        // 速度由每步位移除出来，冲刺时在上限附近有误差。差 2% 以内按跑满算，免得两套材质来回切换。
        float moving = speed < sprint * .98f ? (float)Math.Pow(speed / sprint, SpeedPower) : 1f;
        return progress is float read ? Math.Max(moving, ActionStart + (1f - ActionStart) * read) : moving;
    }

    // 落地后控制器会留下每秒几厘米的抖动。
    public static bool Still(float strength) => strength < .001f;

    public static float Standing(float stillSeconds) => stillSeconds < SettleSeconds ? MinOpacity : MinOpacity / 2f;

    // 在平方根上插值，看起来才是均匀变清楚。不透明度本身到 25% 就已经很显眼。
    public static float Opacity(float strength, float standing)
    {
        float floor = (float)Math.Sqrt(standing);
        float shown = floor + (1f - floor) * strength;
        return shown * shown;
    }

    // 两段时长指站定可见度到 100% 的区间。
    public static float Step(float current, float target, float elapsed)
    {
        if (!(elapsed > 0f))
            return current;
        float duration = target > current ? RevealSeconds : FadeSeconds;
        float change = (1f - MinOpacity) * (elapsed / duration);
        return target > current ? Math.Min(target, current + change) : Math.Max(target, current - change);
    }

    // 各端都看得到速度，不必另发消息。门槛取静步和走路的正中间，叼物时两者一起减半。
    public static bool Silent(float speed, float walking) => speed < walking * (1f + QuietPace) / 2f;
}
