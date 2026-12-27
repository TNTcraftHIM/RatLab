using System.Collections.Generic;

namespace RatLab.Advanced;

internal enum ChefStyle { Listen, Scarecrow, Hunt }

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
    Swapper
}

/// <summary>大厅内接收选择，开局一次性锁定。新玩家不能在局中加入生效名单。</summary>
internal sealed class Roster
{
    private readonly Dictionary<ulong, (Job Rat, ChefStyle Chef)> _choices = new();

    public uint Epoch { get; private set; }
    public bool Locked { get; private set; }
    public bool Running { get; private set; }

    public void Reset(uint epoch)
    {
        Epoch = epoch;
        _choices.Clear();
        Locked = Running = false;
    }

    public static bool Selectable(Job job) => System.Array.IndexOf(JobDraw.Roles, job) >= 0;

    public bool Confirm(uint epoch, ulong id, Job job, ChefStyle chef = ChefStyle.Listen)
    {
        if (Locked || Epoch == 0 || epoch != Epoch || !Selectable(job) ||
            chef is not (ChefStyle.Listen or ChefStyle.Scarecrow or ChefStyle.Hunt))
            return false;
        _choices[id] = (job, chef);
        return true;
    }

    public Job Choice(ulong id) => _choices.TryGetValue(id, out var entry) ? entry.Rat : Job.None;
    public ChefStyle Chef(ulong id) => _choices.TryGetValue(id, out var entry) ? entry.Chef : ChefStyle.Listen;

    public void Forget(ulong id) => _choices.Remove(id);

    public int Confirmed(IReadOnlyList<ulong> players)
    {
        int count = 0;
        for (int i = 0; i < players.Count; i++)
            if (_choices.ContainsKey(players[i]))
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
