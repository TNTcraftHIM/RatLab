using RatLab.API;
using UnityEngine;

namespace RatLab.Advanced;

/// <summary>扩展任务的下一步该碰哪一件：先是要拿的，拿到手再是要去的。描边照它画。</summary>
internal static class TaskStep
{
    internal static Component Find(GameGoal goal, RatController rat)
    {
        var origin = rat.CharacterController.transform.position;
        // 任务没揭晓、已做完或现场不齐时没有去处，也就不用去拿东西。
        var place = ServiceTask.FindNearest(goal, origin);
        if (!place)
            return null;
        string held = rat.HeldObject ? rat.HeldObject.ItemId : null;
        // 蜡烛全灭以后要先叼打火机，再去点桌上的厕纸团。
        if (goal == ServiceTask.Napkins && !NapkinTask.CandleLit)
            return held == "lighter" ? Loose("paper", origin) : place;
        string tool = goal switch
        {
            ServiceTask.Toilets or ServiceTask.Napkins => "paper",
            ServiceTask.Flour => "knife",
            ServiceTask.Relight when ServiceTask.Status(goal) >= Relight.Required => "lighter",
            _ => null
        };
        return tool == null || held == tool ? place : Loose(tool, origin);
    }

    // 只认没人叼着的。餐厅里同样的东西很多，指离自己最近的一件就够。
    internal static PickUpInteractable Loose(string id, Vector3 origin)
    {
        PickUpInteractable nearest = null;
        float best = float.PositiveInfinity;
        foreach (var item in Object.FindObjectsByType<PickUpInteractable>(FindObjectsSortMode.None))
        {
            if (item.ItemId != id || !item.IsSpawned || !item.isActiveAndEnabled || !item.HoldableByRat || item.HeldBy)
                continue;
            float distance = (item.transform.position - origin).sqrMagnitude;
            if (distance < best)
                (nearest, best) = (item, distance);
        }
        return nearest;
    }
}
