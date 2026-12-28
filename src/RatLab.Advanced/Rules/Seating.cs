using System;

namespace RatLab.Advanced;

/// <summary>低三位是法阵点，其余位是整套任务的方案编号。两项各自用 0 表示保留原位。</summary>
internal static class Seating
{
    public const int Altars = 6;
    public const int Objects = 13;
    public const int DiningAlarm = 15;
    public const int EastBox = 16;
    public const int BarBox = 31;
    public const int DiningBox = 32;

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

    // 每行沿用原来的 32 套主表。接线盒在 18 号时不动，原来换到东墙的方案
    // 按警报器位置选择前两列之一。餐厅两件机关不能挤在一起，货架也只能摆一件。
    // 20 号咖啡机占用 36 号酒瓶摔落处。后六列依次为咖啡机、安眠药、电视、录像带、保险箱、酒瓶。
    private static readonly int[,] Sets =
    {
        { EastBox,   EastBox, 19, 22, 25, 28, 33, 36 },
        { BarBox,    BarBox,  20, 23, 25, 29, 35, 37 },
        { DiningBox, EastBox, 21, 24, 26, 30, 34, 36 },
        { EastBox,   BarBox,  20, 22, 26, 30, 35, 37 },
        { BarBox,    EastBox, 21, 23, 25, 28, 33, 36 },
        { DiningBox, BarBox,  19, 24, 26, 28, 34, 37 },
        { EastBox,   EastBox, 21, 22, 25, 29, 35, 37 },
        { BarBox,    BarBox,  19, 23, 26, 29, 35, 36 },
        { DiningBox, EastBox, 20, 24, 25, 30, 34, 37 },
        { EastBox,   BarBox,  19, 22, 26, 29, 34, 36 },
        { BarBox,    EastBox, 20, 23, 26, 28, 33, 37 },
        { DiningBox, BarBox,  21, 24, 25, 30, 33, 36 }
    };

    private static readonly int TableCount = Tables.GetLength(0);
    public static readonly int MainPlans = TableCount * Walls.GetLength(0);
    public static readonly int Plans = MainPlans * Sets.GetLength(0);

    public static int Compose(int altar, int plan) => (plan << 3) | altar;

    public static int Site(int layout, int index)
    {
        if (index == 0)
            return layout & 7;
        int plan = layout >> 3;
        if (plan == 0)
            return 0;
        if (index <= 4)
            return Tables[(plan - 1) % TableCount, index - 1];
        int set = (plan - 1) / MainPlans;
        if (index >= 7)
            return Sets[set, index - 5];
        int wall = (plan - 1) % MainPlans / TableCount;
        int site = Walls[wall, index - 5];
        return site == EastBox ? Sets[set, Walls[wall, 0] == DiningAlarm ? 1 : 0] : site;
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
            int choices = count;
            if (last > 0)
                choices--;
            if (blocked > 0 && blocked != last)
                choices--;
            int choice = pick(choices);
            for (int i = 1; i <= count; i++)
                if (i != last && i != blocked && choice-- == 0)
                    return i;
            throw new ArgumentOutOfRangeException(nameof(pick));
        }

        // 法阵原位就是 1 号茶几。3 号点与储藏室鼠笼共用一条通道。
        int altar = ritual ? Choose(Altars, Math.Max(1, Site(previous, 0)), storageCage ? 3 : 0) : 0;
        // 桌面和整组附属物都避开上一局。墙面保留原来四种选择。
        int lastPlan = previous >> 3;
        int lastTable = lastPlan == 0 ? 0 : (lastPlan - 1) % TableCount + 1;
        int lastSet = lastPlan == 0 ? 0 : (lastPlan - 1) / MainPlans + 1;
        int plan = goals ? Choose(TableCount, lastTable) + pick(Walls.GetLength(0)) * TableCount +
            (Choose(Sets.GetLength(0), lastSet) - 1) * MainPlans : 0;
        return Compose(altar, plan);
    }
}
