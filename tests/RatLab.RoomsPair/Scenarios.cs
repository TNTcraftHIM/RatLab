using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Bootstrap;
using RatLab.LocalPair;
using UnityEngine.SceneManagement;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    private static string _scenario;
    private static uint AdvancedEpoch => MapsOnly ? 0 : (uint)Advanced("Session", "Epoch");

    private static void ConfigureScenario(string[] args)
    {
        int i = Array.IndexOf(args, "-rooms-case");
        if (i < 0 || i + 1 >= args.Length)
            throw new InvalidOperationException("Missing scenario.");
        _scenario = args[i + 1];
        _missing = _scenario is "combo-missing" or "screen-missing" or "screen-missing-6";
        if (!Interrupt && !Combo && !Terrain)
            throw new ArgumentException("Invalid test case.");
    }

    private static void SetMap(int mode, int room)
    {
        var config = Chainloader.PluginInfos["ratlab.rooms"].Instance.Config;
        if (config.Keys.Count(key => key.Section == "Match") != 3 ||
            !config.TryGetEntry<int>("Match", "Mode", out var selected) ||
            !config.TryGetEntry<int>("Match", "Room", out var variant) ||
            !config.TryGetEntry<int>("Match", "Screen", out var screen))
            throw new InvalidOperationException("Expected Match/Mode, Room and Screen.");
        var modes = selected.Description.AcceptableValues;
        Require(modes != null && modes.IsValid(0) && modes.IsValid(1) && modes.IsValid(2) &&
            !modes.IsValid(3) && (int)modes.Clamp(3) == 0, "original restaurant, layouts and host Practice.room only");
        config.SaveOnConfigSet = false;
        selected.Value = mode;
        variant.Value = room;
        screen.Value = 0;
        Require(selected.Value == mode && variant.Value == room && screen.Value == 0, "map settings accepted");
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
}
