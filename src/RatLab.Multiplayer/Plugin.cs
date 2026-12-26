using System;
using System.Collections.Generic;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using RatLab.API;
using Steamworks.Data;

namespace RatLab.Multiplayer;

[BepInPlugin(Id, "Rat Lab Multiplayer", "0.0.0")]
[BepInDependency(Panel.Id)]
[HarmonyPatch]
public sealed class Plugin : BaseUnityPlugin
{
    private const string Id = "ratlab.multiplayer";
    private static ConfigEntry<int> _seats;
    private static ConfigEntry<int> _chefs;

    private void Awake()
    {
        _seats = Config.Bind("Room", "Players", Teams.DefaultSeats, new ConfigDescription(
            "Steam 大厅总人数，包含房主。", new AcceptableValueRange<int>(2, Teams.MaxSeats)));
        _chefs = Config.Bind("Room", "Chefs", Teams.DefaultChefs, new ConfigDescription(
            "对抗模式厨师数，开局至少留一只老鼠。", new AcceptableValueRange<int>(1, Teams.MaxSeats - 1)));
        _chefs.Value = Math.Min(_chefs.Value, _seats.Value - 1);
        Panel.RoomOptions += Draw;
        Round.Started += OnStarted;
        new Harmony(Id).PatchAll(typeof(Plugin).Assembly);
    }

    private static void OnStarted(GameManager game)
    {
        if (game.ChefControllers.Count > 1)
            Capture.GuardThisRound();
    }

    [HarmonyPrefix, HarmonyPatch(typeof(SteamNetworkManager), nameof(SteamNetworkManager.StartHost))]
    private static void CreateRoom(ref uint maxMembers) => maxMembers = (uint)_seats.Value;

    [HarmonyPostfix, HarmonyPatch(typeof(GameManager), "GetChefStartClientIds")]
    private static void AssignChefs(GameManager __instance, List<ulong> __result)
    {
        if (!__instance.IsHost || __instance.GameModeVar.Value != GameMode.Versus || __instance.InTestModeVar.Value)
            return;

        Teams.Fill(__result, __instance.NetworkManager.ConnectedClientsIds,
            _chefs.Value, count => UnityEngine.Random.Range(0, count));
    }

    private static void Draw(Panel panel)
    {
        DrawCapacity(panel, panel.Hosting ? SteamNetworkManager.instance.CurrentLobby : null);
        if (panel.Hosting && GameManager.instance.GameModeVar.Value != GameMode.Versus)
            return;

        int target = panel.Step("厨师数", _chefs.Value, 1, _seats.Value - 1);
        if (target != _chefs.Value)
            _chefs.Value = target;
        int players = panel.Hosting ? panel.Present : _seats.Value;
        int cooks = Teams.ChefCount(players, target);
        panel.Note(players < 2 ? "等待玩家加入" :
            (panel.Hosting ? "当前" : "满员") + $"  {cooks} 厨师 / {players - cooks} 老鼠");
    }

    private static void DrawCapacity(Panel panel, Lobby? room)
    {
        int minimum = Teams.MinimumSeats(panel.Present, room?.MemberCount ?? 0);
        int current = room?.MaxMembers ?? _seats.Value;
        if (current < 2)
            current = _seats.Value;
        int next = panel.Step("总人数", current, minimum, Teams.MaxSeats);
        if (next == current || minimum > Teams.MaxSeats)
            return;

        next = Math.Max(next, minimum);
        if (room.HasValue)
        {
            var lobby = room.Value;
            lobby.MaxMembers = next;
            if (lobby.MaxMembers != next)
                return;
        }
        _seats.Value = next;
        _chefs.Value = Math.Min(_chefs.Value, next - 1);
    }
}
