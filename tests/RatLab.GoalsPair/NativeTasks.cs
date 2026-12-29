using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Bootstrap;
using HarmonyLib;
using TMPro;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    private static PushableBottle _bottle;
    private static SafeInteractable _safe;
    private static ElectricalBox _box;
    private static PostIt[] _notes;
    private static Type _shuffle, _safeSum;
    private static readonly Dictionary<ulong, int> NoteCalls = new();
    private static bool EnabledTasks => _round <= 2;

    private static void ObserveNative(Harmony harmony)
    {
        _shuffle = _task.Assembly.GetType("RatLab.Advanced.WireShuffle", true);
        _safeSum = _task.Assembly.GetType("RatLab.Advanced.SafeSum", true);
        if (Host)
            harmony.Patch(AccessTools.Method(_session, "Open"),
                prefix: new HarmonyMethod(typeof(TrioProbe), nameof(SelectNativeEpoch)));
        harmony.Patch(AccessTools.Method(_shuffle, "Apply"),
            prefix: new HarmonyMethod(typeof(TrioProbe), nameof(BeforeShuffle)));
        harmony.Patch(AccessTools.Method(_shuffle, "Reset"),
            prefix: new HarmonyMethod(typeof(TrioProbe), nameof(BeforeRestore)),
            postfix: new HarmonyMethod(typeof(TrioProbe), nameof(AfterRestore)));
    }

    // Only choose the host's input to Open, before either peer can see this session.
    // Both permutations move every color and differ from their inverses. Keep the random note slot.
    private static void SelectNativeEpoch(ref uint epoch)
    {
        if (_round is not (1 or 2) || epoch == 0 || Epoch != 0)
            throw new InvalidOperationException("Unexpected native session open");
        uint order = _round == 1 ? 9u : 18u;
        while (epoch % 3 != _round || 1 + epoch % 23 != order)
            epoch = unchecked(epoch + 4);
        Log($"CHOICE epoch={epoch} grade={_round} order={order}");
    }

    [HarmonyPostfix, HarmonyPatch(typeof(PostIt), nameof(PostIt.SetTextClientRpc))]
    private static void ObserveNote(PostIt __instance)
    {
        if (!Native || !__instance || !__instance.IsSpawned)
            return;
        NoteCalls.TryGetValue(__instance.NetworkObjectId, out int count);
        NoteCalls[__instance.NetworkObjectId] = count + 1;
    }

    private static void ConfigureNative()
    {
        NoteCalls.Clear();
        ResetWires();
        if (!Host)
            return;
        var cfg = Chainloader.PluginInfos["ratlab.advanced"].Instance.Config;
        bool save = cfg.SaveOnConfigSet;
        try
        {
            cfg.SaveOnConfigSet = false;
            foreach (string key in new[] { "Tasks", "GoalLock" })
            {
                if (!cfg.TryGetEntry<bool>("Match", key, out var entry))
                    throw new InvalidOperationException("Missing Match/" + key);
                entry.Value = key == "Tasks" && EnabledTasks;
            }
        }
        finally { cfg.SaveOnConfigSet = save; }
    }

    private static IEnumerable<Func<bool>> CheckNativeLobby()
    {
        bool Published()
        {
            var data = TaskRuleRows();
            return data.Contains($"F\tratlab.advanced/host.tasks\t原版任务增强\t{(EnabledTasks ? 1 : 0)}") &&
                data.Contains("F\tratlab.advanced/host.enabled\t职业对抗\t0") &&
                data.Contains("F\tratlab.advanced/host.tasks/host.goals\t随机任务点\t0") &&
                data.Contains("B\t随机复活法阵\t0") && data.Contains("B\t任务锁定\t0") &&
                data.Contains("F\tratlab.advanced/host.tasks/host.expanded-goals\t扩展任务池\t1") &&
                data.Contains("B\t两桌吹烛\t0") && data.Contains("B\t别让这杯溢了\t0") &&
                new[] { "电脑题型混排", "咬线换位", "酒瓶重量变化", "保险箱缺位提示", "两台微波炉同时运转", "堵住男女厕马桶", "厨房门留缝" }
                    .All(name => data.Contains("B\t" + name + "\t1"));
        }
        yield return Until("independent task rules published", Published, 8);
        Require(ReportsReady(), "both task plugins reported before loading");
        Log($"RULES roles=0 tasks={(EnabledTasks ? 1 : 0)} puzzles=1 variants=7 shuffle=0 ritual=0 pool=7 lock=0");
    }

    private static string VerifyNativeWorld(bool enhanced)
    {
        _safe = Object.FindAnyObjectByType<SafeInteractable>();
        _bottle = Object.FindAnyObjectByType<PushableBottle>();
        _box = Object.FindAnyObjectByType<ElectricalBox>();
        _notes = Object.FindObjectsByType<PostIt>(FindObjectsSortMode.None).OrderBy(p => p.NetworkObjectId).ToArray();
        Require(_box && _box.IsSpawned && _safe && _safe.IsSpawned && _bottle && _bottle.IsSpawned &&
            _notes.Length == 2 && _notes.All(p => p.IsSpawned && p.Texts.Count == 4) &&
            _stockDraws == (Host ? 1 : 0) && _draws == (Host && enhanced ? 1 : 0) &&
            Deck().SequenceEqual(NativeStock) && Awards.Count == 0 && Points() == 0 &&
            _box.CurrentCableIndexVar.Value == 0 && !_bottle.IsCompleted && !_safe.IsCompleted,
            "original stock tasks and two networked papers");
        Require(!(bool)Read(_local, "HasRoles") && !(bool)Read(_session, "Roles") &&
            Convert.ToInt32(Read(_session, "Features")) == (enhanced ? 7 : 0) &&
            Convert.ToInt32(Read(Frame, "Phase")) == (enhanced ? 2 : 0) &&
            (!enhanced || (Read(Frame, "Job").ToString() == "None" && Read(Frame, "Style").ToString() == "None" &&
                (float)Read(Frame, "TrapMeters") == -1 && (float)Read(Frame, "BreathWait") == -1)),
            "tasks never assign roles or chef styles");
        return $"{Epoch}|{Chef.NetworkObjectId}|{Rat.NetworkObjectId}|{Chef.OwnerClientId}|{Rat.OwnerClientId}|" +
            $"{string.Join(",", Deck().Select(g => (int)g))}|{_box.NetworkObjectId},{_safe.NetworkObjectId},{_bottle.NetworkObjectId}," +
            $"{_notes[0].NetworkObjectId},{_notes[1].NetworkObjectId}";
    }

    private static void VerifyNativeWire(bool enhanced, uint epoch, ulong actorId)
    {
        Require(_wireBad == 0 && (Host || !enhanced ? _wireFrames == 0 :
            _wireFrames > 3 && _observedEpoch != 0 && _observedEpoch == epoch && _latestActor == actorId) &&
            _latestPacked == 0 && _latestLock == 0, "task frame phase, actors and flags");
        Log($"TASKWIRE frames={_wireFrames} invalid={_wireBad} phase={(enhanced ? 2 : 0)} features={(enhanced ? 7 : 0)} epoch={_observedEpoch}");
    }

    private static void VerifyNativeReset()
    {
        Require((byte)Read(_shuffle, "_order") == 0 && Read(_shuffle, "_original") == null &&
            (uint)Read(_safeSum, "_checked") == 0 && Convert.ToInt32(Read(_session, "Features")) == 0 &&
            !_watchReset && !_restoreFailed && _restoredParts == (EnabledTasks ? 16 : 0),
            "original cable and note ownership released");
        Log($"RESET wires={_restoredParts} order=0 safe=0 features=0");
    }

    private static bool NativeScore(int count)
    {
        var expected = new[] { GameGoal.PushBottle, GameGoal.OpenSafe, GameGoal.ChewCables };
        return Points() == count && Game.RestaurantRatingVar.Value == 3 - count && Awards.Count == count &&
            Awards.Select(a => a.Goal).SequenceEqual(expected.Take(count)) &&
            Awards.Select((a, i) => a.Actor == RatName && a.Correct && a.Left == 2 - i).All(ok => ok);
    }

    private static IEnumerable<Func<bool>> MatchNative(string key, string detail)
    {
        Log($"NATIVE {key} {detail}");
        yield return Gate("native-" + key, detail);
        Require(PeerData("native-" + key) == detail, "same " + key);
    }

    private static IEnumerable<Func<bool>> ExerciseNative(bool enhanced)
    {
        var computer = Object.FindAnyObjectByType<Computer>();
        yield return Until("native computer puzzle text", () => computer && computer.PuzzleTextVar.Value.Length > 0 &&
            computer.PuzzleText.text == computer.PuzzleTextVar.Value.ToString());
        string question = computer.PuzzleTextVar.Value.ToString();
        if (Host)
        {
            var questions = computer.Puzzles.Select(p => p.GetText()).ToArray();
            Require(questions.Length == (_round == 2 ? 4 : 3) && question == questions[0] && (enhanced ?
                questions.Count(t => t.Contains("x")) == 1 && questions.Count(t => t.Contains("/")) == 1 :
                questions.All(t => t.Contains("+") && t.EndsWith(" = ?", StringComparison.Ordinal))),
                "native computer deck matches the task switch");
            Log("MATH questions=" + string.Join("|", questions));
        }
        foreach (var wait in MatchNative("computer", question))
            yield return wait;
        foreach (var wait in CheckWires(enhanced))
            yield return wait;
        foreach (var wait in CheckSafePaper("hidden", false))
            yield return wait;
        foreach (var wait in PushBottle(enhanced))
            yield return wait;
        Require(computer.CurrentPuzzleIndexVar.Value == 0 && computer.PuzzleTextVar.Value.ToString() == question &&
            computer.PuzzleText.text == question && SameWireCard(), "same untouched computer question and wiring card");
        if (!enhanced)
        {
            Require(!Fresh && Epoch == 0 && !WatchingSum() && NativeScore(0), "vanilla round after two task rounds");
            yield break;
        }
        foreach (var wait in CheckSafePaper("revealed", true))
            yield return wait;
        // Repeat the two original sends separately. No direct writes to the safe, the paper or its visibility.
        for (int i = 0; i < _notes.Length; i++)
        {
            var note = _notes[i];
            NoteCalls.TryGetValue(note.NetworkObjectId, out int prior);
            yield return Gate("paper-arm-" + i);
            if (Host)
                note.SetTextClientRpc(_safe.WantedCodeVar.Value.ToString(), VisibleDigits(note));
            yield return Until("original paper RPC " + i,
                () => NoteCalls.TryGetValue(note.NetworkObjectId, out int count) && count > prior, 6);
            yield return Delay(.35f);
            foreach (var wait in CheckSafePaper("refill-" + i, true))
                yield return wait;
        }
        foreach (var wait in UnlockSafe())
            yield return wait;
        foreach (var wait in CheckSafePaper("finished", false))
            yield return wait;
        foreach (var wait in BiteWires())
            yield return wait;
        yield return Until("native goals score", () => Game.CurrentGameState.Value == GameState.ScoreScreen &&
            !Busy && Canvas.CurrentScreen is ScoreScreen, 35);
        yield return Delay(.25f);
        var row = Canvas.GetScreen<ScoreScreen>().RatsScoreBoard.RowsParent.GetComponentsInChildren<ScoreRow>().Single();
        var cells = row.GetComponentsInChildren<TextMeshProUGUI>().Select(cell => cell.text).ToArray();
        Require(Game.CurrentGameResult.Value == GameResult.RatsCompletedGoals && NativeScore(3) && cells[0] == RatName &&
            cells[1] == "3" && SharedGameSettings.Current.UnlockedHats.Count == 0 && _interactions == (IsChef ? 0 : 10),
            "three native awards and final row");
        Log($"NATIVE-END result={Game.CurrentGameResult.Value} rat={cells[0]} goals={cells[1]} stars={Game.RestaurantRatingVar.Value} inputs={_interactions}");
    }
}
