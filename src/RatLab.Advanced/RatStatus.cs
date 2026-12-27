namespace RatLab.Advanced;

internal static class RatStatus
{
    public static bool Free(RatController rat) =>
        !rat.IsHeldByChef && !rat.EnteredObject && !rat.GetCurrentTeleport();

    // 入笼不单独禁止施法，但会使这只鼠离开听声与追猎的目标池。
    public static bool CanLocate(RatController rat) =>
        rat && rat.IsSpawned && !rat.IsStunnedOrDead() && Free(rat) && !rat.IsInCage();
}
