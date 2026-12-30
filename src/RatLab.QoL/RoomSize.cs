using System;
using BepInEx.Configuration;
using HarmonyLib;
using RatLab.API;
using Steamworks.Data;

namespace RatLab.QoL;

[HarmonyPatch]
internal static class RoomSize
{
    private static ConfigEntry<int> _seats;

    internal static void Bind(ConfigFile config)
    {
        _seats = config.Bind("Room", "Players", Teams.DefaultSeats, new ConfigDescription(
            Plugin.Copy["room.description"], new AcceptableValueRange<int>(Teams.MinSeats, Teams.MaxSeats)));
    }

    internal static void Unbind()
    {
        _seats = null;
    }

    [HarmonyPrefix, HarmonyPatch(typeof(SteamNetworkManager), nameof(SteamNetworkManager.StartHost))]
    private static void CreateRoom(ref uint maxMembers) => maxMembers = (uint)_seats.Value;

    internal static void Draw(Panel panel)
    {
        var room = panel.Hosting ? SteamNetworkManager.instance?.CurrentLobby : null;
        int? members = room?.MemberCount;
        DrawCapacity(panel, room, Teams.MinimumSeats(panel.ConnectedClientCount, members ?? 0));
        if (panel.Hosting)
            panel.Note(members.HasValue ? Plugin.Copy.Label("room.lobby", panel.ConnectedClientCount, members.Value)
                : Plugin.Copy.Label("room.connected", panel.ConnectedClientCount));
    }

    private static void DrawCapacity(Panel panel, Lobby? room, int minimum)
    {
        int current = room?.MaxMembers ?? _seats.Value;
        if (current < Teams.MinSeats)
            current = _seats.Value;
        int next = panel.Step(Plugin.Copy.Label("room.limit"), current, minimum, Teams.MaxSeats);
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
    }
}
