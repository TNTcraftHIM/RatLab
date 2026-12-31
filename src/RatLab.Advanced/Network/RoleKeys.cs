using System;
using System.Collections.Generic;
using RatLab.API;

namespace RatLab.Advanced;

// 职业在本机的编号和线上散列的对照。0 是没有职业，也用来表示不认识。
internal static class RoleKeys
{
    private static readonly Dictionary<ulong, Job> Jobs = new();
    private static readonly Dictionary<ulong, ChefStyle> Styles = new();
    private static readonly Dictionary<Job, ulong> JobKeys = new();
    private static readonly Dictionary<ChefStyle, ulong> StyleKeys = new();

    // 还没搬的自带职业没有登记表，编号照搬完以后的写法「插件 GUID.职业名」。
    static RoleKeys()
    {
        foreach (Job job in Enum.GetValues(typeof(Job)))
            // 百变鼠只在房主那边抽签，本人收到的是当前那一招。
            if (job is not (Advanced.Job.None or Advanced.Job.Chef or Advanced.Job.Ghost or Advanced.Job.Wildcard))
                Add(Role.Hash("ratlab.advanced." + job.ToString().ToLowerInvariant()), job);
        foreach (ChefStyle style in Enum.GetValues(typeof(ChefStyle)))
            if (style != ChefStyle.None)
                Add(Role.Hash("ratlab.advanced." + style.ToString().ToLowerInvariant()), style);
    }

    internal static void Add(ulong key, Job job)
    {
        Jobs[key] = job;
        JobKeys[job] = key;
    }

    internal static void Add(ulong key, ChefStyle style)
    {
        Styles[key] = style;
        StyleKeys[style] = key;
    }

    internal static ulong Of(Job job) => JobKeys.TryGetValue(job, out ulong key) ? key : 0;
    internal static ulong Of(ChefStyle style) => StyleKeys.TryGetValue(style, out ulong key) ? key : 0;
    internal static Job Job(ulong key) => Jobs.TryGetValue(key, out var job) ? job : Advanced.Job.None;
    internal static ChefStyle Style(ulong key) => Styles.TryGetValue(key, out var style) ? style : ChefStyle.None;
}
