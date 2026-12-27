using System;

namespace RatLab.QoL;

internal static class Teams
{
    public const int MinSeats = 2;
    public const int DefaultSeats = 16;
    public const int MaxSeats = 32;

    public static int MinimumSeats(int players, int lobbyMembers) => Math.Max(MinSeats, Math.Max(players, lobbyMembers));
}
