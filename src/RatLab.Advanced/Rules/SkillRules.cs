namespace RatLab.Advanced;

internal static class SkillRules
{
    // 百变鼠和固定职业共用当前技能的规则。
    public static bool CanUseInCage(Job skill) => skill is Job.Medium or Job.Magician or Job.Tarot;
}
