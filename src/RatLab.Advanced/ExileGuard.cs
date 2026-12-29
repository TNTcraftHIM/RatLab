using RatLab.API;

namespace RatLab.Advanced;

internal static class ExileGuard
{
    // 房主复核两具原身体。空手和瞄准由放逐起手检查，放物与读条沿用决斗规则。
    internal static bool CanEnter(ChefController chef, RatController rat) =>
        chef && chef.IsSpawned && chef.IsServer && !chef.IsBotVar.Value &&
        Round.ControlledPlayer(chef.OwnerClientId) == chef && Duel.State.Phase == DuelPhase.None &&
        DuelAim.Eligible(rat, chef) && rat.ControllingClientIdVar.Value == rat.OwnerClientId &&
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
