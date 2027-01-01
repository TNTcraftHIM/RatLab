using System;
using System.Collections.Generic;
using RatLab.Advanced;
using RatLab.API;
using RatLab.Rooms;

namespace RatLab.Practice;

// 测试房只挑选入口。职业描述读本局技能表，开课、判定和重置仍由对应玩法负责。
internal static class TestCatalog
{
    internal static readonly TextTable Copy = new(typeof(TestCatalog), "testroom");
    private static readonly TextTable Settings = new(typeof(TestCatalog), "settings");

    private sealed class Item
    {
        internal readonly string Id, Icon;
        internal readonly Func<string> Title, Action, Hint;
        internal readonly PracticeEntry Lesson;
        internal readonly GameGoal? Task;
        internal readonly int Draw;

        internal Item(PracticeEntry lesson, Func<string> action, Func<string> hint = null,
            Func<string> title = null, string icon = null)
        {
            Lesson = lesson;
            Id = lesson.Id;
            Icon = icon;
            Title = title ?? (() => lesson.Title);
            Action = action;
            Hint = hint ?? (() => lesson.Goal);
        }

        internal Item(GameGoal goal)
        {
            Task = goal;
            Id = TaskId(goal);
            Title = () => TaskTitle(goal);
            Action = () => TaskAction(goal);
            Hint = () => TaskHint(goal);
        }

        internal Item(int draw, string key)
        {
            Draw = draw;
            Id = key;
            Title = () => AnnexNames.Words[key];
            Action = () => MapTour.Action(0);
            Hint = () => AnnexNames.Words[key + "-note"];
        }
    }

    private static readonly List<Item> Rats = new(), Chefs = new(), Tasks = new(), Original = new(),
        Maps = new(), Layouts = new(), Scenarios = new();
    private static readonly (Func<string> Title, List<Item> Items)[] Groups =
    {
        (() => Settings["page.rats"], Rats),
        (() => Settings["page.chefs"], Chefs),
        (() => Copy["group.expanded"], Tasks),
        (() => Copy["group.original"], Original),
        (() => Copy["group.restaurant"], Maps),
        (() => Copy["group.layouts"], Layouts),
        (() => Copy["group.scenarios"], Scenarios)
    };

    private static readonly Dictionary<int, PracticeEntry> ByLayout = new();
    private static readonly Dictionary<int, byte> ReorderCodes = new();
    private static readonly Dictionary<int, (List<Item> Items, int Index)> MapIndex = new();
    private static byte _previousReorder;
    private static (int Room, PracticeEntry Lesson) _drawn;

    internal static readonly Dictionary<GameGoal, (string Key, GoalPool Pool)> TaskKeys = new()
    {
        [ServiceTask.Ovens] = ("pool.ovens", GoalPool.Ovens),
        [ServiceTask.Toilets] = ("pool.toilets", GoalPool.Toilets),
        [ServiceTask.Heist] = ("pool.heist", GoalPool.Heist),
        [ServiceTask.Paper] = ("pool.paper", GoalPool.Paper),
        [ServiceTask.Relight] = ("pool.relight", GoalPool.Relight),
        [ServiceTask.Flour] = ("pool.flour", GoalPool.Flour),
        [ServiceTask.Napkins] = ("pool.napkins", GoalPool.Napkins)
    };

    static TestCatalog()
    {
        void Rat(Job job, string id, Course course)
        {
            var lesson = PracticeCatalog.Basic(id, course);
            Rats.Add(new Item(lesson, () => RoleLine(RoleRuntime.Of(job), job == Job.Fighter ? ".tip" : ".use"),
                () => job switch
                {
                    Job.Fighter => Copy["hint.fighter"],
                    Job.Shaman => Copy["hint.thunder"],
                    Job.Wildcard or Job.Tarot => lesson.Goal,
                    _ => RoleLine(RoleRuntime.Of(job), ".tip")
                }, () => Words.JobName(job), Words.JobKey(job)));
        }

        Rat(Job.Trickster, "sprint", Course.Sprint);
        Rat(Job.Fighter, "escape", Course.Escape);
        Rat(Job.Puppeteer, "puppetally", Course.PuppetAlly);
        Rat(Job.Scout, "rescue", Course.Rescue);
        Rat(Job.Glider, "flight", Course.Flight);
        Rat(Job.Wildcard, "wildcard", Course.Wildcard);
        Rat(Job.Wisp, "wisp", Course.Wisp);
        Rat(Job.Medium, "spirit", Course.Spirit);
        Rat(Job.Shaman, "thunder", Course.Thunder);
        Rat(Job.Magician, "swap", Course.Swap);
        Rat(Job.Tarot, "tarot", Course.Tarot);

        void Chef(ChefStyle style, string id = null, PracticeEntry entry = null)
        {
            Chefs.Add(new Item(entry ?? PracticeCatalog.Chef(id, style), () => style switch
                {
                    ChefStyle.Shepherd => Copy.Prompt("action.shepherd", Use, HudArt.Binding("Sprint")),
                    _ => RoleLine(RoleRuntime.Of(style), ".use")
                },
                () => style == ChefStyle.Exile ? Copy["hint.exiler"] : RoleLine(RoleRuntime.Of(style), ".tip"),
                icon: Words.StyleKey(style)));
        }

        Chef(ChefStyle.Gunslinger, entry: LaserDrill.Entry);
        Chef(ChefStyle.Listen, "listen");
        Chef(ChefStyle.Scarecrow, "warden");
        Chef(ChefStyle.Cloak, "cloak-chef");
        Chef(ChefStyle.Shepherd, "shepherd");
        Chef(ChefStyle.Hunter, "hunter");
        Chef(ChefStyle.Exile, entry: ExileDrill.Entry);
        Chef(ChefStyle.Gambler, "gambler");

        foreach (var goal in TaskKeys.Keys)
            Tasks.Add(new Item(goal));

        AddMaps();

        void Scene(PracticeEntry entry, Func<string> action, Func<string> hint = null) =>
            Scenarios.Add(new Item(entry, action, hint));

        Scene(PracticeCatalog.Basic("capture", Course.Capture, () => Copy["title.capture"]),
            () => Copy.Prompt("capture.grab", Use), () => Copy.Prompt("hint.capture", Use));
        Scene(PracticeCatalog.Basic("escort", Course.Escort), () => Room.Lessons.Prompt("escort.cage", Use));
        Scene(PracticeCatalog.Basic("struggle", Course.Struggle), () => Room.Lessons.Prompt("struggle.tug", HudArt.Binding("Taunt")),
            () => Copy["hint.struggle"]);
        Scene(PracticeCatalog.Basic("traps", Course.Traps), () => Copy.Prompt("action.traps", HudArt.Binding("Interact_RMB")));
        Scene(PracticeCatalog.Basic("sudoku", Course.Sudoku), () => Copy.Prompt("action.sudoku", Use), () => Copy["hint.sudoku"]);
        Scene(SabotageDrill.Entry, () => SabotageDrill.Action, () => SabotageDrill.Hint);
        Scene(PracticeCatalog.Basic("puppetcorpse", Course.PuppetCorpse), () => RoleLine(RoleRuntime.Of(Job.Puppeteer), ".use"));
        Scene(PracticeCatalog.Basic("puppetprop", Course.PuppetProp), () => RoleLine(RoleRuntime.Of(Job.Puppeteer), ".use"));
        Scene(PracticeCatalog.Basic("dodge", Course.Dodge, () => Copy["title.dodge"]),
            () => PracticeHud.Copy["goal.dodge"], () => PracticeHud.Copy["dodge.second"]);
        Scene(PracticeCatalog.Basic("cloak", Course.Cloak), () => PracticeHud.Copy["goal.cloak"]);
        Scene(PracticeCatalog.Trial("exile", ChefTrial.Exile, () => Copy["title.rope"]),
            () => Copy.Prompt("action.rope", HudArt.Binding("Jump")), () => Copy["hint.rope"]);
        Scene(PracticeCatalog.Trial("orders", ChefTrial.Orders, () => Copy["title.orders"]),
            () => Copy["action.orders"], () => Copy["hint.orders"]);
        Scene(PracticeCatalog.Basic("layout", Course.Layout), () => Copy["action.layout"]);
    }

    private static string Use => HudArt.Binding("Interact_Use");

    // 在整厅地图还没分配职业时，菜单仍可查看下一项的开场操作。
    private static string RoleLine(Role role, string suffix) =>
        NativeHud.Line(RoleRuntime.LiveSheet(role) ?? RoleSheet.FromSettings(role, Tuning.Current.ChefCd), role.Name + suffix);

    // 当前项只从测试房实际提供的场景里查。整厅漫游时，Room.Current 仍可能保存先前的鼠职。
    internal static PracticeEntry CurrentLesson
    {
        get
        {
            foreach (var group in Groups)
                foreach (var item in group.Items)
                    if (item.Lesson is { } entry && (entry.ReorderChoice != 0) == ReorderLab.Requested && entry.Matches())
                        return entry;
            return null;
        }
    }

    private static void AddMaps()
    {
        foreach (var entry in PracticeCatalog.RestaurantMaps)
            ByLayout.Add(ReorderLab.LayoutFor(entry.ReorderChoice), entry);
        MapIndex.Add(0, (Maps, Maps.Count));
        Maps.Add(new Item(MapTour.OriginalEntry, () => MapTour.Action(0), () => Copy["hint.original"]));
        foreach (var map in ShortcutRoute.ManualMaps)
        {
            MapIndex.Add(map.Room, (Maps, Maps.Count));
            if (ShortcutRoute.IsFurniture(map.Code))
                Maps.Add(new Item(map.Room, map.Title));
            else
            {
                ReorderCodes.Add(map.Layout, map.Code);
                Maps.Add(new Item(ByLayout[map.Layout], () => MapTour.Action(map.Layout),
                    title: () => AnnexNames.Words[map.Title]));
            }
        }
        MapIndex.Add(ShortcutRoute.RandomReorder, (Maps, Maps.Count));
        Maps.Add(new Item(ShortcutRoute.RandomReorder, "rooms.random-reorder"));

        // 7 号在地图页用于抽签。归入它的旧房号仍能直接定位到各自的单练摆法。
        for (int room = ShortcutRoute.FirstReorder; room <= ShortcutRoute.LastRoom; room++)
        {
            if (ShortcutRoute.NormalizeRoom(room) != ShortcutRoute.FirstReorder)
                continue;
            byte code = ShortcutRoute.Encode(room);
            int layout = ShortcutRoute.ReorderLayout(code);
            var lesson = ByLayout[layout];
            ReorderCodes.Add(layout, code);
            if (room != ShortcutRoute.FirstReorder)
                MapIndex.Add(room, (Layouts, Layouts.Count));
            Layouts.Add(new Item(lesson, () => MapTour.Action(layout),
                title: () => lesson.Id == "reorder-cross" ? AnnexNames.Words["rooms.cross"] : lesson.Title));
        }

        void Annex(PracticeEntry entry) =>
            Layouts.Add(new Item(entry, () => Copy["action.annex"], () => AnnexTour.Hint(entry)));
        for (int room = 1; room <= ShortcutRoute.Rooms; room++)
            Annex(AnnexTour.Entry(room));
        Annex(AnnexTour.Entry(0, 2));
        Annex(AnnexTour.Entry(0, 3));
    }

    internal static int GroupCount => Groups.Length;
    internal static string GroupTitle(int group) => Groups[group].Title();
    internal static int Count(int group) => Groups[group].Items.Count;
    internal static string Id(int group, int index) => Groups[group].Items[index].Id;
    internal static string Title(int group, int index) => Groups[group].Items[index].Title();
    internal static string IconKey(int group, int index) => Groups[group].Items[index].Icon;
    internal static string Action(int group, int index) => Groups[group].Items[index].Action();
    internal static string Hint(int group, int index) => Groups[group].Items[index].Hint();

    internal static (int Group, int Index) Map(int roomNumber)
    {
        var (items, index) = MapIndex[roomNumber];
        return (Array.FindIndex(Groups, group => group.Items == items), index);
    }

    internal static byte ActiveReorder => NativeReorder.Active ? ReorderCodes[NativeReorder.Layout] : (byte)0;

    internal static string LaserTitle => Copy.Format("title.laser", NativeHud.StyleName(ChefStyle.Gunslinger));
    internal static string LaserHint => Copy.Prompt("hint.laser", HudArt.Binding("Sprint"));
    internal static string OriginalTitle => Copy["title.original"];

    // 保留双炉和双厕的旧菜单 ID，所有扩展任务都交给同一个 TestTasks 入口。
    internal static string TaskId(GameGoal goal) => goal switch
    {
        ServiceTask.Ovens => "twinovens",
        ServiceTask.Toilets => "toilets",
        _ => TaskKeys.TryGetValue(goal, out var task) ? task.Key : OriginalTasks.Id(goal)
    };

    internal static string TaskTitle(GameGoal goal) =>
        TaskKeys.TryGetValue(goal, out var task) ? Settings[task.Key] : OriginalTasks.Title(goal);

    private static string TaskAction(GameGoal goal) => goal switch
    {
        ServiceTask.Ovens => PracticeHud.Copy.Prompt("goal.twinovens", Use),
        ServiceTask.Toilets => Copy.Prompt("action.toilets", Use),
        ServiceTask.Heist => Copy.Prompt("action.heist", Use),
        ServiceTask.Paper => Copy.Prompt("action.paper", Use),
        ServiceTask.Relight => Copy.Prompt("action.relight", Use),
        ServiceTask.Flour => Copy.Prompt("action.flour", Use),
        ServiceTask.Napkins => Copy.Prompt("action.napkins", Use),
        _ => OriginalTasks.ActionFor(goal)
    };

    internal static string TaskHint(GameGoal goal)
    {
        bool playing = TestTasks.IsCurrent(goal) && !PracticeHub.Open;
        if (!TaskKeys.TryGetValue(goal, out var task))
            return playing ? OriginalTasks.Short(goal) : OriginalTasks.Hint(goal);
        if (playing)
            return PlanElement.GetGoalText(goal, preferShort: true, addLocation: false);
        return goal switch
        {
            ServiceTask.Toilets => Settings.Format("pool.toilets-note", TaskProgress.PerToilet),
            ServiceTask.Paper => Copy.Format("hint.paper", PaperTaskRules.Pulls, PaperSupply.DispenserLimit),
            ServiceTask.Relight => Copy.Format("hint.relight", Relight.Required),
            ServiceTask.Flour => Copy.Format("hint.flour", FlourTask.Required),
            ServiceTask.Napkins => Copy.Format("hint.napkins", NapkinTask.Required),
            _ => Settings[task.Key + "-note"]
        };
    }

    // 课内换边、重开地图后按实际状态定位。随机选图只记入口，不在打开菜单时重抽。
    internal static (int Group, int Index) Current
    {
        get
        {
            var lesson = CurrentLesson;
            if (lesson != null && lesson == _drawn.Lesson)
                return Map(_drawn.Room);
            for (int group = 0; group < GroupCount; group++)
                for (int index = 0; index < Count(group); index++)
                {
                    var item = Groups[group].Items[index];
                    if (item.Task is GameGoal goal ? TestTasks.IsCurrent(goal) : lesson != null && item.Lesson == lesson)
                        return (group, index);
                }
            return (-1, -1);
        }
    }

    internal static bool IsCurrent(int group, int index) => Current == (group, index);

    internal static string CurrentTitle
    {
        get
        {
            var (group, index) = Current;
            return group < 0 ? string.Empty : Title(group, index);
        }
    }

    internal static bool Enter(int group, int index)
    {
        if (!Room.Ready || PracticeHub.Open)
            return false;
        // 原版候选表要从游戏实例读取。开场进入第一项时才有就绪的餐厅。
        if (Original.Count == 0)
            foreach (var original in OriginalTasks.Goals)
                Original.Add(new Item(original));
        // 手选和随机共用上次已载入的重排图。原图和其他练习不清掉记录，R 重开不抽签。
        byte previous = ActiveReorder;
        if (previous != 0)
            _previousReorder = previous;
        var item = Groups[group].Items[index];
        var lesson = item.Lesson;
        if (item.Draw != 0)
        {
            byte code = ShortcutRoute.Choose(item.Draw, false, UnityEngine.Random.Range, _previousReorder);
            lesson = ByLayout[ShortcutRoute.ReorderLayout(code)];
        }
        bool entered = item.Task is GameGoal goal ? TestTasks.Enter(goal) : lesson.Enter();
        if (entered)
            _drawn = item.Draw == 0 ? default : (item.Draw, lesson);
        return entered;
    }
}
