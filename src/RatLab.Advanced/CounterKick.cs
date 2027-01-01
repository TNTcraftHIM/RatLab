using RatLab.API;
using UnityEngine;

namespace RatLab.Advanced;

// 只认被瞄准的机关。电脑的数字键、提交键和屏幕都算同一台电脑。
internal static class CounterKick
{
    private static readonly int ChefLayer = LayerMask.NameToLayer("Chef");
    private static readonly int HiddenLayer = LayerMask.NameToLayer("ChefInvisible");
    private static RaycastHit[] _hits = new RaycastHit[16];

    internal static Component Target(Component hit) => !hit ? null : hit.GetComponentInParent<IGameGoalObject>() switch
    {
        BellInteractable bell => bell,
        Computer computer => computer,
        _ => hit.GetComponentInParent<PaperDispenser>()
    };

    internal static Component Aim(ChefController chef) =>
        chef && chef.CameraPositionTransform ? Aim(chef, chef.CameraPositionTransform.forward) : null;

    // 沿用 ChefController.UpdateNearestTrigger 的眼位、距离和遮挡。远端只报朝向，眼位取房主看到的。
    internal static Component Aim(ChefController chef, Vector3 direction)
    {
        if (!chef || !chef.CameraPositionTransform)
            return null;
        int count = HitQuery.Cast(chef.CameraPositionTransform.position, direction, ref _hits, chef.MaxGrabDistance,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.UseGlobal);
        float nearest = float.PositiveInfinity;
        Component selected = null;
        for (int i = 0; i < count; i++)
        {
            var hit = _hits[i];
            if (hit.distance >= nearest)
                continue;
            var part = hit.collider;
            var target = Target(part);
            if (!target)
            {
                var other = part.GetComponentInParent<Interactable>();
                if (other ? !other.enabled || !other.CanBeInteractedBy(chef) :
                    part.gameObject.layer == ChefLayer || part.gameObject.layer == HiddenLayer)
                    continue;
            }
            // 比机关近的墙或原版可用交互会挡住它。
            nearest = hit.distance;
            selected = target;
        }
        return selected;
    }

    internal static bool CanKick(Component target) => Loss(target, out _) > 0;

    internal static bool CanKick(Component target, out byte previous)
    {
        bool ready = Loss(target, out var goal) > 0;
        previous = ready ? (byte)TaskKick.Count(goal) : (byte)0;
        return ready;
    }

    private static int Loss(Component target, out GameGoal goal)
    {
        goal = default;
        if (!target)
            return 0;
        int current;
        switch (target)
        {
            case PaperDispenser rack when rack.isActiveAndEnabled && rack == PaperTask.Nearest():
                goal = ServiceTask.Paper;
                // 任务帧还没汇总时，房主已经可能记下了最后一张。
                current = Round.Active ? PaperTask.Status : ServiceTask.Status(goal);
                break;
            case BellInteractable bell when bell.IsSpawned && bell.isActiveAndEnabled && !bell.IsCompleted:
                goal = GameGoal.RingBell;
                current = bell.RingTimesVar.Value;
                break;
            case Computer computer when computer.IsSpawned && computer.isActiveAndEnabled && !computer.IsCompleted:
                goal = GameGoal.HackComputer;
                current = computer.CurrentPuzzleIndexVar.Value;
                // 末题答对当场进位，完成标志要等原版 Update。题库只在房主生成。
                if (current >= (Round.Active ? computer.Puzzles.Count : GameDifficultySettings.Current.ComputerPuzzleCount))
                    return 0;
                break;
            default:
                return 0;
        }
        if (Round.Active ? !TaskKick.CanKick(goal) :
            !Plugin.TaskKickEnabled || GoalLock.Remaining > 0 || !ServiceTask.Revealed(goal))
            return 0;
        return TaskKickRules.Loss(current, TaskKick.Count(goal));
    }

    internal static bool TryKick(Component target, byte previous)
    {
        if (!Round.Active)
            return false;
        uint epoch = Session.Epoch;
        int loss = Loss(target, out var goal);
        if (loss == 0 || TaskKick.Count(goal) != previous)
            return false;
        switch (target)
        {
            case PaperDispenser:
                PaperTask.Rewind(loss);
                break;
            case BellInteractable bell:
                bell.RingTimesVar.Value -= loss;
                break;
            case Computer computer:
                // 原版提交只带答题人，按当前输入判题。先清掉旧答案，再同步退回的题号和题面。
                int index = computer.CurrentPuzzleIndexVar.Value - loss;
                computer.CurrentInputVar.Value = "";
                computer.CurrentPuzzleIndexVar.Value = index;
                computer.PuzzleTextVar.Value = computer.Puzzles[index].GetText();
                break;
        }
        if (epoch != Session.Epoch)
            return false;
        TaskKick.Record(goal);
        return true;
    }
}
