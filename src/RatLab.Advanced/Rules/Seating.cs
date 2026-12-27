using System;
using System.Collections.Generic;

namespace RatLab.Advanced;

/// <summary>五个位置字段依次代表法阵、铃、电话、戒指、电脑，0 保留原位。方案与本局任务清单无关。</summary>
internal static class Seating
{
    public const int Sites = 6;
    public const int Objects = 5;
    public static int Site(int layout, int index) => (layout >> (3 * index)) & 7;

    public static bool ReturnRing(int previous, int next) =>
        Site(previous, 3) != 0 && Site(next, 3) == 0;

    public static bool Uses(int layout, int site)
    {
        for (int i = 0; i < Objects; i++)
            if (Site(layout, i) == site)
                return true;
        return false;
    }

    public static bool Valid(int layout)
    {
        if (layout < 0 || (layout >> (Objects * 3)) != 0)
            return false;
        int seen = 0;
        for (int i = 0; i < Objects; i++)
        {
            int site = Site(layout, i);
            if (site == 0 && i > 0)
                continue;
            if (site == 0)
                site = 1;
            if (site > Sites || (seen & (1 << site)) != 0)
                return false;
            seen |= 1 << site;
        }
        return true;
    }

    public static int Draw(bool goals, bool ritual, int previous, Func<int, int> pick, bool storageCage = false)
    {
        var free = new List<int> { 1, 2, 3, 4, 5, 6 };
        if (storageCage)
            free.Remove(3);
        int layout = 0;
        if (ritual)
        {
            // 避免连续两局在同一个位置出现。1 是办公室旧茶几。
            int last = Site(previous, 0);
            if (last == 0)
                last = 1;
            bool removed = free.Remove(last);
            layout = free[pick(free.Count)];
            if (removed)
                free.Add(last);
        }
        free.Remove(ritual ? layout : 1);
        if (goals)
            for (int i = 1; i < Objects; i++)
            {
                int slot = pick(free.Count);
                layout |= free[slot] << (3 * i);
                free.RemoveAt(slot);
            }
        return layout;
    }
}
