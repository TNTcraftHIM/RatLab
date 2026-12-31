using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    private static MonoBehaviour _stormDriver;
    private static int _lateStormCues;
    private static SinkOverflow _movedBasin;
    private static bool? _restoredWater;

    // Observe the map's own cue, including the safe pulse on machines with thunder disabled.
    private static void ObserveStormCue()
    {
        if (_stormDriver is not null && (!Game || Game.CurrentGameState?.Value != GameState.InGame))
            _lateStormCues++;
    }

    private static IEnumerable<Func<bool>> CheckStormScore()
    {
        const string storm = "NativeStormCycle";
        double Clock() => (double)Rooms(storm, "_animTime");
        _stormDriver = (MonoBehaviour)Rooms(storm, "_driver");
        double live = Clock();
        yield return Until("active Blood Moon clock", () => _stormDriver && _stormDriver.isActiveAndEnabled && Clock() > live);
        var cue = AccessTools.Method(_rooms.GetType("RatLab.Rooms." + storm, true), "TriggerTransitionCue");
        new Harmony("test.rooms17.offline").Patch(cue,
            prefix: new HarmonyMethod(typeof(TrioProbe), nameof(ObserveStormCue)));
        yield return Gate("storm-observers");
        if (!IsChef)
            Rat.KillMeServerRpc();
        yield return Until("native Blood Moon score screen", () => Game.CurrentGameResult.Value == GameResult.RatsDead &&
            Game.CurrentGameState.Value == GameState.ScoreScreen && !Busy && Canvas.CurrentScreen is ScoreScreen);

        // Cross the next scheduled strike on the real network clock. That is the only moment the map plays its cue.
        double frozen = Clock(), start = Net.ServerTime.Time;
        var phase = Rooms(storm, "_phase");
        var strike = AccessTools.Method(_rooms.GetType("RatLab.Rooms.StormClock", true), "Strike");
        long slot = (long)Math.Floor(start / (double)Rooms("StormClock", "Slot"));
        double edge = (double)strike.Invoke(null, new object[] { slot });
        if (edge <= start)
            edge = (double)strike.Invoke(null, new object[] { slot + 1 });
        // Two strikes are at most 72 seconds apart.
        yield return Until("next scheduled Blood Moon strike", () => Net.ServerTime.Time > edge, 80);
        yield return Gate("storm-edge");
        Log(FormattableString.Invariant($"STORM_SCORE result=RatsDead phase={phase} clock={frozen:F3} start={start:F3} edge={edge:F3} end={Net.ServerTime.Time:F3} cues={_lateStormCues}"));
        Require(Active && _stormDriver && _stormDriver.isActiveAndEnabled && Game.CurrentGameState.Value == GameState.ScoreScreen &&
            Canvas.CurrentScreen is ScoreScreen && Clock() == frozen && phase.Equals(Rooms(storm, "_phase")) && _lateStormCues == 0,
            "Blood Moon stays frozen through a scheduled transition on the native score screen");
    }

    private static bool SampleBasin(SinkOverflow basin, bool moved, string stage)
    {
        if (!basin || !basin.WaterPlane || !basin.WaterPlaneTarget)
            return false;
        var delta = moved ? Vector3.forward * .65f : Vector3.zero;
        var start = (Vector3)Read(basin, "waterPlaneStart");
        var target = basin.WaterPlaneTarget.position;
        bool aligned = Vector3.Distance(basin.transform.position, new Vector3(6.557f, 1.268f, -12.548f) + delta) < .03f &&
            Vector3.Distance(start, new Vector3(6.58111f, 1.21695f, -12.52673f) + delta) < .015f &&
            Vector3.Distance(target, new Vector3(6.58111f, 1.36727f, -12.52673f) + delta) < .015f &&
            WaterAligned(basin);
        Log($"BASIN_{stage} id={basin.NetworkObjectId} sink={Position(basin.transform.position)} start={Position(start)} " +
            $"target={Position(target)} water={Position(basin.WaterPlane.position)} aligned={aligned}");
        return aligned;
    }

    private static void WatchBasin(SinkOverflow basin, bool moved)
    {
        Require(basin && basin.IsSpawned && basin.GameGoal == GameGoal.OverflowSinkToilet &&
            SampleBasin(basin, moved, moved ? "MOVED" : "STOCK"),
            moved ? "shifted washroom basin and water aligned" : "stock washroom basin and water aligned");
        if (!moved)
            return;
        if (_round == 1)
            new Harmony("test.rooms17.offline").Patch(AccessTools.Method(_rooms.GetType("RatLab.Rooms.NativeReorder", true), "Reset"),
                postfix: new HarmonyMethod(typeof(TrioProbe), nameof(ObserveBasinReset)));
        _movedBasin = basin;
        _restoredWater = null;
    }

    // Inspect the same object immediately after restoration, before the restaurant is unloaded.
    private static void ObserveBasinReset()
    {
        if (!_movedBasin || _restoredWater.HasValue)
            return;
        _restoredWater = SampleBasin(_movedBasin, false, "RETURN");
    }

    private static void CheckRetiredMap()
    {
        if (_stormDriver is not null)
        {
            Require(!_stormDriver && Rooms("NativeStormCycle", "_driver") == null && _lateStormCues == 0,
                "Blood Moon driver removed in lobby without any late cue");
            _stormDriver = null;
        }
        if (_movedBasin is not null)
        {
            Require(_restoredWater == true, "same washroom basin and water restored before scene unload");
            _movedBasin = null;
        }
    }
}
