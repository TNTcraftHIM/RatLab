using System;
using System.Collections.Generic;

namespace RatLab.Advanced;

internal enum Assignment { Choice = 0, Balanced = 1 }

internal static class JobDraw
{
    internal static readonly Job[] Roles =
    {
        Job.Scout, Job.Trickster, Job.Fighter, Job.Glider, Job.Shaman, Job.Medium, Job.Swapper
    };

    internal static ChefStyle NextChef(ChefStyle style) => style switch
    {
        ChefStyle.Listen => ChefStyle.Scarecrow,
        ChefStyle.Scarecrow => ChefStyle.Hunt,
        _ => ChefStyle.Listen
    };

    internal static Job Next(Job job) => Roles[(Array.IndexOf(Roles, job) + 1) % Roles.Length];

    /// <summary>在首厨和副厨确定后，只为本局老鼠分配职业。pick 的上限不包含在取值内。</summary>
    public static Dictionary<ulong, Job> Distribute(IReadOnlyList<ulong> ratIds, Assignment mode,
        Func<ulong, Job> preferred, Func<int, int> pick)
    {
        var result = new Dictionary<ulong, Job>(ratIds.Count);
        if (mode == Assignment.Choice)
        {
            foreach (ulong id in ratIds)
            {
                var role = preferred(id);
                if (Array.IndexOf(Roles, role) < 0)
                    throw new ArgumentException("Expected a rat job.", nameof(preferred));
                result.Add(id, role);
            }
            return result;
        }
        if (mode != Assignment.Balanced)
            throw new ArgumentOutOfRangeException(nameof(mode));

        // 只抽取余数所需的职业。人数少于职业数时，抽取顺序本身已是公平分配。
        var roles = (Job[])Roles.Clone();
        ShuffleFirst(roles, ratIds.Count % roles.Length, pick);
        var deck = new Job[ratIds.Count];
        for (int i = 0; i < deck.Length; i++)
            deck[i] = roles[i % roles.Length];
        if (deck.Length >= roles.Length)
            ShuffleFirst(deck, deck.Length - 1, pick);
        for (int i = 0; i < deck.Length; i++)
            result.Add(ratIds[i], deck[i]);
        return result;
    }

    private static void ShuffleFirst(Job[] jobs, int count, Func<int, int> pick)
    {
        for (int i = 0; i < count; i++)
        {
            int remaining = jobs.Length - i;
            int offset = pick(remaining);
            if ((uint)offset >= (uint)remaining)
                throw new ArgumentOutOfRangeException(nameof(pick));
            (jobs[i], jobs[i + offset]) = (jobs[i + offset], jobs[i]);
        }
    }
}
