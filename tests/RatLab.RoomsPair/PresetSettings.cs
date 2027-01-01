using System;
using BepInEx.Bootstrap;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    private static bool NativeBellCase => _scenario == "native-bell";
    private static bool PresetCase => Mix || NativeBellCase;
    private static bool SetPreset => _round == 1 || Mix && _round is 2 or 4;
    private static bool RolesOn => DispatchCase ? _round is 3 or 4 : NativeBellCase ||
        (Mix ? _round == 1 : Combo && _round < ComboRounds);
    private static bool TasksOn => NewMapCase || OpenKitchenCase || GravityAnomalyCase || EastLoopCase ? _round == 2 && !SplitCase :
        DispatchCase ? _round is 2 or 4 : ReorderTasks ? _round < ComboRounds :
        !NativeBellCase && (Mix ? _round is 2 or 3 : Combo && _round < ComboRounds);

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
        Require(roles.Value == (Host && RolesOn) && tasks.Value == (Host && TasksOn) &&
            (AdvancedEpoch != 0) == frame && (!live || LocalControl()) &&
            (bool)Advanced("LocalView", "InMatch") == frame && (bool)Advanced("Session", "Roles") == (live && RolesOn) &&
            (live && TasksOn ? Placement > 7 : Placement == 0), "presets and active rules follow the committed map");
        Log($"PRESET stage={stage} roles={roles.Value} tasks={tasks.Value} set={stage == "lobby" && SetPreset} " +
            $"epoch={AdvancedEpoch} layout={Placement}");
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
        int code = PassageCode(ComboRoom, false);
        Require(code != 0 ? sync != null && (bool)Read(sync, "Offered") && (byte)Read(sync, "_shortcut") == code &&
            (int)Read(sync, "OfferBytes") == 6 && ((int)Read(sync, "Seed") & 1) == (int)theme - 1 :
            sync == null, "expected combo proposal or no map");
        Log($"COMBO_OFFER code={code}");
    }
}
