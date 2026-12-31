using System;
using System.Collections.Generic;
using System.Linq;
using RatLab.API;

namespace RatLab.Advanced;

// 抽签只看这几项。
internal readonly struct RoleCard
{
    internal RoleCard(Job job, RoleDuty duty, int minRats = 1, bool repeatable = false)
    {
        Job = job;
        Duty = duty;
        MinRats = minRats;
        Repeatable = repeatable;
    }

    internal readonly Job Job;
    internal readonly RoleDuty Duty;
    internal readonly int MinRats;
    internal readonly bool Repeatable;
}

internal static class JobDraw
{
    // 还没搬的自带职业。搬完一个删一行，登记表里写着同样的几项。
    private static readonly RoleCard[] Unported =
    {
        new(Job.Trickster, RoleDuty.Vanguard, repeatable: true), new(Job.Fighter, RoleDuty.Vanguard),
        new(Job.Puppeteer, RoleDuty.Vanguard, minRats: 2),
        new(Job.Scout, RoleDuty.Ranger, repeatable: true), new(Job.Glider, RoleDuty.Ranger, repeatable: true),
        new(Job.Wildcard, RoleDuty.Ranger), new(Job.Wisp, RoleDuty.Ranger),
        new(Job.Medium, RoleDuty.Support), new(Job.Magician, RoleDuty.Support, minRats: 2), new(Job.Tarot, RoleDuty.Support)
    };
    private static readonly (ChefStyle Style, int MinRats)[] UnportedStyles =
    {
        (ChefStyle.Listen, 1), (ChefStyle.Scarecrow, 1), (ChefStyle.Cloak, 1), (ChefStyle.Shepherd, 3), (ChefStyle.Hunter, 1),
        (ChefStyle.Gunslinger, 1), (ChefStyle.Exile, 1), (ChefStyle.Gambler, 1)
    };
    private static readonly Dictionary<Job, RoleCard> Cards = new();
    private static readonly Dictionary<ChefStyle, int> StyleRats = new();

    static JobDraw() => Register(Array.Empty<RoleCard>(), Array.Empty<(ChefStyle, int)>());

    // 登记名单每次变了都整份交来。
    internal static void Register(IEnumerable<RoleCard> rats, IEnumerable<(ChefStyle Style, int MinRats)> chefs)
    {
        Cards.Clear();
        foreach (var card in Unported.Concat(rats))
            Cards.Add(card.Job, card);
        // 先锋、游侠、支援各排在一起，名单和设置页都按这个顺序。
        Roles = Cards.Values.OrderBy(card => card.Duty).Select(card => card.Job).ToArray();
        StyleRats.Clear();
        foreach (var (style, minRats) in UnportedStyles.Concat(chefs))
            StyleRats.Add(style, minRats);
        Styles = StyleRats.Keys.ToArray();
    }

    internal static IReadOnlyList<Job> Roles { get; private set; }
    internal static IReadOnlyList<ChefStyle> Styles { get; private set; }
    internal static bool EnabledByDefault(Job job) => Cards.ContainsKey(job);
    internal static bool EnabledByDefault(ChefStyle style) => StyleRats.ContainsKey(style);
    internal static bool CanRepeat(Job job) => Cards.TryGetValue(job, out var card) && card.Repeatable;

    // 普通鼠也能配合，按总鼠数判断，不看技能名额。
    internal static bool FitsRatCount(Job job, int rats) => !Cards.TryGetValue(job, out var card) || rats >= card.MinRats;

    public static string Duty(Job job) => !Cards.TryGetValue(job, out var card) ? "duty.rat" : card.Duty switch
    {
        RoleDuty.Vanguard => "duty.vanguard",
        RoleDuty.Ranger => "duty.ranger",
        _ => "duty.support"
    };

    public static Dictionary<ulong, Job> Rats(IReadOnlyList<ulong> ids, Func<int, int> pick,
        Func<Job, bool> enabled = null, int slots = 3, bool fill = false)
    {
        int limit = fill ? ids.Count : Math.Min(slots, ids.Count);
        var jobs = new List<Job>(ids.Count);
        if (limit <= 0)
            return Deal(ids, jobs, Job.None, pick);

        enabled ??= EnabledByDefault;
        bool Available(Job job) => enabled(job) && FitsRatCount(job, ids.Count);
        List<Job> Group(RoleDuty duty) => Roles.Where(job => Cards[job].Duty == duty && Available(job)).ToList();
        var vanguard = Group(RoleDuty.Vanguard);
        var rangers = Group(RoleDuty.Ranger);
        var support = Group(RoleDuty.Support);
        // 全员职业的人数不够发齐时，直接按职业等概率抽取，不优先任何职责。
        if (fill && ids.Count < vanguard.Count + rangers.Count + support.Count)
            return Deal(ids, vanguard.Concat(rangers).Concat(support).ToList(), Job.None, pick);

        var repeatable = fill
            ? vanguard.Concat(rangers).Concat(support).Where(CanRepeat).ToArray()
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
        // 初抽和备选都按开局鼠数计算，普通鼠也算。中途离队不改派。
        // 最少鼠数写 1 就是不限，厨师独自开局也照样发。
        return Styles.Where(style => Math.Max(rats, 1) >= StyleRats[style] && enabled(style)).ToList();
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
