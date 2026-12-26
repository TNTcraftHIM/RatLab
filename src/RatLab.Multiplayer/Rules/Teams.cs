using System;
using System.Collections.Generic;

namespace RatLab.Multiplayer;

internal static class Teams
{
    public const int DefaultSeats = 16;
    public const int MaxSeats = 32;
    public const int DefaultChefs = 1;

    public static int ChefCount(int present, int requested) =>
        Math.Min(Math.Max(1, requested), Math.Max(0, present - 1));

    public static int MinimumSeats(int players, int lobbyMembers) => Math.Max(2, Math.Max(players, lobbyMembers));

    // 保留原版首厨。没有首厨的原版分支不补人，避免把派对或测试模式变成对抗。
    public static void Fill(List<ulong> chefs, IReadOnlyList<ulong> players, int requested, Func<int, int> pick)
    {
        int target = ChefCount(players.Count, requested);
        if (chefs.Count == 0 || chefs.Count >= target)
            return;

        var candidates = new List<ulong>(players);
        candidates.RemoveAll(chefs.Contains);
        while (chefs.Count < target)
        {
            int index = pick(candidates.Count);
            chefs.Add(candidates[index]);
            candidates.RemoveAt(index);
        }
    }
}
