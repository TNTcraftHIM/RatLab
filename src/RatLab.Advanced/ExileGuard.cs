using RatLab.API;

namespace RatLab.Advanced;

internal static class ExileGuard
{
    // 房主已在圈里选出目标。这里再查控制权与放物。正在读条和刚钻进洞口的鼠也带得走。
    internal static bool CanEnter(ChefController chef, RatController rat) =>
        chef && chef.IsSpawned && chef.IsServer && !chef.IsBotVar.Value &&
        Round.ControlledPlayer(chef.OwnerClientId) == chef && Duel.State.Phase == DuelPhase.None &&
        rat.ControllingClientIdVar.Value == rat.OwnerClientId &&
        rat.AllVisuals && rat.FirstPersonCameraPosition && DuelGuard.CanLeave(chef, rat, tube: true);

    // 房主已放逐鼠，远端原版位置还没同步时，先移走这只鼠的抓取候选。
    internal static void HidePickup(ChefController chef)
    {
        if (Exile.State.Kind == ExileKind.None)
            return;
        var actions = chef.PossibleInteractables;
        for (int i = actions.Count - 1; i >= 0; i--)
            if (actions[i] is RatPickupInteractable pickup && Exile.Contains(pickup.Rat))
                actions.RemoveAt(i);
    }
}
