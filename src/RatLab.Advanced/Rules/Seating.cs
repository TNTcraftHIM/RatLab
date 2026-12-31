using System;
using System.Linq;

namespace RatLab.Advanced;

// 只用于房主抽签。所有客户端仍按原方案编号查同一张表。
[Flags]
internal enum FixedSites { None = 0, Walls = 1, Equipment = 2, Safe = 4 }

/// <summary>低三位是法阵点，接着九位是任务方案，第 12 位表示库房炉移入扩建。0 表示保留原位。</summary>
internal static class Seating
{
    private const int OvenInAnnex = 1 << 12;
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
        { EastBox,   BarBox,  20, 22, 26, 30, 35, 38 },
        { BarBox,    EastBox, 21, 23, 25, 28, 33, 38 },
        { DiningBox, BarBox,  19, 24, 26, 28, 34, 37 },
        { EastBox,   EastBox, 21, 22, 25, 29, 35, 37 },
        { BarBox,    BarBox,  19, 23, 26, 29, 35, 38 },
        { DiningBox, EastBox, 20, 24, 25, 30, 34, 38 },
        { EastBox,   BarBox,  19, 22, 26, 29, 34, 36 },
        { BarBox,    EastBox, 20, 23, 26, 28, 33, 37 },
        { DiningBox, BarBox,  21, 24, 25, 30, 33, 36 }
    };

    private static readonly int TableCount = Tables.GetLength(0);
    public static readonly int MainPlans = TableCount * Walls.GetLength(0);
    public static readonly int Plans = MainPlans * Sets.GetLength(0);

    // 按整组筛选。只有首组保留原电器和酒瓶；单独复原酒瓶会占用 20 号咖啡机的位置。
    private static readonly int[] Original = { 1 };
    private static readonly int[] AllSets = Enumerable.Range(1, Sets.GetLength(0)).ToArray();
    private static readonly int[] OriginalSafe = AllSets.Where(id => Sets[id - 1, 6] == 33).ToArray();

    private static int[] EligibleSets(FixedSites keep, bool longTableMoved = false, bool islandMoved = false)
    {
        var sets = (keep & FixedSites.Equipment) != 0 ? Original :
            (keep & FixedSites.Safe) != 0 ? OriginalSafe : AllSets;
        // 横摆长桌后 38 号的摔落方向不对，厨房岛台转向后 37 号的瓶底悬空。剔除整组，保留原编号。
        if (longTableMoved)
            sets = sets.Where(id => Sets[id - 1, 7] != 38).ToArray();
        if (islandMoved)
            sets = sets.Where(id => Sets[id - 1, 7] != 37).ToArray();
        return sets;
    }

    // 失重厅和打烊搬家共用迁桌位。东坡挡住 5 号烛台，高桌压在 6 号法阵上。
    private static bool Blocked(int site, bool eastRamp) => eastRamp && site is 5 or 6;

    internal static bool FitsMap(int layout, bool longTableMoved, bool islandMoved, bool eastRamp = false)
    {
        if (Blocked(Site(layout, 0), eastRamp))
            return false;
        int plan = Plan(layout);
        return plan == 0 || Array.IndexOf(EligibleSets(FixedSites.None, longTableMoved, islandMoved),
            (plan - 1) / MainPlans + 1) >= 0;
    }

    private static int WallCount(FixedSites keep) => (keep & FixedSites.Walls) != 0 ? 1 : Walls.GetLength(0);

    internal static int Count(FixedSites keep) => TableCount * WallCount(keep) * EligibleSets(keep).Length;

    public static int Compose(int altar, int plan) => (plan << 3) | altar;

    public static bool AnnexOven(int layout) => (layout & OvenInAnnex) != 0;
    public static int SetOven(int layout, bool annex) => annex ? layout | OvenInAnnex : layout & ~OvenInAnnex;
    public static int Plan(int layout) => (layout & ~OvenInAnnex) >> 3;

    public static int Site(int layout, int index)
    {
        if (index == 0)
            return layout & 7;
        int plan = Plan(layout);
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

    public static bool Valid(int layout)
    {
        int plan = Plan(layout);
        return (layout & 7) <= Altars && plan >= (AnnexOven(layout) ? 1 : 0) && plan <= Plans;
    }

    public static bool RingMoved(int previous, int next) =>
        Site(previous, 3) != Site(next, 3);

    public static bool Uses(int layout, int site)
    {
        for (int i = 0; i < Objects; i++)
            if (Site(layout, i) == site)
                return true;
        return false;
    }

    public static int Draw(bool goals, bool ritual, int previous, Func<int, int> pick,
        bool storageCage = false, FixedSites keep = FixedSites.None, bool longTableMoved = false,
        bool annexOven = false, bool islandMoved = false, bool eastRamp = false)
    {
        int Choose(int count, int last, int cage = 0, bool avoidRamp = false)
        {
            bool Free(int id) => id != last && id != cage && !Blocked(id, avoidRamp);
            int choices = 0;
            for (int i = 1; i <= count; i++)
                if (Free(i))
                    choices++;
            int choice = pick(choices);
            for (int i = 1; i <= count; i++)
                if (Free(i) && choice-- == 0)
                    return i;
            throw new ArgumentOutOfRangeException(nameof(pick));
        }

        // 法阵原位就是 1 号茶几。3 号点与储藏室鼠笼共用一条通道。
        int altar = ritual ? Choose(Altars, Math.Max(1, Site(previous, 0)), storageCage ? 3 : 0, eastRamp) : 0;
        if (!goals)
            return Compose(altar, 0);
        // 先排除上局桌面，再按原顺序选墙面和配套组。缩小范围后上局组可能已经不在池里。
        int lastPlan = Plan(previous);
        int lastTable = lastPlan == 0 ? 0 : (lastPlan - 1) % TableCount + 1;
        int lastSet = lastPlan == 0 ? 0 : (lastPlan - 1) / MainPlans + 1;
        var sets = EligibleSets(keep, longTableMoved, islandMoved);
        int table = Choose(TableCount, lastTable);
        int walls = WallCount(keep);
        int wall = walls == 1 ? 0 : pick(walls);
        int set = sets.Length == 1 ? sets[0] : sets[Choose(sets.Length, Array.IndexOf(sets, lastSet) + 1) - 1];
        int plan = table + wall * TableCount + (set - 1) * MainPlans;
        // 独立抽签。同一套桌面和电器仍可配原库或新增库，固定设备时不消耗一次抽签。
        bool moveOven = annexOven && (keep & FixedSites.Equipment) == 0 && pick(2) == 1;
        return SetOven(Compose(altar, plan), moveOven);
    }
}
