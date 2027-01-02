using System.Collections.Generic;
using UnityEngine;

namespace RatLab.Advanced;

/// <summary>侦察选最近一处，描边收集当前能用的机关和材料。两者都只看已揭晓的任务。</summary>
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

    internal static void Collect(GameGoal goal, RatController rat, List<Component> output,
        System.Func<PickUpInteractable[]> pickups)
    {
        int before = output.Count;
        switch (goal)
        {
            case ServiceTask.Napkins:
                NapkinTask.CollectTargets(rat, output, pickups);
                return;
            case ServiceTask.Relight:
                Relight.CollectTargets(output);
                break;
            case ServiceTask.Ovens or ServiceTask.Toilets or ServiceTask.Flour or ServiceTask.Paper or ServiceTask.Heist:
                ServiceTask.CollectTargets(goal, rat, output);
                break;
            default:
                // 外部任务只约定提供一个当前指引点。
                var next = Destination(goal, rat.CharacterController.transform.position, rat.HeldObject);
                if (next)
                    output.Add(next);
                return;
        }
        if (output.Count == before)
            return;
        string tool = goal switch
        {
            ServiceTask.Toilets => "paper",
            ServiceTask.Flour => "knife",
            ServiceTask.Relight when ServiceTask.Status(goal) >= Relight.Required => "lighter",
            _ => null
        };
        if (tool == null || rat.HeldObject && rat.HeldObject.ItemId == tool)
            return;
        foreach (var item in pickups())
            if (LooseItem(item, tool) && (goal != ServiceTask.Toilets || item.TryGetComponent<Cloggable>(out _)))
                output.Add(item);
    }

    internal static PickUpInteractable[] FindPickups() => Object.FindObjectsByType<PickUpInteractable>(FindObjectsSortMode.None);

    internal static bool LooseItem(PickUpInteractable item, string id) => item && item.ItemId == id &&
        item.IsSpawned && item.isActiveAndEnabled && item.HoldableByRat && !item.HeldBy;

    // 侦察只认最近一件，和任务描边共用可拾取条件。
    internal static PickUpInteractable Loose(string id, Vector3 origin, IReadOnlyList<Interactable> items)
    {
        PickUpInteractable nearest = null;
        float best = float.PositiveInfinity;
        for (int i = 0; i < items.Count; i++)
        {
            if (items[i] is not PickUpInteractable item || !LooseItem(item, id))
                continue;
            float distance = (item.transform.position - origin).sqrMagnitude;
            if (distance < best)
                (nearest, best) = (item, distance);
        }
        return nearest;
    }
}
