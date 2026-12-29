using HarmonyLib;
using RatLab.API;
using UnityEngine;

namespace RatLab.Advanced;

// 原版固定写 Hold。只替换搬笼这一行的键帽，保留当前设备和玩家改键。
[HarmonyPatch(typeof(GameScreen), "GetTextForInteractionKey")]
internal static class CageHint
{
    private static readonly TextTable Text = new(typeof(CageHint), "cage");
    private static (ChefController Chef, int Frame, string Reason) _aim;
    private static (string Language, string Binding, string Label) _hold;

    // 厨师选目标和 HUD 绘制都在 LateUpdate。只读提示可以用上一帧，不能借此补交互。
    internal static void Observe(ChefController chef, string reason) => _aim = (chef, Time.frameCount, reason);

    internal static string Reason(ChefController chef)
    {
        if (!chef || _aim.Chef != chef || Time.frameCount - _aim.Frame is not (0 or 1) ||
            !LocalView.TryGetState(chef, out var state) || state.MoveWait < 0 || !chef.CanControlCharacter() ||
            Duel.Contains(chef) || Duel.Stunned(chef) || LocalView.Cloaked(chef))
            return null;
        return state.MoveWait > 0 ? "cage.cooldown" : _aim.Reason;
    }

    [HarmonyPostfix]
    private static void Hold(InteractionKey key, InteractionType interactionType, ref string __result)
    {
        if (key == InteractionKey.Use && interactionType == InteractionType.Status_RequireInteraction &&
            GameManager.instance.GetControlledPlayerController() is ChefController chef &&
            chef.PossibleInteractables.Exists(action => action is CageDoorInteractable) && LocalView.CanMoveCage(chef))
        {
            string binding = InputController.instance.GetActionDisplayString(key);
            if (_hold.Language != TextTable.Language || _hold.Binding != binding)
                _hold = (TextTable.Language, binding, Text.Format("cage.hold", binding));
            __result = _hold.Label;
        }
    }
}
