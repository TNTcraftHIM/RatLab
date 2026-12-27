namespace RatLab.Advanced;

internal static class RatStatus
{
    public static bool Free(RatController rat) =>
        !rat.IsHeldByChef && !rat.EnteredObject && !rat.GetCurrentTeleport();

    // 原版 IsInCage 已排除被抱住的鼠，格斗者在厨师手上仍能挣脱。
    public static bool CageBlocks(RatController rat, Job job) =>
        !SkillRules.CanUseInCage(job) && rat.IsInCage();

    public static bool CanLocate(RatController rat) =>
        rat && rat.IsSpawned && !rat.IsStunnedOrDead() && Free(rat) && !rat.IsInCage();
}
