using RatLab.Advanced;

namespace RatLab.Practice;

internal enum Course
{
    Sprint = 1, Escape, Rescue, Capture, Sudoku, Listening, ClosingTime, Dodge, Flight, Spirit,
    Thunder, Layout, Swap, RescueRelay, TwinOvens, PrepCounter, Wildcard, PuppetAlly, PuppetCorpse, Cloak,
    Struggle, Traps, Computer, Toilets, Branch, Tubes, Annex, Doors, Escort, Remix, Wisp, Ring, LockTrap
}

internal enum TaskLesson { None, Candles, CoffeeReturn, LastCall }
internal enum ChefTrial { None, Exile, Portals, Duel, Orders }

internal static class TrainingRules
{
    internal const string Shortcuts = "1234567890-=XJKPBUINOM,./[];'`";
    public static bool Ready(bool host, bool localTransport, bool practice, int participants, bool inGame)
        => host && localTransport && practice && participants == 1 && inGame;

    internal static bool SelectHub(string[] args)
    {
        bool Has(string flag) => System.Array.IndexOf(args, flag) >= 0;
        return Has("-ratlab-practice") && (Has("-ratlab-verify") ? Has("-ratlab-hub-check") : Has("-ratlab-hub"));
    }

    // 旧试验保留隔离自检，练习快捷方式不能开启。
    internal static TaskLesson SelectTask(string[] args)
    {
        bool Has(string flag) => System.Array.IndexOf(args, flag) >= 0;
        if (!Has("-ratlab-verify") || Has("-ratlab-template") || Has("-ratlab-hub-check"))
            return TaskLesson.None;
        if (Has("-ratlab-candles-check"))
            return TaskLesson.Candles;
        if (Has("-ratlab-coffee-return-check"))
            return TaskLesson.CoffeeReturn;
        return Has("-ratlab-last-call-check") ? TaskLesson.LastCall : TaskLesson.None;
    }

    // 不抢占专用任务和模板的入口。独立实验共用普通餐厅的鼠视角，不向 30 项菜单插课。
    internal static ChefTrial SelectTrial(string[] args)
    {
        bool Has(string flag) => System.Array.IndexOf(args, flag) >= 0;
        if (Has("-ratlab-template") || SelectTask(args) != TaskLesson.None)
            return ChefTrial.None;
        string suffix = Has("-ratlab-verify") ? "-check" : "";
        if (Has("-ratlab-exile" + suffix))
            return ChefTrial.Exile;
        if (Has("-ratlab-verify") && !Has("-ratlab-hub-check") && Has("-ratlab-portals-check"))
            return ChefTrial.Portals;
        if (Has("-ratlab-duel" + suffix))
            return ChefTrial.Duel;
        return Has("-ratlab-orders" + suffix) ? ChefTrial.Orders : ChefTrial.None;
    }

    internal static bool SelectNorthSouth(string[] args)
    {
        bool Has(string flag) => System.Array.IndexOf(args, flag) >= 0;
        if (Has("-ratlab-template") || SelectTask(args) != TaskLesson.None || SelectTrial(args) != ChefTrial.None)
            return false;
        return Has("-ratlab-verify")
            ? Has("-ratlab-remix-check") && Has("-ratlab-remix-northsouth-only") &&
                !Has("-ratlab-remix-mouse-only") && !Has("-ratlab-remix-views-only")
            : Has("-ratlab-northsouth");
    }

    internal static bool SelectDive(string[] args)
    {
        bool Has(string flag) => System.Array.IndexOf(args, flag) >= 0;
        if (Has("-ratlab-template") || SelectTask(args) != TaskLesson.None || SelectTrial(args) != ChefTrial.None ||
            SelectNorthSouth(args))
            return false;
        return Has("-ratlab-verify") ? Has("-ratlab-dive-check") : Has("-ratlab-dive");
    }

    internal static bool SelectPhoneRelay(string[] args)
    {
        bool Has(string flag) => System.Array.IndexOf(args, flag) >= 0;
        return Has("-ratlab-practice") && !Has("-ratlab-reorder") && !SelectHub(args) && !Has("-ratlab-template") &&
            SelectTask(args) == TaskLesson.None && SelectTrial(args) == ChefTrial.None &&
            !SelectNorthSouth(args) && !SelectDive(args) &&
            Has(Has("-ratlab-verify") ? "-ratlab-phone-relay-check" : "-ratlab-phone-relay");
    }

    public static int PuzzleDigit(int x, int y) => 1 + (x + 3 * y + y / 3 + 1) % 9;

    // 借用两个原案的空台面。只改本课的盒位，巡览抽到同一行仍按原表摆放。
    internal static int RingLayout(bool kitchen) => Seating.Compose(0, kitchen ? 5 : 1);

    internal static int RingSite(Course course, int layout)
    {
        if (course == Course.Ring)
        {
            if (layout == RingLayout(false))
                return 10;
            if (layout == RingLayout(true))
                return 7;
        }
        return Seating.Site(layout, 3);
    }

    public static bool KitchenCourse(Course course) => course is Course.TwinOvens or Course.PrepCounter;
    public static bool PuppetCourse(Course course) => course is Course.PuppetAlly or Course.PuppetCorpse;
    public static bool HunterCourse(Course course, ChefStyle style) =>
        course == Course.Listening && style is ChefStyle.Shepherd or ChefStyle.Hunter;
    public static bool ChefCourse(Course course) =>
        course is Course.Capture or Course.Listening or Course.ClosingTime or Course.PrepCounter or Course.Traps or Course.LockTrap;
    public static ChefStyle NextStyle(ChefStyle style) => style switch
    {
        ChefStyle.Listen => ChefStyle.Scarecrow,
        ChefStyle.Scarecrow => ChefStyle.Cloak,
        ChefStyle.Cloak => ChefStyle.Shepherd,
        ChefStyle.Shepherd => ChefStyle.Hunter,
        _ => ChefStyle.Listen
    };

    public static bool InCage(Course course, int mouse)
        => (course is Course.Rescue or Course.Wisp && (mouse == 1 || mouse == 2)) ||
           (course == Course.LockTrap && mouse > 0) ||
           (course == Course.RescueRelay && mouse < 3) ||
           (course is Course.Sudoku or Course.Swap && mouse == 0);
}

// 一只笼外陪练来回跑，按 F 的时机决定你要跑多远才能折返开门。
internal sealed class RescueRelay
{
    public const float Seconds = 10f;
    public float Elapsed { get; private set; }
    public bool Traded { get; private set; }
    public bool Won { get; private set; }
    public bool Finished => Won || Elapsed >= Seconds;

    public void Tick(float delta, bool playerOutside, bool helperInside, bool doorOpen)
    {
        if (Finished || delta <= 0)
            return;
        Elapsed = System.Math.Min(Seconds, Elapsed + delta);
        if (Elapsed >= Seconds)
            return;
        if (playerOutside && helperInside && !doorOpen)
            Traded = true;
        Won = Traded && doorOpen && playerOutside && !helperInside;
    }
}

internal sealed class ClosingTime
{
    public const int Seconds = 60;
    public const int Goal = 3;
    public int Secured { get; private set; }
    public float Elapsed { get; private set; }
    public bool Won => Secured >= Goal;
    public bool Finished => Won || Elapsed >= Seconds;
    public void Tick(float delta, int held)
    {
        if (Finished || delta <= 0)
            return;
        Elapsed = System.Math.Min(Seconds, Elapsed + delta);
        Secured = held;
    }
}
