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
    private const GameGoal Sinks = (GameGoal)1006;
    private static readonly GameGoal[] SinkStock =
        { GameGoal.RingBell, GameGoal.StealRing, GameGoal.PushBottle, GameGoal.HackComputer };
    private static readonly GameGoal[] SinkDeck =
        { GameGoal.RingBell, Sinks, GameGoal.PushBottle, GameGoal.HackComputer };
    private static readonly List<(int Mask, double At)> FaucetEdges = new();
    private static SinkOverflow[] _sinks;
    private static OpenFaucetInteractable[] _faucets;
    private static Type _sinkTask;
    private static int FlowMask => (_sinks[0].IsOpenVar.Value ? 1 : 0) | (_sinks[1].IsOpenVar.Value ? 2 : 0);
    private static int FlowSeconds => (int)(_sinks[0].FillAmountVar.Value * 8);
    private static double BothSeconds => (double)Read(Read(_sinkTask, "_hold"), "Elapsed");
    private static Vector3 Handle(int index) => _faucets[index].GetComponent<Collider>().bounds.center;
    private static Component FaucetTarget(int index) => (Component)AccessTools.Method(_task, "FindNearest")
        .Invoke(null, new object[] { Sinks, Handle(index) });

    // Only timestamp actual changes after the native handler. No task timer is written by this probe.
    private static void ObserveFaucet()
    {
        if (_sinks != null && FlowMask != (FaucetEdges.Count == 0 ? 0 : FaucetEdges.Last().Mask))
        {
            FaucetEdges.Add((FlowMask, Server));
            Log($"SINK-EDGE mask={FlowMask} at={Stamp(Server)}");
        }
    }

    private static void DumpSinks()
    {
        if (_sinks is not { Length: 2 } || !_sinks.All(s => s))
            return;
        Log($"SINK-STATE mask={FlowMask} levels={_sinks[0].FillAmountVar.Value},{_sinks[1].FillAmountVar.Value} " +
            $"kitchen={Handle(0):F4} restroom={Handle(1):F4} rat={Rat.CharacterController.transform.position:F4} " +
            $"chef={Chef.CameraPositionTransform.position:F4} lock={LockUntil} server={Server}");
    }

    private static bool Water(int mask, int seconds) => FlowMask == mask &&
        _sinks.All(s => s && s.IsSpawned && !s.IsOverflownVar.Value && s.FillAmountVar.Value == seconds / 8f);

    private static string VerifySinks()
    {
        FaucetEdges.Clear();
        _sinkTask = _task.Assembly.GetType("RatLab.Advanced.ServiceSinks", true);
        _sinks = Object.FindObjectsByType<SinkOverflow>(FindObjectsSortMode.None)
            .OrderByDescending(s => s.Location == Location.Kitchen).ToArray();
        _faucets = _sinks.Select(s => s.GetComponentsInChildren<OpenFaucetInteractable>().Single()).ToArray();
        _bell = Object.FindAnyObjectByType<BellInteractable>();
        _bottle = Object.FindAnyObjectByType<PushableBottle>();
        Require(_sinks.Length == 2 && _sinks[0].Location == Location.Kitchen && _sinks[1].Location == Location.RestRoom &&
            _sinks.All(s => ReferenceEquals(Targets[s.GameGoal], s) && !Game.ChosenGoalsContains(s.GameGoal)) &&
            _faucets.All(t => t.IsSpawned && t.GetComponent<Collider>().enabled) && Water(0, 0) &&
            _bell && _bell.IsSpawned && _bell.RingTimesVar.Value == 0 && _bottle && _bottle.IsSpawned &&
            !_bottle.WasPushedVar.Value, "both original sinks idle and excluded from the opening deck");
        Require(_draws == (Host ? 1 : 0) && _stockDraws == _draws && _poolVerified == Host &&
            Deck().SequenceEqual(SinkDeck) && Targets[Sinks]?.GetType() == _task && Progress == 0 &&
            Rat.UserNameVar.Value.ToString() == RatName && Score(0) && Convert.ToInt32(Read(Frame, "Phase")) == 2 &&
            !(bool)Read(_session, "Roles"), "priority faucet card visible in a task-only round");
        Log($"SINK-POS kitchen={Handle(0):F4} restroom={Handle(1):F4}");
        return $"{Epoch}|{Chef.NetworkObjectId}|{Rat.NetworkObjectId}|{Chef.OwnerClientId}|{Rat.OwnerClientId}|" +
            $"{string.Join(",", Deck().Select(g => (int)g))}|{_faucets[0].NetworkObjectId},{_faucets[1].NetworkObjectId}," +
            $"{_bell.NetworkObjectId},{_bottle.NetworkObjectId}";
    }

    // Find a real horizontal ledge for the rat or an adjacent floor for the chef.
    // Positioning is staged. The native start, ownership, receiving handler and reach check stay live.
    private static void PlaceAtFaucet(int index)
    {
        var point = Handle(index);
        var body = IsChef ? Chef.CharacterController : Rat.CharacterController;
        int layers = LayerMask.GetMask("Default", "DontPush");
        float[] radii = IsChef ? new[] { 1.15f, 1.4f, 1.65f, 1.9f } : new[] { .24f, .32f, .4f, .48f };
        foreach (float radius in radii)
            for (int i = 0; i < 12; i++)
            {
                var offset = Quaternion.Euler(0, i * 30, 0) * Vector3.forward * radius;
                var hits = Physics.RaycastAll(point + offset + Vector3.up * .35f, Vector3.down, 3f, layers,
                    QueryTriggerInteraction.Ignore);
                foreach (var hit in hits.OrderBy(h => h.distance))
                {
                    float below = point.y - hit.point.y;
                    if (hit.normal.y < .85f || (IsChef ? below < .85f : below < -.1f || below > .55f))
                        continue;
                    var feet = hit.point + Vector3.up * .025f;
                    float r = body.radius * .95f;
                    if (Physics.CheckCapsule(feet + Vector3.up * r, feet + Vector3.up * (body.height - r),
                        r, layers, QueryTriggerInteraction.Ignore))
                        continue;
                    var position = feet + Vector3.up * (body.height * .5f - body.center.y);
                    var rotation = Quaternion.LookRotation(-offset);
                    if (IsChef)
                    {
                        Chef.TeleportTo(position, rotation);
                        Chef.Visuals.SetPositionAndRotation(position, rotation);
                    }
                    else
                        Rat.TeleportTo(position, rotation);
                    Log($"SINK-STAND index={index} chef={IsChef} ground={hit.collider.name} pos={position:F4}");
                    return;
                }
            }
        throw new InvalidOperationException($"No stance next to faucet {index} at {point:F4}");
    }

    private static IEnumerable<Func<bool>> FaucetUse(int index, bool chef, string step)
    {
        if (IsChef == chef)
        {
            PlaceAtFaucet(index);
            yield return Delay(.4f);
        }
        float Distance() => Vector3.Distance(Handle(index), chef ? Chef.CameraPositionTransform.position :
            Rat.CharacterController.transform.position);
        float reach = chef ? Chef.MaxGrabDistance + .2f : .75f;
        yield return Until("faucet in reach " + step, () => Distance() <= reach, 5);
        yield return Gate("reach-" + step);
        if (IsChef == chef)
        {
            Log($"SINK-USE step={step} index={index} mm={Ms(Distance())} reach={Ms(reach)}");
            Use(_faucets[index], chef ? (PlayerController)Chef : Rat);
        }
    }

    private static bool FaucetBook(int mask, int seconds, int done, string step = null)
    {
        if (!Water(mask, seconds) || !StableBook(done, 0, 0, 0))
            return false;
        string line = mask switch
        {
            1 => "去洗手间开水龙头",
            2 => "去厨房开水龙头",
            3 => "两边都在放水",
            _ => "厨房和洗手间同时放水"
        };
        string brief = $"{line} · {seconds}/8 秒";
        string plan = mask == 0 ? "打开厨房和洗手间的水龙头，同时放水累计 0/8 秒。关水暂停，重开继续。" : brief;
        if (Pages[1].GoalText.text.Split('\n')[0] != "• " + plan || !Screen.TodoText.text.Split('\n').Contains("• " + brief))
            return false;
        if (step != null)
            Log($"SINK-PAGE step={step} mask={FlowMask} seconds={FlowSeconds} plan={plan} short={brief}");
        return true;
    }

    private static IEnumerable<Func<bool>> SinkLock(int done, int first)
    {
        yield return Until("faucet lock " + done, () => CurrentFrame() && LockUntil > Server && Score(done) &&
            (done == 1 ? Water(3, FlowSeconds) && FlowSeconds is > 0 and < 8 : Water(0, 8)), 5);
        double deadline = LockUntil;
        int seconds = FlowSeconds;
        double saved = Host ? BothSeconds : 0;
        Require(deadline - Server is > 1.8 and <= 3.2 && (!Host || Math.Abs(deadline - Awards[done - 1].At - 3) < .001),
            "faucet lock starts on stock award " + done);
        yield return Gate("sink-lock-" + done);
        if (done == 1 && IsChef)
            Use(_faucets[first], Chef);
        double at = Server;
        yield return Until("faucet lock holds " + done, () =>
        {
            if (Server >= deadline || LockUntil != deadline || !Score(done) || !Water(done == 1 ? 3 : 0, seconds) ||
                (Host && BothSeconds != saved))
                throw new InvalidOperationException("flow, switch or credit changed inside the lock");
            return Server - at >= 1.05;
        }, 3);
        string report = $"SINK-LOCK n={done} until={Stamp(deadline)} mask={FlowMask} seconds={seconds} points={Points()} stars={Game.RestaurantRatingVar.Value}";
        Log(report);
        yield return Gate("flow-frozen-" + done, report);
        Require(PeerData("flow-frozen-" + done) == report, "same frozen water and deadline " + done);
        // The guest can receive the unlock frame before its buffered estimate of server time catches up.
        // Check the actual release against the host clock, then wait out any remaining guest-side lag.
        yield return Until("faucet unlock " + done, () => CurrentFrame() && LockUntil == 0 && Score(done), 6);
        double receipt = Server;
        Log($"SINK-UNLOCK n={done} observed={Stamp(receipt)} deadline={Stamp(deadline)}");
        Require(!Host || (receipt >= deadline && BothSeconds - saved is >= 0 and < .6),
            "flow excludes the native lock " + done);
        if (!Host)
            yield return Until("guest faucet clock " + done, () => Server >= deadline && CurrentFrame() &&
                LockUntil == 0 && Score(done), 3);
    }

    private static IEnumerable<Func<bool>> ExerciseSinks()
    {
        int first = _round - 1, other = 1 - first;
        yield return Until("opening faucet book", () => FaucetBook(0, 0, 0, "opening"), 8);
        Require(FaucetTarget(first) == _faucets[first] && !_faucets[first].CanBeInteractedBy(Chef) &&
            Sinks.GetGoalLocation() == Location.Multiple, "unopened faucet allows rat and excludes chef");
        int rings = GameDifficultySettings.Current.BellRingAmount;
        Require(rings > 1, "bell supports a partial run");
        if (!IsChef)
        {
            Rat.TeleportTo(_bell.transform.position + new Vector3(0, .07f, -.23f), Quaternion.identity);
            yield return Delay(.35f);
            for (int i = 1; i < rings; i++)
            {
                yield return Until("partial bell ready", () => _bell.CanBeInteractedBy(Rat), 5);
                Use(_bell, Rat);
                yield return Until("partial bell received", () => _bell.RingTimesVar.Value == i, 5);
            }
        }
        yield return Until("final ring pending", () => _bell.RingTimesVar.Value == rings - 1 && Score(0), 25);
        foreach (var wait in FaucetUse(first, false, "first"))
            yield return wait;
        yield return Until("one faucet only", () => FaucetBook(1 << first, 0, 0), 6);
        yield return Delay(1.2f);
        Require(FaucetBook(1 << first, 0, 0, "single") && FaucetTarget(first) == _faucets[other] &&
            _faucets[first].CanBeInteractedBy(Chef), "single faucet stays empty and points to the other station");
        foreach (var wait in FaucetUse(other, false, "both"))
            yield return wait;
        yield return Until("two live seconds on both pages", () => FaucetBook(3, 2, 0, "both"), 6);
        foreach (var wait in FaucetUse(first, true, "interrupt"))
            yield return wait;
        yield return Until("chef closed first faucet", () => FlowSeconds is >= 2 and <= 4 &&
            FaucetBook(1 << other, FlowSeconds, 0), 5);
        int partial = FlowSeconds;
        double saved = Host ? BothSeconds : 0;
        yield return Delay(1.3f);
        Require(FaucetBook(1 << other, partial, 0, "closed") && FaucetTarget(other) == _faucets[first] &&
            !_faucets[first].CanBeInteractedBy(Chef) && (!Host || BothSeconds == saved),
            "chef interruption freezes water and leaves the rat a restart");
        string paused = $"SINK-PAUSE mask={FlowMask} seconds={partial} points={Points()} stars={Game.RestaurantRatingVar.Value}";
        Log(paused);
        yield return Gate("closed", paused);
        Require(PeerData("closed") == paused, "both peers saw the chef close the same faucet");
        foreach (var wait in FaucetUse(first, false, "resume"))
            yield return wait;
        yield return Until("resumed faucet book", () => FaucetBook(3, partial, 0) || FaucetBook(3, partial + 1, 0), 3);
        Require(!FaucetTarget(first) && (!Host || BothSeconds >= saved), "reopen preserves accumulated flow");
        if (!IsChef)
        {
            Rat.TeleportTo(_bell.transform.position + new Vector3(0, .07f, -.23f), Quaternion.identity);
            yield return Delay(.4f);
            Use(_bell, Rat);
        }
        foreach (var wait in SinkLock(1, first))
            yield return wait;
        Log($"SINK-BELL rings={_bell.RingTimesVar.Value} points={Points()} stars={Game.RestaurantRatingVar.Value}");
        yield return Until("resumed running progress", () => FlowSeconds is > 0 and < 8 && FaucetBook(3, FlowSeconds, 1, "resumed"), 5);
        yield return Until("stock faucet credit", () => Score(2) && Water(0, 8), 10);
        if (Host)
        {
            Require(FaucetEdges.Select(x => x.Mask).SequenceEqual(new[] { 1 << first, 3, 1 << other, 3 }),
                "exactly four accepted faucet changes");
            double before = FaucetEdges[2].At - FaucetEdges[1].At;
            double after = Awards[1].At - FaucetEdges[3].At - 3;
            Log($"SINK-TIME before={Ms(before)} after={Ms(after)} total={Ms(before + after)}");
            Require(Math.Abs(saved - before) < .001 && before + after is >= 7.999 and < 8.4,
                "eight seconds across two flows excluding interruption and lock");
        }
        foreach (var wait in SinkLock(2, first))
            yield return wait;
        yield return Until("both taps closed and crossed off", () => StableBook(2, 0, 0, 0) &&
            Pages[1].GoalText.text == "<s>• 两边放水已满 8 秒</s>" && !FaucetTarget(other) &&
            _faucets.All(t => !t.CanBeInteractedBy(Rat)), 5);
        foreach (var wait in Stand(new Vector3(2.45f, 2.2125f, -7.952f), Vector3.right).Concat(Aim(_bottle)))
            yield return wait;
        yield return Gate("last-bottle");
        if (!IsChef)
            Use(_bottle, Rat);
        yield return Until("final stock bottle", () => Score(3) && Game.CurrentGameResult.Value == GameResult.RatsCompletedGoals,
            _bottle.InteractionTime + 7);
        Require(_bottle.WasPushedVar.Value && Water(0, 8) && !Game.GoalCompleted(GameGoal.HackComputer) &&
            LockUntil == 0, "faucets score only once and the spare stays unused");
        yield return Until("native water scoreboard", () => Game.CurrentGameState.Value == GameState.ScoreScreen &&
            !Busy && Canvas.CurrentScreen is ScoreScreen, 35);
        yield return Delay(.25f);
        var cells = Canvas.GetScreen<ScoreScreen>().RatsScoreBoard.RowsParent.GetComponentsInChildren<ScoreRow>()
            .Single().GetComponentsInChildren<TextMeshProUGUI>().Select(x => x.text).ToArray();
        Require(Score(3) && cells[0] == RatName && cells[1] == "3" && _interactions == (IsChef ? 2 : rings + 4),
            "three rat credits and exact faucet inputs on native scoreboard");
        Log($"END result={Game.CurrentGameResult.Value} rat={cells[0]} goals={cells[1]} stars={Game.RestaurantRatingVar.Value} awards={Awards.Count} inputs={_interactions}");
    }

    private static void VerifySinkWire()
    {
        Require(_wireBad == 0 && _latestLock == 0 && (Host ? _wireFrames == 0 :
            _wireFrames > 20 && WireLocks.Count == 2), "both faucet locks arrive without a custom progress byte");
        Log($"SINK-WIRE frames={_wireFrames} locks={WireLocks.Count} invalid={_wireBad}");
    }

    private static void VerifySinkReset()
    {
        Require(new[] { "_hold", "_kitchen", "_restroom", "_last" }.All(key => Read(_sinkTask, key) == null),
            "faucets, actor and time cleared in lobby");
        _sinks = null;
        _faucets = null;
    }
}
