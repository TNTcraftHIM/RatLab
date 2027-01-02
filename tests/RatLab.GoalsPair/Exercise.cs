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
    private static readonly Vector3[] Hinges = { new(2, 1.45f, -4.6f), new(-2.4f, 1.45f, 3), new(-5.983f, 1.45f, -4.6f) };
    private static BigRotatingDoorInteractable[] _doors;
    private static MicrowaveTimerInteractable[] _ovens;
    private static ClogToiletInteractable[] _bowls;
    private static BellInteractable _bell;
    private static readonly List<(GameGoal Goal, int Left, string Actor, bool Correct, double At)> Awards = new();
    private static int _interactions;
    private static string RatName => _round % 2 == 1 ? "one" : "host";
    private static GameScreen Screen => Canvas.GetScreen<GameScreen>();
    private static PlanElement[] Pages => Screen.PlanParent.GetComponentsInChildren<PlanElement>(true);
    private static Dictionary<GameGoal, IGameGoalObject> Targets =>
        AccessTools.FieldRefAccess<GameManager, Dictionary<GameGoal, IGameGoalObject>>(Game, "goalToObject");
    private static bool Gap(BigRotatingDoorInteractable door) =>
        door.IsOpenVar.Value && Mathf.Abs(door.OpenAmountVar.Value) == door.SmallOpenAmount;
    private static bool Running(MicrowaveTimerInteractable oven) => oven.IsOnVar.Value && !oven.MicrowaveDoor.IsOpenVar.Value;
    private static int OvenCode => Progress & 15;
    private static int ToiletCode => (Progress >> 8) & 255;
    private static int DoorCode => (Progress >> 16) & 255;
    private static bool PaperRound => _round == 2;

    private static void ResetRound()
    {
        ResetWire();
        _drawing = _book = false;
        _stockDraws = _draws = _interactions = 0;
        Awards.Clear();
        Array.Clear(Papers, 0, Papers.Length);
    }

    private static string DumpText(string value) => value.Replace("\r", "").Replace("\n", "~");
    private static void Dump()
    {
        if (!Game || !Canvas || !Screen)
            return;
        Log($"diagnostic progress={Progress} state={Game.CurrentGameState.Value} epoch={Epoch} stars={Game.RestaurantRatingVar.Value} " +
            $"chosen={string.Join(",", Deck())} notices={Awards.Count} " +
            $"pages={string.Join("|", Pages.Select(p => DumpText(p.GoalText.text)))} todo={DumpText(Screen.TodoText.text)}");
        if (SinkScenario)
            DumpSinks();
    }

    private static int Points()
    {
        if (Game.ScoreDatas.Count != 2)
            return -1;
        for (int i = 0; i < Game.ScoreDatas.Count; i++)
        {
            var row = Game.ScoreDatas[i];
            if (!row.IsChefData && row.ClientId == Rat.OwnerClientId)
                return row.GetValue(ScoreDataField_Rat.GoalsCompleted);
        }
        return -1;
    }

    // Observe the receiver-side native notification, including the final star before host teardown.
    // No active-goal queries here. CheckWinConditions can still be walking its shared list.
    [HarmonyPostfix, HarmonyPatch(typeof(GameScreen), nameof(GameScreen.ShowGoalCompletedMessage))]
    private static void SawGoal(GameScreen __instance, GameGoal goal, int goalsLeft, string userName)
    {
        if (_round is not (1 or 2))
            return;
        var suffix = goal switch
        {
            Ovens => " 让两台微波炉同时运转了！",
            Toilets => " 把男女厕的马桶都堵住了！",
            Doors => "让两扇厨房门连续留缝满了 8 秒！",
            Candles => "吹灭了两桌的蜡烛！",
            Relight => " 重新点燃了蜡烛！",
            Pour => "接好了这杯酒！",
            Sinks => "让厨房和洗手间同时放够了水！",
            Flour => " 割开了面粉袋！",
            Napkins => " 烧掉了厕纸团！",
            _ => null
        };
        bool title = suffix == null || __instance.GameMessageParent.GetComponentsInChildren<GameMessageElement>(true)
            .Count(row => row.MessageText.text == userName + suffix) == 1;
        bool correct = title && userName == RatName && (!Host ||
            (Targets.TryGetValue(goal, out var target) && target.CompletedBy == Rat));
        Awards.Add((goal, goalsLeft, userName, correct, Net.ServerTime.Time));
        Log($"AWARD id={(int)goal} left={goalsLeft} actor={userName} titleAndCredit={correct}");
    }

    // Relight is revealed third but completed second so the last flame must replicate before the match ends.
    private static GameGoal[] ScoreOrder => RelightScenario ? RelightOrder : Expected;
    private static bool Score(int done) => Points() == done && Game.RestaurantRatingVar.Value == 3 - done &&
        Awards.Count == done && ScoreOrder.Take(done).All(Game.GoalCompleted) &&
        !ScoreOrder.Skip(done).Any(Game.GoalCompleted) && Awards.Select(a => a.Goal).SequenceEqual(ScoreOrder.Take(done)) &&
        Awards.Select((a, i) => a.Correct && a.Actor == RatName && a.Left == 2 - i).All(ok => ok);

    private static string VerifyWorld()
    {
        var all = Object.FindObjectsByType<BigRotatingDoorInteractable>(FindObjectsSortMode.None);
        _doors = Hinges.Select(p => all.Single(d => Vector3.Distance(d.transform.position, p) < .12f)).ToArray();
        _ovens = Object.FindObjectsByType<MicrowaveTimerInteractable>(FindObjectsSortMode.None)
            .OrderByDescending(o => o.transform.position.z).ToArray();
        _bowls = Object.FindObjectsByType<ClogToiletInteractable>(FindObjectsSortMode.None)
            .OrderByDescending(b => b.IsMaleToilet).ToArray();
        _bell = Object.FindObjectsByType<BellInteractable>(FindObjectsSortMode.None).Single();
        _bottle = Object.FindObjectsByType<PushableBottle>(FindObjectsSortMode.None).Single();
        Require(_doors.All(d => d.IsSpawned && !d.IsOpenVar.Value && d.SmallOpenAmount > 0 && d.NormalOpenAmount > d.SmallOpenAmount) &&
            _ovens.Length == 2 && _ovens.All(o => o.IsSpawned && o.MicrowaveDoor.IsSpawned && !o.IsOnVar.Value && !o.MicrowaveDoor.IsOpenVar.Value) &&
            _bowls.Length == 2 && _bowls[0].IsMaleToilet && !_bowls[1].IsMaleToilet &&
            _bowls.All(b => b.IsSpawned && b.ClogAmountVar.Value == 0) && _bell.IsSpawned && _bell.RingTimesVar.Value == 0 &&
            _bottle.IsSpawned && !_bottle.WasPushedVar.Value && !_bottle.IsTimingVar.Value,
            "stock devices, all idle");
        // The registry includes every supported card even when it is excluded from this draw.
        const GameGoal heist = (GameGoal)1007, paper = (GameGoal)1009;
        var registered = Targets.Where(pair => pair.Value?.GetType() == _task).ToArray();
        var ids = registered.Select(pair => pair.Key).OrderBy(id => id).ToArray();
        Log($"REGISTRY service={string.Join(",", ids)} draws={_draws} stock={_stockDraws} points={Points()}");
        Require(_draws == (Host ? 1 : 0) && _stockDraws == _draws && Deck().SequenceEqual(Expected) &&
            ids.SequenceEqual(new[] { Ovens, Toilets, heist, Relight, paper, Flour, Napkins }) && registered.All(pair => pair.Value.GameGoal == pair.Key) &&
            !new[] { Doors, Candles, Pour, Sinks }.Any(Targets.ContainsKey) &&
            Convert.ToInt32(Read(_session, "Features")) == 0 &&
            Convert.ToInt32(Read(Frame, "Phase")) == 2 && !(bool)Read(_session, "Roles") &&
            Rat.UserNameVar.Value.ToString() == RatName && Score(0), "production draw and native goal registry");
        var devices = _doors.Cast<NetworkBehaviour>().Concat(_ovens).Concat(_bowls).Append(_bell).Append(_bottle);
        return $"{Epoch}|{Chef.NetworkObjectId}|{Rat.NetworkObjectId}|{Chef.OwnerClientId}|{Rat.OwnerClientId}|" +
            $"{string.Join(",", Deck().Select(g => (int)g))}|{string.Join(",", devices.Select(d => d.NetworkObjectId))}";
    }

    private static bool StableBook(int done, int oven, int toilet, int door)
    {
        if (!CurrentFrame() || LockUntil != 0 || Game.CurrentGameState.Value != GameState.InGame || Game.CurrentGameResult.Value != GameResult.None ||
            !Score(done) || OvenCode != oven || ToiletCode != toilet || DoorCode != door ||
            Progress != (int)Read(Frame, "TaskProgress") || !Game.GetCurrentGoals().SequenceEqual(Expected.Skip(done).Take(2)))
            return false;
        var pages = Pages;
        if (!pages.Select(p => p.MyGoal).SequenceEqual(Expected) || !Deck().SequenceEqual(Expected) ||
            Screen.TodoText.text != Screen.GetGoalsText() || Screen.TodoText.text.Contains("---MISSING---") ||
            Screen.TodoText.text.Contains("???") || Screen.TodoText.isActiveAndEnabled != (!IsChef && !_book))
            return false;
        for (int i = 0; i < pages.Length; i++)
        {
            string text = pages[i].GoalText.text;
            var goal = pages[i].MyGoal;
            if (i < done)
            {
                if (text != "<s>" + PlanElement.GetGoalText(goal) + "</s>")
                    return false;
            }
            else if (i < done + 2)
            {
                if (!text.Contains(PlanElement.GetGoalText(goal)) || !text.Contains("\n<i>") || text.Contains("???") ||
                    text.Contains("---MISSING---") || text.Contains("<s>") ||
                    !Screen.TodoText.text.Contains(PlanElement.GetGoalText(goal, true, true)))
                    return false;
            }
            else if (!text.Contains("???") || Screen.TodoText.text.Contains(PlanElement.GetGoalText(goal, true, true)))
                return false;
        }
        return true;
    }

    // PlanElement appends the destination after any clue. The short list has one line per task.
    private static bool TaskLine(int index, string caption, Location room, string clue = null)
    {
        string location = room.TranslateEnum();
        string extra = clue == null ? "" : $"\n<i>{clue}</i>";
        return Pages[index].GoalText.text == $"• {caption}{extra}\n<i>位置：{location}" &&
            Screen.TodoText.text.Contains($"\n• {caption} <size=70%>({location})</size>\n") &&
            !Screen.TodoText.text.Contains("位置：");
    }

    private static IEnumerable<Func<bool>> Book(string step, int done, int oven, int toilet, int door,
        string caption, string todo)
    {
        yield return Until("book " + step, () => StableBook(done, oven, toilet, door), 9);
        var pages = Pages;
        string full = string.Join("|", pages.Select(p => DumpText(p.GoalText.text)));
        string compact = DumpText(Screen.TodoText.text);
        Require(full.Contains(caption) && compact.Contains(todo) && (door != 0 || !full.Contains("厨房门")) &&
            (toilet == 0 || TaskLine(1, toilet == 1 ? "用厕纸团堵住男女厕马桶 男 0/4 女 0/4" : caption, Location.RestRoom)),
            "long and short captions " + step);
        string snapshot = $"BOOK step={step} progress={Progress} points={Points()} stars={Game.RestaurantRatingVar.Value} cards={full} short={compact}";
        Log(snapshot);
        yield return Gate("book-" + step, snapshot);
        Require(PeerData("book-" + step) == snapshot, "matching task text " + step);
    }

    private static void Use(Interactable station, PlayerController actor)
    {
        if (!actor.IsOwner || actor != Game.GetControlledPlayerController() || !station.IsSpawned ||
            !station.isActiveAndEnabled || !station.CanBeInteractedBy(actor))
            throw new InvalidOperationException("Cannot interact with " + station.name);
        _interactions++;
        Log($"INPUT station={station.GetType().Name} id={station.NetworkObjectId} owner={actor.OwnerClientId}");
        station.StartInteract(actor);
    }

    private static IEnumerable<Func<bool>> Ring(int prior = 1)
    {
        int count = GameDifficultySettings.Current.BellRingAmount;
        Require(count > 1 && _bell.RingTimesVar.Value == 0, "fresh stock bell after blocked attempt");
        if (!IsChef)
        {
            Rat.TeleportTo(_bell.transform.position + new Vector3(0, .07f, -.23f), Quaternion.identity);
            yield return Delay(.35f);
            for (int i = 0; i < count - 1; i++)
            {
                yield return Until("bell cooldown", () => _bell.CanBeInteractedBy(Rat), 6);
                Use(_bell, Rat);
                yield return Until("native bell RPC", () => _bell.RingTimesVar.Value == i + 1, 6);
            }
        }
        yield return Until("one bell left", () => Score(prior) && _bell.RingTimesVar.Value == count - 1, 25);
        yield return Gate("last-ring");
        if (!IsChef)
        {
            yield return Until("last bell available", () => _bell.CanBeInteractedBy(Rat), 3);
            Use(_bell, Rat);
        }
        yield return Until("stock bell credit", () => Score(prior + 1) && _bell.RingTimesVar.Value == count, 6);
        Log($"BELL rings={count} points={prior + 1} stars={2 - prior}");
    }

    private static int ToiletStatus(int delivered) => 1 + Math.Min(4, delivered) + 5 * Math.Max(0, delivered - 4);

    private static IEnumerable<Func<bool>> DropPapers()
    {
        if (_gallery != null)
        {
            // Leave the original oven pins alone. Give them time to expire before the next pair.
            if (IsChef)
                yield return Until("oven alerts gone", () => !Screen.GetAlertWithId(KitchenPin) &&
                    !Screen.GetAlertWithId(StoragePin), 15);
            yield return Gate("paper-view");
        }
        var spawned = Net.SpawnManager.SpawnedObjects;
        for (int i = 0; i < 8; i++)
        {
            ulong id = Papers[i];
            int side = i < 4 ? 0 : 1;
            var paper = spawned[id].GetComponent<PickUpInteractable>();
            var facing = Quaternion.LookRotation(new Vector3(0, -.75f, -1));
            if (!IsChef)
            {
                Rat.TeleportTo(paper.transform.position + new Vector3(0, .04f, .19f), facing);
                Use(paper, Rat);
            }
            yield return Until("paper held " + i, () => paper && paper.IsSpawned && paper.HeldBy == Rat &&
                Rat.HeldObject == paper && paper.LastHeldBy == Rat, 6);
            Require(Score(1) && ToiletCode == ToiletStatus(i), "holding paper awards nothing " + i);
            yield return Gate("held-" + i);
            if (!IsChef)
            {
                yield return Delay(.22f);
                var area = _bowls[side].ClogCheckCollider.bounds;
                var target = new Vector3(area.center.x, area.max.y + .32f, area.center.z);
                var pos = target + new Vector3(0, .04f, .18f);
                Rat.TeleportTo(pos, facing);
                Physics.SyncTransforms();
                Rat.TeleportTo(pos + target - paper.transform.position, facing);
                Physics.SyncTransforms();
                paper.Drop(Rat);
                Require(paper && paper.IsSpawned && !paper.HeldBy && paper.LastHeldBy == Rat &&
                    paper.GetComponent<Collider>().bounds.min.y > area.max.y, "released above stock trigger " + i);
            }
            int n = i + 1, code = ToiletStatus(n);
            yield return Until("paper consumed " + n, () => !spawned.ContainsKey(id) && !Rat.HeldObject &&
                CurrentFrame() && ToiletCode == code && Score(n == 8 ? 2 : 1), 6);
            Require(_bowls.All(b => b.ClogAmountVar.Value == 0) && Papers.Take(n).All(p => !spawned.ContainsKey(p)) &&
                Papers.Skip(n).All(p => spawned.ContainsKey(p)), "one paper consumed and stock bowls unchanged " + n);
            Log($"DROP n={n} side={(side == 0 ? "M" : "F")} paper={id} points={Points()} stars={Game.RestaurantRatingVar.Value} code={code} stock=0,0");
            if (n < 8)
            {
                string caption = n >= 4 ? $"用厕纸团堵住女厕马桶 {n - 4}/4" : $"用厕纸团堵住男女厕马桶 男 {n}/4 女 0/4";
                foreach (var wait in Book("paper-" + n, 1, 4, code, 0, caption, caption))
                    yield return wait;
                if (n == 6 && _gallery != null && IsChef)
                    AlertPicture("toilets", "ratlab.toilet.male", _bowls[0].ClogCheckCollider.bounds.center,
                        "ratlab.toilet.female", _bowls[1].ClogCheckCollider.bounds.center);
            }
        }
    }

    private static Func<bool> WaitForLock(int done, Func<bool> expected) =>
        Until("receive task lock " + done, () =>
        {
            double until = LockUntil;
            if (until <= Server || !CurrentFrame() || !Score(done) || !expected())
                return false;
            // Relight also waits for the last candle receipt. Only the host sees the actual scoring tick.
            double remaining = until - Server;
            Require(remaining > OneRatLockSeconds - (RelightScenario ? 1.6 : 1.2) && remaining <= OneRatLockSeconds + .2 &&
                (!Host || Math.Abs(until - Awards[done - 1].At - OneRatLockSeconds) < .001),
                (RelightScenario ? "relight lock follows native credit " : "lock tied to native star ") + done);
            return true;
        }, RelightScenario ? 4 : 3);

    private static Func<bool> WaitForUnlock(int done, double deadline, Func<bool> unchanged) =>
        Until("unlock " + done, () =>
        {
            double until = LockUntil;
            if ((until != 0 && until != deadline) || (Host && until == 0 && Server < deadline) ||
                !Score(done) || !unchanged())
                throw new InvalidOperationException("task lock, progress or score changed before expiry " + done);
            return until == 0 && Server >= deadline && CurrentFrame();
        }, (float)(deadline - Server) + 3);

    private static IEnumerable<Func<bool>> StockLock(int done)
    {
        int toilet = !PaperRound ? 0 : done == 1 ? 1 : 25;
        int packed = 4 + (toilet << 8);
        yield return WaitForLock(done, () => Progress == packed && Game.GoalIsActive(GameGoal.PushBottle));
        double until = LockUntil;
        string state = $"{Stamp(until)}|{packed}";
        yield return Gate("locked-" + done, state, 4);
        Require(PeerData("locked-" + done) == state, "same lock deadline and progress " + done);
        if (!IsChef)
        {
            if (done == 1 && !PaperRound)
                Use(_bell, Rat);
            else
                Use(_bottle, Rat);
        }
        bool Unchanged() => Progress == packed && !_bottle.IsTimingVar.Value && _bottle.FillAmountVar.Value == 0 &&
            (done == 2 && !PaperRound || _bell.RingTimesVar.Value == 0);
        double began = Server;
        yield return Until("stock interaction blocked " + done, () =>
        {
            if (LockUntil != until || Server >= until || !Score(done) || !Unchanged())
                throw new InvalidOperationException("stock interaction or score changed inside lock " + done);
            return Server - began >= 1.05;
        }, 3);
        Log($"LOCK n={done} until={Stamp(until)} packed={Progress} frozenMs={Ms(Server - began)} points={Points()} stars={Game.RestaurantRatingVar.Value}");
        if (done == 1 && _gallery != null && IsChef)
            AlertPicture("ovens", KitchenPin, _ovens[0].transform.position, StoragePin, _ovens[1].transform.position);
        yield return WaitForUnlock(done, until, Unchanged);
        Require(Server >= until, "lock ends on server clock " + done);
        yield return Until("local lock expiry", () => Server >= until && StableBook(done, 4, toilet, 0), 4);
        yield return Gate("unlocked-" + done, seconds: 4);
    }

    private static IEnumerable<Func<bool>> Exercise()
    {
        int initial = PaperRound ? 1 : 0;
        foreach (var wait in Book("initial", 0, 1, initial, 0, "让两台微波炉同时运转 0/2~<i>微波炉位置：厨房、储藏室</i>",
            "让两台微波炉同时运转 0/2 <size=70%>(厨房、储藏室)</size>"))
            yield return wait;
        _book = true;
        yield return Until("native todo key", () => IsChef ? Screen.TodoList.localScale.x < .1f :
            Screen.TodoList.localScale.x > .5f && Pages.All(page => page.GoalText.isActiveAndEnabled), 6);
        Require(!Screen.TodoText.isActiveAndEnabled, "native book visible only to mouse");
        _book = false;
        yield return Gate("view");
        if (!IsChef)
        {
            Use(_doors[0], Rat);
            Use(_doors[1], Rat);
        }
        yield return Until("stock east and north door RPCs", () => GapMask() == 3, 8);
        double hidden = Server;
        yield return Until("hidden hold", () => Server - hidden >= 8.15, 12);
        Require(Score(0) && DoorCode == 0 && GapMask() == 3 &&
            Pages[2].GoalText.text.Contains("???") && !Screen.TodoText.text.Contains("厨房门"), "stock doors earn no credit");
        yield return Gate("hidden");
        int first = _round - 1;
        if (!IsChef)
            Use(_ovens[first], Rat);
        yield return Until("one running", () => Running(_ovens[first]) && !Running(_ovens[1 - first]), 8);
        string other = first == 0 ? "打开储藏室的微波炉 1/2" : "打开厨房的微波炉 1/2";
        foreach (var wait in Book("oven", 0, 2 + first, initial, 0, other, other))
            yield return wait;
        if (!IsChef)
            Use(_ovens[1 - first], Rat);
        yield return Until("two running, first credit", () => _ovens.All(Running) && Score(1), 8);
        foreach (var wait in StockLock(1))
            yield return wait;
        foreach (var wait in Book("bottle", 1, 4, initial, 0, "瓶", "瓶"))
            yield return wait;
        foreach (var wait in PaperRound ? DropPapers() : Ring())
            yield return wait;
        foreach (var wait in StockLock(2))
            yield return wait;
        if (PaperRound)
            Require(Pages[1].GoalText.text == "<s>• 用厕纸团堵住男女厕马桶 男 4/4 女 4/4</s>" &&
                !Screen.TodoText.text.Contains("厕纸团"),
                "all eight papers credited on the book");
        foreach (var wait in PushBottle(false))
            yield return wait;
        foreach (var wait in Stand(new Vector3(2.45f, 2.2125f, -7.952f), Vector3.right).Concat(Aim(_bottle)))
            yield return wait;
        yield return Gate("finish-bottle");
        if (!IsChef)
            Use(_bottle, Rat);
        yield return Until("final stock bottle", () => Score(3) && Game.CurrentGameResult.Value == GameResult.RatsCompletedGoals,
            _bottle.InteractionTime + 7);
        Require(_bottle.WasPushedVar.Value && !Game.GoalCompleted(Reserve) && LockUntil == 0,
            "final stock bottle credit, reserve unused and no final lock");
        yield return Until("native score screen", () => Game.CurrentGameState.Value == GameState.ScoreScreen &&
            !Busy && Canvas.CurrentScreen is ScoreScreen, 35);
        yield return Delay(.25f);
        var board = Canvas.GetScreen<ScoreScreen>();
        var rows = board.RatsScoreBoard.RowsParent.GetComponentsInChildren<ScoreRow>();
        var cells = rows.Single().GetComponentsInChildren<TextMeshProUGUI>().Select(cell => cell.text).ToArray();
        int expected = IsChef ? 0 : 7 + (PaperRound ? 8 : GameDifficultySettings.Current.BellRingAmount);
        Require(Game.CurrentGameResult.Value == GameResult.RatsCompletedGoals && Score(3) && cells[0] == RatName && cells[1] == "3" &&
            board.ChefScoreBoard.RowsParent.GetComponentsInChildren<ScoreRow>().Length == 1 &&
            SharedGameSettings.Current.UnlockedHats.Count == 0 && _interactions == expected,
            "real native score rows and exact input count");
        Log($"END result={Game.CurrentGameResult.Value} rat={cells[0]} goals={cells[1]} stars={Game.RestaurantRatingVar.Value} awards={Awards.Count} inputs={_interactions}");
    }
}
