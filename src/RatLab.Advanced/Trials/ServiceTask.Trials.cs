using RatLab.API;
using UnityEngine;
using RelightTask = RatLab.Advanced.Relight;

namespace RatLab.Advanced;

// 旧练习和离线回归显式选择这一套任务。旧进度与面粉、餐巾共用高位，不能混用。
internal sealed partial class ServiceTask
{
    public const GameGoal Doors = (GameGoal)1003, Candles = (GameGoal)1004, Pour = (GameGoal)1005, Sinks = (GameGoal)1006;
    internal static bool Experimental { get; set; }

    private static bool TrialGoal(GameGoal goal) => goal is Doors or Candles or Pour or Sinks;

    internal static void DrawExperimental(GameManager game, GoalPool pool)
    {
        Reset();
        const GoalPool known = GoalPool.Ovens | GoalPool.Toilets | GoalPool.Heist | GoalPool.Relight | GoalPool.Paper |
            GoalPool.Doors | GoalPool.Candles | GoalPool.Pour | GoalPool.Sinks;
        pool &= known;
        if (pool == GoalPool.None)
            return;
        Experimental = true;
        // 两桌吹烛专项独占桌烛。
        if ((pool & GoalPool.Candles) != 0)
            pool &= ~GoalPool.Relight;
        DrawCore(game, pool);
    }

    static partial void PrepareTrials(GameManager game)
    {
        if (!Experimental)
            return;
        if (game.ChosenGoalsContains(Candles))
            TableCandles.TryPrepare(game);
        if (game.ChosenGoalsContains(Pour))
            ServicePour.TryPrepare(game);
        if (game.ChosenGoalsContains(Sinks))
            ServiceSinks.TryPrepare(game);
    }

    static partial void OfferTrials(GameManager game, GoalPool pool, GameGoal[] hand, int first, System.Action<GameGoal, bool, bool> offer)
    {
        if (!Experimental)
            return;
        bool main = first < game.GoalCountVar.Value;
        offer(Doors, (pool & GoalPool.Doors) != 0 && ServiceGoals.CanUseDoors(), false);
        offer(Candles, (pool & GoalPool.Candles) != 0 && main && TableCandles.TryPrepare(game), true);
        offer(Pour, (pool & GoalPool.Pour) != 0 && main && ServicePour.TryPrepare(game), true);
        offer(Sinks, (pool & GoalPool.Sinks) != 0 && System.Array.IndexOf(hand, Toilets) < 0 &&
            main && ServiceSinks.TryPrepare(game), true);
    }

    static partial void FinishTrial(GameGoal goal)
    {
        if (goal == Sinks)
            ServiceSinks.StopWater();
    }

    static partial void ClearTrials(GameManager game)
    {
        if (!game || !game.ChosenGoalsContains(Candles))
            TableCandles.Reset();
        if (!game || !game.ChosenGoalsContains(Pour))
            ServicePour.Reset();
        if (!game || !game.ChosenGoalsContains(Sinks))
            ServiceSinks.Reset();
    }

    private static int TrialStatus(GameGoal goal) => goal switch
    {
        Doors => TaskProgress.Doors(Progress),
        Candles => TableCandles.Status,
        Pour => Round.Active ? ServicePour.Status : TaskProgress.Pour(Progress),
        Sinks => ServiceSinks.Status,
        _ => 0
    };

    private static void ReceiveTrial(int packed)
    {
        if (!TaskProgress.Valid(packed))
            return;
        Progress = packed;
        if (Session.Epoch == 0)
        {
            ResetStations();
            ServiceAlerts.Reset();
            return;
        }
        ServiceAlerts.Notify();
    }

    private static Component TrialNearest(GameGoal goal, Vector3 origin)
    {
        if (goal == Candles)
            return TableCandles.Nearest(origin);
        if (goal == Pour)
            return ServicePour.Nearest(origin);
        if (goal == Sinks)
            return ServiceSinks.Nearest(origin);
        var card = Card(Doors);
        if (card._targets == null && ServiceGoals.ScanDue(ref card._nextScan))
            card._targets = ServiceGoals.FindDoors();
        return NearestTarget(Doors, card._targets, origin, 3);
    }

    private static bool PendingDoor(BigRotatingDoorInteractable door, int status) =>
        door.CanBeInteractedBy(null) && status is not (2 or 3 or 9) && ServiceGoals.Gap(door) == (status == 8 || status >= 10);

    private static int ExperimentalProgress(int ovens)
    {
        double remaining = System.Math.Min(TaskProgress.DoorSeconds, _goals.DoorRemaining);
        int doors = _goals.DoorRearm ? 8 : remaining > 0 ? 10 + (int)System.Math.Ceiling(remaining * 10) :
            _goals.DoorCount;
        return TaskProgress.Pack(ovens, _goals.ToiletState, doors, ServicePour.Status, RelightTask.Status);
    }
}
