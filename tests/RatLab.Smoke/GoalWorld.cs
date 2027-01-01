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

// Mirror the two stock Translate calls; the real TaskBook transpiler chooses the completion template.
public struct LocParam
{
    public string Name, Value;
    public static LocParam Create(string name, string value) => new() { Name = name, Value = value };
    public static LocParam Plural(string name, int count) => Create(name, count.ToString());
}
public static class LocCache
{
    public static string FillInCached(string template, LocParam[] args)
    {
        foreach (var arg in args)
            template = template.Replace("[" + arg.Name + "]", arg.Value);
        return template;
    }
}
public static class S
{
    public static readonly Dictionary<string, string> Terms = new(System.StringComparer.OrdinalIgnoreCase);
    public static string Translate(this string term) => Terms[term];
    public static string Translate(this string term, params LocParam[] args) => LocCache.FillInCached(term.Translate(), args);
}
public partial class GameScreen
{
    public readonly List<PlanElement> Plans = new();
    public string CompletedText, RemainingText;
    public int TodoRefreshes;
    public void UpdateTodo() => TodoRefreshes++;

    // The native screen seeds each title before PlanElement.Update decides which cards to reveal.
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void InitializePlanElements()
    {
        Plans.Clear();
        foreach (int code in GameManager.instance.ChosenGoals)
        {
            var goal = (GameGoal)code;
            Plans.Add(new PlanElement { MyGoal = goal, GoalText = goal.TranslateEnum() });
        }
    }

    public string GetGoalsText()
    {
        string text = "";
        foreach (var goal in GameManager.instance.GetCurrentGoals())
            text += PlanElement.GetGoalText(goal, true, true) + "\n";
        return text;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public void ShowGoalCompletedMessage(GameGoal goal, int left, string userName)
    {
        CompletedText = $"gamegoal_{goal}_completed".Translate(LocParam.Create("name", userName));
        RemainingText = "label_game_goals_left".Translate(LocParam.Plural("amount", left));
    }
}
public class PlanElement
{
    public GameGoal MyGoal;
    public string GoalText;
    private bool textCreated;
    public int Updates;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void Update()
    {
        var game = GameManager.instance;
        if (game.GoalCompleted(MyGoal))
            GoalText = "<s>" + GetGoalText(MyGoal) + "</s>";
        else if (!game.GoalIsActive(MyGoal))
            GoalText = "•  ???";
        else if (!textCreated)
        {
            // The native Tab detail is a separate lookup, independent of the title and short list.
            GoalText = GetGoalText(MyGoal) + "\n<i>" + MyGoal.GetGoalLocation().TranslateEnum();
            Updates++;
            textCreated = true;
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static string GetGoalText(GameGoal goal, bool preferShort = false, bool addLocation = false)
    {
        // As in PlanElement.GetGoalText, an optional localised short title can differ from TranslateEnum.
        string title = preferShort && S.Terms.TryGetValue($"gamegoal_{goal}_short", out string brief) ?
            brief : goal.TranslateEnum();
        return "• " + title + (addLocation ? $" <size=70%>({goal.GetGoalLocation().TranslateEnum()})</size>" : "");
    }
}
public static class GoalExtensions
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static Location GetGoalLocation(this GameGoal goal) => StockLocation(goal);

    // Stock GoalExtensions groups, before any Advanced postfix runs. No seating or map data here.
    public static Location StockLocation(GameGoal goal) => goal switch
    {
        GameGoal.ClogToiletMale or GameGoal.ClogToiletFemale or GameGoal.OverflowSinkToilet => Location.RestRoom,
        GameGoal.ChewCables => Location.StorageRoom,
        GameGoal.OpenSafe or GameGoal.PushBottle or GameGoal.EmptyBeerTaps => Location.Bar,
        GameGoal.HackComputer or GameGoal.StealRing or GameGoal.PlayTape => Location.BackOffice,
        GameGoal.OverflowSinkKitchen or GameGoal.RingBell or GameGoal.SleepingPill or GameGoal.GasLeak => Location.Kitchen,
        GameGoal.SetOffTraps => Location.Multiple,
        GameGoal.StealReservedSign or GameGoal.ExtinguishCandles => Location.MainRestaurant,
        GameGoal.PrankCall => Location.Hearth,
        GameGoal.TriggerAlarm => Location.Entrance,
        _ => Location.None
    };
}

public partial class GameManager
{
    public Level CurrentLevel = new();
    public readonly V<GoalDifficulty> GoalDifficultyVar = new(GoalDifficulty.Medium);
    public NetworkList<int> ChosenGoals = new();
    public bool ChosenGoalsContains(GameGoal goal) => ChosenGoals.Contains((int)goal);
    public readonly V<int> RestaurantRatingVar = new();
    public readonly V<int> GoalCountVar = new();
    public readonly List<(GameGoal Goal, ulong Owner)> GoalCredits = new();
    private readonly List<GameGoal> _current = new();
    private readonly HashSet<GameGoal> _ready = new();
    private readonly HashSet<GameGoal> _completed = new();
    private readonly Dictionary<GameGoal, IGameGoalObject> goalToObject = new();
    public IEnumerable<GameGoal> RegisteredGoals => goalToObject.Keys;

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

    public bool GoalIsActive(GameGoal goal) => InTestModeVar.Value ||
        (CurrentGameState.Value != GameState.GameEnd && GetCurrentGoals().Contains(goal));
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

    // A native device can already be complete before the server's next settlement pass.
    public void MarkReady(GameGoal goal) => _ready.Add(goal);

    public void SettleGoals(params GameGoal[] ready)
    {
        _ready.UnionWith(ready);
        CheckWinConditions();
    }
}

public class CandleInteractable : Interactable
{
    public V<bool> IsOnVar = new(true);
    public UnityEngine.Collider Hit;
    public int Effects, RawCredits;
    public static int ColliderQueries, ColliderArrays;
    public CandleInteractable() => Hit = new UnityEngine.Collider { Parent = this };
    public T[] GetComponentsInChildren<T>() where T : class
    {
        ColliderQueries++;
        ColliderArrays++;
        return new T[] { Hit as T };
    }
    public void GetComponentsInChildren<T>(bool includeInactive, List<T> results) where T : class
    {
        ColliderQueries++;
        results.Clear();
        if (includeInactive || Hit.gameObject.activeInHierarchy)
            results.Add(Hit as T);
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public override bool CanBeInteractedBy(PlayerController po) => IsOnVar.Value && po is RatController;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public override string GetText(PlayerController po) => "interact_extinguish".Translate();
    public void PlayExtinguishEffectClientRpc() => Effects++;

    // Native receive-side handler writes the flame, sound and original counter unconditionally.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void __rpc_handler_1968221274(NetworkBehaviour target, FastBufferReader reader, __RpcParams rpcParams)
    {
        var c = (CandleInteractable)target;
        c.IsOnVar.Value = false;
        c.PlayExtinguishEffectClientRpc();
        c.RawCredits++;
    }

    public void Send(PlayerController body, ulong? sender = null, int length = 10) =>
        __rpc_handler_1968221274(this, new FastBufferReader(body, length), new __RpcParams(sender ?? body.OwnerClientId));
}
public class PushableBottle : Interactable, IGameGoalObject
{
    public GameGoal GameGoal => GameGoal.PushBottle;
    public override InteractionType InteractionType => InteractionType.Status_RequireInteraction;
    public override bool ResetOnStart => false;
    public float NativeTime = 4;
    public override float InteractionTime
    {
        [MethodImpl(MethodImplOptions.NoInlining)]
        get => NativeTime;
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public override string GetText(PlayerController po) => "Push";
    [MethodImpl(MethodImplOptions.NoInlining)]
    public override string GetStatusBarText() => "Pushing";
}
public class PlayTapeInteractable : Interactable, IGameGoalObject
{
    public GameGoal GameGoal => GameGoal.PlayTape;
    public override InteractionType InteractionType => InteractionType.Status_RequireInteraction;
    public override float InteractionTime => 3;
}
public class GoalButton : Interactable { }
public class AlcoholInteractable : Interactable
{
    public int Drinks;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public override bool CanBeInteractedBy(PlayerController po) => po is RatController;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public override string GetText(PlayerController po) => "Drink";

    // Stock DrinkServerRpc reads one reference and adds .2 before the next player update.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void __rpc_handler_1264822390(NetworkBehaviour target, FastBufferReader reader, __RpcParams rpcParams)
    {
        reader.ReadValueSafe(out NetworkBehaviourReference reference);
        if (reference.TryGet(out PlayerController actor))
        {
            actor.DrunkAmountVar.Value += .2f;
            actor.TimeSinceLastDrink = 0;
            ((AlcoholInteractable)target).Drinks++;
        }
    }

    public void Send(PlayerController actor, ulong? sender = null, int length = 10) =>
        __rpc_handler_1264822390(this, new FastBufferReader(actor, length), new __RpcParams(sender ?? actor.OwnerClientId));
}

public class BeerTapInteractable : Interactable
{
    public V<bool> IsOpenVar = new();
    public int Sounds, NativeToggles;
    public AlcoholInteractable Stream;
    public T GetComponentInChildren<T>() where T : class => Stream as T;
    public void PlaySoundClientRpc(bool on) => Sounds++;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public override bool CanBeInteractedBy(PlayerController po) => po is ChefController ? IsOpenVar.Value :
        GameManager.instance.GoalIsActive(GameGoal.EmptyBeerTaps);
    [MethodImpl(MethodImplOptions.NoInlining)]
    public override string GetText(PlayerController po) => IsOpenVar.Value ? "Close tap" : "Open tap";

    // The native toggle has no sender check and credits the original task on open.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void __rpc_handler_3004362759(NetworkBehaviour target, FastBufferReader reader, __RpcParams rpcParams)
    {
        var tap = (BeerTapInteractable)target;
        reader.ReadValueSafe(out NetworkBehaviourReference reference);
        tap.NativeToggles++;
        tap.IsOpenVar.Value = !tap.IsOpenVar.Value;
        if (tap.IsOpenVar.Value && reference.TryGet(out PlayerController actor))
        {
            tap.GoalParent.CompletedBy = actor;
            GameManager.instance.ShowAlertWithIdClientRpc(tap.transform.position, new Unity.Collections.FixedString64Bytes("beer_tap"));
        }
        tap.PlaySoundClientRpc(tap.IsOpenVar.Value);
    }

    public void Send(PlayerController actor, ulong? sender = null, int length = 10) =>
        __rpc_handler_3004362759(this, new FastBufferReader(actor, length), new __RpcParams(sender ?? actor.OwnerClientId));
}
public class RotatingDoorInteractable : Interactable { }

// Counters isolate the original Update dispatch. Scene objects, animations and scoring need Unity.
public abstract class GoalDevice : Behaviour, IGameGoalObject
{
    public abstract GameGoal GameGoal { get; }
    public virtual bool IsCompleted { get; set; }
    public PlayerController CompletedBy { get; set; }
    public int Updates;
}

public class SinkOverflow : GoalDevice
{
    public Location Location;
    public V<bool> IsOpenVar = new(), IsOverflownVar = new();
    public V<float> FillAmountVar = new();
    public OpenFaucetInteractable Tap;
    public override bool IsCompleted { get => IsOverflownVar.Value; set => IsOverflownVar.Value = value; }
    public override GameGoal GameGoal => Location == Location.Kitchen ? GameGoal.OverflowSinkKitchen : GameGoal.OverflowSinkToilet;

    public SinkOverflow(Location location = Location.Kitchen, ulong id = 0)
    {
        Location = location;
        NetworkObjectId = id;
        Tap = new OpenFaucetInteractable { NetworkObjectId = id, GoalParent = this };
    }
    public T[] GetComponentsInChildren<T>() where T : class => new[] { Tap as T };

    // The stock IsOwner branch controls the fill only. Water and sound still run below it.
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void Update()
    {
        if (IsOwner && !IsOverflownVar.Value && IsOpenVar.Value)
        {
            FillAmountVar.Value += 1f / GameDifficultySettings.Current.SinkOverflowTime * UnityEngine.Time.deltaTime;
            if (FillAmountVar.Value >= 1)
                IsOverflownVar.Value = true;
        }
        Updates++;
    }
}

public class OpenFaucetInteractable : Interactable
{
    public UnityEngine.Collider Hit = new();
    public T GetComponent<T>() where T : class => Hit as T;
    private SinkOverflow Sink => (SinkOverflow)GoalParent;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public override bool CanBeInteractedBy(PlayerController po) => Sink.IsOverflownVar.Value ||
        GameManager.instance.GoalIsActive(Sink.GameGoal) && po is not GhostController &&
        (po is not ChefController || Sink.IsOpenVar.Value);

    // The stock receiver unconditionally toggles the valve. Only opening sends an alert and records a player.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void __rpc_handler_1907421309(NetworkBehaviour target, FastBufferReader reader, __RpcParams rpcParams)
    {
        var tap = (OpenFaucetInteractable)target;
        reader.ReadValueSafe(out NetworkBehaviourReference reference);
        var sink = tap.Sink;
        sink.IsOpenVar.Value = !sink.IsOpenVar.Value;
        if (sink.IsOpenVar.Value)
        {
            GameManager.instance.ShowAlertClientRpc(tap.transform.position);
            sink.CompletedBy = reference.TryGet(out PlayerController actor) ? actor : null;
        }
    }

    public void Send(PlayerController actor, ulong? sender = null, int length = 10) =>
        __rpc_handler_1907421309(this, new FastBufferReader(actor, length), new __RpcParams(sender ?? actor.OwnerClientId));
}

public class BeerTapGoal : GoalDevice
{
    public override GameGoal GameGoal => GameGoal.EmptyBeerTaps;
    public float TimeOpenAmount;
    public V<bool> IsCompletedVar = new();
    public override bool IsCompleted { get => IsCompletedVar.Value; set => IsCompletedVar.Value = value; }
    public BeerTapInteractable[] Handles = System.Array.Empty<BeerTapInteractable>();
    public T[] GetComponentsInChildren<T>() where T : class => Handles as T[];
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void Update()
    {
        Updates++;
        if (!NetworkManager.IsHost || IsCompleted)
            return;
        foreach (var tap in Handles)
            if (tap.IsOpenVar.Value)
                TimeOpenAmount += UnityEngine.Time.deltaTime;
        if (TimeOpenAmount >= GameDifficultySettings.Current.BeerTapOpenTime)
            IsCompletedVar.Value = true;
    }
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
    public V<int> CurrentPuzzleIndexVar = new();
    public V<Unity.Collections.FixedString64Bytes> CurrentInputVar = new(), PuzzleTextVar = new();
    public V<bool> IsCompletedVar = new();
    public override bool IsCompleted { get => IsCompletedVar.Value; set => IsCompletedVar.Value = value; }
    public readonly List<ComputerPuzzle> Puzzles = new();
    public int Count = 4;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void GeneratePuzzles()
    {
        Puzzles.Clear();
        for (int i = 0; i < Count; i++)
            Puzzles.Add(new ComputerPuzzle { InputA = 3, InputB = 12, Result = 15 });
    }
    // The owner publishes the new question or marks the last answer complete on the following Update.
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void Update()
    {
        Updates++;
        if (!IsOwner || Puzzles.Count == 0)
            return;
        if (CurrentPuzzleIndexVar.Value >= Puzzles.Count)
            IsCompletedVar.Value = true;
        PuzzleTextVar.Value = IsCompleted ? "label_access_granted" : Puzzles[CurrentPuzzleIndexVar.Value].GetText();
    }
}

public class SafeInteractable : GoalDevice
{
    public override GameGoal GameGoal => GameGoal.OpenSafe;
    public readonly V<Unity.Collections.FixedString64Bytes> WantedCodeVar = new();
    public readonly V<bool> WasCrackedVar = new();
    [MethodImpl(MethodImplOptions.NoInlining)] public void Update() => Updates++;
}

public enum GoalDifficulty { Easy, Medium, Hard }
// Build 27255890, GameDifficultySettings assets 2081/2083/2082. See docs/research/stock-coverage.md.
public sealed class GameDifficultySettings
{
    public float BeerTapOpenTime, SinkOverflowTime;
    public int BellRingAmount, ComputerPuzzleCount, ToiletClogAmount;
    private static readonly GameDifficultySettings[] Presets =
    {
        new() { BeerTapOpenTime = 30, SinkOverflowTime = 10, BellRingAmount = 10, ComputerPuzzleCount = 3, ToiletClogAmount = 2 },
        new() { BeerTapOpenTime = 45, SinkOverflowTime = 15, BellRingAmount = 15, ComputerPuzzleCount = 4, ToiletClogAmount = 3 },
        new() { BeerTapOpenTime = 60, SinkOverflowTime = 20, BellRingAmount = 20, ComputerPuzzleCount = 6, ToiletClogAmount = 4 }
    };
    public static GameDifficultySettings Current => Presets[(int)GameManager.instance.GoalDifficultyVar.Value];
}
public class SafeButtonInteractable : Interactable
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    public override string GetText(PlayerController po) => "Key";
}
public class PostIt : Behaviour
{
    public readonly List<TMPro.TextMeshPro> Texts = new() { new(), new(), new(), new() };
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void SetTextClientRpc(string code, int[] visible)
    {
        for (int i = 0; i < System.Math.Min(Texts.Count, code.Length); i++)
        {
            Texts[i].text = code[i].ToString();
            Texts[i].gameObject.activeSelf = System.Array.IndexOf(visible, i) >= 0;
        }
    }
}
namespace TMPro
{
    public class TextMeshPro : UnityEngine.Component
    {
        public string text;
        public UnityEngine.GameObject gameObject = new();
        public TMP_FontAsset font = new();
    }
    public class TMP_FontAsset : UnityEngine.Object
    {
        public bool CanShowQuestion = true;
        public bool HasCharacter(char value, bool searchFallbacks, bool tryAddCharacter) => value != '?' || CanShowQuestion;
    }
}

public class PhoneInteractable : GoalDevice
{
    // Build 27255890, level4. The owner compares the entered string against these fields in Update.
    public const string StockNumber = "0306351801", StockSecret = "1800737678";
    public string WantedNumber = StockNumber, SecretNumber = StockSecret;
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
