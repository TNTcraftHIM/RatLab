using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Unity.Netcode;

public enum GameGoal
{
    ClogToiletMale, ChewCables, OpenSafe, HackComputer, OverflowSinkKitchen, StealRing, SetOffTraps, PushBottle,
    OverflowSinkToilet, ClogToiletFemale, StealReservedSign, EmptyBeerTaps, RingBell, PlayTape, PrankCall,
    SleepingPill, ExtinguishCandles, TriggerAlarm, GasLeak
}

public interface IGameGoalObject
{
    GameGoal GameGoal { get; }
    bool IsCompleted { get; }
    PlayerController CompletedBy { get; set; }
}

public partial class GameManager
{
    public Level CurrentLevel = new();
    public NetworkList<int> ChosenGoals = new();
    public bool ChosenGoalsContains(GameGoal goal) => ChosenGoals.Contains((int)goal);
    public readonly V<int> RestaurantRatingVar = new();
    public readonly V<int> GoalCountVar = new();
    public readonly List<(GameGoal Goal, ulong Owner)> GoalCredits = new();
    private readonly List<GameGoal> _current = new();
    private readonly HashSet<GameGoal> _ready = new();
    private readonly HashSet<GameGoal> _completed = new();
    private readonly Dictionary<GameGoal, IGameGoalObject> goalToObject = new();

    public void SetGoals(params GameGoal[] goals)
    {
        ChosenGoals.Clear();
        foreach (var goal in goals)
            ChosenGoals.Add((int)goal);
        _ready.Clear();
        _completed.Clear();
        GoalCredits.Clear();
        // The native draw includes one fallback goal beyond the remaining star count.
        RestaurantRatingVar.Value = GoalCountVar.Value = System.Math.Max(0, goals.Length - 1);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private List<GameGoal> GetAllGoals() => new((GameGoal[])System.Enum.GetValues(typeof(GameGoal)));

    [MethodImpl(MethodImplOptions.NoInlining)]
    public List<GameGoal> GetPickableGoals()
    {
        var goals = new List<GameGoal>((GameGoal[])System.Enum.GetValues(typeof(GameGoal)));
        goals.Remove(GameGoal.SetOffTraps);
        return goals;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private IGameGoalObject GetObjectForGoal(GameGoal goal) => null;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public void InitGoals()
    {
        _completed.Clear();
        goalToObject.Clear();
        foreach (var goal in GetAllGoals())
            goalToObject[goal] = GetObjectForGoal(goal);
    }

    // Like the native short list, GoalIsActive rebuilds the very list CheckWinConditions enumerates.
    public List<GameGoal> GetCurrentGoals()
    {
        _current.Clear();
        foreach (int code in ChosenGoals)
        {
            var goal = (GameGoal)code;
            if (!_completed.Contains(goal))
                _current.Add(goal);
            if (_current.Count == 2)
                break;
        }
        return _current;
    }

    public bool GoalIsActive(GameGoal goal) => GetCurrentGoals().Contains(goal);
    public bool GoalCompleted(GameGoal goal) => _completed.Contains(goal);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public bool GoalIsCompleteNow(GameGoal goal) => CurrentGameState.Value == GameState.InGame &&
        (_ready.Contains(goal) || (goalToObject.TryGetValue(goal, out var item) && item != null && item.IsCompleted));

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void CheckWinConditions()
    {
        foreach (var goal in GetCurrentGoals())
            if (GoalIsCompleteNow(goal) && _completed.Add(goal))
            {
                RestaurantRatingVar.Value--;
                // The native settlement asks the goal object again before crediting the owner.
                var owner = GetObjectForGoal(goal)?.CompletedBy;
                if (owner)
                    GoalCredits.Add((goal, owner.OwnerClientId));
            }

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
    public bool IsCompleted { get; set; }
    public PlayerController CompletedBy { get; set; }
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

public class ComputerPuzzle
{
    public int InputA, InputB, Result;
    private string txt;
    public string GetText() => txt ??= $"{InputA}+{InputB} = ?";
}

public class Computer : GoalDevice
{
    public override GameGoal GameGoal => GameGoal.HackComputer;
    public readonly List<ComputerPuzzle> Puzzles = new();
    public int Count = 4;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void GeneratePuzzles()
    {
        Puzzles.Clear();
        for (int i = 0; i < Count; i++)
            Puzzles.Add(new ComputerPuzzle { InputA = 3, InputB = 12, Result = 15 });
    }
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
    public bool IsMaleToilet = true;
    public GameGoal GameGoal => IsMaleToilet ? GameGoal.ClogToiletMale : GameGoal.ClogToiletFemale;
    public UnityEngine.BoxCollider ClogCheckCollider = new();
    public UnityEngine.LayerMask ClogCheckMask = new() { value = 1 };
    public V<int> ClogAmountVar = new();
    public int Updates;
    [MethodImpl(MethodImplOptions.NoInlining)] public void Update() => Updates++;
}
