using System.Collections.Generic;
using HarmonyLib;
using RatLab.API;
using UnityEngine;

namespace RatLab.Advanced;

// 两件原物沿用各自的拾取、掉落和入窝判定。房主只把同一时刻的两件交付合成一星。
[HarmonyPatch]
internal static class ServiceHeist
{
    private const GameGoal Goal = ServiceTask.Heist;
    private static PickUpInteractable _ring, _sign;
    private static float _nextScan;
    private static int _inside;
    private static PlayerController _last;

    private static bool Ready(PickUpInteractable item) =>
        item && item.IsSpawned && item.isActiveAndEnabled && item.HoldableByRat;

    private static bool Scan()
    {
        PickUpInteractable ring = null, sign = null;
        foreach (var item in Object.FindObjectsByType<StealInteractable>(FindObjectsSortMode.None))
        {
            if (!Ready(item))
                continue;
            if (item.GameGoal == GameGoal.StealRing)
            {
                if (ring)
                    return false;
                ring = item;
            }
            else if (item.GameGoal == GameGoal.StealReservedSign)
            {
                if (sign)
                    return false;
                sign = item;
            }
        }
        foreach (var item in Object.FindObjectsByType<RingInteractable>(FindObjectsSortMode.None))
        {
            if (!Ready(item))
                continue;
            if (ring)
                return false;
            ring = item;
        }
        if (!ring || !sign)
            return false;
        _ring = ring;
        _sign = sign;
        return true;
    }

    internal static bool TryPrepare(GameManager game) =>
        Round.Active && game == GameManager.instance && !game.InTestModeVar.Value &&
        game.CurrentLevel.Id == LevelId.Restaurant && !game.ChosenGoalsContains(GameGoal.StealRing) &&
        !game.ChosenGoalsContains(GameGoal.StealReservedSign) && Scan();

    private static bool Visible => (Round.Active || LocalView.InMatch) &&
        ServiceTask.Selected(Goal, GameGoal.StealRing, GameGoal.StealReservedSign) && ServiceTask.Revealed(Goal) &&
        ((Ready(_ring) && Ready(_sign)) || (!Round.Active && ServiceGoals.ScanDue(ref _nextScan) && Scan()));

    internal static bool Owns(Interactable target) => target is StealInteractable or RingInteractable &&
        Visible && (target == _ring || target == _sign);

    // 只替换两个拾取方法中的任务门槛。单件任务、持有者放手、原版身体与空手检查不变。
    private static bool Available(GameManager game, GameGoal goal) => game.GoalIsActive(goal) ||
        (goal is GameGoal.StealRing or GameGoal.StealReservedSign && game == GameManager.instance &&
            game.CurrentGameState.Value == GameState.InGame && Visible);

    [HarmonyTranspiler, HarmonyPatch(typeof(StealInteractable), nameof(StealInteractable.CanBeInteractedBy))]
    private static IEnumerable<CodeInstruction> Steal(IEnumerable<CodeInstruction> instructions) =>
        Transpilers.MethodReplacer(instructions, AccessTools.Method(typeof(GameManager), nameof(GameManager.GoalIsActive)),
            AccessTools.Method(typeof(ServiceHeist), nameof(Available)));

    [HarmonyTranspiler, HarmonyPatch(typeof(RingInteractable), nameof(RingInteractable.CanBeInteractedBy))]
    private static IEnumerable<CodeInstruction> Ring(IEnumerable<CodeInstruction> instructions) => Steal(instructions);

    private static int ReadNest() =>
        ((_ring is RingInteractable ring ? ring.IsInNest() : ((StealInteractable)_ring).IsInNest()) ? 1 : 0) |
        (((StealInteractable)_sign).IsInNest() ? 2 : 0);

    internal static int Status
    {
        get
        {
            if ((Round.Active || LocalView.InMatch) && GameManager.instance && GameManager.instance.GoalCompleted(Goal))
                return 3;
            if (!Visible)
                return 0;
            // 客机复用原物件位置。锁定期间放下物件也等解锁后才刷新任务进度。
            if (!Round.Active && GoalLock.Remaining <= 0)
                _inside = ReadNest();
            return _inside;
        }
    }

    internal static bool Tick(out PlayerController actor)
    {
        actor = null;
        if (!Round.Active || GoalLock.Until > 0 || !Visible)
            return false;
        int current = ReadNest();
        int arrived = current & ~_inside;
        _inside = current;
        if (arrived != 0)
        {
            var item = (arrived & 2) != 0 ? _sign : _ring;
            _last = item.HeldBy ? item.HeldBy : item.LastHeldBy ? item.LastHeldBy : ((IGameGoalObject)item).CompletedBy;
        }
        if (current != 3)
            return false;
        actor = _last is RatController ? ServiceGoals.Current(_last) : null;
        return true;
    }

    // 和入窝进度用相同的两位。只用于选取提示目标，拿在手里的物件仍按原版规则交付。
    internal static int CarriedMask => (_ring && _ring.HeldBy ? 1 : 0) | (_sign && _sign.HeldBy ? 2 : 0);

    private static (PickUpInteractable Ring, PickUpInteractable Sign) Targets()
    {
        if (!Visible)
            return default;
        int mask = Status | CarriedMask;
        return ((mask & 1) == 0 ? _ring : null, (mask & 2) == 0 ? _sign : null);
    }

    internal static void CollectTargets(List<Component> output)
    {
        var (ring, sign) = Targets();
        if (ring)
            output.Add(ring);
        if (sign)
            output.Add(sign);
    }

    internal static Component Nearest(Vector3 origin)
    {
        var (ring, sign) = Targets();
        if (!ring || !sign)
            return ring ? ring : sign;
        return (ring.transform.position - origin).sqrMagnitude <= (sign.transform.position - origin).sqrMagnitude
            ? ring : sign;
    }

    internal static void Reset()
    {
        _ring = _sign = null;
        _last = null;
        _inside = 0;
        _nextScan = 0;
    }
}
