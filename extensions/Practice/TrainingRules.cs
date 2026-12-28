using RatLab.Advanced;

namespace RatLab.Practice;

internal enum Course
{
    Sprint = 1, Escape, Rescue, Capture, Sudoku, Listening, ClosingTime, Dodge, Flight, Spirit,
    Thunder, Layout, Swap, RescueRelay, TwinOvens, PrepCounter, Wildcard, PuppetAlly, PuppetCorpse, Cloak,
    Strongman, Traps, Computer, Toilets, Branch, Tubes, Annex, Doors, Escort, Remix
}

internal enum PracticeBall { Live, Corpse, Poison, Gun, Cheese }
internal enum TaskLesson { None, Candles, CoffeeReturn, LastCall }

internal static class TrainingRules
{
    internal const string Shortcuts = "1234567890-=XJKPBUINOM,./[];'`";
    public static bool Ready(bool host, bool localTransport, bool practice, int participants, bool inGame)
        => host && localTransport && practice && participants == 1 && inGame;

    // 专用任务只在启动时选一次。验证入口只认对应的 -check，普通入口不注册自检补丁。
    internal static TaskLesson SelectTask(string[] args)
    {
        bool Has(string flag) => System.Array.IndexOf(args, flag) >= 0;
        if (Has("-ratlab-template"))
            return TaskLesson.None;
        string suffix = Has("-ratlab-verify") ? "-check" : "";
        if (Has("-ratlab-candles" + suffix))
            return TaskLesson.Candles;
        if (Has("-ratlab-coffee-return" + suffix))
            return TaskLesson.CoffeeReturn;
        return Has("-ratlab-last-call" + suffix) ? TaskLesson.LastCall : TaskLesson.None;
    }

    public static int PuzzleDigit(int x, int y) => 1 + (x + 3 * y + y / 3 + 1) % 9;
    public static bool KitchenCourse(Course course) => course is Course.TwinOvens or Course.PrepCounter;
    public static bool PuppetCourse(Course course) => course is Course.PuppetAlly or Course.PuppetCorpse;
    public static bool HunterCourse(Course course, ChefStyle style) =>
        course == Course.Listening && style is ChefStyle.Bowler or ChefStyle.Shepherd or ChefStyle.Hunter;
    public static PracticeBall NextBall(PracticeBall ball) => ball switch
    {
        PracticeBall.Live => PracticeBall.Corpse,
        PracticeBall.Corpse => PracticeBall.Poison,
        PracticeBall.Poison => PracticeBall.Gun,
        PracticeBall.Gun => PracticeBall.Cheese,
        _ => PracticeBall.Live
    };
    public static bool ChefCourse(Course course) =>
        course is Course.Capture or Course.Listening or Course.ClosingTime or Course.PrepCounter or Course.Traps;
    public static ChefStyle NextStyle(ChefStyle style) => style switch
    {
        ChefStyle.Listen => ChefStyle.Scarecrow,
        ChefStyle.Scarecrow => ChefStyle.Cloak,
        ChefStyle.Cloak => ChefStyle.Shepherd,
        ChefStyle.Shepherd => ChefStyle.Bowler,
        ChefStyle.Bowler => ChefStyle.Hunter,
        _ => ChefStyle.Listen
    };

    public static bool InCage(Course course, int mouse)
        => (course == Course.Rescue && (mouse == 1 || mouse == 2)) ||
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
