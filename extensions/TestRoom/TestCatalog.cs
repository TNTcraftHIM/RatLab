using System;
using System.Collections.Generic;
using RatLab.Advanced;
using RatLab.API;
using RatLab.Rooms;

namespace RatLab.Practice;

// 只给现有入口分组。开课、换图和当前状态仍由具体课程管理。
internal static class TestCatalog
{
    private static readonly TextTable Copy = new(typeof(TestCatalog), "testroom");
    private static readonly TextTable Settings = new(typeof(TestCatalog), "settings");

    private readonly struct Item
    {
        internal readonly PracticeEntry Lesson;
        internal readonly string MapTitle;
        internal readonly GameGoal Task;
        internal bool Draw => MapTitle != null && Lesson == null;

        internal Item(PracticeEntry lesson, string mapTitle = null) : this() =>
            (Lesson, MapTitle) = (lesson, mapTitle);

        internal Item(GameGoal task) : this() => Task = task;
    }

    private static readonly List<Item> Rats = new(), Chefs = new(), Maps = new(), Tasks = new(), Capture = new(), Rooms = new();
    private static readonly Dictionary<int, (byte Code, PracticeEntry Lesson)> Furniture = new();
    private static byte _previousFurniture;
    private static PracticeEntry _drawn;
    private static readonly (Func<string> Title, List<Item> Items)[] Groups =
    {
        (() => PracticeCatalog.Copy["group.rats"], Rats),
        (() => Settings["page.chefs"], Chefs),
        (() => Copy["group.restaurant"], Maps),
        (() => PracticeCatalog.Copy["group.tasks"], Tasks),
        (() => PracticeCatalog.Copy["group.capture"], Capture),
        (() => Copy["group.rooms"], Rooms)
    };

    // 这些任务需要重开餐厅。TestTasks 用同一行选择正式任务和抽签开关。
    internal static readonly Dictionary<GameGoal, (string Key, GoalPool Pool)> TaskKeys = new()
    {
        [ServiceTask.Heist] = ("pool.heist", GoalPool.Heist),
        [ServiceTask.Paper] = ("pool.paper", GoalPool.Paper),
        [ServiceTask.Relight] = ("pool.relight", GoalPool.Relight),
        [ServiceTask.Flour] = ("pool.flour", GoalPool.Flour),
        [ServiceTask.Napkins] = ("pool.napkins", GoalPool.Napkins)
    };

    static TestCatalog()
    {
        var layouts = new Dictionary<int, PracticeEntry>();
        for (int group = 0; group < PracticeCatalog.GroupCount; group++)
            for (int row = 0; row < PracticeCatalog.Count(group); row++)
                for (int option = 0; option < PracticeCatalog.OptionCount(group, row); option++)
                {
                    var lesson = PracticeCatalog.At(group, row, option);
                    var item = new Item(lesson);
                    switch (PracticeCatalog.GroupKey(group))
                    {
                        case "group.rats" when lesson.Id is not ("mirror-swap" or "decoy-burst" or "dive"):
                            Rats.Add(item);
                            break;
                        case "group.chefs":
                        case "group.evasion" when lesson.Id is "exile" or "orders":
                            // 测试房从餐厅发射激光选鼠，直接进场试射仍留在练习房。
                            Chefs.Add(lesson.Id == "duel" ? new Item(LaserDrill.Entry) : item);
                            break;
                        case "group.capture" when lesson.Id is not ("lock-trap" or "closingtime"):
                        case "group.evasion" when lesson.Id is "dodge" or "cloak":
                            Capture.Add(item);
                            break;
                        case "group.tasks" when lesson.Id is not ("drunk-run" or "vault-snack" or "phone-relay"):
                            Tasks.Add(item);
                            break;
                        case "group.restaurant" when lesson.ReorderChoice != ReorderLab.Delivery:
                            // 两间房、四张桌只有一张正式地图。先送戒指是另一套开局任务。
                            layouts.Add(ReorderLab.LayoutFor(lesson.ReorderChoice), lesson);
                            break;
                        case "group.rooms" when lesson.ReorderChoice == 0 && lesson.Id is not ("northsouth" or "prepcounter" or "tubes"):
                        case "group.maps" when lesson.Id is not ("screenedhatch" or "splitdining"):
                            Rooms.Add(item);
                            break;
                    }
                }

        // 正式手选顺序和标题来自同一张表，不收录练习房的通道试验和双廊专项。
        foreach (var map in ShortcutRoute.ManualMaps)
            Maps.Add(new Item(ShortcutRoute.IsFurniture(map.Code) ? null : layouts[map.Layout], map.Title));

        // 正式地图之后保留各摆法的单练入口。用联机编号找布局，不把练习编号当房号。
        for (int room = ShortcutRoute.FirstReorder; room <= ShortcutRoute.LastRoom; room++)
        {
            if (ShortcutRoute.NormalizeRoom(room) != ShortcutRoute.FirstReorder)
                continue;
            byte code = ShortcutRoute.Encode(room);
            int layout = ShortcutRoute.ReorderLayout(code);
            var lesson = layouts[layout];
            Furniture.Add(layout, (code, lesson));
            Maps.Add(new Item(lesson, lesson.Id == "reorder-cross" ? "rooms.cross" : null));
        }
        foreach (var task in TaskKeys.Keys)
            Tasks.Add(new Item(task));
    }

    internal static int GroupCount => Groups.Length;
    internal static string GroupTitle(int group) => Groups[group].Title();
    internal static int Count(int group) => Groups[group].Items.Count;

    internal static (int Group, int Index) Map(int roomNumber) =>
        (Array.FindIndex(Groups, group => group.Items == Maps), ShortcutRoute.ManualIndex(roomNumber));

    internal static string LaserTitle => Copy.Format("title.laser", NativeHud.StyleName(ChefStyle.Gunslinger));
    internal static string LaserHint => Copy.Prompt("hint.laser", HudArt.Binding("Sprint"));

    internal static string TaskTitle(GameGoal goal) => Settings[TaskKeys[goal].Key];
    internal static string TaskHint(GameGoal goal) => goal switch
    {
        ServiceTask.Paper => Copy.Format("hint.paper", PaperTaskRules.Pulls),
        ServiceTask.Relight => Copy["hint.relight"],
        // 菜单解释操作，进场后单行提示沿用任务书的本局难度、进度与完成状态。
        ServiceTask.Flour or ServiceTask.Napkins when TestTasks.IsCurrent(goal) && !PracticeHub.Open =>
            PlanElement.GetGoalText(goal, preferShort: true, addLocation: false),
        _ => Settings[TaskKeys[goal].Key + "-note"]
    };

    internal static string Id(int group, int index)
    {
        var item = Groups[group].Items[index];
        return item.Lesson?.Id ?? item.MapTitle ?? TaskKeys[item.Task].Key;
    }

    internal static string Title(int group, int index)
    {
        var item = Groups[group].Items[index];
        return item.MapTitle != null ? AnnexNames.Words[item.MapTitle] : item.Lesson?.MenuTitle ?? TaskTitle(item.Task);
    }

    internal static string Hint(int group, int index)
    {
        var item = Groups[group].Items[index];
        if (item.Draw)
            return AnnexNames.Words[item.MapTitle + "-note"];
        if (item.Lesson == null)
            return TaskHint(item.Task);
        if (item.Lesson == LaserDrill.Entry)
            return LaserHint;
        return item.Lesson.Id is "exile" or "orders" ? Copy.Format("hint.rat", item.Lesson.Goal) : item.Lesson.Goal;
    }

    // 切换视角、重开餐厅后按实际场景定位。每次打开菜单只查一次当前课程。
    internal static (int Group, int Index) Current
    {
        get
        {
            var lesson = TestTasks.Active ? null : PracticeCatalog.Current;
            if (lesson != null && lesson == _drawn)
                return Map(ShortcutRoute.FirstReorder);
            for (int group = 0; group < GroupCount; group++)
                for (int index = 0; index < Count(group); index++)
                {
                    var item = Groups[group].Items[index];
                    if (item.Draw)
                        continue;
                    if (item.Lesson == null ? TestTasks.IsCurrent(item.Task) : item.Lesson == lesson)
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
        // 只记实际开过的场景。R 由 Room.Retry 直接重开具体课程，不经过这里。
        if (NativeReorder.Active && Furniture.TryGetValue(NativeReorder.Layout, out var previous))
            _previousFurniture = previous.Code;
        var item = Groups[group].Items[index];
        var lesson = item.Lesson;
        if (item.Draw)
        {
            byte code = ShortcutRoute.Choose(ShortcutRoute.FirstReorder, false, UnityEngine.Random.Range, _previousFurniture);
            lesson = Furniture[ShortcutRoute.ReorderLayout(code)].Lesson;
        }
        if (!(lesson?.Enter() ?? TestTasks.Enter(item.Task)))
            return false;
        _drawn = item.Draw ? lesson : null;
        return true;
    }
}
