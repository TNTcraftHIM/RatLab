using HarmonyLib;
using UnityEngine;

namespace RatLab.Advanced;

// 只为本机当前候选提供原版即时交互。不给面粉袋挂组件，否则平时原版的射线也会穿过袋子。
[HarmonyPatch]
internal sealed class KitchenInteract : Interactable
{
    private static KitchenInteract _prompt;
    private PickUpInteractable _held;
    private Interactable _target;
    private int _sack;

    // 原版叼物时不再提供拾取。只让可点燃的桌上纸团进入本次瞄准候选。
    [HarmonyPostfix, HarmonyPatch(typeof(PickUpInteractable), nameof(PickUpInteractable.CanBeInteractedBy))]
    private static void Paper(PickUpInteractable __instance, PlayerController po, ref bool __result)
    {
        if (!__result && __instance.ItemId == "paper" && po is RatController rat && rat.IsControlled &&
            rat.HeldObject && rat.HeldObject.ItemId == "lighter" && NapkinTask.CanUse(rat, __instance))
            __result = true;
    }

    // 原版已按距离和按键筛过候选，接下来才决定是否改成松口。保留其他物件的使用键。
    [HarmonyPrefix, HarmonyPatch(typeof(PlayerController), "InteractWithHoldingObject")]
    private static void Offer(PlayerController __instance)
    {
        if (__instance is not RatController rat || !rat.IsControlled || !rat.HeldObject)
            return;
        var actions = rat.PossibleInteractables;
        var held = rat.HeldObject;
        if (held.ItemId == "knife")
        {
            if (actions.Exists(item => item && item.InteractionKey == InteractionKey.Use))
                return;
            int index = FlourTask.Aimed(rat);
            if (index >= 0 && FlourTask.CanCut(rat, index))
                actions.Add(Prompt(held, null, index));
            return;
        }
        if (held.ItemId is not ("lighter" or "paper"))
            return;
        for (int i = 0; i < actions.Count; i++)
        {
            var target = actions[i];
            if (!target || target.InteractionKey != InteractionKey.Use)
                continue;
            if (NapkinTask.CanUse(rat, target))
                actions[i] = Prompt(held, target, -1);
            return;
        }
    }

    private static KitchenInteract Prompt(PickUpInteractable held, Interactable target, int sack)
    {
        if (!_prompt)
            _prompt = new GameObject("RatLab Kitchen Interaction").AddComponent<KitchenInteract>();
        _prompt.transform.position = target ? target.transform.position : FlourTask.Sack(sack).bounds.center;
        _prompt._held = held;
        _prompt._target = target;
        _prompt._sack = sack;
        return _prompt;
    }

    public override string GetText(PlayerController po) => _sack >= 0 ? TaskBook.FlourPrompt : TaskBook.NapkinPrompt;

    public override bool CanBeInteractedBy(PlayerController po) =>
        this == _prompt && po is RatController rat && rat.IsControlled && _held && rat.HeldObject == _held &&
        (_sack >= 0 ? FlourTask.CanCut(rat, _sack) && FlourTask.Aimed(rat) == _sack : NapkinTask.CanUse(rat, _target));

    public override void CompleteInstantInteraction(PlayerController po)
    {
        if (!CanBeInteractedBy(po) || GoalLock.Remaining > 0)
            return;
        if (_sack >= 0)
            Session.RequestKitchen(1, po.NetworkObjectId, (ulong)_sack, _held.NetworkObjectId);
        else
            Session.RequestKitchen(2, po.NetworkObjectId, _target.NetworkObjectId, _held.NetworkObjectId);
    }

    internal static void Reset()
    {
        if (_prompt)
            Object.Destroy(_prompt.transform.gameObject);
        _prompt = null;
    }
}
