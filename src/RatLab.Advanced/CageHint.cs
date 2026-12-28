using HarmonyLib;
using RatLab.API;

namespace RatLab.Advanced;

// 原版固定写 Hold。只替换搬笼这一行的键帽，保留当前设备和玩家改键。
[HarmonyPatch(typeof(GameScreen), "GetTextForInteractionKey")]
internal static class CageHint
{
    private static readonly TextTable Text = new(typeof(CageHint), "cage");

    [HarmonyPostfix]
    private static void Hold(InteractionKey key, InteractionType interactionType, ref string __result)
    {
        if (key == InteractionKey.Use && interactionType == InteractionType.Status_RequireInteraction &&
            GameManager.instance.GetControlledPlayerController() is ChefController chef &&
            chef.PossibleInteractables.Exists(action => action is CageDoorInteractable) && LocalView.CanMoveCage(chef))
            __result = Text.Format("cage.hold", InputController.instance.GetActionDisplayString(key));
    }
}
