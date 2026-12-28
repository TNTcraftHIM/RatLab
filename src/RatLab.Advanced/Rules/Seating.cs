using System;
using System.Collections.Generic;

namespace RatLab.Advanced;

/// <summary>低三位是法阵点，其余位是整套任务的方案编号。两项各自用 0 表示保留原位。</summary>
internal static class Seating
{
    public const int Altars = 6;
    public const int Objects = 7;
    public const int DiningAlarm = 15;
    public const int EastBox = 16;

    // 铃、电话、戒指、电脑仍按整行抽。11、13 号是封闭的下层柜。
    private static readonly int[,] Tables =
    {
        { 7, 8, 9, 14 },
        { 8, 10, 12, 14 },
        { 10, 7, 9, 14 },
        { 7, 9, 12, 14 },
        { 9, 8, 12, 14 },
        { 12, 10, 9, 14 },
        { 8, 7, 12, 14 },
        { 10, 8, 9, 14 }
    };

    // 每组沿用相同的八套桌面。前八案保留警报器和接线盒的原位（17、18）。
    private static readonly int[,] Walls =
    {
        { 17, 18 },
        { DiningAlarm, 18 },
        { 17, EastBox },
        { DiningAlarm, EastBox }
    };

    private static readonly int TableCount = Tables.GetLength(0);
    public static readonly int Plans = TableCount * Walls.GetLength(0);

    public static int Compose(int altar, int plan) => (plan << 3) | altar;

    public static int Site(int layout, int index)
    {
        if (index == 0)
            return layout & 7;
        int plan = layout >> 3;
        if (plan == 0)
            return 0;
        return index <= 4 ? Tables[(plan - 1) % TableCount, index - 1] : Walls[(plan - 1) / TableCount, index - 5];
    }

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
        // 即使墙上机关换了，也不重复上局的桌面。四种墙面搭配与桌面、法阵独立抽取。
        int lastPlan = previous >> 3;
        int lastTable = lastPlan == 0 ? 0 : (lastPlan - 1) % TableCount + 1;
        int plan = goals ? Choose(TableCount, lastTable) + pick(Walls.GetLength(0)) * TableCount : 0;
        return Compose(altar, plan);
    }
}
