using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    private static readonly GameGoal[] RelightOrder =
        { GameGoal.PushBottle, Relight, GameGoal.RingBell, GameGoal.HackComputer };
    private static PickUpInteractable _lighter;
    private static CandleInteractable _third;
    private static (CandleInteractable Candle, bool Lit)[] _otherLights;
    private static int RelightCode => (Progress >> 4) & 15;
    private static Type RelightState => _task.Assembly.GetType("RatLab.Advanced.Relight", true);
    private static bool HoldsLighter => _lighter && _lighter.IsSpawned && _lighter.ItemId == "lighter" &&
        Rat.HeldObject == _lighter && _lighter.HeldBy == Rat && _lighter.OwnerClientId == Rat.OwnerClientId;

    private static string VerifyRelight()
    {
        CandleReceipts.Clear();
        CandleAlerts.Clear();
        _watch = null;
        _ordinary = Object.FindAnyObjectByType<ExtinguishCandlesGoal>();
        _bottle = Object.FindAnyObjectByType<PushableBottle>();
        _bell = Object.FindAnyObjectByType<BellInteractable>();
        _altar = Object.FindObjectsByType<WaxineInteractable>(FindObjectsSortMode.None);
        _altarBefore = _altar.Select(c => c.IsOnVar.Value).ToArray();
        var candles = Object.FindObjectsByType<CandleInteractable>(FindObjectsSortMode.None);
        _long = candles.Where(c => c.transform.parent && c.transform.parent.parent &&
            c.transform.parent.parent.name == "BigTable").OrderBy(c => c.NetworkObjectId).ToArray();
        _third = candles.Except(_long).Where(c => c.IsSpawned && c.isActiveAndEnabled && c.IsOnVar.Value)
            .OrderBy(c => c.NetworkObjectId).FirstOrDefault(c => Seat(c, out _, out _));
        _otherLights = candles.Except(_long).Where(c => c != _third).Select(c => (c, c.IsOnVar.Value)).ToArray();
        // Keep the original object and position. Prefer the ground-floor lighter to the lower-level one.
        _lighter = Object.FindObjectsByType<PickUpInteractable>(FindObjectsSortMode.None)
            .Where(item => item.IsSpawned && item.isActiveAndEnabled && item.HoldableByRat &&
                item.ItemId == "lighter" && !item.HeldBy)
            .OrderByDescending(item => item.transform.position.y).ThenBy(item => item.NetworkObjectId).FirstOrDefault();
        Require(_ordinary && _ordinary.IsSpawned && _bottle && _bottle.IsSpawned && !_bottle.WasPushedVar.Value &&
            _bell && _bell.IsSpawned && _bell.RingTimesVar.Value == 0 && _lighter && !Rat.HeldObject &&
            _altar.Length == 5 && _otherLights.Length > 0 && _long.Length == 2 && _third &&
            (int)Read(RelightState, "Required") == 3 &&
            _long[0].transform.parent.parent == _long[1].transform.parent.parent &&
            _long[0].NetworkObjectId != _long[1].NetworkObjectId &&
            _long.All(c => c.IsSpawned && c.isActiveAndEnabled && c.IsOnVar.Value &&
                c.GetComponentsInChildren<Collider>().Any(h => h.enabled && h.GetComponentInParent<CandleInteractable>() == c)),
            "two long-table flames, a third table candle and a real free lighter");
        // Reverse the long-table pair in round two. Always relight in reverse order.
        _first = _long[_round - 1];
        _second = _long[2 - _round];
        Require(_draws == (Host ? 1 : 0) && _stockDraws == _draws && _poolVerified == Host &&
            Deck().SequenceEqual(RelightDeck) && Targets[Relight]?.GetType() == _task && !Targets.ContainsKey(Candles) &&
            ReferenceEquals(Targets[GameGoal.ExtinguishCandles], _ordinary) && !Game.ChosenGoalsContains(GameGoal.ExtinguishCandles) &&
            !(bool)Read(_task, "Experimental") && (bool)Read(RelightState, "Selected") &&
            Rat.UserNameVar.Value.ToString() == RatName && Score(0) && RelightFlames(0) &&
            Convert.ToInt32(Read(Frame, "Phase")) == 2 && !(bool)Read(_session, "Roles") &&
            Convert.ToInt32(Read(_session, "Features")) == 0, "production relight draw and stock fallback");
        return $"{Epoch}|{Chef.NetworkObjectId}|{Rat.NetworkObjectId}|{Chef.OwnerClientId}|{Rat.OwnerClientId}|" +
            $"{string.Join(",", Deck().Select(g => (int)g))}|{_bottle.NetworkObjectId},{_bell.NetworkObjectId}," +
            $"{_ordinary.NetworkObjectId},{_long[0].NetworkObjectId},{_long[1].NetworkObjectId},{_third.NetworkObjectId},{_lighter.NetworkObjectId}";
    }

    private static bool Flame(CandleInteractable candle, bool lit) => candle && candle.IsSpawned &&
        candle.IsOnVar.Value == lit && candle.ObjectsToToggle.Count > 0 &&
        candle.ObjectsToToggle.All(item => item && item.activeSelf == lit);

    private static bool RelightFlames(int step) =>
        Progress == (step << 4) && RelightCode == step && (!Host || (int)Read(RelightState, "Status") == step) &&
        Flame(_first, step is 0 or 6) && Flame(_second, step is < 2 or >= 5) && Flame(_third, step != 3) &&
        _otherLights.All(pair => pair.Candle && pair.Candle.IsOnVar.Value == pair.Lit) &&
        _ordinary.CandlesExtinguishedVar.Value == 0 && _altar.Select(c => c.IsOnVar.Value).SequenceEqual(_altarBefore);

    private static IEnumerable<Func<bool>> RelightPage(string name, int step, int done)
    {
        bool hidden = done == 0;
        string plan = hidden ? "???" : step < 3 ? $"回头点灯 · 空手吹灭餐桌上的蜡烛 {step}/3，再用打火机点回" :
            $"回头点灯 · 用打火机点回吹灭的蜡烛 {step - 3}/3";
        string brief = step < 3 ? $"空手吹灭餐桌蜡烛 {step}/3" : $"拿打火机点回餐桌蜡烛 {step - 3}/3";
        string location = Location.MainRestaurant.TranslateEnum();
        yield return Until("relight page " + name, () => StableBook(done, 0, 0, 0) && RelightFlames(step) &&
            Pages[2].GoalText.text.Contains(plan) && (hidden ? !Screen.TodoText.text.Contains("蜡烛") :
            Pages[2].GoalText.text.Contains(location) && Screen.TodoText.text.Contains(brief) &&
            Screen.TodoText.text.Contains(location)), 8);
        var nearest = (Component)AccessTools.Method(_task, "FindNearest").Invoke(null, new object[] { Relight, Vector3.zero });
        Require(hidden ? !nearest : nearest is CandleInteractable target && target.IsSpawned &&
            target.IsOnVar.Value == (step < 3) && (step < 3 || _long.Contains(target) || target == _third),
            "only a pending table flame is marked " + name);
        string row = $"RELIGHT-PAGE step={name} packed={Progress} points={Points()} stars={Game.RestaurantRatingVar.Value} " +
            $"card={DumpText(Pages[2].GoalText.text)} short={DumpText(Screen.TodoText.text)}";
        Log(row);
        yield return Gate("relight-page-" + name, row);
        Require(PeerData("relight-page-" + name) == row, "matching relight text " + name);
    }

    // Accepted transitions always start through the native interaction. Direct RPCs only replay rejected requests.
    private static IEnumerable<Func<bool>> ChangeFlame(int n, string action, CandleInteractable candle, int step, bool use)
    {
        if (use)
        {
            foreach (var wait in ApproachCandle(candle).Concat(Aim(candle)))
                yield return wait;
            if (!IsChef)
            {
                bool light = step > 3;
                Require((light ? HoldsLighter : !Rat.HeldObject) && candle.InteractionKey == InteractionKey.Use &&
                    candle.GetText(Rat) == (light ? "interact_light" : "interact_extinguish").Translate(),
                    "real candle prompt and held item " + action);
            }
            yield return Gate("relight-aim-" + n);
        }
        if (!IsChef)
        {
            if (use)
                Use(candle, Rat);
            else
                candle.ExtinguishServerRpc(new NetworkBehaviourReference(Rat));
        }
        yield return Until("relight receipt " + action, () => (!Host || CandleReceipts.Count >= n) && CurrentFrame() &&
            RelightFlames(step) && CandleAlerts.Count == (IsChef && step >= 3 ? 1 : 0), 5);
        if (Host)
        {
            var entry = CandleReceipts[n - 1];
            Require(CandleReceipts.Count == n && !entry.Original && entry.Id == candle.NetworkObjectId &&
                entry.Sender == Rat.OwnerClientId && entry.On == candle.IsOnVar.Value, "relight receiver " + action);
        }
        if (IsChef && step >= 3)
            Require(CandleAlerts[0] == ("ratlab.candle.relight", _third.transform.position), "third candle alert " + action);
        string row = $"RELIGHT-RX n={n} kind={action} id={candle.NetworkObjectId} owner={Rat.OwnerClientId} " +
            $"lit={(candle.IsOnVar.Value ? 1 : 0)} packed={Progress} held={(HoldsLighter ? 1 : 0)} original=0 altar=5";
        Log(row + $" alerts={CandleAlerts.Count}");
        yield return Gate("relight-rx-" + n, row);
        Require(PeerData("relight-rx-" + n) == row && RelightFlames(step), "same relight outcome " + action);
    }

    private static IEnumerable<Func<bool>> TakeLighter()
    {
        if (!IsChef)
        {
            // Use the real pickup at its current location, never assign owner, held item or flame state.
            Vector3 p = _lighter.transform.position;
            bool clear = false;
            foreach (var side in CandleSides)
            {
                if (!Physics.Raycast(p + side + Vector3.up * .15f, Vector3.down, out var floor, .36f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) || floor.normal.y < .85f ||
                    floor.collider.GetComponentInParent<PickUpInteractable>() ||
                    Physics.CheckSphere(floor.point + Vector3.up * .125f, .098f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                    continue;
                foreach (var wait in Stand(floor.point, -side.normalized).Concat(Aim(_lighter)))
                    yield return wait;
                clear = true;
                break;
            }
            Require(clear && Rat.PossibleInteractables.Contains(_lighter), "physical lighter selection");
            Use(_lighter, Rat);
        }
        yield return Until("held original lighter", () => HoldsLighter && _lighter.LastHeldBy == Rat &&
            RelightFlames(3) && Score(1), 6);
        string row = $"LIGHTER id={_lighter.NetworkObjectId} rat={Rat.NetworkObjectId} owner={_lighter.OwnerClientId} packed=48";
        Log(row);
        yield return Gate("lighter", row);
        Require(PeerData("lighter") == row, "same lighter and owner");
    }

    private static IEnumerable<Func<bool>> RelightLock(int done)
    {
        int step = done == 1 ? 0 : 6;
        yield return WaitForLock(done, () => RelightFlames(step));
        double deadline = LockUntil;
        if (done == 1)
        {
            _watch = _first;
            _lockHint = null;
            foreach (var wait in ApproachCandle(_first))
                yield return wait;
            if (!IsChef)
            {
                // Match GoalLockRules.DisplaySeconds at whole-second boundaries.
                yield return Until("locked candle hint", () =>
                    _lockHint == $"任务暂停 {Math.Ceiling(deadline - Server - 1e-7)} 秒", 1.1f);
                Require(Rat.PossibleInteractables.Contains(_first) && Server < deadline, "locked candle available");
                Log($"RELIGHT-HINT id={_first.NetworkObjectId} text={_lockHint}");
                Use(_first, Rat);
            }
            _watch = null;
            foreach (var wait in ChangeFlame(2, "locked", _first, 0, false))
                yield return wait;
        }
        else
        {
            Require(HoldsLighter && !_long.Any(c => c.CanBeInteractedBy(Rat)) && !_third.CanBeInteractedBy(Rat) &&
                (!Host || (RatController)Read(RelightState, "Last") == Rat), "last light belongs to the lighter holder");
            if (!IsChef)
                _lighter.Drop(Rat);
            yield return Until("lighter released", () => !_lighter.HeldBy && !Rat.HeldObject, 3);
            if (!IsChef)
                Use(_bell, Rat);
            yield return Delay(.25f);
        }
        bool Unchanged() => RelightFlames(step) && _bell.RingTimesVar.Value == 0;
        Require(Server < deadline && LockUntil == deadline && Score(done) && Unchanged(),
            "locked relight and score unchanged " + done);
        yield return WaitForUnlock(done, deadline, Unchanged);
        string row = $"RELIGHT-LOCK n={done} until={Stamp(deadline)} packed={Progress} points={Points()} stars={3 - done}";
        Log(row);
        yield return Gate("relight-lock-" + done, row);
        Require(PeerData("relight-lock-" + done) == row, "matching relight lock " + done);
    }

    private static IEnumerable<Func<bool>> ExerciseRelight()
    {
        foreach (var wait in RelightPage("hidden", 0, 0).Concat(ApproachCandle(_first)))
            yield return wait;
        Require(!_first.CanBeInteractedBy(Rat), "hidden long table is not usable");
        foreach (var wait in ChangeFlame(1, "hidden", _first, 0, false))
            yield return wait;
        foreach (var wait in Stand(new Vector3(2.45f, 2.2125f, -7.952f), Vector3.right).Concat(Aim(_bottle)))
            yield return wait;
        yield return Gate("relight-bottle");
        if (!IsChef)
            Use(_bottle, Rat);
        yield return Until("reveal long table", () => _bottle.WasPushedVar.Value && Score(1), _bottle.InteractionTime + 6);
        foreach (var wait in RelightLock(1).Concat(RelightPage("open", 0, 1)))
            yield return wait;
        foreach (var wait in ChangeFlame(3, "out1", _first, 1, true).Concat(RelightPage("oneOut", 1, 1))
            .Concat(ChangeFlame(4, "repeatOut", _first, 1, false)))
            yield return wait;
        foreach (var wait in ChangeFlame(5, "out2", _second, 2, true).Concat(RelightPage("twoOut", 2, 1))
            .Concat(ChangeFlame(6, "out3", _third, 3, true)).Concat(RelightPage("allOut", 3, 1)))
            yield return wait;
        Require(!Rat.HeldObject && !_long.Any(c => c.CanBeInteractedBy(Rat)) && !_third.CanBeInteractedBy(Rat),
            "empty hands cannot relight");
        foreach (var wait in ChangeFlame(7, "empty", _third, 3, false).Concat(TakeLighter()))
            yield return wait;
        foreach (var wait in ChangeFlame(8, "on1", _third, 4, true).Concat(RelightPage("oneLit", 4, 1))
            .Concat(ChangeFlame(9, "repeatOn", _third, 4, false)))
            yield return wait;
        foreach (var wait in ChangeFlame(10, "on2", _second, 5, true).Concat(RelightPage("twoLit", 5, 1))
            .Concat(ChangeFlame(11, "on3", _first, 6, true)).Concat(RelightLock(2)))
            yield return wait;
        yield return Until("completed relight page", () => Pages[2].GoalText.text == "<s>• 吹灭的蜡烛都点回来了 3/3</s>" &&
            !Screen.TodoText.text.Contains("蜡烛") && Score(2) && RelightFlames(6), 6);
        Log($"RELIGHT-END card={Pages[2].GoalText.text} received={CandleReceipts.Count} alerts={CandleAlerts.Count}");
        yield return Gate("relight-done");
        foreach (var wait in Ring(2))
            yield return wait;
        Require(LockUntil == 0 && !Game.GoalCompleted(GameGoal.HackComputer) && CandleReceipts.Count == (Host ? 11 : 0) &&
            CandleAlerts.Count == (IsChef ? 1 : 0) && _ordinary.CandlesExtinguishedVar.Value == 0 &&
            Flame(_first, true) && Flame(_second, true) && Flame(_third, true) && _altar.Select(c => c.IsOnVar.Value).SequenceEqual(_altarBefore),
            "no extra credit or ritual changes");
        yield return Until("native relight score screen", () => Game.CurrentGameState.Value == GameState.ScoreScreen &&
            !Busy && Canvas.CurrentScreen is ScoreScreen, 35);
        yield return Delay(.25f);
        var board = Canvas.GetScreen<ScoreScreen>();
        var cells = board.RatsScoreBoard.RowsParent.GetComponentsInChildren<ScoreRow>().Single()
            .GetComponentsInChildren<TextMeshProUGUI>().Select(c => c.text).ToArray();
        Require(Game.CurrentGameResult.Value == GameResult.RatsCompletedGoals && Score(3) && cells[0] == RatName && cells[1] == "3" &&
            _interactions == (IsChef ? 0 : GameDifficultySettings.Current.BellRingAmount + 10),
            "one relight award on the native scoreboard");
        Log($"END result={Game.CurrentGameResult.Value} rat={cells[0]} goals={cells[1]} stars=0 awards={Awards.Count} inputs={_interactions}");
    }

    private static void VerifyRelightWire()
    {
        Require(_wireBad == 0 && _latestLock == 0 && (Host ? _wireFrames == 0 :
            _wireFrames > 8 && WireLocks.Count == 2 && _latestPacked == 96 && RelightFrames.SequenceEqual(Enumerable.Range(0, 7))),
            "ordered relight progress in task frames");
        Log($"RELIGHT-WIRE frames={_wireFrames} locks={WireLocks.Count} codes={string.Join(",", RelightFrames)} packed={_latestPacked} invalid={_wireBad}");
    }

    private static void VerifyRelightReset()
    {
        Require((int)Read(RelightState, "Status") == 0 && Read(RelightState, "_targets") == null &&
            Read(RelightState, "Last") == null, "released relight targets and actor");
    }
}
