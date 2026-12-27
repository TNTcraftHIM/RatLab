using System.Collections.Generic;

namespace RatLab.Advanced;

internal enum ChefStyle { Listen, Scarecrow, Hunt, None = 3 }

internal enum Job
{
    None,
    Scout,
    Trickster,
    Fighter,
    Chef,
    Ghost,
    Glider,
    Shaman,
    Medium,
    Magician
}

/// <summary>大厅内确认到场，开局一次性锁定。新玩家不能在局中加入生效名单。</summary>
internal sealed class Roster
{
    private readonly HashSet<ulong> _confirmed = new();

    public uint Epoch { get; private set; }
    public bool Locked { get; private set; }
    public bool Running { get; private set; }

    public void Reset(uint epoch)
    {
        Epoch = epoch;
        _confirmed.Clear();
        Locked = Running = false;
    }

    public bool Confirm(uint epoch, ulong id)
    {
        if (Locked || Epoch == 0 || epoch != Epoch)
            return false;
        _confirmed.Add(id);
        return true;
    }

    public bool Contains(ulong id) => _confirmed.Contains(id);
    public void Forget(ulong id) => _confirmed.Remove(id);

    public int Confirmed(IReadOnlyList<ulong> players)
    {
        int count = 0;
        for (int i = 0; i < players.Count; i++)
            if (Contains(players[i]))
                count++;
        return count;
    }

    public bool Ready(IReadOnlyList<ulong> players) =>
        Epoch != 0 && players.Count >= 2 && Confirmed(players) == players.Count;

    public bool Start(IReadOnlyList<ulong> players)
    {
        if (!Locked)
        {
            Locked = true;
            Running = Ready(players);
        }
        return Running;
    }

    public void CheckMembership(IReadOnlyList<ulong> players)
    {
        if (Running && !Ready(players))
            Running = false;
    }
}
