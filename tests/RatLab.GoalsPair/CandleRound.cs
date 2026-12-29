using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    private static readonly bool CandleScenario = Environment.GetEnvironmentVariable("RATLAB_GOALS_SCENARIO") == "Candles";
    private static readonly GameGoal[] CandleStock =
        { GameGoal.PushBottle, GameGoal.RingBell, GameGoal.StealRing, GameGoal.HackComputer };
    private static readonly GameGoal[] CandleDeck =
        { GameGoal.PushBottle, GameGoal.RingBell, Candles, GameGoal.HackComputer };
    private static readonly Vector3[] CandleSides =
    {
        Vector3.forward * .235f, Vector3.back * .235f, Vector3.left * .235f, Vector3.right * .235f,
        new(-.2121f, 0, .2121f), new(.2121f, 0, -.2121f)
    };
    private static readonly List<(ulong Id, ulong Sender, bool On, bool Original)> CandleReceipts = new();
    private static readonly List<(string Id, Vector3 Point)> CandleAlerts = new();
    private static CandleInteractable[] _small, _long;
    private static CandleInteractable _first, _second, _repeat, _watch;
    private static ExtinguishCandlesGoal _ordinary;
    private static WaxineInteractable[] _altar;
    private static bool[] _altarBefore;
    private static string _lockHint;
    private static int CandleMask => (int)AccessTools.Method(_task, "Status").Invoke(null, new object[] { Candles });
    private static int HalfMask => _round == 1 ? 1 : 2;

    private static void ObserveCandles(Harmony harmony)
    {
        // Observe the actual receive hook, without consuming its shared NGO reader or changing the result.
        if (Host)
            harmony.Patch(AccessTools.Method(typeof(CandleInteractable), "__rpc_handler_1968221274"),
                postfix: new HarmonyMethod(typeof(TrioProbe), nameof(ReceivedCandle)));
        harmony.Patch(AccessTools.Method(typeof(GameScreen), nameof(GameScreen.ShowAlertMessage),
            new[] { typeof(Vector3), typeof(string) }), postfix: new HarmonyMethod(typeof(TrioProbe), nameof(CandleAlert)));
        harmony.Patch(AccessTools.Method(_task.Assembly.GetType("RatLab.Advanced.GoalLock", true), "Hint"),
            postfix: new HarmonyMethod(typeof(TrioProbe), nameof(CandleHint)));
    }

    private static void ReceivedCandle(NetworkBehaviour target, __RpcParams rpcParams, bool __runOriginal) =>
        CandleReceipts.Add((target.NetworkObjectId, rpcParams.Server.Receive.SenderClientId,
            ((CandleInteractable)target).IsOnVar.Value, __runOriginal));

    private static void CandleAlert(Vector3 worldPos, string id)
    {
        if (id is "ratlab.candle.small" or "ratlab.candle.long")
            CandleAlerts.Add((id, worldPos));
    }

    private static void CandleHint(PlayerController actor, GameScreen screen)
    {
        if (!_watch || IsChef || actor != Rat || !actor.PossibleInteractables.Contains(_watch))
            return;
        var row = screen.InteractElements.FirstOrDefault(e => e && e.Enable && e.isActiveAndEnabled &&
            e.ControlText.text == "" && e.InteractText.text.StartsWith("任务暂停 ", StringComparison.Ordinal));
        if (row && !row.InteractText.isTextTruncated)
            _lockHint = row.InteractText.text;
    }

    // Controlled RNG input only. Production must check the world, admit the card, and replace exactly index 2.
    private static void ChooseCandleSeed(GameManager game)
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
        throw new InvalidOperationException("No candle test seed.");
    }

    private static string VerifyCandles()
    {
        CandleReceipts.Clear();
        CandleAlerts.Clear();
        _first = _second = _repeat = _watch = null;
        _ordinary = Object.FindAnyObjectByType<ExtinguishCandlesGoal>();
        _bottle = Object.FindAnyObjectByType<PushableBottle>();
        _bell = Object.FindAnyObjectByType<BellInteractable>();
        _altar = Object.FindObjectsByType<WaxineInteractable>(FindObjectsSortMode.None);
        _altarBefore = _altar.Select(c => c.IsOnVar.Value).ToArray();
        var all = Object.FindObjectsByType<CandleInteractable>(FindObjectsSortMode.None).OrderBy(c => c.NetworkObjectId).ToList();
        _small = all.Where(c => c.transform.parent &&
            c.transform.parent.name.StartsWith("ReadyTable_2p", StringComparison.Ordinal)).ToArray();
        _long = all.Where(c => c.transform.parent && c.transform.parent.parent &&
            c.transform.parent.parent.name == "BigTable").ToArray();
        bool Usable(CandleInteractable c) => c.IsSpawned && c.isActiveAndEnabled && c.IsOnVar.Value &&
            c.GetComponentsInChildren<Collider>().Any(h => h.enabled);
        Require(_ordinary && _ordinary.IsSpawned && _ordinary.CandlesExtinguishedVar.Value == 0 &&
            _altar.Length == 5 && _bottle && _bottle.IsSpawned && _bell && _bell.IsSpawned && _bell.RingTimesVar.Value == 0 &&
            _small.Length >= 2 && _long.Length >= 2 && _small.Concat(_long).All(Usable) &&
            _small.Concat(_long).Select(c => c.NetworkObjectId).Distinct().Count() == _small.Length + _long.Length,
            "real lit table stock, ordinary counter and five separate ritual lights");
        Require(_draws == (Host ? 1 : 0) && _stockDraws == _draws && _poolVerified == Host &&
            Deck().SequenceEqual(CandleDeck) && Targets[Candles]?.GetType() == _task &&
            ReferenceEquals(Targets[GameGoal.ExtinguishCandles], _ordinary) && !Game.ChosenGoalsContains(GameGoal.ExtinguishCandles) &&
            Rat.UserNameVar.Value.ToString() == RatName && Score(0) && CandleMask == 0 && Progress == 0 &&
            Convert.ToInt32(Read(Frame, "Phase")) == 2 && !(bool)Read(_session, "Roles") &&
            Convert.ToInt32(Read(_session, "Features")) == 7, "one actual candle main card, three stars and original fallback");
        string Ids(CandleInteractable[] candles) => string.Join(",", candles.Select(c => c.NetworkObjectId));
        return $"{Epoch}|{Chef.NetworkObjectId}|{Rat.NetworkObjectId}|{Chef.OwnerClientId}|{Rat.OwnerClientId}|" +
            $"{string.Join(",", Deck().Select(g => (int)g))}|{_bottle.NetworkObjectId},{_bell.NetworkObjectId},{_ordinary.NetworkObjectId}|" +
            $"{Ids(_small)}|{Ids(_long)}";
    }

    private static bool Seat(CandleInteractable c, out Vector3 feet, out Vector3 facing)
    {
        foreach (var offset in CandleSides)
        {
            var point = c.transform.position + offset;
            if (!Physics.Raycast(point + Vector3.up * .10f, Vector3.down, out var floor, .16f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) || floor.normal.y < .85f ||
                Mathf.Abs(floor.point.y - point.y) > .035f || floor.collider.GetComponentInParent<PickUpInteractable>() ||
                Physics.CheckSphere(floor.point + Vector3.up * .125f, .098f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                continue;
            var side = -offset.normalized;
            if (Physics.Raycast(floor.point + Vector3.up * .13f, side, out var hit, Rat.MaxInteractDistance,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && hit.collider.GetComponentInParent<CandleInteractable>() == c)
            {
                feet = floor.point;
                facing = side;
                return true;
            }
        }
        feet = facing = default;
        return false;
    }

    private static IEnumerable<Func<bool>> CandleSeats()
    {
        var first = _round == 1 ? _small : _long;
        var other = _round == 1 ? _long : _small;
        string selected = "waiting";
        if (!IsChef)
        {
            IEnumerable<CandleInteractable> Seats(CandleInteractable[] group) => group
                .OrderBy(c => Mathf.Abs(c.transform.position.x - 4f)).ThenByDescending(c => c.transform.position.z)
                .Where(c => Seat(c, out _, out _));
            var a = Seats(first).Take(2).ToArray();
            var b = Seats(other).FirstOrDefault();
            Require(a.Length == 2 && b, "two independent table stations plus same-type alternative");
            selected = $"{a[0].NetworkObjectId},{a[1].NetworkObjectId},{b.NetworkObjectId}";
        }
        yield return Gate("candle-seats", selected);
        var ids = (IsChef ? PeerData("candle-seats") : selected).Split(',').Select(ulong.Parse).ToArray();
        Require(ids.Length == 3 && ids.Distinct().Count() == 3, "three distinct candle IDs");
        _first = first.Single(c => c.NetworkObjectId == ids[0]);
        _repeat = first.Single(c => c.NetworkObjectId == ids[1]);
        _second = other.Single(c => c.NetworkObjectId == ids[2]);
        Log($"CANDLE-SEATS order={(_round == 1 ? "small,long" : "long,small")} ids={string.Join(",", ids)}");
    }

    private static IEnumerable<Func<bool>> ApproachCandle(CandleInteractable c)
    {
        if (IsChef)
            yield break;
        Require(Seat(c, out var feet, out var face), "visible candle has a clear landing");
        foreach (var wait in Stand(feet, face))
            yield return wait;
        Require(Vector3.Distance(Rat.CharacterController.transform.position, c.transform.position) < .5f,
            "mouse is physically beside the selected candle");
    }

    private static bool Flames(int accepted)
    {
        if (_ordinary.CandlesExtinguishedVar.Value != 0 || !_altar.Select(c => c.IsOnVar.Value).SequenceEqual(_altarBefore))
            return false;
        return _small.Concat(_long).All(c => c.IsSpawned && c.IsOnVar.Value ==
            !((accepted >= 1 && c == _first) || (accepted == 2 && c == _second)));
    }

    private static IEnumerable<Func<bool>> CandleBook(string step, int done, int mask)
    {
        string caption = done == 0 ? "???" : mask == 0 ? "双人桌和长桌各吹灭一支蜡烛，顺序不限 0/2" :
            mask == 1 ? "去长桌吹灭一支蜡烛 1/2" : "去双人桌吹灭一支蜡烛 1/2";
        string shortText = mask == 0 ? "双人桌和长桌各吹一支 0/2" : caption;
        string location = Location.MainRestaurant.TranslateEnum();
        yield return Until("candle page " + step, () => StableBook(done, 0, 0, 0) && CandleMask == mask &&
            Pages[2].GoalText.text.Contains(caption) && (done == 0 ? !Screen.TodoText.text.Contains("蜡烛") :
            Pages[2].GoalText.text.Contains(location) && Screen.TodoText.text.Contains(shortText) &&
            Screen.TodoText.text.Contains(location)), 8);
        var nearest = (Component)AccessTools.Method(_task, "FindNearest").Invoke(null, new object[] { Candles, Vector3.zero });
        Require(done == 0 ? !nearest : nearest is CandleInteractable target && target.IsOnVar.Value &&
            (mask == 0 || (mask == 1 ? _long : _small).Contains(target)), "only the remaining table is marked " + step);
        string line = $"CANDLE-PAGE step={step} mask={mask} points={Points()} stars={Game.RestaurantRatingVar.Value} " +
            $"card={DumpText(Pages[2].GoalText.text)} short={DumpText(Screen.TodoText.text)}";
        Log(line);
        yield return Gate("page-" + step, line);
        Require(PeerData("page-" + step) == line, "same task page " + step);
    }

    // Direct dispatch replays an already-sent request, never substitutes for the two credited interactions.
    private static IEnumerable<Func<bool>> Blow(int sequence, string kind, CandleInteractable c, int accepted, bool use)
    {
        if (!IsChef)
        {
            if (use)
                Use(c, Rat);
            else
                c.ExtinguishServerRpc(new NetworkBehaviourReference(Rat));
        }
        yield return Until("receive candle " + kind, () => (!Host || CandleReceipts.Count >= sequence) && Flames(accepted), 5);
        if (Host)
        {
            var entry = CandleReceipts[sequence - 1];
            Require(CandleReceipts.Count == sequence && entry.Id == c.NetworkObjectId && entry.Sender == Rat.OwnerClientId &&
                !entry.Original && entry.On == c.IsOnVar.Value, "receiver and result " + kind);
        }
        string line = $"CANDLE-RX n={sequence} kind={kind} id={c.NetworkObjectId} owner={Rat.OwnerClientId} " +
            $"lit={(c.IsOnVar.Value ? 1 : 0)} out={accepted} original={_ordinary.CandlesExtinguishedVar.Value} altar=5";
        Log(line);
        yield return Gate("rx-" + sequence, line);
        Require(PeerData("rx-" + sequence) == line && Flames(accepted), "same candle outcome " + kind);
    }

    private static IEnumerable<Func<bool>> CandleLock(int done, CandleInteractable c)
    {
        int mask = done == 1 ? 0 : HalfMask;
        yield return Until("candle lock " + done, () => CurrentFrame() && LockUntil > Server &&
            Score(done) && CandleMask == mask && c.CanBeInteractedBy(Rat), 4);
        double deadline = LockUntil;
        Require(deadline - Server is > 1.8 and <= 3.2 &&
            (!Host || Math.Abs(deadline - Awards[done - 1].At - 3) < .001), "candle deadline on actual native star");
        _watch = c;
        _lockHint = null;
        foreach (var wait in ApproachCandle(c))
            yield return wait;
        if (!IsChef)
        {
            yield return Until("lock appears on candle interaction", () => _lockHint != null, 1.1f);
            Require(Rat.PossibleInteractables.Contains(c) && Server < deadline, "real locked candle selected");
            Log($"CANDLE-HINT n={done} id={c.NetworkObjectId} text={_lockHint}");
            Use(c, Rat);
        }
        _watch = null;
        foreach (var wait in Blow(done == 1 ? 2 : 6, "locked" + done, c, done - 1, false))
            yield return wait;
        Require(LockUntil == deadline && Server < deadline && Score(done) && CandleMask == mask && Flames(done - 1),
            "start and late request preserve both fire and credit");
        yield return Until("candle unlock " + done, () => CurrentFrame() && LockUntil == 0 && Score(done) &&
            CandleMask == mask && Flames(done - 1), 6);
        Require(Server >= deadline - .1, "candle lock did not expire early");
        string line = $"CANDLE-LOCK n={done} until={Stamp(deadline)} mask={mask} points={Points()} stars={Game.RestaurantRatingVar.Value}";
        Log(line);
        yield return Gate("lock-" + done, line);
        Require(PeerData("lock-" + done) == line, "same candle lock and recovery " + done);
        foreach (var wait in CandleBook(done == 1 ? "open" : "resumed", done, mask))
            yield return wait;
        foreach (var wait in Aim(c))
            yield return wait;
        yield return Gate("aim-" + done);
    }

    private static IEnumerable<Func<bool>> ExerciseCandles()
    {
        foreach (var wait in CandleSeats())
            yield return wait;
        foreach (var wait in CandleBook("hidden", 0, 0).Concat(ApproachCandle(_first)))
            yield return wait;
        Require(!_first.CanBeInteractedBy(Rat) && (IsChef || !Rat.PossibleInteractables.Contains(_first)),
            "unrevealed candle has no usable prompt");
        foreach (var wait in Blow(1, "hidden", _first, 0, false))
            yield return wait;
        foreach (var wait in Stand(new Vector3(2.45f, 2.2125f, -7.952f), Vector3.right).Concat(Aim(_bottle)))
            yield return wait;
        yield return Gate("candle-bottle");
        if (!IsChef)
            Use(_bottle, Rat);
        yield return Until("bottle reveals candles", () => _bottle.WasPushedVar.Value && Score(1), _bottle.InteractionTime + 6);
        foreach (var wait in CandleLock(1, _first))
            yield return wait;
        foreach (var wait in Blow(3, "first", _first, 1, true))
            yield return wait;
        foreach (var wait in CandleBook("half", 1, HalfMask))
            yield return wait;
        foreach (var wait in Blow(4, "same", _first, 1, false).Concat(ApproachCandle(_repeat)))
            yield return wait;
        Require(!_repeat.CanBeInteractedBy(Rat) && _second.CanBeInteractedBy(Rat), "only the opposite table is selectable");
        foreach (var wait in Blow(5, "group", _repeat, 1, false).Concat(Ring()))
            yield return wait;
        foreach (var wait in CandleLock(2, _second))
            yield return wait;
        foreach (var wait in Blow(7, "finish", _second, 2, true))
            yield return wait;
        yield return Until("full candle score", () => Score(3) && Game.CurrentGameResult.Value == GameResult.RatsCompletedGoals &&
            Pages[2].GoalText.text == "<s>• 两桌各吹灭了一支蜡烛 2/2</s>" && CandleAlerts.Count == (IsChef ? 2 : 0), 6);
        if (IsChef)
        {
            string Station(CandleInteractable c) => _small.Contains(c) ? "ratlab.candle.small" : "ratlab.candle.long";
            Require(CandleAlerts[0] == (Station(_first), _first.transform.position) &&
                CandleAlerts[1] == (Station(_second), _second.transform.position), "two chef alerts point to actual candles");
        }
        Require(CandleReceipts.Count == (Host ? 7 : 0) && Flames(2) && !Game.GoalCompleted(GameGoal.HackComputer) &&
            LockUntil == 0, "ordinary counter and ritual unchanged, no reserve use or final lock");
        Log($"CANDLE-END card={Pages[2].GoalText.text} alerts={CandleAlerts.Count} received={CandleReceipts.Count} remaining=0");
        yield return Until("candle native score screen", () => Game.CurrentGameState.Value == GameState.ScoreScreen &&
            !Busy && Canvas.CurrentScreen is ScoreScreen, 35);
        yield return Delay(.25f);
        var board = Canvas.GetScreen<ScoreScreen>();
        var cells = board.RatsScoreBoard.RowsParent.GetComponentsInChildren<ScoreRow>().Single()
            .GetComponentsInChildren<TextMeshProUGUI>().Select(x => x.text).ToArray();
        Require(Score(3) && cells[0] == RatName && cells[1] == "3" &&
            _interactions == (IsChef ? 0 : GameDifficultySettings.Current.BellRingAmount + 5),
            "one candle credit on the native scoreboard and exact input count");
        Log($"END result={Game.CurrentGameResult.Value} rat={cells[0]} goals={cells[1]} stars={Game.RestaurantRatingVar.Value} awards={Awards.Count} inputs={_interactions}");
    }

    private static void VerifyCandleWire()
    {
        Require(_wireBad == 0 && _latestPacked == 0 && _latestLock == 0 &&
            (Host ? _wireFrames == 0 : _wireFrames > 8 && WireLocks.Count == 2), "two wire locks without a candle progress field");
        Log($"CANDLE-WIRE frames={_wireFrames} locks={WireLocks.Count} packed={_latestPacked} invalid={_wireBad}");
    }

    private static void VerifyCandleReset()
    {
        var type = _task.Assembly.GetType("RatLab.Advanced.TableCandles", true);
        Require(Read(type, "_pair") == null && Read(type, "Last") == null &&
            (int)Read(Read(type, "Targets"), "Count") == 0, "host and guest release candle targets and actor");
        Log("CANDLE-RESET pair=0 actor=0 targets=0");
    }
}
