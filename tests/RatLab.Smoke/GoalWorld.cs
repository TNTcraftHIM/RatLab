using System.Collections.Generic;
using System.Runtime.CompilerServices;

public enum GameGoal
{
    ClogToiletMale, ChewCables, OpenSafe, HackComputer, OverflowSinkKitchen, StealRing, SetOffTraps, PushBottle,
    OverflowSinkToilet, ClogToiletFemale, StealReservedSign, EmptyBeerTaps, RingBell, PlayTape, PrankCall,
    SleepingPill, ExtinguishCandles, TriggerAlarm, GasLeak
}

public interface IGameGoalObject { GameGoal GameGoal { get; } }

public partial class GameManager
{
    public readonly V<int> RestaurantRatingVar = new();
    private readonly List<GameGoal> _current = new();
    private readonly HashSet<GameGoal> _ready = new();
    private readonly HashSet<GameGoal> _completed = new();
    private GameGoal[] _chosen = System.Array.Empty<GameGoal>();

    public void SetGoals(params GameGoal[] goals)
    {
        _chosen = goals;
        _ready.Clear();
        _completed.Clear();
        // The native draw includes one fallback goal beyond the remaining star count.
        RestaurantRatingVar.Value = System.Math.Max(0, goals.Length - 1);
    }

    // Like the native short list, GoalIsActive rebuilds the very list CheckWinConditions enumerates.
    private List<GameGoal> GetCurrentGoals()
    {
        _current.Clear();
        foreach (var goal in _chosen)
        {
            if (!_completed.Contains(goal))
                _current.Add(goal);
            if (_current.Count == 2)
                break;
        }
        return _current;
    }

    public bool GoalIsActive(GameGoal goal) => GetCurrentGoals().Contains(goal);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public bool GoalIsCompleteNow(GameGoal goal) => CurrentGameState.Value == GameState.InGame && _ready.Contains(goal);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void CheckWinConditions()
    {
        foreach (var goal in GetCurrentGoals())
            if (GoalIsCompleteNow(goal) && _completed.Add(goal))
                RestaurantRatingVar.Value--;

        // Only the settlement drills run victory checks. Keep both native call sites in this
        // method so the real transpiler runs alongside the goal-lock prefix and postfix.
        if (!CheckResults)
            return;
        if (!AnyRatAlive())
            EndGame(GameResult.RatsDead);
        if (ChefControllers.Count == 0)
            EndGame(GameResult.ChefsDead);
        if (RestaurantRatingVar.Value <= 0)
            EndGame(GameResult.RatsCompletedGoals);
        bool all = !RatCage.CageDoorInteractable.IsOpenVar.Value;
        if (all)
            foreach (var rat in RatControllers)
                if (rat && rat.RatStateVar.Value != RatController.RatState.Dead && !rat.IsInCage())
                {
                    all = false;
                    break;
                }
        AllCaught = all ? AllCaught + UnityEngine.Time.deltaTime : 0;
        if (AllCaught >= 2)
            EndGame(GameResult.RatsCaught);
    }

    public void SettleGoals(params GameGoal[] ready)
    {
        _ready.UnionWith(ready);
        CheckWinConditions();
    }
}

public class CandleInteractable : Interactable { }
public class PlayTapeInteractable : Interactable, IGameGoalObject
{
    public GameGoal GameGoal => GameGoal.PlayTape;
    public override InteractionType InteractionType => InteractionType.Status_RequireInteraction;
    public override float InteractionTime => 3;
}
public class GoalButton : Interactable { }
public class AlcoholInteractable : Interactable { }
public class RotatingDoorInteractable : Interactable { }

// Counters isolate the original Update dispatch. Scene objects, animations and scoring need Unity.
public abstract class GoalDevice : Behaviour, IGameGoalObject
{
    public abstract GameGoal GameGoal { get; }
    public int Updates;
}

public class SinkOverflow : GoalDevice
{
    public override GameGoal GameGoal => GameGoal.OverflowSinkKitchen;
    [MethodImpl(MethodImplOptions.NoInlining)] public void Update() => Updates++;
}

public class BeerTapGoal : GoalDevice
{
    public override GameGoal GameGoal => GameGoal.EmptyBeerTaps;
    [MethodImpl(MethodImplOptions.NoInlining)] public void Update() => Updates++;
}

public class GasLeakGoal : GoalDevice
{
    public override GameGoal GameGoal => GameGoal.GasLeak;
    [MethodImpl(MethodImplOptions.NoInlining)] private void Update() => Updates++;
    public void Tick() => Update();
}

public class Computer : GoalDevice
{
    public override GameGoal GameGoal => GameGoal.HackComputer;
    [MethodImpl(MethodImplOptions.NoInlining)] public void Update() => Updates++;
}

public class SafeInteractable : GoalDevice
{
    public override GameGoal GameGoal => GameGoal.OpenSafe;
    [MethodImpl(MethodImplOptions.NoInlining)] public void Update() => Updates++;
}

public class PhoneInteractable : GoalDevice
{
    public override GameGoal GameGoal => GameGoal.PrankCall;
    [MethodImpl(MethodImplOptions.NoInlining)] public void Update() => Updates++;
}

public class ClogToiletInteractable : Interactable, IGameGoalObject
{
    public GameGoal GameGoal => GameGoal.ClogToiletMale;
    public int Updates;
    [MethodImpl(MethodImplOptions.NoInlining)] public void Update() => Updates++;
}
