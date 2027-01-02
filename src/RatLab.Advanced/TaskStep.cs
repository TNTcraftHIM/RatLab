using System.Collections.Generic;
using UnityEngine;

namespace RatLab.Advanced;

/// <summary>扩展任务的下一步和目的地。找工具时，两者可以是不同的物件。</summary>
internal sealed class TaskStep
{
    // 第三方任务的 Nearest 可以调用 GoalIsActive，它会清空并重填原版清单。
    // 描边和侦察各自留一份，先抄完全部已揭晓任务，再逐项问目标。
    private readonly List<GameGoal> _goals = new();

    internal List<GameGoal> CurrentGoals()
    {
        _goals.Clear();
        _goals.AddRange(GameManager.instance.GetCurrentGoals());
        return _goals;
    }

    // 自己叼着组合任务的物件时，下一步是送回鼠窝。描边和侦察都不再指向另一件。
    internal static Component Destination(GameGoal goal, Vector3 origin, PickUpInteractable held) =>
        goal == ServiceTask.Heist && ServiceHeist.Owns(held) ? null : ServiceTask.FindNearest(goal, origin);

    internal static Component Find(GameGoal goal, RatController rat) =>
        Find(goal, rat, out _, static () => FindPickups());

    internal static Component Find(GameGoal goal, RatController rat, out Component place,
        System.Func<PickUpInteractable[]> pickups)
    {
        if (goal == ServiceTask.Napkins)
            return NapkinTask.Next(rat, out place, pickups);
        var origin = rat.CharacterController.transform.position;
        place = Destination(goal, origin, rat.HeldObject);
        // 任务没揭晓、已做完或现场不齐时没有去处，也就不用去拿东西。
        if (!place)
            return null;
        string tool = goal switch
        {
            ServiceTask.Toilets => "paper",
            ServiceTask.Flour => "knife",
            ServiceTask.Relight when ServiceTask.Status(goal) >= Relight.Required => "lighter",
            _ => null
        };
        return tool == null || rat.HeldObject && rat.HeldObject.ItemId == tool ? place : Loose(tool, origin, pickups());
    }

    internal static PickUpInteractable[] FindPickups() => Object.FindObjectsByType<PickUpInteractable>(FindObjectsSortMode.None);

    // 只认没人叼着的。餐厅里同样的东西很多，指离自己最近的一件就够。
    internal static PickUpInteractable Loose(string id, Vector3 origin, IReadOnlyList<Interactable> items,
        System.Func<PickUpInteractable, bool> fits = null)
    {
        PickUpInteractable nearest = null;
        float best = float.PositiveInfinity;
        for (int i = 0; i < items.Count; i++)
        {
            if (items[i] is not PickUpInteractable item || !item || item.ItemId != id || !item.IsSpawned ||
                !item.isActiveAndEnabled || !item.HoldableByRat || item.HeldBy || fits != null && !fits(item))
                continue;
            float distance = (item.transform.position - origin).sqrMagnitude;
            if (distance < best)
                (nearest, best) = (item, distance);
        }
        return nearest;
    }
}
