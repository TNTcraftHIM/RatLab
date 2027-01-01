using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Bootstrap;
using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    private const GameGoal Ovens = (GameGoal)1001, Toilets = (GameGoal)1002, Doors = (GameGoal)1003;
    private const GameGoal Candles = (GameGoal)1004, Pour = (GameGoal)1005, Relight = (GameGoal)1008;
    private static bool ThirdCard => CandleScenario || PourScenario || RelightScenario;
    private static bool PriorityOpening => SinkScenario || Scenario == "Expanded" && _round == 1;
    private static readonly GameGoal[] ThirdStock =
        { GameGoal.PushBottle, GameGoal.RingBell, GameGoal.StealRing, GameGoal.HackComputer };
    private static readonly GameGoal[] CandleDeck =
        { GameGoal.PushBottle, GameGoal.RingBell, Candles, GameGoal.HackComputer };
    private static readonly GameGoal[] RelightDeck =
        { GameGoal.PushBottle, GameGoal.RingBell, Relight, GameGoal.HackComputer };
    private static readonly GameGoal[] PourDeck =
        { GameGoal.PushBottle, GameGoal.RingBell, Pour, GameGoal.HackComputer };
    // The first three stock picks each remove one candidate. Put the restroom
    // conflict last so the native exclusion list needs no probe-side emulation.
    private static GameGoal Reserve => KitchenScenario || PaperRound ? GameGoal.HackComputer : GameGoal.ClogToiletMale;
    private static GameGoal[] ServiceStock => new[] { GameGoal.ChewCables, GameGoal.RingBell, GameGoal.PushBottle, Reserve };
    private static readonly GameGoal[] NativeStock =
        { GameGoal.PushBottle, GameGoal.ChewCables, GameGoal.OpenSafe, GameGoal.HackComputer };
    private static GameGoal[] Stock => KickScenario ? KickStock : Native ? NativeStock : SinkScenario ? SinkStock : ThirdCard ? ThirdStock : ServiceStock;
    private static GameGoal[] Expected => KitchenScenario ? new[] { Flour, Napkins, GameGoal.PushBottle, GameGoal.HackComputer } :
        RelightScenario ? RelightDeck : CandleScenario ? CandleDeck : PourScenario ? PourDeck : SinkScenario ? SinkDeck :
        new[] { Ovens, PaperRound ? Toilets : GameGoal.RingBell, GameGoal.PushBottle, Reserve };
    private static bool _drawing;
    private static int _stockDraws, _draws;
    private static readonly ulong[] Papers = new ulong[8];
    private static int PoolMask => KitchenScenario ? 1536 : RelightScenario ? 128 : 3;
    private static Type _supplyType;
    private static int _poolSeed, _poolSize, _clogCalls;
    private static bool _canClog, _poolVerified;
    private static HashSet<ulong> _stockPaper;

    // Only the lobby host changes its own pending options. Keep the fixture config reusable on failure.
    private static void ConfigurePool()
    {
        Require(_round is 1 or 2 && Game.CurrentGameState.Value == GameState.InLobby, "goal options in lobby");
        _stockDraws = _draws = _clogCalls = 0;
        _drawing = _canClog = _poolVerified = false;
        _stockPaper = null;
        Array.Clear(Papers, 0, Papers.Length);
        if (!Host)
            return;
        var plugin = Chainloader.PluginInfos["ratlab.advanced"].Instance;
        var config = plugin.Config;
        void Set(string key, bool value)
        {
            if (!config.TryGetEntry<bool>("Match", key, out var option))
                throw new InvalidOperationException("Missing Match/" + key);
            option.Value = value;
        }
        bool persist = config.SaveOnConfigSet;
        try
        {
            config.SaveOnConfigSet = false;
            Set("GoalPriority", PriorityOpening);
            Set("GoalRelight", RelightScenario);
            Set("GoalPaper", false);
            Set("GoalOvens", !RelightScenario && !KitchenScenario);
            Set("GoalToilets", !RelightScenario && !KitchenScenario);
            if (KitchenScenario)
            {
                Set("GoalLock", false);
                foreach (string key in new[] { "GoalFlour", "GoalNapkins" })
                {
                    if (!config.TryGetEntry<bool>("Match", key, out var option) || !(bool)option.DefaultValue)
                        throw new InvalidOperationException("Missing kitchen goal default " + key);
                    option.Value = (bool)option.DefaultValue;
                }
                Require((int)Read(Read(plugin, "_settings"), "GoalLockSeconds") == 0, "kitchen goals use their enabled defaults");
            }
        }
        finally { config.SaveOnConfigSet = persist; }
        var settings = Read(plugin, "_settings");
        Require((bool)Read(settings, "ExpandedGoals") && Convert.ToInt32(Read(settings, "AllowedGoals")) == PoolMask,
            "configured goal mask " + PoolMask);
    }

    // Only reorder native candidates inside PickGoals. Restore random state before the real draw.
    [HarmonyPrefix, HarmonyPatch(typeof(GameManager), "PickGoals")]
    private static void EnterPool(GameManager __instance, Location cageLocation)
    {
        _cage = cageLocation;
        _drawing = Host && Game == __instance && __instance.IsHost &&
            (_round is 1 or 2 || (Native && _round == 3) || KickScenario && _round is >= 1 and <= 6) &&
            __instance.CurrentGameState.Value == GameState.InitializingGame;
    }

    // PickGoals also drops these conflicting candidates after each pick, so the next range is shorter.
    private static Location _cage;
    private static GameGoal[] Conflicts(GameGoal goal) => goal switch
    {
        GameGoal.ClogToiletMale or GameGoal.ClogToiletFemale =>
            new[] { GameGoal.ClogToiletMale, GameGoal.ClogToiletFemale, GameGoal.OverflowSinkToilet },
        GameGoal.OverflowSinkKitchen when _cage == Location.Kitchen =>
            new[] { GameGoal.OverflowSinkToilet, GameGoal.SleepingPill, GameGoal.GasLeak },
        GameGoal.OverflowSinkKitchen => new[] { GameGoal.OverflowSinkToilet },
        _ => Array.Empty<GameGoal>()
    };

    [HarmonyFinalizer, HarmonyPatch(typeof(GameManager), "PickGoals")]
    private static void LeavePool() => _drawing = false;

    [HarmonyPostfix, HarmonyPriority(Priority.Last), HarmonyPatch(typeof(GameManager), nameof(GameManager.GetPickableGoals))]
    private static void OrderPool(GameManager __instance, List<GameGoal> __result)
    {
        if (!_drawing || Game != __instance)
            return;
        var state = Random.state;
        try
        {
            var indices = Enumerable.Range(0, __result.Count).ToList();
            foreach (var goal in Stock)
            {
                int draw = Random.Range(0, indices.Count);
                int dest = indices[draw];
                indices.RemoveAt(draw);
                int source = __result.IndexOf(goal);
                if (source < 0)
                    throw new InvalidOperationException("Stock goal unavailable: " + goal);
                (__result[source], __result[dest]) = (__result[dest], __result[source]);
                foreach (var other in Conflicts(goal))
                    indices.Remove(__result.IndexOf(other));
            }
            _stockDraws++;
        }
        finally { Random.state = state; }
    }

    private static void InstallDraw(Harmony harmony)
    {
        _supplyType = _task.Assembly.GetType("RatLab.Advanced.ToiletSupply", true);
        var goals = _task.Assembly.GetType("RatLab.Advanced.ServiceGoals", true);
        harmony.Patch(AccessTools.Method(goals, "CanClog"),
            postfix: new HarmonyMethod(typeof(TrioProbe), nameof(ObserveClog)));
        harmony.Patch(AccessTools.Method(_task, "Draw"),
            prefix: new HarmonyMethod(typeof(TrioProbe), nameof(SelectSeed)),
            postfix: new HarmonyMethod(typeof(TrioProbe), nameof(ObserveSupply)),
            finalizer: new HarmonyMethod(typeof(TrioProbe), nameof(RestoreRandom)));
    }

    private static GameGoal[] Deck() => Enumerable.Range(0, Game.ChosenGoals.Count)
        .Select(i => (GameGoal)Game.ChosenGoals[i]).ToArray();

    private static void ObserveClog(bool __result)
    {
        if (_draws == 1 && !_poolVerified)
        {
            _clogCalls++;
            _canClog = __result;
        }
    }

    // Observe real scene stock on either side of production Draw, before physics can move anything.
    private static HashSet<ulong> NearbyPapers()
    {
        var bowls = Object.FindObjectsByType<ClogToiletInteractable>(FindObjectsSortMode.None);
        if (bowls.Length != 2 || bowls[0].IsMaleToilet == bowls[1].IsMaleToilet)
            throw new InvalidOperationException("Expected both restroom fixtures.");
        int mask = bowls[0].ClogCheckMask.value & bowls[1].ClogCheckMask.value;
        var nearby = new HashSet<ulong>();
        foreach (var tag in Object.FindObjectsByType<Cloggable>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (!tag.TryGetComponent<PickUpInteractable>(out var item) || !item.IsSpawned ||
                !item.isActiveAndEnabled || !item.HoldableByRat || item.ItemId != "paper" ||
                !tag.TryGetComponent<Collider>(out var hit) || !hit.enabled || (mask & (1 << hit.gameObject.layer)) == 0)
                continue;
            foreach (var bowl in bowls)
            {
                var delta = item.transform.position - bowl.ClogCheckCollider.bounds.center;
                if (delta.x * delta.x + delta.z * delta.z <= 36f)
                    nearby.Add(item.NetworkObjectId);
            }
        }
        return nearby;
    }

    // Never invoke Draw or its availability checks ourselves. A skipped version check must fail the test.
    private static void SelectSeed(GameManager game, object[] __args, out Random.State __state)
    {
        __state = Random.state;
        if (!Host || !game.IsHost || game != Game || _round is not (1 or 2) || _stockDraws != 1 ||
            _draws != 0 || game.InTestModeVar.Value || !Deck().SequenceEqual(Stock) ||
            __args.Length != 2 || Convert.ToInt32(__args[1]) != (PoolMask | (PriorityOpening ? 1 << 30 : 0)))
            throw new InvalidOperationException("Unexpected production draw: " + string.Join(",", Deck()));
        if (SinkScenario)
        {
            _poolSize = game.GetPickableGoals().Count;
            for (int seed = 1; seed <= 2000; seed++)
            {
                Random.InitState(seed);
                int ordinary = Random.Range(0, _poolSize + 1);
                if (ordinary < Stock.Length || Random.Range(0, 2) != 1)
                    continue;
                Log($"SINK-DRAW stock={string.Join(",", Stock.Select(g => (int)g))} count={_poolSize} seed={seed} ordinary={ordinary} pool={PoolMask}");
                _draws++;
                Random.InitState(seed);
                return;
            }
            throw new InvalidOperationException("No priority seed for the second main slot.");
        }
        if (ThirdCard)
        {
            _poolSize = game.GetPickableGoals().Count;
            for (int seed = 1; seed <= 2000; seed++)
            {
                Random.InitState(seed);
                if (Random.Range(0, _poolSize + 1) != 2)
                    continue;
                _poolSeed = seed;
                _draws++;
                Random.InitState(seed);
                return;
            }
            throw new InvalidOperationException("No test seed for third main goal.");
        }
        if (Native)
        {
            // The original safe is fixed. Keep the other three slots while the real offer loop runs.
            int eligible = game.GetPickableGoals().Count - 1;
            for (int candidate = 1; candidate <= 1000; candidate++)
            {
                Random.InitState(candidate);
                if (Enumerable.Range(1, 3).All(i => Random.Range(0, eligible + i) >= 3))
                {
                    _draws++;
                    Random.InitState(candidate);
                    return;
                }
            }
            throw new InvalidOperationException("Could not keep all three native slots.");
        }
        if (!KitchenScenario)
            _stockPaper = NearbyPapers();
        _poolSize = game.GetPickableGoals().Count;
        for (int seed = 1; seed < 250000; seed++)
        {
            Random.InitState(seed);
            int seen = _poolSize;
            if (PriorityOpening)
            {
                // The original male toilet in reserve excludes the pair even though
                // the ordinary draw would temporarily replace it with the ovens.
                if (Random.Range(0, ++seen) != 3 || Random.Range(0, 2) != 0)
                    continue;
                Log("PRIORITY ordinary=3 slot=0 restored=ClogToiletMale");
            }
            else if (Random.Range(0, ++seen) != 0 || Random.Range(0, ++seen) != 1)
                continue;
            _poolSeed = seed;
            _draws++;
            Random.InitState(seed);
            return;
        }
        throw new InvalidOperationException("No test seed for this production draw.");
    }

    private static void RestoreRandom(Random.State __state) => Random.state = __state;

    private static void ObserveSupply()
    {
        if (Native)
            return;
        if (KitchenScenario)
        {
            Require(Deck().SequenceEqual(Expected), "real draw opens both kitchen tasks");
            _poolVerified = true;
            return;
        }
        if (SinkScenario)
        {
            Require(Deck().SequenceEqual(SinkDeck) && _clogCalls == 0, "priority adds faucets to the second slot after a miss");
            _poolVerified = true;
            return;
        }
        if (ThirdCard)
        {
            string card = RelightScenario ? "relight" : PourScenario ? "pour" : "candle";
            Require(Deck().SequenceEqual(Expected) && _clogCalls == 0, card + " replaces the third stock goal only");
            Log($"{card.ToUpperInvariant()}-DRAW stock={string.Join(",", Stock.Select(g => (int)g))} count={_poolSize} seed={_poolSeed} pool={PoolMask}");
            _poolVerified = true;
            return;
        }
        var after = NearbyPapers();
        var added = (List<PickUpInteractable>)Read(_supplyType, "Added");
        bool started = (bool)Read(Read(_supplyType, "Supply"), "Started");
        var spawned = new HashSet<ulong>(added.Where(p => p && p.IsSpawned && p.IsOwner).Select(p => p.NetworkObjectId));
        bool enabled = _round == 2;
        int missing = enabled ? Math.Max(0, Papers.Length - _stockPaper.Count) : 0;
        Log($"DRAW stock={string.Join(",", Stock)} count={_poolSize} seed={_poolSeed} pool={PoolMask} canClog={_canClog} " +
            $"nearby={_stockPaper.Count} spawned={added.Count} total={after.Count}");
        Require(_clogCalls == 1 && _canClog == enabled && started == enabled &&
            Deck().SequenceEqual(Expected) && added.Count == missing && spawned.Count == missing &&
            _stockPaper.IsSubsetOf(after) && spawned.SetEquals(after.Except(_stockPaper)),
            "production goal filter, stock preserved and only missing paper supplied");
        if (enabled)
        {
            var selected = after.OrderByDescending(id => spawned.Contains(id)).ThenBy(id => id).Take(Papers.Length).ToArray();
            Require(selected.Length == Papers.Length, "four paper balls per bowl in production scene");
            Array.Copy(selected, Papers, Papers.Length);
        }
        _poolVerified = true;
    }

    // These files identify objects only. Both endpoints independently inspect the real NGO instances.
    private static IEnumerable<Func<bool>> VerifySupply()
    {
        Require(Deck().SequenceEqual(Expected) && _poolVerified == Host && _draws == (Host ? 1 : 0) &&
            _stockDraws == _draws && Game.GoalCountVar.Value == 3 && Game.RestaurantRatingVar.Value == 3,
            "three stars and one reserve from production deck");
        if (_round == 2)
        {
            yield return Gate("supply-ids", Host ? string.Join(",", Papers) : "waiting");
            if (!Host)
            {
                var ids = PeerData("supply-ids").Split(',').Select(ulong.Parse).ToArray();
                Require(ids.Length == Papers.Length, "eight host paper ids");
                Array.Copy(ids, Papers, Papers.Length);
            }
            Require(Papers.Distinct().Count() == Papers.Length, "distinct paper ids");
            yield return Until("all production paper objects replicated", () => Papers.All(id =>
                Net.SpawnManager.SpawnedObjects.TryGetValue(id, out var obj) && obj && obj.IsSpawned &&
                obj.NetworkObjectId == id && obj.IsOwner == Host && obj.GetComponent<Cloggable>() &&
                obj.TryGetComponent<PickUpInteractable>(out var item) && item.isActiveAndEnabled &&
                item.HoldableByRat && item.ItemId == "paper" && !item.HeldBy), 12);
        }
        string selected = _round == 2 ? string.Join(",", Papers) : "none";
        string report = $"SUPPLY pool={PoolMask} selected={(_round == 2 ? Papers.Length : 0)} ids={selected}";
        Log(report);
        yield return Gate("supply-ready", report);
        Require(PeerData("supply-ready") == report, "same usable paper ids");
    }
}
