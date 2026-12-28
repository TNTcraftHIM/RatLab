using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Bootstrap;
using HarmonyLib;
using RatLab.LocalPair;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    private static string _scenario;
    private static bool _advanced, _reconnect;
    private static int _singleLayout = -1, _singleSpot;
    private static int _chosen;
    private static bool Trial => _remix || _declined || _advanced;
    private static bool Drawings => _scenario is "drawings" or "missing-drawing";
    private static bool PlayerMaps => _scenario == "player-maps";
    private static bool GuestMap => PlayerMaps || _scenario is "guest-map" or "missing-guest-map";
    private static bool GuestMapActive => PlayerMaps || GuestMap && !_missing && _round is 2 or 3;
    private static int Rounds => _scenario switch
    {
        "both" => 5,
        "guest-map" => 4,
        "drawings" => 3,
        "missing" or "remix" or "reconnect" or "player-maps" => 2,
        _ when Capture || Interrupt => 2,
        _ => 1
    };
    private static int Layout => _singleLayout >= 0 ? _singleLayout : 4;
    private static int Slot => _singleLayout >= 0 ? _singleSpot : _round == 1 ? 1 : 0;
    private static LevelTheme TrialTheme => Slot == 1 ? LevelTheme.Regular : LevelTheme.Holidays;
    private static uint AdvancedEpoch => (uint)Read(Chainloader.PluginInfos["ratlab.advanced"].Instance
        .GetType().Assembly.GetType("RatLab.Advanced.Session", true), "Epoch");

    private static void ConfigureScenario(string[] args)
    {
        int i = Array.IndexOf(args, "-rooms-case");
        if (i < 0 || i + 1 >= args.Length)
            throw new InvalidOperationException("Missing scenario.");
        _scenario = args[i + 1];
        _missing = _scenario is "missing" or "missing-remix" or "missing-drawing" or "missing-guest-map" or "combo-missing";
        _declined = _scenario == "missing-remix";
        _advanced = _scenario == "advanced-conflict";
        _reconnect = _scenario == "reconnect";
        if (Capture)
        {
            _singleLayout = _scenario switch { "capture-d" or "capture-open" => 3, "capture-f" => 5, _ => 4 };
            _singleSpot = _singleLayout == 4 ? 0 : 1;
        }
        if (_scenario.Length == 2 && _scenario[0] is >= 'a' and <= 'f' && _scenario[1] is '0' or '1')
        {
            _singleLayout = _scenario[0] - 'a';
            _singleSpot = _scenario[1] - '0';
        }
        _remix = _singleLayout >= 0 || _scenario == "remix" || _reconnect;
        if (!Interrupt && !Combo && !Trial && !Drawings && !GuestMap && _scenario is not ("both" or "missing"))
            throw new ArgumentException("Invalid test case.");
    }

    private static void InstallSeedProbe()
    {
        if (!Host || !Trial || _advanced)
            return;
        var select = AccessTools.Method(_rooms.GetType("RatLab.Rooms.RemixPlan", true), "Select",
            new[] { typeof(int), typeof(LevelTheme), typeof(int) });
        if (select == null)
            throw new MissingMethodException("RemixPlan.Select");
        new Harmony("test.rooms17.offline").Patch(select, postfix:
            new HarmonyMethod(AccessTools.Method(typeof(TrioProbe), nameof(ChooseSlot))));
    }

    // Only choose a slot within a valid layout and theme. Never set a network or score variable.
    private static void ChooseSlot(ref int __result)
    {
        if (!Host || !Trial || _advanced || _round < 1 || _round > Rounds)
            return;
        if (__result < 0 || __result > 999999 || __result % 6 != Layout || __result / 12 % 2 + 1 != (int)TrialTheme)
            throw new InvalidOperationException("Host selected a different room or theme.");
        __result += (Slot - __result / 6 % 2) * 6;
        _chosen++;
    }

    private static void SetMap(int mode, int room, int layout)
    {
        var config = Chainloader.PluginInfos["ratlab.rooms"].Instance.Config;
        if (!config.TryGetEntry<int>("Match", "Mode", out var selected) ||
            !config.TryGetEntry<int>("Match", "Room", out var variant) ||
            !config.TryGetEntry<int>("Match", "Layout", out var plan) ||
            !config.TryGetEntry<int>("Match", "Drawing", out var drawing))
            throw new InvalidOperationException("Expected Match/Mode, Room, Layout and Drawing.");
        config.SaveOnConfigSet = false;
        selected.Value = mode;
        variant.Value = room;
        plan.Value = layout;
        int map = Host && mode == 2 ? (GuestMap || BadDrawing ? 4 : Drawings || Interrupt ? _round : 0) : 0;
        drawing.Value = map;
        Require(selected.Value == mode && variant.Value == room && plan.Value == layout && drawing.Value == map,
            "map settings accepted");
    }

    private static void SelectTrial(bool reset = false)
    {
        _chosen = 0;
        int mode = !reset && Host ? 3 : 0;
        int layout = mode == 3 ? Layout + 1 : 0;
        if (_rooms != null)
            SetMap(mode, 0, layout);
        else
            Require(_declined && !Host, "expected missing client");
        bool advanced = Host && _advanced && !reset;
        var config = Chainloader.PluginInfos["ratlab.advanced"].Instance.Config;
        if (!config.TryGetEntry<bool>("Match", "Enabled", out var enabled))
            throw new InvalidOperationException("Expected Advanced switch.");
        config.SaveOnConfigSet = false;
        enabled.Value = advanced;
        Require(enabled.Value == advanced, "requested advanced setting");
        Log($"TRIAL case={_scenario} module={_rooms != null} mode={mode} room=0 layout={layout} advanced={advanced} reset={reset}");
    }

    private static string VerifyAdvanced()
    {
        Require(!Active && ActualRoom == 0 && Rooms("RoomsPlugin", "_sync") == null &&
            Rooms("NativeRemix", "Root") == null && Rooms("BranchRound", "Remix") == null &&
            !GameObject.Find("RatLab · Annex") && Rooms("RoomsGeometry", "Root") == null &&
            !Game.InTestModeVar.Value && AdvancedEpoch != 0 && Game.GoalCountVar.Value == 4 &&
            Game.RestaurantRatingVar.Value == 4 && Points() == 0, "advanced room uses no map extension");
        Log($"ADVANCED active=True epoch={AdvancedEpoch} map=False stars=4");
        return $"advanced/{AdvancedEpoch}|{Chef.OwnerClientId}:{Chef.NetworkObjectId}|{Rat.OwnerClientId}:{Rat.NetworkObjectId}";
    }

    private static IEnumerable<Func<bool>> ConnectPair()
    {
        Require(!Net.IsListening && !Net.ShutdownInProgress && !Game.UseSteamNetwork, "native loopback startup guard");
        if (Net.NetworkConfig.NetworkTransport is not LoopbackTransport)
            LoopbackTransport.Attach(Net);
        if (!Host)
        {
            yield return Until("host ready", () => Has("host-ready-" + _round), 70);
            Game.JoinLobbyEvent = new JoinLobbyEvent();
            Canvas.SetScreen<GameScreen>();
        }
        Require(Host ? Net.StartHost() : Net.StartClient(), "NGO start");
        if (Host)
        {
            yield return Until("host lobby", () => Net.IsConnectedClient && !Busy && Game.CurrentGameState.Value == GameState.InLobby &&
                Game.GetControlledPlayerController() && SceneManager.GetActiveScene().name == Game.LobbyScene);
            Put("ready-" + _round);
        }
    }

    private static IEnumerable<Func<bool>> DropSession()
    {
        Require(Active && !Busy && Game.CurrentGameState.Value == GameState.InGame && Points() == 0 &&
            (bool)Rooms("BranchRound", "Live"), "disconnect from a live round");
        yield return Gate("active-disconnect");
        if (Host)
            Game.DisconnectAndRestart(false);
        yield return Until("disconnect during remix", Menu, 60);
        if (Canvas.ModalScreen.gameObject.activeSelf)
            Canvas.CloseModal();
        yield return Delay(.65f);
        Require(!Active && ActualRoom == 0 && !Net.IsConnectedClient && !Net.IsListening && !Net.ShutdownInProgress &&
            Rooms("RoomsPlugin", "_sync") == null && Rooms("NativeRemix", "Root") == null &&
            Rooms("RemixStage", "Anchors") == null && Rooms("BranchRound", "Remix") == null &&
            Rooms("RoomStations", "Bell") == null && Rooms("RoomProps", "_cage") == null &&
            !GameObject.Find("RatLab · Remix") && !Canvas.ShowLoadingScreen,
            "disconnect releases native and map session");
        Log("DETACHED menu=True sync=False root=False anchors=False mask=False");
        yield return Gate("detached");
    }
}
