using System;
using System.Collections.Generic;
using System.Linq;

namespace RatLab.Advanced;

internal static class JobDraw
{
    private static readonly Job[] Vanguard = { Job.Trickster, Job.Fighter, Job.Puppeteer, Job.Packer };
    private static readonly Job[] Rangers = { Job.Scout, Job.Glider, Job.Wildcard, Job.Wisp };
    private static readonly Job[] Support = { Job.Medium, Job.Shaman, Job.Magician, Job.Tarot };

    internal static IReadOnlyList<ChefStyle> Styles { get; } = new[]
    {
        ChefStyle.Listen, ChefStyle.Scarecrow, ChefStyle.Cloak, ChefStyle.Shepherd, ChefStyle.Hunter,
        ChefStyle.Gunslinger, ChefStyle.Exile, ChefStyle.Doorman, ChefStyle.Gambler
    };

    internal static IReadOnlyList<Job> Roles { get; } = Vanguard.Concat(Rangers).Concat(Support).ToArray();
    internal static bool EnabledByDefault(Job job) => job != Job.Packer && Roles.Contains(job);
    internal static bool EnabledByDefault(ChefStyle style) => style != ChefStyle.Doorman && Styles.Contains(style);
    internal static bool CanRepeat(Job job) => job is Job.Trickster or Job.Glider or Job.Scout;

    // 普通鼠也能配合，按总鼠数判断，不看技能名额。
    internal static bool FitsRatCount(Job job, int rats) =>
        rats > 1 || job is not (Job.Magician or Job.Puppeteer or Job.Packer);

    public static string Duty(Job job) => Vanguard.Contains(job) ? "duty.vanguard" : Rangers.Contains(job) ? "duty.ranger" :
        Support.Contains(job) ? "duty.support" : "duty.rat";

    public static Dictionary<ulong, Job> Rats(IReadOnlyList<ulong> ids, Func<int, int> pick,
        Func<Job, bool> enabled = null, int slots = 3, bool fill = false)
    {
        int limit = fill ? ids.Count : Math.Min(slots, ids.Count);
        var jobs = new List<Job>(ids.Count);
        if (limit <= 0)
            return Deal(ids, jobs, Job.None, pick);

        enabled ??= EnabledByDefault;
        bool Available(Job job) => enabled(job) && FitsRatCount(job, ids.Count);
        var vanguard = Vanguard.Where(Available).ToList();
        var rangers = Rangers.Where(Available).ToList();
        var support = Support.Where(Available).ToList();
        // 全员职业的人数不够发齐时，直接按职业等概率抽取，不优先任何职责。
        if (fill && ids.Count < vanguard.Count + rangers.Count + support.Count)
            return Deal(ids, vanguard.Concat(rangers).Concat(support).ToList(), Job.None, pick);

        var repeatable = fill
            ? vanguard.Concat(rangers).Where(CanRepeat).ToArray()
            : Array.Empty<Job>();
        var pool = new List<List<Job>>();
        if (limit == 1 && ids.Count > 1)
        {
            // 只有一个技能名额时仍有普通队友，按职业等概率抽。
            pool.Add(vanguard.Concat(rangers).Concat(support).ToList());
        }
        else
        {
            pool.Add(vanguard);
            pool.Add(support);
            // 单鼠和双名额优先游侠。只开游侠时照常轮抽。
            if (limit <= 2 && rangers.Count > 0 && (vanguard.Count > 0 || support.Count > 0))
                jobs.Add(Take(rangers, pick));
            else
                pool.Add(rangers);
        }

        // 先配队。每轮每组各出一名，不满一轮时均等抽组。
        while (jobs.Count < limit)
        {
            var round = pool.Where(group => group.Count > 0).Select(group => Take(group, pick)).ToList();
            if (round.Count == 0)
            {
                // 全员职业也先发完每职一份，再按轮补齐可重复的职业。
                if (repeatable.Length == 0)
                    break;
                round.AddRange(repeatable);
            }
            while (round.Count > 0 && jobs.Count < limit)
                jobs.Add(Take(round, pick));
        }

        return Deal(ids, jobs, Job.None, pick);
    }

    public static Dictionary<ulong, ChefStyle> Chefs(IReadOnlyList<ulong> ids, int rats, Func<int, int> pick, Func<ChefStyle, bool> enabled = null) =>
        Deal(ids, ChefPool(rats, enabled), ChefStyle.None, pick);

    internal static List<ChefStyle> ChefPool(int rats, Func<ChefStyle, bool> enabled)
    {
        enabled ??= EnabledByDefault;
        return Styles.Where(style => (style != ChefStyle.Shepherd || rats >= 2) && enabled(style)).ToList();
    }

    private static Dictionary<ulong, T> Deal<T>(IReadOnlyList<ulong> ids, List<T> pool, T ordinary, Func<int, int> pick)
    {
        if (pool.Count == 0)
            return ids.ToDictionary(id => id, _ => ordinary);

        // 普通身份一起洗牌，连接先后不决定谁能拿到限量职业或流派。
        while (pool.Count < ids.Count)
            pool.Add(ordinary);
        var result = new Dictionary<ulong, T>(ids.Count);
        foreach (ulong id in ids)
            result.Add(id, Take(pool, pick));
        return result;
    }

    internal static T Take<T>(List<T> pool, Func<int, int> pick)
    {
        int index = pool.Count == 1 ? 0 : pick(pool.Count);
        var value = pool[index];
        pool.RemoveAt(index);
        return value;
    }
}
