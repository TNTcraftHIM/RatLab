using System;
using HarmonyLib;

namespace RatLab.Advanced;

[HarmonyPatch]
internal static class PropHint
{
    // 原版在没有交互目标时仍会列出默认动作。保留嘲讽键供放下物品，语音和任务单照常。
    internal static bool HideControl(string control)
    {
        var actor = Puppet.PropActor;
        return actor && (string.IsNullOrEmpty(control) || control.StartsWith("Interact_", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(control, "Emote", StringComparison.OrdinalIgnoreCase)) &&
            Puppet.IsPropActor(actor) && actor.IsControlled;
    }

    // 披上当帧，GameScreen 可能已用旧候选画好没有 ControlName 的物品行。
    internal static void ClearPrevious(GameScreen screen)
    {
        foreach (var row in screen.InteractElements)
            if (row && row.gameObject.activeSelf && HideControl(row.ControlName))
            {
                row.Enable = false;
                HudArt.Visible(row, false);
            }
    }

    [HarmonyPostfix, HarmonyPatch(typeof(RatPickupInteractable), nameof(RatPickupInteractable.GetText))]
    private static void Pickup(RatPickupInteractable __instance, PlayerController po, ref string __result)
    {
        if (po is not ChefController || !Puppet.IsPropActor(__instance.Rat) ||
            !PropPickup.Held(__instance.Rat, Puppet.Prop))
            return;

        // 实物仍在鼠手里，直接调用 GetText 会得到“放下”。沿用原版空手拿起时的词条和缺省文案。
        __result = ItemName(Puppet.Prop) is string name
            ? "interact_pick_up_item".Translate(LocParam.Create("name", name))
            : "interact_pick_up".Translate();
    }

    // 原版拾取提示用的物品名，跟随游戏语言。原版没起名的返回 null。
    internal static string ItemName(PickUpInteractable item)
    {
        string term = "item_" + item.ItemId + "_name";
        return item.ItemId != null && SokLoc.TermExists(term) ? term.Translate() : null;
    }
}
