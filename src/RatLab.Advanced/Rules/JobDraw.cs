using System;
using System.Collections.Generic;
using System.Linq;

namespace RatLab.Advanced;

internal static class JobDraw
{
    private static readonly Job[] Vanguard = { Job.Trickster, Job.Fighter };
    private static readonly Job[] Rangers = { Job.Scout, Job.Glider };
    private static readonly Job[] Support = { Job.Medium, Job.Shaman, Job.Magician };

    private static readonly Job[] Extra = { Job.Scout, Job.Trickster, Job.Fighter, Job.Glider };
    private static readonly ChefStyle[] Styles = { ChefStyle.Listen, ChefStyle.Scarecrow, ChefStyle.Hunt };

    public static string Duty(Job job) => Vanguard.Contains(job) ? "先锋" : Rangers.Contains(job) ? "游侠" : "支援";

    public static Dictionary<ulong, Job> Rats(IReadOnlyList<ulong> ids, Func<int, int> pick)
    {
        var pool = new List<List<Job>> { Vanguard.ToList(), Support.ToList() };
        var jobs = new List<Job>(ids.Count);
        // 小队至少有一名能独立转点的游侠。人数只看开局，阵亡不会触发重抽。
        if (ids.Count is 1 or 2)
            jobs.Add(Take(Rangers.ToList(), pick));
        else
            pool.Add(Rangers.ToList());

        // 先配队。每轮每组各出一名，不满一轮时均等抽组。
        while (jobs.Count < ids.Count)
        {
            var round = pool.Where(group => group.Count > 0).Select(group => Take(group, pick)).ToList();
            if (round.Count == 0)
                round.AddRange(Extra);
            while (round.Count > 0 && jobs.Count < ids.Count)
                jobs.Add(Take(round, pick));
        }

        // 再把整套职业打乱发给玩家，连接先后不决定职责。
        var result = new Dictionary<ulong, Job>(ids.Count);
        foreach (ulong id in ids)
            result.Add(id, Take(jobs, pick));
        return result;
    }

    public static Dictionary<ulong, ChefStyle> Chefs(IReadOnlyList<ulong> ids, Func<int, int> pick)
    {
        var result = new Dictionary<ulong, ChefStyle>(ids.Count);
        var pool = new List<ChefStyle>();
        foreach (ulong id in ids)
        {
            if (pool.Count == 0)
                pool.AddRange(Styles);
            result.Add(id, Take(pool, pick));
        }
        return result;
    }

    private static T Take<T>(List<T> pool, Func<int, int> pick)
    {
        int index = pool.Count == 1 ? 0 : pick(pool.Count);
        var value = pool[index];
        pool.RemoveAt(index);
        return value;
    }
}
