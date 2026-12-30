using System;
using RatLab.Advanced;
using RatLab.API;
using RatLab.Rooms;

namespace RatLab.Practice;

internal sealed class PracticeEntry
{
    private readonly Func<string> _title;
    private readonly Func<bool> _enter;
    private readonly string _goal;
    internal readonly Func<bool> Matches;
    internal string Id { get; }
    internal int ReorderChoice { get; }
    internal string Title => _title();
    internal string MenuTitle => Id == "exile-mix" ? PracticeCatalog.Copy["title.exile-mix"] : Title;
    internal string Goal => PracticeCatalog.Copy[_goal];
    internal bool IsCurrent => PracticeCatalog.Current == this;

    internal PracticeEntry(string id, Func<string> title, Func<bool> matches, Func<bool> enter)
    {
        Id = id;
        _goal = "goal." + id;
        _title = title;
        Matches = matches;
        _enter = enter;
    }

    internal PracticeEntry(string id, int choice)
        : this(id, () => PracticeCatalog.Copy["title." + id], () => NativeReorder.Active && ReorderLab.Choice == choice, null)
    {
        ReorderChoice = choice;
    }

    // 整张餐厅和戒指课要换场，普通课程仍在本场切换。
    internal bool Enter()
    {
        if (!Room.Ready)
            return false;
        return Room.NeedsReload(this) ? Room.ChangeMap(this) : _enter() && IsCurrent;
    }
}

internal static class PracticeCatalog
{
    internal static readonly TextTable Copy = new(typeof(PracticeCatalog), "catalog");
    private static readonly PracticeEntry CustomMap = Drawing("practice", "Practice");
    private static readonly Random ExileDraw = new();
    internal static readonly PracticeEntry Ring = Basic("ring", Course.Ring);

    private static readonly (string Name, PracticeEntry[] Items)[] Groups =
    {
        ("group.new", new[]
        {
            Trial("duel", ChefTrial.Duel),
            Drill("dive", () => PracticeHud.Copy["trial.dive"], () => Room.Dive, Room.StartDive),
            Drill("exile-mix", ExileTitle, () => Room.RandomExile, () =>
                Room.StartTrial(ExileDraw.Next(2) == 0 ? ChefTrial.Exile : ChefTrial.Orders, randomExile: true)),
            Trial("exile", ChefTrial.Exile),
            Trial("orders", ChefTrial.Orders)
        }),
        ("group.rats", new[]
        {
            Basic("wisp", Course.Wisp),
            Basic("sprint", Course.Sprint),
            Trick("mirror-swap", TrickMode.MirrorSwap),
            Trick("decoy-burst", TrickMode.DecoyBurst),
            Basic("flight", Course.Flight),
            Basic("escape", Course.Escape),
            Basic("rescue", Course.Rescue),
            Basic("spirit", Course.Spirit),
            Basic("thunder", Course.Thunder),
            Basic("wildcard", Course.Wildcard),
            Basic("puppetally", Course.PuppetAlly),
            Basic("puppetcorpse", Course.PuppetCorpse)
        }),
        ("group.chefs", new[]
        {
            Chef("listen", ChefStyle.Listen),
            Chef("warden", ChefStyle.Scarecrow),
            Chef("cloak-chef", ChefStyle.Cloak),
            Chef("shepherd", ChefStyle.Shepherd),
            Chef("hunter", ChefStyle.Hunter),
            Basic("cloak", Course.Cloak)
        }),
        ("group.capture", new[]
        {
            Basic("swap", Course.Swap),
            Basic("rescuerelay", Course.RescueRelay),
            Basic("capture", Course.Capture),
            Basic("escort", Course.Escort),
            Basic("struggle", Course.Struggle),
            Basic("closingtime", Course.ClosingTime),
            Basic("sudoku", Course.Sudoku)
        }),
        ("group.tasks", new[]
        {
            Basic("twinovens", Course.TwinOvens),
            Basic("toilets", Course.Toilets),
            Basic("computer", Course.Computer),
            Basic("layout", Course.Layout),
            Drill("phone-relay", Title("phone-relay"), () => PhoneRelay.Active, Room.StartPhoneRelay),
            Ring
        }),
        ("group.field", new[]
        {
            Basic("dodge", Course.Dodge),
            Basic("traps", Course.Traps),
            Basic("prepcounter", Course.PrepCounter),
            Basic("tubes", Course.Tubes),
            Drill("branch", () => Copy["title.branch"],
                () => Room.Current == Course.Branch && string.IsNullOrEmpty(BranchLab.Plan?.LayoutName), BranchLab.Next),
            Basic("lock-trap", Course.LockTrap)
        }),
        ("group.restaurant", new[]
        {
            new PracticeEntry("reorder-back", 1),
            new PracticeEntry("reorder-front", 2),
            new PracticeEntry("reorder-both", 3),
            new PracticeEntry("reorder-four", 4),
            new PracticeEntry("reorder-pantry", 5),
            new PracticeEntry("reorder-north", 6),
            new PracticeEntry("reorder-south", 7),
            new PracticeEntry("reorder-tables", 8),
            new PracticeEntry("reorder-cross", 9),
            new PracticeEntry("reorder-delivery", ReorderLab.Delivery)
        }),
        ("group.annex", new[]
        {
            Annex("annex-stock", 0, "annex.stock"),
            Annex("annex-office", 1, "annex.office"),
            Annex("sorting", 2, "annex.sorting"),
            Annex("storage-turn", 3, "annex.rotated-stock"),
            Annex("office-turn", 4, "annex.rotated-office"),
            Drawing("quayside", "Quayside"),
            Drawing("twinlocks", "TwinLocks"),
            Drawing("switchback", "Switchback"),
            Drawing("screenedhatch", "ScreenedHatch"),
            Drawing("splitdining", "SplitDining"),
            CustomMap
        }),
        ("group.remix", new[]
        {
            Remix("staggered", 0, "remix.staggered"),
            Remix("parallel", 1, "remix.parallel"),
            Remix("opposite", 2, "remix.opposite"),
            Remix("remix-stock", 3, "remix.stock"),
            Remix("doubleloop", NativeRemix.DoubleLoop, "remix.double"),
            Remix("mousepassage", NativeRemix.MousePassage, "remix.passage"),
            Remix("northsouth", NativeRemix.NorthSouth, "remix.north-south")
        })
    };

    internal static int GroupCount => Groups.Length;
    internal static string GroupTitle(int group) => Copy[Groups[group].Name];
    internal static int Count(int group) => Groups[group].Items.Length;
    internal static PracticeEntry At(int group, int index) => Groups[group].Items[index];

    // 从当前课反查。脚本直达、流派轮换、课内换图都不依赖上一次菜单点击。
    internal static PracticeEntry Current
    {
        get
        {
            foreach (var group in Groups)
                foreach (var item in group.Items)
                    if ((item.ReorderChoice != 0) == ReorderLab.Requested && item.Matches())
                        return item;
            // -ratlab-template 仍可传自己的文件名。重练由 Room 保留已载入的图纸。
            return !ReorderLab.Requested && Room.Current == Course.Branch ? CustomMap : null;
        }
    }

    private static PracticeEntry Drill(string id, Func<string> title, Func<bool> matches, Action start) =>
        new(id, title, matches, () =>
        {
            start();
            return true;
        });

    private static Func<string> Title(string id)
    {
        string key = "title." + id;
        return () => Copy[key];
    }

    private static PracticeEntry Basic(string id, Course course) =>
        Drill(id, () => PracticeHud.CourseTitle(course),
            () => Room.Current == course && Room.Lesson == TaskLesson.None && Room.Trial == ChefTrial.None &&
                !Room.Dive && !TrickLesson.Experimental && !VariantLesson.Active && !PhoneRelay.Active, () => Room.Select(course));

    private static string ExileTitle() => Copy[!Room.RandomExile ? "title.exile-mix" :
        Room.Trial == ChefTrial.Exile ? "mix.rope" : "mix.orders"];

    private static PracticeEntry Trial(string id, ChefTrial trial)
    {
        string key = "trial." + id;
        return Drill(id, () => PracticeHud.Copy[key], () => !Room.RandomExile && Room.Trial == trial,
            () => Room.StartTrial(trial, randomExile: false));
    }

    private static PracticeEntry Chef(string id, ChefStyle style) =>
        Drill(id, () => NativeHud.StyleName(style), () => Room.Current == Course.Listening && Session.Style == style,
            () => Room.StartHunters(style));

    private static PracticeEntry Trick(string id, TrickMode trick) =>
        Drill(id, Title(id), () => TrickLesson.Mode == trick, () => Room.Select(Course.Sprint, trick: trick));

    private static PracticeEntry Annex(string id, int room, string key) =>
        Drill(id, () => Room.Lessons[key], () => Room.Current == Course.Annex && AnnexLab.Index == room,
            () => AnnexLab.Select(room, 0));

    private static PracticeEntry Remix(string id, int layout, string key) =>
        Drill(id, () => Room.Lessons[key], () => Room.Current == Course.Remix && RemixLab.Index == layout,
            () => RemixLab.Select(layout, 0));

    private static PracticeEntry Drawing(string id, string name) =>
        new(id, Title(id), () => Room.Current == Course.Branch &&
            string.Equals(BranchLab.Plan?.LayoutName, name, StringComparison.OrdinalIgnoreCase),
            () => BranchLab.LoadDrawing(name));
}
