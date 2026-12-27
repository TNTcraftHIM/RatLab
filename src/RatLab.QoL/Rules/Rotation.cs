using System;
using System.Collections.Generic;
using System.Linq;

namespace RatLab.QoL;

internal sealed class Rotation
{
    private readonly Dictionary<ulong, int> _turns = new();
    private readonly HashSet<ulong> _last = new();

    public void Clear()
    {
        _turns.Clear();
        _last.Clear();
    }

    public void Record(IEnumerable<ulong> chefs)
    {
        _last.Clear();
        foreach (ulong id in chefs)
        {
            _last.Add(id);
            _turns.TryGetValue(id, out int count);
            _turns[id] = count + 1;
        }
    }

    public void Apply(List<ulong> chefs, IReadOnlyList<ulong> players, bool random, Func<int, int> pick)
    {
        if (!random || _turns.Count == 0 || chefs.Count == 0)
            return;

        // 名额数沿用游戏已抽出的结果。每个名额只在原人选不合适时重抽。
        var remaining = new List<ulong>(players);
        for (int slot = 0; slot < chefs.Count; slot++)
        {
            var best = remaining.Min(Rank);
            var tied = remaining.FindAll(id => Rank(id) == best);
            if (!tied.Contains(chefs[slot]))
                chefs[slot] = tied[pick(tied.Count)];
            remaining.Remove(chefs[slot]);
        }
    }

    private (int Turns, bool LastRound) Rank(ulong id)
    {
        _turns.TryGetValue(id, out int count);
        return (count, _last.Contains(id));
    }
}
