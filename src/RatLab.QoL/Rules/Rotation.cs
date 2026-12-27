using System;
using System.Collections.Generic;
using System.Linq;

namespace RatLab.QoL;

internal sealed class Rotation
{
    private readonly Dictionary<ulong, int> _turns = new();
    private ulong? _last;

    public void Clear()
    {
        _turns.Clear();
        _last = null;
    }

    public void Record(ulong chef)
    {
        _turns.TryGetValue(chef, out int count);
        _turns[chef] = count + 1;
        _last = chef;
    }

    public ulong Choose(ulong original, IReadOnlyList<ulong> players, Func<int, int> pick)
    {
        if (!_last.HasValue || players.Count == 0)
            return original;

        var best = players.Min(Rank);
        if (Rank(original) == best && players.Contains(original))
            return original;

        var tied = players.Where(id => Rank(id) == best).ToArray();
        return tied.Length == 1 ? tied[0] : tied[pick(tied.Length)];
    }

    private (int Turns, bool LastRound) Rank(ulong id)
    {
        _turns.TryGetValue(id, out int count);
        return (count, _last == id);
    }
}
