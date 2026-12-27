using System;
using System.Collections.Generic;

namespace RatLab.Advanced;

/// <summary>低三位是法阵点，其余位是整套任务的方案编号。两项各自用 0 表示保留原位。</summary>
internal static class Seating
{
    public const int Altars = 6;
    public const int Plans = 8;
    public const int Objects = 5;

    // 每行依次为铃、电话、戒指、电脑。只抽整行，避免单独可用的点组合后互相遮挡。
    // 保留原站点编号。厨房中岛和出酒台的封闭下层（11、13）不能从外侧进入。
    private static readonly int[,] Stations =
    {
        { 0, 0, 0, 0 },
        { 7, 8, 9, 14 },
        { 8, 10, 12, 14 },
        { 10, 7, 9, 14 },
        { 7, 9, 12, 14 },
        { 9, 8, 12, 14 },
        { 12, 10, 9, 14 },
        { 8, 7, 12, 14 },
        { 10, 8, 9, 14 }
    };

    public static int Compose(int altar, int plan) => (plan << 3) | altar;

    public static int Site(int layout, int index) =>
        index == 0 ? layout & 7 : Stations[layout >> 3, index - 1];

    public static bool Valid(int layout) =>
        layout >= 0 && (layout & 7) <= Altars && (layout >> 3) <= Plans;

    public static bool RingMoved(int previous, int next) =>
        Site(previous, 3) != Site(next, 3);

    public static bool Uses(int layout, int site)
    {
        for (int i = 0; i < Objects; i++)
            if (Site(layout, i) == site)
                return true;
        return false;
    }

    public static int Draw(bool goals, bool ritual, int previous, Func<int, int> pick, bool storageCage = false)
    {
        int Choose(int count, int last, int blocked = 0)
        {
            var choices = new List<int>(count);
            for (int i = 1; i <= count; i++)
                if (i != last && i != blocked)
                    choices.Add(i);
            return choices[pick(choices.Count)];
        }

        // 法阵原位就是 1 号茶几。3 号点与储藏室鼠笼共用一条通道。
        int altar = ritual ? Choose(Altars, Math.Max(1, Site(previous, 0)), storageCage ? 3 : 0) : 0;
        int plan = goals ? Choose(Plans, previous >> 3) : 0;
        return Compose(altar, plan);
    }
}
