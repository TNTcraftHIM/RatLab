using System;

namespace RatLab.Advanced;

internal static class HuntRules
{
    public const int MaxTier = 3;
    public const int MaxRats = 31;
    public const int InjuryPressure = 15;
    private static int Tier(int caged) => Math.Max(0, Math.Min(caged, MaxTier));
    public static int Speed(int tier, int baseSpeed) => baseSpeed + (tier > 0 ? 15 : 0);
    public static int Pressure(int tier, int perRat) => perRat * Tier(tier);
    public static float TrackSeconds(int tier) => tier <= 0 ? 4f : 6.5f + .5f * Tier(tier);
    public static bool Silent(int tier) => tier >= MaxTier;

    // 只在发动时按关押数减一次。尽量留出四秒间隔，房规原本更短时不延长。
    public static float CooldownReduction(float cooldown, int tier, float duration) =>
        tier >= 2 && cooldown is > 0f and < float.PositiveInfinity
            ? Math.Min(cooldown * .25f, Math.Max(0f, cooldown - duration - 4f)) : 0f;

    // 只按原版实际支出加耗。免耗、回复和技能自己的固定费用都不再计一次。
    public static float Spend(float left, float spent, int tier, int perRat, bool injured = false) =>
        Math.Max(0f, left - Math.Max(0f, spent) * ((Pressure(tier, perRat) + (injured ? InjuryPressure : 0)) * .01f));
}
