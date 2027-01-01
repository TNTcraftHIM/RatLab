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
#if !RATLAB_TEST_ROOM
    internal string MenuTitle => Id == "exile-mix" ? PracticeCatalog.Copy["title.exile-mix"] : Title;
#endif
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
        : this(id, null, () => NativeReorder.Active && ReorderLab.Choice == choice, null)
    {
        ReorderChoice = choice;
#if RATLAB_TEST_ROOM
        if (choice == ReorderLab.Original)
        {
            _title = () => TestCatalog.OriginalTitle;
            Matches = () => MapTour.Original;
            return;
        }
#elif RATLAB_TRIALS
        if (choice == ReorderLab.Loft)
        {
            _title = () => PracticeCatalog.Copy["title.loft"];
            return;
        }
#endif
        var (copy, key) = choice >= ReorderLab.OpenKitchen
            ? (AnnexNames.Words, ShortcutRoute.ReorderTitle(choice))
            : (PracticeCatalog.Copy, "title." + id);
        _title = () => copy[key];
    }

    // 整厅课和需要还原实物的任务要换场，普通课程仍在本场切换。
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

    // 两个单人房共用正式餐厅的实际摆法。练习房特有的开局和通道单列在旧菜单里。
    internal static readonly PracticeEntry[] RestaurantMaps =
    {
        new PracticeEntry("reorder-back", 1),
        new PracticeEntry("reorder-front", 2),
        new PracticeEntry("reorder-both", 3),
        new PracticeEntry("reorder-four", 4),
        new PracticeEntry("reorder-tables", 8),
        new PracticeEntry("reorder-cross", 9),
        new PracticeEntry("reorder-dispatch", ReorderLab.Dispatch),
        new PracticeEntry("reorder-east-loop", ReorderLab.East),
        new PracticeEntry("reorder-openkitchen", ReorderLab.OpenKitchen),
        new PracticeEntry("reorder-anomaly", ReorderLab.GravityAnomaly),
        new PracticeEntry("reorder-storm", ReorderLab.Storm),
        new PracticeEntry("reorder-mirror", ReorderLab.Mirror),
        new PracticeEntry("reorder-flooded", ReorderLab.Flooded),
        new PracticeEntry("reorder-closing", ReorderLab.ClosingTime),
        new PracticeEntry("reorder-unfinished", ReorderLab.Unfinished)
    };

#if RATLAB_TEST_ROOM
    internal static PracticeEntry Current => TestCatalog.CurrentLesson;
#else
    private static PracticeEntry Restaurant(int choice) =>
        Array.Find(RestaurantMaps, entry => entry.ReorderChoice == choice);

#if RATLAB_TRIALS
    // 跃层餐厅只从命令行进入。保留课程供显示和重练，不放进选课菜单。
    private static readonly PracticeEntry Loft = new("loft", ReorderLab.Loft);
#endif
    private static readonly PracticeEntry CustomMap = Drawing("practice", "Practice");
    private static readonly Random ExileDraw = new();
    internal static readonly PracticeEntry Ring = Basic("ring", Course.Ring);
    internal static readonly PracticeEntry Vault = Basic("vault-snack", Course.VaultSnack);

    // 只有一项的行直接进入，有多个选项时再选一次。标题随游戏语言读取，重练仍由具体课程决定。
    private readonly struct Row
    {
        private readonly string _name;
        internal readonly PracticeEntry[] Options;
        internal string Title => _name == null ? Options[0].MenuTitle : Copy["row." + _name];
        internal string Goal => _name == null ? Options[0].Goal : Copy["hint." + _name];

        internal Row(PracticeEntry entry) : this(null, entry) { }

        internal Row(string name, params PracticeEntry[] options) => (_name, Options) = (name, options);
    }

    private static readonly (string Name, Row[] Rows)[] Groups =
    {
        ("group.chefs", new Row[]
        {
            new(Trial("duel", ChefTrial.Duel)),
            new(Chef("listen", ChefStyle.Listen)),
            new(Chef("warden", ChefStyle.Scarecrow)),
            new(Chef("cloak-chef", ChefStyle.Cloak)),
            new(Chef("shepherd", ChefStyle.Shepherd)),
            new(Chef("hunter", ChefStyle.Hunter)),
            new(Chef("gambler", ChefStyle.Gambler))
        }),
        ("group.rats", new Row[]
        {
            new("trickster",
                Basic("sprint", Course.Sprint),
                Trick("mirror-swap", TrickMode.MirrorSwap),
                Trick("decoy-burst", TrickMode.DecoyBurst)),
            new(Basic("escape", Course.Escape)),
            new("puppeteer",
                Basic("puppetally", Course.PuppetAlly),
                Basic("puppetcorpse", Course.PuppetCorpse),
                Basic("puppetprop", Course.PuppetProp)),
            new(Basic("spirit", Course.Spirit)),
            new(Basic("thunder", Course.Thunder)),
            new(Basic("swap", Course.Swap)),
            new(Basic("rescue", Course.Rescue)),
            new("glider",
                Basic("flight", Course.Flight),
                Drill("dive", () => PracticeHud.Copy["trial.dive"], () => Room.Dive, Room.StartDive)),
            new(Basic("wildcard", Course.Wildcard)),
            new(Basic("wisp", Course.Wisp)),
            new(Basic("tarot", Course.Tarot))
        }),
        ("group.capture", new Row[]
        {
            new(Basic("capture", Course.Capture)),
            new("carry", Basic("escort", Course.Escort), Basic("struggle", Course.Struggle)),
            new("traps", Basic("traps", Course.Traps), Basic("lock-trap", Course.LockTrap)),
            new(Basic("sudoku", Course.Sudoku)),
            new(Basic("rescuerelay", Course.RescueRelay)),
            new(Basic("closingtime", Course.ClosingTime))
        }),
        ("group.evasion", new Row[]
        {
            new(Basic("dodge", Course.Dodge)),
            new(Basic("cloak", Course.Cloak)),
            new("exile",
                Drill("exile-mix", ExileTitle, () => Room.RandomExile, () =>
                    Room.StartTrial(ExileDraw.Next(2) == 0 ? ChefTrial.Exile : ChefTrial.Orders, randomExile: true)),
                Trial("exile", ChefTrial.Exile),
                Trial("orders", ChefTrial.Orders))
        }),
        ("group.tasks", new Row[]
        {
            new(Basic("drunk-run", Course.DrunkRun)),
            new(Vault),
            new(Basic("layout", Course.Layout)),
            new(Basic("computer", Course.Computer)),
            new(Basic("twinovens", Course.TwinOvens)),
            new(Basic("toilets", Course.Toilets)),
            new(Drill("phone-relay", Title("phone-relay"), () => PhoneRelay.Active, Room.StartPhoneRelay)),
            new(Ring)
        }),
        ("group.restaurant", new Row[]
        {
            new(new PracticeEntry("reorder-circuit", ReorderLab.Circuit)),
            new(Restaurant(ReorderLab.Dispatch)),
            new(Restaurant(1)),
            new("dining",
                Restaurant(2),
                Restaurant(8)),
            new("combined",
                Restaurant(3),
                Restaurant(4)),
            new("two-rooms",
                Restaurant(9),
                new PracticeEntry("reorder-delivery", ReorderLab.Delivery)),
            new(Restaurant(ReorderLab.East)),
            new(Restaurant(ReorderLab.OpenKitchen)),
            new(Restaurant(ReorderLab.GravityAnomaly)),
            new("variants",
                Restaurant(ReorderLab.Storm),
                Restaurant(ReorderLab.Mirror),
                Restaurant(ReorderLab.Flooded),
                Restaurant(ReorderLab.ClosingTime),
                Restaurant(ReorderLab.Unfinished))
        }),
        ("group.rooms", new Row[]
        {
            new("annex",
                Annex("annex-stock", 0, "annex.stock"),
                Annex("annex-office", 1, "annex.office"),
                Annex("sorting", 2, "annex.sorting"),
                Annex("storage-turn", 3, "annex.rotated-stock"),
                Annex("office-turn", 4, "annex.rotated-office")),
            new("remix",
                Remix("staggered", 0, "remix.staggered"),
                Remix("parallel", 1, "remix.parallel"),
                Remix("opposite", 2, "remix.opposite"),
                Remix("remix-stock", 3, "remix.stock"),
                Remix("doubleloop", NativeRemix.DoubleLoop, "remix.double"),
                Remix("mousepassage", NativeRemix.MousePassage, "remix.passage")),
            new(Remix("northsouth", NativeRemix.NorthSouth, "remix.north-south")),
            new("passages",
                new PracticeEntry("reorder-pantry", 5),
                new PracticeEntry("reorder-north", 6),
                new PracticeEntry("reorder-south", 7)),
            new(Basic("prepcounter", Course.PrepCounter)),
            new(Basic("tubes", Course.Tubes))
        }),
        ("group.maps", new Row[]
        {
            new(Drill("branch", Title("branch"),
                () => Room.Current == Course.Branch && string.IsNullOrEmpty(BranchLab.Plan?.LayoutName), BranchLab.Next)),
            new("samples",
                Drawing("quayside", "Quayside"),
                Drawing("twinlocks", "TwinLocks"),
                Drawing("switchback", "Switchback"),
                Drawing("screenedhatch", "ScreenedHatch"),
                Drawing("splitdining", "SplitDining")),
            new(CustomMap)
        })
    };

    // 首页只保存已有课程的引用，选课、跨图和重练都沿用原入口。
    internal static readonly PracticeEntry[] Featured = Array.ConvertAll(new[]
    {
        "reorder-storm", "reorder-mirror", "reorder-flooded", "reorder-closing", "reorder-unfinished",
        "drunk-run", "vault-snack", "duel"
    }, id =>
    {
        foreach (var group in Groups)
            foreach (var row in group.Rows)
                foreach (var entry in row.Options)
                    if (entry.Id == id)
                        return entry;
        throw new InvalidOperationException(id);
    });

    internal static int GroupCount => Groups.Length;
    internal static string GroupTitle(int group) => Copy[Groups[group].Name];
    internal static int Count(int group) => Groups[group].Rows.Length;
    internal static string RowTitle(int group, int row) => Groups[group].Rows[row].Title;
    internal static string RowGoal(int group, int row) => Groups[group].Rows[row].Goal;
    internal static int OptionCount(int group, int row) => Groups[group].Rows[row].Options.Length;
    internal static PracticeEntry At(int group, int row, int option = 0) => Groups[group].Rows[row].Options[option];

    internal static bool Locate(PracticeEntry entry, out int group, out int row, out int option)
    {
        for (group = 0; group < GroupCount; group++)
            for (row = 0; row < Count(group); row++)
                for (option = 0; option < OptionCount(group, row); option++)
                    if (At(group, row, option) == entry)
                        return true;
        group = row = option = 0;
        return false;
    }

    // 从当前课反查。脚本直达、流派轮换、课内换图都不依赖上一次菜单点击。
    internal static PracticeEntry Current
    {
        get
        {
#if RATLAB_TRIALS
            if (Loft.Matches())
                return Loft;
#endif
            foreach (var group in Groups)
                foreach (var row in group.Rows)
                    foreach (var item in row.Options)
                        if ((item.ReorderChoice != 0) == ReorderLab.Requested && item.Matches())
                            return item;
            // -ratlab-template 仍可传自己的文件名。重练由 Room 保留已载入的图纸。
            return !ReorderLab.Requested && Room.Current == Course.Branch ? CustomMap : null;
        }
    }
#endif

    private static PracticeEntry Drill(string id, Func<string> title, Func<bool> matches, Action start) =>
        new(id, title, matches, () =>
        {
            start();
            return true;
        });

    internal static PracticeEntry Basic(string id, Course course, Func<string> title = null) =>
        Drill(id, title ?? (() => PracticeHud.CourseTitle(course)), () => MatchesCourse(course), () => Room.Select(course));

    private static bool MatchesCourse(Course course)
    {
#if !RATLAB_TEST_ROOM
        if (Room.Dive || TrickLesson.Experimental || VariantLesson.Active || PhoneRelay.Active)
            return false;
#endif
        return Room.Current == course && Room.Trial == ChefTrial.None;
    }

#if RATLAB_TEST_ROOM
    internal static PracticeEntry Trial(string id, ChefTrial trial, Func<string> title) =>
        Drill(id, title, () => Room.Trial == trial, () => Room.StartTrial(trial));
#else
    private static PracticeEntry Trial(string id, ChefTrial trial)
    {
        string key = "trial." + id;
        return Drill(id, () => PracticeHud.Copy[key], () => !Room.RandomExile && Room.Trial == trial,
            () => Room.StartTrial(trial, randomExile: false));
    }
#endif

    internal static PracticeEntry Chef(string id, ChefStyle style) =>
        Drill(id, () => NativeHud.StyleName(style), () => Room.Current == Course.Listening && Session.Style == style,
            () => Room.StartHunters(style));

#if !RATLAB_TEST_ROOM
    private static Func<string> Title(string id)
    {
        string key = "title." + id;
        return () => Copy[key];
    }

    private static string ExileTitle() => Copy[!Room.RandomExile ? "title.exile-mix" :
        Room.Trial == ChefTrial.Exile ? "mix.rope" : "mix.orders"];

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
#endif
}
