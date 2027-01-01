using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Bootstrap;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    private static bool AdvancedConflict => _scenario == "advanced-conflict";
    private static bool MissingChallenge => _scenario == "missing-challenge";
    private static bool NativeBellCase => _scenario == "native-bell";
    private static bool PresetCase => Mix || AdvancedConflict || MissingChallenge || NativeBellCase;
    private static bool MixDrawing => Mix && _round == 3;
    private static bool InvalidDrawing => AdvancedConflict && _round == 4;
    private static bool MissingDrawingOffer => MissingChallenge && _round == 1;
    private static bool Challenge => MixDrawing || AdvancedConflict && _round == 2;

    // 下一局只换地图。Mix 仅在换开关组合的局次重新设一次，避免把错误清空的配置写回。
    private static bool SetPreset => _round == 1 || Mix && _round is 2 or 5;
    // 配货间依次核对全关、只开任务、只开职业、全开，最后回原图全关。
    private static bool PresetRoles => DispatchCase ? _round is 3 or 4 : AdvancedConflict || MissingChallenge || NativeBellCase ||
        (Mix ? _round == 1 : Combo && _round < ComboRounds);
    private static bool PresetTasks => NewMapCase || OpenKitchenCase || GravityAnomalyCase || EastLoopCase ? _round == 2 && !SplitCase : DispatchCase ? _round is 2 or 4 :
        ReorderTasks ? _round < ComboRounds : !NativeBellCase && (AdvancedConflict || MissingChallenge ||
        (Mix ? _round is 2 or 3 or 4 : Combo && _round < ComboRounds));

    private static bool LocalControl()
    {
        var body = Game.GetControlledPlayerController();
        return Playing() && body && body.IsOwner && body.IsControlled && body.CanControlCharacter() &&
            ReferenceEquals(body, IsChef ? (PlayerController)Chef : Rat) && body.OwnerClientId == Net.LocalClientId;
    }

    private static void CheckPreset(string stage)
    {
        var config = Chainloader.PluginInfos["ratlab.advanced"].Instance.Config;
        if (!config.TryGetEntry<bool>("Match", "Enabled", out var roles) ||
            !config.TryGetEntry<bool>("Match", "Tasks", out var tasks))
            throw new InvalidOperationException("Missing host rules.");
        bool live = stage is "live" or "done";
        bool frame = live && (RolesOn || TasksOn);
        bool stations = _rooms != null && (bool)Rooms("BranchRound", "OwnsStations");
        Require(roles.Value == (Host && PresetRoles) && tasks.Value == (Host && PresetTasks) &&
            stations == (live && Challenge) && (AdvancedEpoch != 0) == frame && (!live || LocalControl()) &&
            (bool)Advanced("LocalView", "InMatch") == frame && (bool)Advanced("Session", "Roles") == (live && RolesOn) &&
            (live && TasksOn ? Placement > 7 : Placement == 0), "presets and active rules follow the committed map");
        if (live && (InvalidDrawing || MissingDrawingOffer))
            Require(!Active && ActualRoom == 0 && NoGuestMaps && (_rooms == null ||
                Rooms("RoomsPlugin", "_sync") == null && Rooms("RoomsGeometry", "Root") == null &&
                Rooms("NativeRemix", "Root") == null), "rejected challenge kept enhanced restaurant");
        Log($"PRESET stage={stage} roles={roles.Value} tasks={tasks.Value} set={stage == "lobby" && SetPreset} " +
            $"stations={stations} epoch={AdvancedEpoch} layout={Placement}");
    }

    private static void CheckComboOffer(LevelTheme theme)
    {
        var sync = Rooms("RoomsPlugin", "_sync");
        if (ScreenCase)
        {
            CheckScreenOffer(sync, theme);
            return;
        }
        if (ShuffledFurniture && ComboRoom == 7 || ReorderTasks && ComboRoom == 11)
        {
            Require(sync != null && (bool)Read(sync, "Offered") && (int)Read(sync, "OfferBytes") == 6 &&
                ExpectedDraw((byte)Read(sync, "_shortcut")) && ((int)Read(sync, "Seed") & 1) == (int)theme - 1,
                "random restaurant proposal contains a concrete layout");
            Log($"COMBO_OFFER code={Read(sync, "_shortcut")}");
            return;
        }
        if (_remix)
            VerifyOffer();
        else if (MixDrawing || MissingDrawingOffer)
            VerifyDrawingOffer();
        else if (InvalidDrawing)
        {
            Require(sync != null && (bool)Read(sync, "InvalidHostMap") && !(bool)Read(sync, "Offered") &&
                (int)Read(sync, "OfferBytes") == 0 && (int)Rooms("RoomsPlugin", "DrawingChoice") == 4,
                "invalid host file rejected before the challenge");
            ArchiveGuestFixture();
            Log("INVALID drawing=4 offered=False bytes=0");
        }
        else
            Require(ComboRoom != 0 ? sync != null && (bool)Read(sync, "Offered") &&
                (byte)Read(sync, "_shortcut") == PassageCode(ComboRoom, false) && (int)Read(sync, "OfferBytes") == 6 &&
                ((int)Read(sync, "Seed") & 1) == (int)theme - 1 : sync == null, "expected combo proposal or no map");
        Log($"COMBO_OFFER code={(_remix ? 3 : PassageCode(ComboRoom, false))}");
    }

    private static string CheckChallenge()
    {
        _sink = Object.FindObjectsByType<SinkOverflow>(FindObjectsSortMode.None)
            .Single(s => s.GameGoal == GameGoal.OverflowSinkKitchen);
        _tap = _sink.GetComponentInChildren<OpenFaucetInteractable>();
        Require(Active && ActualRoom == (_remix ? 3 : 0) && _draws == 0 &&
            Game.GetCurrentGoals().Contains(GameGoal.RingBell) && Points() == 0 &&
            (int)Read(Rooms("RoomsPlugin", "_sync"), "OfferBytes") == 6 &&
            (bool)Rooms("BranchRound", "Live") && Advanced("Session", "Features").ToString() == "None",
            "challenge owns both native objectives with no Advanced frame");
        return _remix ? VerifyRemix() : VerifyWorld();
    }

    private static IEnumerable<Func<bool>> ScoreChallenge()
    {
        if (!IsChef)
            foreach (var wait in _remix ? RingTrialBell() : RingBranchBell(false))
                yield return wait;
        yield return Until("one native point during suspended rules", () => Game.GoalCompleted(GameGoal.RingBell) &&
            Game.RestaurantRatingVar.Value == 1 && Points() == 1 && _bell.RingTimesVar.Value == GameDifficultySettings.Current.BellRingAmount, 50);
        CheckNotice(GameGoal.RingBell);
        var remaining = _remix ? GameGoal.TriggerAlarm : GameGoal.OverflowSinkKitchen;
        Require(Game.GetCurrentGoals().SequenceEqual(new[] { remaining }) && Game.ChosenGoals.Count == 2 &&
            Game.GoalCountVar.Value == 2 && Game.CurrentGameResult.Value == GameResult.None &&
            (!Host || _bell.CompletedBy == Rat) && LocalControl(), "one challenge point goes to the controlling mouse");
        Log($"CHALLENGE_SCORE rings={_bell.RingTimesVar.Value} points=1 stars=1 remaining={remaining} control=True");
    }
}
