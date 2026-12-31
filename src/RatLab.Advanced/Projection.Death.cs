using HarmonyLib;
using RatLab.API;

namespace RatLab.Advanced;

internal static partial class Projection
{
    internal static bool CanReturnAfterDeath(GhostController ghost)
    {
        if (!ghost || !ghost.IsSpawned || ghost.ControllingClientIdVar.Value != ghost.OwnerClientId)
            return false;
        if (!ghost.IsServer)
            return ghost.IsOwner && ghost.IsControlled && LocalView.TryGetActorFrame(ghost, out var state) &&
                state.Job == Job.Medium && state.BoostUntil == 0;
        return ghost != Spirit && Round.ControlledPlayer(ghost.OwnerClientId) == ghost &&
            RoleRuntime.LastChance(ghost.OwnerClientId) == Job.Medium;
    }

    internal static bool TryRevive(ulong owner)
    {
        if (Round.ControlledPlayer(owner) is not GhostController ghost || !ghost || !ghost.IsServer)
            return false;
        var vessel = Destination(ghost, null);
        if (!vessel || !Inhabit(ghost, vessel, null))
            return false;
        RoleRuntime.ConsumeLife(owner);
        CageHunger.Revived(owner);
        return true;
    }

    // 法阵先创建新鼠再销毁幽灵。同帧的原版控制名单可能仍以刚销毁的幽灵为首项。
    [HarmonyPostfix, HarmonyPatch(typeof(GameManager), nameof(GameManager.ReviveGhostRatServerRpc))]
    private static void Revived(bool __runOriginal, (GhostController Ghost, ulong Owner, int Round) __state)
    {
        var (ghost, owner, round) = __state;
        if (!__runOriginal || ghost is null || (ghost && ghost.IsSpawned) || !Plugin.Active || round != Round.Id)
            return;
        foreach (var rat in GameManager.instance.RatControllers)
        {
            if (!rat || !rat.IsSpawned || rat.RatStateVar.Value == RatController.RatState.Dead ||
                rat.OwnerClientId != owner || rat.ControllingClientIdVar.Value != owner)
                continue;
            RoleRuntime.ConsumeLife(owner);
            CageHunger.Revived(owner);
            return;
        }
    }
}
