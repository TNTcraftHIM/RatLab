using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using TMPro;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    private static BeerTapGoal _bar;
    private static BeerTapInteractable[] _handles;
    private static BeerTapInteractable Tap => _handles[1];
    private static AlcoholInteractable _stream;
    private static int Marks => Progress >> 24;
    private static bool Rescue => _round == 2;
    private static Component PourTarget() => (Component)AccessTools.Method(_task, "FindNearest")
        .Invoke(null, new object[] { Pour, Tap.transform.position });

    private static bool BarState(bool running) => _bar.IsSpawned && !_bar.IsCompleted && !_bar.CompletedBy &&
        _bar.TimeOpenAmount == 0 && _handles.All(t => t.IsSpawned && t.IsOpenVar.Value == (running && t == Tap));

    private static string VerifyPour()
    {
        _bar = Object.FindObjectsByType<BeerTapGoal>(FindObjectsSortMode.None).Single();
        _handles = _bar.GetComponentsInChildren<BeerTapInteractable>().OrderBy(t => t.transform.position.z).ToArray();
        _bottle = Object.FindAnyObjectByType<PushableBottle>();
        _bell = Object.FindAnyObjectByType<BellInteractable>();
        Require(_handles.Length == 3 && _handles.Distinct().Count() == 3 && _handles.All(t =>
            t.isActiveAndEnabled && t.GetComponentInChildren<AlcoholInteractable>() is { IsSpawned: true }) &&
            _bottle && _bottle.IsSpawned && !_bottle.WasPushedVar.Value && _bell && _bell.IsSpawned &&
            _bell.RingTimesVar.Value == 0 && BarState(false) && Rat.DrunkAmountVar.Value == 0,
            "three closed stock beer taps with separate streams and a sober rat");
        _stream = Tap.GetComponentInChildren<AlcoholInteractable>();
        Require(_draws == (Host ? 1 : 0) && _stockDraws == _draws && _poolVerified == Host &&
            Deck().SequenceEqual(PourDeck) && Targets[Pour]?.GetType() == _task &&
            ReferenceEquals(Targets[GameGoal.EmptyBeerTaps], _bar) && !Game.ChosenGoalsContains(GameGoal.EmptyBeerTaps) &&
            Rat.UserNameVar.Value.ToString() == RatName && Score(0) && Progress == 0 &&
            Convert.ToInt32(Read(Frame, "Phase")) == 2 && !(bool)Read(_session, "Roles"),
            "one rat, a third main pour card and the original reserve");
        // Several behaviours can share a NetworkObject. Compare the three positions as well as their IDs.
        return $"{Epoch}|{Chef.NetworkObjectId}|{Rat.NetworkObjectId}|{Chef.OwnerClientId}|{Rat.OwnerClientId}|" +
            $"{string.Join(",", Deck().Select(g => (int)g))}|{_bottle.NetworkObjectId},{_bell.NetworkObjectId}," +
            $"{_bar.NetworkObjectId},{Tap.NetworkObjectId},{_stream.NetworkObjectId}|" +
            string.Join(",", _handles.Select(t => Mathf.RoundToInt(t.transform.position.z * 1000)));
    }

    // Use the same measured tray and nozzle as the offline last-call lesson.
    private static IEnumerable<Func<bool>> AtBar(float aside = 0)
    {
        if (IsChef)
            yield break;
        var point = _stream.transform.position + Vector3.left * .19f + Vector3.back * aside;
        var floor = Physics.RaycastAll(point + Vector3.up * .5f, Vector3.down, .85f,
            LayerMask.GetMask("Default", "DontPush"), QueryTriggerInteraction.Ignore)
            .FirstOrDefault(h => h.collider.name == "beer_holes" && h.normal.y > .85f && Mathf.Abs(h.point.y - 1.441f) <= .06f);
        Require(floor.collider, "bar tray under the staged rat");
        foreach (var wait in Stand(floor.point, Vector3.right))
            yield return wait;
    }

    private static IEnumerable<Func<bool>> AimBar(Interactable target)
    {
        if (IsChef)
            yield break;
        var eye = Rat.FirstPersonCameraPosition;
        var point = _stream.transform.position + Vector3.up * (target == Tap ? .184f : 0);
        eye.rotation = Quaternion.LookRotation(point - eye.position);
        yield return Delay(.15f);
        string key = InputController.instance.GetActionDisplayString(target.InteractionKey);
        string label = target.GetText(Rat);
        if (Rat.PossibleInteractables.Contains(target) && target.CanBeInteractedBy(Rat) &&
            !string.IsNullOrEmpty(key) && !string.IsNullOrEmpty(label) && Screen.InteractElements.Any(e =>
                e && e.Enable && e.isActiveAndEnabled && e.ControlText.text == key && e.InteractText.text == label &&
                !e.InteractText.isTextTruncated))
        {
            Log($"AIM station={target.GetType().Name} eye={eye.position:F4} key={key} label={DumpText(label)}");
            yield break;
        }
        foreach (var wait in Aim(target))
            yield return wait;
    }

    private static void PlaceBarChef()
    {
        var point = _stream.transform.position + Vector3.left * 1.05f;
        Require(Physics.Raycast(new Vector3(point.x, 1.85f, point.z), Vector3.down, out var floor, 5f,
            LayerMask.GetMask("Default", "DontPush"), QueryTriggerInteraction.Ignore), "bar floor for the chef");
        var body = Chef.CharacterController;
        var position = floor.point + Vector3.up * (body.height * .5f - body.center.y + .035f);
        var rotation = Quaternion.LookRotation(Vector3.right);
        Chef.TeleportTo(position, rotation);
        Chef.Visuals.SetPositionAndRotation(position, rotation);
    }

    private static IEnumerable<Func<bool>> PourLock(int done)
    {
        bool running = done == 2;
        yield return Until("pour lock " + done, () => CurrentFrame() && LockUntil > Server &&
            Score(done) && BarState(running) && Tap.CanBeInteractedBy(Rat), 4);
        double deadline = LockUntil;
        int frozen = Marks;
        Require(deadline - Server is > 1.8 and <= 3.2 && (!Host || Math.Abs(deadline - Awards[done - 1].At - 3) < .001) &&
            (running ? frozen is > 0 and < 85 : frozen == 0), "pour lock begins on native credit " + done);
        if (running && Rescue && IsChef)
            PlaceBarChef();
        foreach (var wait in AtBar())
            yield return wait;
        yield return Gate("pour-lock-" + done);
        if (!IsChef)
            Use(Tap, Rat);
        yield return Delay(.55f);
        Require(CurrentFrame() && LockUntil == deadline && Server < deadline && Score(done) &&
            BarState(running) && Marks == frozen, "paused tap rejects input and preserves the cup " + done);
        string line = $"POUR-LOCK n={done} until={Stamp(deadline)} marks={frozen} open={(running ? 1 : 0)} points={Points()} stars={Game.RestaurantRatingVar.Value}";
        Log(line);
        yield return Gate("pour-frozen-" + done, line);
        Require(PeerData("pour-frozen-" + done) == line, "matching pour lock " + done);
        yield return Until("pour unlock " + done, () => CurrentFrame() && LockUntil == 0 && Score(done) &&
            BarState(running) && Marks >= frozen, 6);
        Require(Server >= deadline - .1 && Marks <= frozen + 3, "resumes without counting paused time " + done);
    }

    // PlanElement and the short list can update one frame after the amount changes.
    // Poll for both exact texts at the current level. Never mix two successive levels.
    private static bool PourPage(string plan, string brief)
    {
        if (!CurrentFrame() || Pages[2].GoalText.text != "• " + plan + "\n<i>位置：吧台" ||
            !Screen.TodoText.text.Split('\n').Contains("• " + brief) || Screen.TodoText.text.Contains("---MISSING---"))
            return false;
        Log($"POUR-PAGE marks={Marks} plan={DumpText(plan)} short={brief}");
        return true;
    }

    private static IEnumerable<Func<bool>> ExercisePour()
    {
        yield return Until("hidden pour page", () => StableBook(0, 0, 0, 0) && Pages[2].GoalText.text.Contains("???"), 8);
        Require(!Screen.TodoText.text.Contains("酒头") && !Tap.CanBeInteractedBy(Rat) && !PourTarget(),
            "hidden bar has no prompt, short entry or scout point");
        foreach (var wait in Stand(new Vector3(2.45f, 2.2125f, -7.952f), Vector3.right).Concat(Aim(_bottle)))
            yield return wait;
        yield return Gate("pour-bottle");
        if (!IsChef)
            Use(_bottle, Rat);
        yield return Until("bottle reveals bar", () => _bottle.WasPushedVar.Value && Score(1), _bottle.InteractionTime + 6);
        foreach (var wait in PourLock(1))
            yield return wait;
        const string target = "85～100 格全关，厨师关完也算。";
        yield return Until("pour plan", () => StableBook(1, 0, 0, 0) && Progress == 0 &&
            PourPage("去吧台开酒头，每开一个每秒加 5 格。" + target, "去吧台开酒头，85～100 格全关"), 6);
        Require(PourTarget() == Tap && !Tap.CanBeInteractedBy(Chef) && Pour.GetGoalLocation() == Location.Bar,
            "revealed bar points to the tap and only the rat can open it");
        foreach (var wait in AimBar(Tap))
            yield return wait;
        yield return Gate("pour-open");
        if (!IsChef)
            Use(Tap, Rat);
        yield return Until("first live pour", () => BarState(true) && Marks is >= 4 and < 85 && Score(1) &&
            PourPage($"吧台接酒 {Marks} 格 · 开着 1 个酒头\n" + target, $"开着 1 个酒头 · {Marks} 格，85～100 格全关"), 6);
        Require(PourTarget() == Tap && Tap.CanBeInteractedBy(Chef), "one running tap is the active scout point");
        foreach (var wait in Ring().Concat(PourLock(2)))
            yield return wait;
        foreach (var wait in AimBar(Rescue ? (Interactable)_stream : Tap))
            yield return wait;
        if (Rescue)
        {
            yield return Until("overfill without credit", () => Marks is >= 101 and <= 108 && Score(2) &&
                _stream.GetText(Rat).Contains("喝一口") && PourPage($"对准酒流喝一口 · {Marks} 格。每口最多减 15 格，醉满无效。超量时全关会清零。",
                    $"对准酒流喝一口 · {Marks} 格"), 24);
            int before = Marks;
            yield return Gate("pour-sip");
            if (!IsChef)
                Use(_stream, Rat);
            yield return Until("one native sip", () => CurrentFrame() && Rat.DrunkAmountVar.Value == .2f &&
                Marks is >= 85 and <= 100 && Score(2) && BarState(true), 2);
            Log($"POUR-SIP before={before} after={Marks} drunk={Ms(Rat.DrunkAmountVar.Value)} points={Points()}");
            foreach (var wait in AtBar(.43f))
                yield return wait;
        }
        yield return Until("both closing hints", () => Marks is >= 86 and <= 99 && Score(2) && BarState(true) &&
            Tap.GetText(Rat).Contains("全关交杯") && Tap.GetText(Chef).Contains("全关会帮鼠") &&
            PourPage($"快关酒头，还剩 1 个 · {Marks} 格\n" + target, $"快关酒头，还剩 1 个 · {Marks} 格"), 23);
        var closer = Rescue ? (PlayerController)Chef : Rat;
        Require(!Rescue || Vector3.Distance(Chef.CameraPositionTransform.position, Tap.transform.position) <= Chef.MaxGrabDistance + .2f,
            "closing actor in reach");
        Log($"POUR-CLOSE marks={Marks} by={(Rescue ? "chef" : "rat")} points={Points()} stars={Game.RestaurantRatingVar.Value}");
        yield return Gate("pour-close");
        if (closer.IsOwner)
            Use(Tap, closer);
        yield return Until("one final native pour award", () => Score(3) && Game.CurrentGameResult.Value == GameResult.RatsCompletedGoals &&
            Pages[2].GoalText.text == "<s>• 酒头已全关，酒量正好</s>" && BarState(false), 6);
        Require(!Game.GoalCompleted(GameGoal.HackComputer) && LockUntil == 0 && !PourTarget(),
            "no reserve, scout point or extra lock after pouring");
        yield return Until("stock pour score screen", () => Game.CurrentGameState.Value == GameState.ScoreScreen &&
            !Busy && Canvas.CurrentScreen is ScoreScreen, 35);
        yield return Delay(.25f);
        var cells = Canvas.GetScreen<ScoreScreen>().RatsScoreBoard.RowsParent.GetComponentsInChildren<ScoreRow>()
            .Single().GetComponentsInChildren<TextMeshProUGUI>().Select(x => x.text).ToArray();
        Require(Score(3) && cells[0] == RatName && cells[1] == "3" &&
            _interactions == (IsChef ? (Rescue ? 1 : 0) : GameDifficultySettings.Current.BellRingAmount + 5),
            "one pour credit on the native scoreboard and exact input count");
        Log($"END result={Game.CurrentGameResult.Value} rat={cells[0]} goals={cells[1]} stars={Game.RestaurantRatingVar.Value} awards={Awards.Count} inputs={_interactions}");
    }

    private static void VerifyPourWire()
    {
        Require(_wireBad == 0 && _latestLock == 0 && (Host ? _wireFrames == 0 :
            _wireFrames > 20 && WireLocks.Count == 2 && PourFrames.Count > 20 &&
            PourFrames.Any(n => n is >= 85 and <= 100) && PourFrames.Any(n => n is > 100 and <= 115) == Rescue),
            "guest receives both locks and the cup in the fourth progress byte");
        Log($"POUR-WIRE frames={_wireFrames} locks={WireLocks.Count} levels={PourFrames.Count} invalid={_wireBad}");
    }

    private static void VerifyPourReset()
    {
        var type = _task.Assembly.GetType("RatLab.Advanced.ServicePour", true);
        Require(Read(type, "_cup") == null && Read(type, "_last") == null &&
            Read(type, "_bar") == null && Read(type, "_stations") == null, "bar, cup and actor released at lobby");
        _handles = null;
        _bar = null;
        _stream = null;
    }
}
