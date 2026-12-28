using System;

namespace RatLab.Advanced;

internal static class HuntRules
{
    public const int MaxTier = 3;
    public const int MaxRats = 31;
    private static int Tier(int caged) => Math.Min(caged, MaxTier);
    public static int Speed(int tier) => Tuning.Current.HuntSpeed + 5 * Tier(tier);
    public static int Pressure(int tier) => Tuning.Current.HuntPressure * Tier(tier);
    public static float TrackSeconds(int tier) => 4f + .5f * Tier(tier);

    // 只按原版实际支出加耗。免耗、回复和技能自己的固定费用都不再计一次。
    public static float Spend(float left, float spent, int tier) =>
        Math.Max(0f, left - Math.Max(0f, spent) * (Pressure(tier) * .01f));
}
