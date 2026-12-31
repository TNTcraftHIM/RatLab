using RatLab.API;

namespace RatLab.Advanced;

internal static class ExileGuard
{
    // 房主已用 DuelAim.Select 复核视线和目标资格，并比对身体编号。这里再查控制权、放物与读条。
    internal static bool CanEnter(ChefController chef, RatController rat) =>
        chef && chef.IsSpawned && chef.IsServer && !chef.IsBotVar.Value &&
        Round.ControlledPlayer(chef.OwnerClientId) == chef && Duel.State.Phase == DuelPhase.None &&
        rat.ControllingClientIdVar.Value == rat.OwnerClientId &&
        rat.AllVisuals && rat.FirstPersonCameraPosition && DuelGuard.CanLeave(chef, rat);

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
