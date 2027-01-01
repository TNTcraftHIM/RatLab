using System;
using System.Collections.Generic;
using System.Linq;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    private const string RulesTitle = "职业与任务", RolesEnabledTitle = "职业对抗", TaskTitle = "任务异化";
    private const string MatchTabPath = "ratlab.advanced/match";
    private const string RolesEnabledPath = MatchTabPath + "/host.enabled", TaskPath = MatchTabPath + "/host.tasks";
    private const string RatsPath = "ratlab.advanced/rats", ChefsPath = "ratlab.advanced/chef", TasksTabPath = "ratlab.advanced/tasks";
    private const string Preview = "按当前人数，抽到职业 1 只，普通鼠 0 只。";
    private const string RolesOff = "职业对抗已关，开局不抽鼠职。";
    private static string Paused => ChineseText("home.challenge");
    private const string EscapeTitle = "挣脱所需按键（次）";
    private const string Wisp = "幽影", Traps = "鼠夹与受伤", PoisonTrapsTitle = "鼠夹抹药", PoisonSecondsTitle = "药夹毒发时间（秒）";
    private const string Poison = "毒饵警报", FastPoison = "快速下药";
    private const string Tarot = "塔罗师", Gambler = "赌徒";
    private const string MoveCage = "厨师可搬空笼", CageHunger = "笼内饥饿加速";
    private static string TaskKickTitle => ChineseText("host.task-kick");
    private const string Sites = "随机任务点", Phone = "随机电话号码", Pool = "扩展任务池";
    private const string Priority = "扩展任务优先", Ovens = "两台微波炉同时运转", Toilets = "堵住男女厕马桶", Heist = "偷走戒指和预订牌", Paper = "去洗手间抽纸";
    private const string Relight = "回头点灯", CageTiming = "开笼时机判定";
    private const string Flour = "割面粉袋", Napkins = "烧餐巾";

    private static readonly (string Key, string Title, bool Default, bool IsHead)[] TaskSwitches =
    {
        ("ExpandedGoals", Pool, true, true),
        ("GoalPriority", Priority, false, false),
        ("GoalOvens", Ovens, true, false),
        ("GoalToilets", Toilets, true, false),
        ("GoalHeist", Heist, true, false),
        ("GoalPaper", Paper, true, false),
        ("GoalRelight", Relight, true, false),
        ("GoalFlour", Flour, true, false),
        ("GoalNapkins", Napkins, true, false),
        ("ShuffleGoals", Sites, true, true),
        ("RandomPhone", Phone, true, false)
    };

    // Walk the four combinations one switch at a time, ending on the original settings.
    private static readonly (string Stage, string Key, bool Roles, bool Tasks)[] RuleModes =
    {
        ("tasks-only", "Enabled", false, true),
        ("neither", "Tasks", false, false),
        ("roles-only", "Enabled", true, false),
        ("combined", "Tasks", true, true)
    };

    // Cloak and Fighter each change twice. Each switch is toggled and restored before the rule modes and reset checks.
    private static int RuleWrites => 2 + 2 + 2 * (9 + TaskSwitches.Length) + RuleModes.Length + 15;

    private static bool SplitSnapshot(string[] rows, bool roles, bool tasks, bool challenge = false) =>
        rows.Contains($"F\t{RolesEnabledPath}\t{RolesEnabledTitle}\t{(roles ? 1 : 0)}\td=1") &&
        rows.Contains($"F\t{TaskPath}\t{TaskTitle}\t{(tasks ? 1 : 0)}\td=1") &&
        rows.Contains($"P\t{RatsPath}\t老鼠\tt=rats") &&
        rows.Contains($"P\t{ChefsPath}\t厨师\tt=chef") &&
        rows.Contains($"P\t{TasksTabPath}\t任务\tt=tasks") &&
        rows.Where(row => row.StartsWith($"F\t{TasksTabPath}/", StringComparison.Ordinal))
            .Select(row => row.Split('\t')[1])
            .SequenceEqual(new[] { TasksTabPath + "/host.expanded-goals", TasksTabPath + "/host.goals" }) &&
        rows.Count(r => r == "D\t" + Paused) == (challenge ? 2 : 0) &&
        rows.Count(r => r == "D\t" + Preview) == (!challenge && roles ? 1 : 0) &&
        rows.Count(r => r == "D\t" + RolesOff) == (!challenge && !roles ? 1 : 0);

    private static bool MatchView(bool roles, bool tasks, bool challenge = false,
        bool timing = true, bool hunger = true, bool traps = false, bool poisonTraps = true,
        bool poison = false, bool fast = false, int players = 12)
    {
        if (!OnTab("match") || !NoRetiredBalance())
            return false;
        string expectedPreview = challenge ? Paused : roles ? Preview : RolesOff;
        var enabledRows = CardRows("host.enabled");
        var taskRows = CardRows("host.tasks");
        bool previewOk = enabledRows.Any(r => r.name == "Note" && Texts(r).Contains(Displayed(expectedPreview)));
        bool taskChallengeOk = taskRows.Any(r => r.name == "Note" && Texts(r).Contains(Displayed(Paused))) == challenge;
        bool poisonSecondsOk = poisonTraps
            ? Value(PoisonSecondsTitle, "45", numeric: true)
            : !FindRow(Host ? "Step" : "Value", PoisonSecondsTitle);
        bool harmOrderOk = CardRows("harm")
            .Where(r => r.name is "Toggle" or "Value" && RowTitle(r) != Displayed(PoisonSecondsTitle))
            .Select(RowTitle)
            .SequenceEqual(new[] { Traps, PoisonTrapsTitle, Poison, FastPoison }.Select(Displayed));
        bool cageOrderOk = CardRows("cage")
            .Where(r => r.name is "Toggle" or "Value")
            .Select(RowTitle)
            .SequenceEqual(new[] { "逆风开笼", "数独开笼", CageTiming, CageHunger }.Select(Displayed));
        var changesCard = CardRows("changes");
        bool changesOk = changesCard.Length >= 2 &&
            changesCard[0].name == "Head" && RowTitle(changesCard[0]) == LocalText("api:group.changes") &&
            (!changesCard.Any(r => r.name == "Button") || Host);
        return HeadSwitch(RolesEnabledTitle, roles) && HeadSwitch(TaskTitle, tasks) &&
            Value("全员职业", ToggleText(false)) &&
            Value("总人数", players.ToString(), numeric: true) &&
            Value("逆风开笼", ToggleText(true)) && Value("数独开笼", ToggleText(true)) &&
            Value(CageTiming, ToggleText(timing)) && Value(CageHunger, ToggleText(hunger)) &&
            Value(Traps, ToggleText(traps)) && Value(PoisonTrapsTitle, ToggleText(poisonTraps)) &&
            poisonSecondsOk && Value(Poison, ToggleText(poison)) && Value(FastPoison, ToggleText(fast)) &&
            previewOk && taskChallengeOk && harmOrderOk && cageOrderOk && changesOk;
    }

    private static bool OnMatchTab() => MatchView(true, true);

    private static bool CommonView(bool move = true) =>
        OnListPane("chef", "厨师通用") &&
        Value("大房抱鼠加速", ToggleText(true)) &&
        Value(MoveCage, ToggleText(move)) &&
        Value("搬笼冷却（秒）", "60", numeric: true) &&
        Value(TaskKickTitle, ToggleText(true)) && NoteFromCatalog("chef.task-kick") &&
        FindRow("Head", "基础冷却") &&
        Value("7 只鼠时（秒）", "30", numeric: true);

    private static bool TasksView(bool sites = true, bool phone = true, bool pool = true,
        bool ovens = true, bool toilets = true, bool heist = true, bool paper = true, bool relight = true,
        bool flour = true, bool napkins = true, bool priority = false)
    {
        if (!OnTab("tasks"))
            return false;
        bool poolOrder = CardRows("host.expanded-goals")
            .Where(r => r.name is "Toggle" or "Value")
            .Select(RowTitle)
            .SequenceEqual(new[] { Ovens, Toilets, Heist, Paper, Relight, Flour, Napkins, Priority }.Select(Displayed));
        bool siteOrder = CardRows("host.goals")
            .Where(r => r.name is "Toggle" or "Value")
            .Select(RowTitle)
            .SequenceEqual(new[] { "警报器和接线盒", "咖啡机、电视、酒瓶和微波炉", "保险箱和密码纸" }.Select(Displayed));
        bool extrasOrder = CardRows("extras")
            .Where(r => r.name is "Toggle" or "Value")
            .Select(RowTitle)
            .SequenceEqual(new[] { "随机复活法阵", Phone, "任务锁定" }.Select(Displayed));
        return HeadSwitch(Pool, pool) && HeadSwitch(Sites, sites) &&
            poolOrder && siteOrder && extrasOrder &&
            Value(Ovens, ToggleText(ovens)) && Value(Toilets, ToggleText(toilets)) &&
            Value(Heist, ToggleText(heist)) && Value(Paper, ToggleText(paper)) && Value(Relight, ToggleText(relight)) &&
            Value(Flour, ToggleText(flour)) && Value(Napkins, ToggleText(napkins)) && Value(Priority, ToggleText(priority)) &&
            Value("警报器和接线盒", ToggleText(true)) &&
            Value("咖啡机、电视、酒瓶和微波炉", ToggleText(true)) &&
            Value("保险箱和密码纸", ToggleText(true)) &&
            Value("随机复活法阵", ToggleText(true)) &&
            Value(Phone, ToggleText(phone)) &&
            Value("任务锁定", ToggleText(true)) &&
            !FindRow(Host ? "Toggle" : "Value", Traps) &&
            !FindRow(Host ? "Toggle" : "Value", Poison) &&
            !FindRow(Host ? "Toggle" : "Value", FastPoison);
    }

    private static IEnumerable<Func<bool>> ExerciseFighter()
    {
        string escapeTitle = RoleStepLabel("fighter", "escape", "escape");
        string writeKey = RoleConfigWriteKey("fighter", "escape", "Skills", "FighterTugs");
        yield return OpenTab("rats", () => Rats());
        yield return PickItem(RoleTitle("fighter", rat: true), () => FighterPage(10));
        NavigationOnly(true);
        foreach (bool increase in new[] { true, false })
        {
            string stage = increase ? "FighterTugs-increased" : "FighterTugs-restored";
            int presses = increase ? 12 : 10;
            int before = _writes;
            yield return Gate("ready-" + stage);
            if (Host)
                Click(Arrow(FindRow("Step", escapeTitle), increase ? "+" : MinusCaption).transform);
            yield return Until(stage, () => FighterPage(presses) &&
                SnapshotRows.Contains($"N\t{escapeTitle}\t{presses}\t1\td=8"), 5);
            NavigationOnly(true);
            Require(Host ? _writes == before + 1 && Changed.Last() == writeKey &&
                RoleSetting<int>("fighter", "escape", "Skills", "FighterTugs") == presses
                : ReadOnly && _writes == 0 && ConfigDefaults(),
                "independent fighter step " + stage);
            Dump(stage);
            if (increase)
                Picture(stage);
            yield return Gate(stage, RecordSnapshot(stage));
            Require(PeerData(stage) == Digest(Snapshot), "matching fighter presses " + stage);
        }
        Require(ConfigDefaults() && _writes == (Host ? 4 : 0), "fighter presses restored");
    }

    private static IEnumerable<Func<bool>> ExerciseSwitches()
    {
        // Match tab switches (cage & harm cards, including PoisonTraps toggling PoisonSeconds visibility)
        yield return OpenTab("match", () => MatchView(true, true));
        foreach (var wait in ToggleRowSwitch("CageCheck", CageTiming, true, true, enabled => MatchView(true, true, timing: enabled)))
            yield return wait;
        foreach (var wait in ToggleRowSwitch("CageHunger", CageHunger, true, true, enabled => MatchView(true, true, hunger: enabled)))
            yield return wait;
        foreach (var wait in ToggleRowSwitch("PoisonTraps", PoisonTrapsTitle, true, true, enabled => MatchView(true, true, poisonTraps: enabled)))
            yield return wait;
        foreach (var wait in ToggleRowSwitch("PoisonAlarm", Poison, false, true, enabled => MatchView(true, true, poison: enabled)))
            yield return wait;
        foreach (var wait in ToggleRowSwitch("FastPoison", FastPoison, false, true, enabled => MatchView(true, true, fast: enabled)))
            yield return wait;

        // Chef common switch
        yield return OpenTab("chef", () => Chefs(false));
        yield return PickItem("厨师通用", () => CommonView(true));
        foreach (var wait in ToggleRowSwitch("MoveEmptyCage", MoveCage, true, true, enabled => CommonView(enabled)))
            yield return wait;

        // Rats tab list switches (Wisp, Tarot)
        yield return OpenTab("rats", () => Rats());
        foreach (var wait in ToggleListRoleSwitch("Wisp", "wisp", true, false, enabled => RatPage(enabled)))
            yield return wait;
        foreach (var wait in ToggleListRoleSwitch("Tarot", "tarot", true, true, enabled => RatPage(false, tarot: enabled)))
            yield return wait;

        // Chef tab list switch (Gambler)
        yield return OpenTab("chef", () => Chefs(false));
        foreach (var wait in ToggleListRoleSwitch("Gambler", "gambler", false, true, enabled => Chefs(false, gambler: enabled)))
            yield return wait;

        // Tasks tab switches
        yield return OpenTab("tasks", () => TasksView());
        foreach (var (key, title, initial, isHead) in TaskSwitches)
        {
            string path = key switch
            {
                "ShuffleGoals" => TasksTabPath + "/host.goals",
                "ExpandedGoals" => TasksTabPath + "/host.expanded-goals",
                _ => null
            };
            bool defaultVal = key != "GoalPriority";
            bool Visible(bool enabled) => key switch
            {
                "ExpandedGoals" => TasksView(pool: enabled),
                "GoalPriority" => TasksView(priority: enabled),
                "GoalOvens" => TasksView(ovens: enabled),
                "GoalToilets" => TasksView(toilets: enabled),
                "GoalHeist" => TasksView(heist: enabled),
                "GoalPaper" => TasksView(paper: enabled),
                "GoalRelight" => TasksView(relight: enabled),
                "GoalFlour" => TasksView(flour: enabled),
                "GoalNapkins" => TasksView(napkins: enabled),
                "ShuffleGoals" => TasksView(sites: enabled),
                "RandomPhone" => TasksView(phone: enabled),
                _ => false
            };
            foreach (var wait in ToggleRowSwitch(key, title, initial, defaultVal, Visible, path, isHead))
                yield return wait;
        }
        yield return OpenTab("match", () => MatchView(true, true));
    }

    private static IEnumerable<Func<bool>> ToggleRowSwitch(string key, string title, bool initial, bool defaultVal,
        Func<bool, bool> visible, string path = null, bool isHead = false)
    {
        foreach (bool restore in new[] { false, true })
        {
            int before = _writes;
            bool enabled = restore == initial;
            string stage = key + (restore ? "-restored" : "-changed");
            yield return Gate("ready-" + stage);
            if (Host)
            {
                var row = FindRow(isHead ? "Head" : "Toggle", title);
                Click(RowSwitch(row));
            }
            string kind = path == null ? "B" : "F\t" + path;
            string record = $"{kind}\t{title}\t{(enabled ? 1 : 0)}\td={(defaultVal ? 1 : 0)}";
            yield return Until(stage, () => SnapshotRows.Contains(record) && visible(enabled), 5);
            NavigationOnly(true);
            bool poolSwitch = key is "GoalPriority" or "GoalOvens" or "GoalToilets" or "GoalHeist" or
                "GoalPaper" or "GoalRelight" or "GoalFlour" or "GoalNapkins";
            if (poolSwitch)
                Require(SplitSnapshot(SnapshotRows, true, true) &&
                    SnapshotRows.Contains($"F\t{TasksTabPath}/host.expanded-goals\t{Pool}\t1\td=1"), "goal leaves master on " + stage);
            Dump(stage);
            if (!restore && (poolSwitch || key is "PoisonTraps" or "PoisonAlarm" or "FastPoison" or "MoveEmptyCage" or "CageHunger" or "RandomPhone" or "CageCheck"))
                Picture(stage);
            Require(Host ? _writes == before + 1 && Changed.Last() == "ratlab.advanced/Match/" + key &&
                Setting<bool>("advanced", "Match", key) == enabled : _writes == 0 && ConfigDefaults(), "isolated switch " + stage);
            yield return Gate(stage, RecordSnapshot(stage));
            Require(PeerData(stage) == Digest(Snapshot), "matching switch " + stage);
        }
    }

    private static IEnumerable<Func<bool>> ToggleListRoleSwitch(string stagePrefix, string roleName, bool rat,
        bool initial, Func<bool, bool> visible)
    {
        string title = RoleTitle(roleName, rat);
        string path = RolePath(roleName, rat);
        string writeKey = RoleConfigWriteKey(roleName, "Enabled", rat ? "Rats" : "Chef", stagePrefix);
        foreach (bool restore in new[] { false, true })
        {
            int before = _writes;
            bool enabled = restore == initial;
            string stage = stagePrefix + (restore ? "-restored" : "-changed");
            yield return Gate("ready-" + stage);
            if (Host)
                Click(ItemSwitch(FindListItem(title)));
            string record = $"F\t{path}\t{title}\t{(enabled ? 1 : 0)}\td=1";
            yield return Until(stage, () => SnapshotRows.Contains(record) && visible(enabled), 5);
            NavigationOnly(true);
            Dump(stage);
            if (!restore)
                Picture(stage);
            Require(Host ? _writes == before + 1 && Changed.Last() == writeKey &&
                RoleSwitch(roleName, rat) == enabled : _writes == 0 && ConfigDefaults(), "isolated switch " + stage);
            yield return Gate(stage, RecordSnapshot(stage));
            Require(PeerData(stage) == Digest(Snapshot), "matching switch " + stage);
        }
    }

    private static IEnumerable<Func<bool>> InspectRuleDetails(bool roles, bool tasks, bool challenge = false)
    {
        yield return OpenTab("rats", () => Rats());
        NavigationOnly(true);
        yield return OpenTab("chef", () => Chefs(false));
        NavigationOnly(true);
        yield return OpenTab("tasks", () => TasksView());
        NavigationOnly(true);
        yield return OpenTab("match", () => MatchView(roles, tasks, challenge));
        NavigationOnly(true);
    }

    private static IEnumerable<Func<bool>> CheckTabReset(string original, string tasksOnly, string neither)
    {
        // On the Match tab with both Enabled and Tasks off, verify 2-click "Reset this tab" sweeps all
        // 6 Match-tab overrides (across both Advanced and QoL) while leaving Rats/Chef/Tasks untouched.
        Require(Host ? FootReset && FootReset.gameObject.activeInHierarchy && Texts(FootReset).Contains(LocalText("api:board.reset-tab"))
            : !FootReset || !FootReset.gameObject.activeInHierarchy, "match tab reset visible on host only");

        // First click arms confirmation with zero writes and unchanged snapshot.
        int armWrites = _writes;
        if (Host)
        {
            Click(FootReset);
            yield return Until("arm tab reset", () => FootReset && Texts(FootReset).Contains(LocalText("api:board.confirm")));
            Require(_writes == armWrites && Snapshot == neither, "first reset click only arms confirmation");
        }
        yield return Gate("ready-reset-match");
        int before = _writes;
        if (Host)
            Click(FootReset);
        yield return Until("reset-match", () => MatchView(true, true, traps: true, poison: true, fast: true, players: 16) &&
            SplitSnapshot(SnapshotRows, true, true) &&
            (!Host || !FootReset || !FootReset.gameObject.activeInHierarchy), 5);
        NavigationOnly(true);
        string[] sweepKeys =
        {
            "ratlab.advanced/Match/FastPoison",
            "ratlab.advanced/Match/PoisonAlarm",
            "ratlab.advanced/Match/Traps",
            "ratlab.advanced/Match/Tasks",
            "ratlab.advanced/Match/Enabled",
            "ratlab.qol/Room/Players"
        };
        Require(Host ? _writes == before + sweepKeys.Length &&
            Changed.Skip(before).SequenceEqual(sweepKeys) &&
            Setting<int>("qol", "Room", "Players") == 16 &&
            Setting<bool>("advanced", "Match", "Enabled") && Setting<bool>("advanced", "Match", "Tasks") &&
            Setting<bool>("advanced", "Match", "Traps") && Setting<bool>("advanced", "Match", "PoisonAlarm") &&
            Setting<bool>("advanced", "Match", "FastPoison") &&
            RoleSetting<int>("fighter", "escape", "Skills", "FighterTugs") == 10 &&
            RoleSetting<int>("scarecrow", "duration", "Skills", "Scarecrow") == 13 &&
            Setting<bool>("advanced", "Match", "GoalRelight") && Setting<bool>("advanced", "Match", "GoalFlour") &&
            Setting<bool>("advanced", "Match", "GoalNapkins")
            : _writes == 0 && ReadOnly && ConfigDefaults(), "isolated match tab reset");
        Dump("reset-match");
        string matchDigest = Digest(Snapshot);
        Log($"reset stage=reset-match roles=True tasks=True writes={_writes - before} readonly={ReadOnly} sha256={matchDigest}");
        yield return Gate("reset-match", matchDigest);
        Require(PeerData("reset-match") == matchDigest, "matching root reset reset-match");

        // Restore the Match tab preset (Players 16->12, Traps/PoisonAlarm/FastPoison off) to match `before`.
        before = _writes;
        yield return Gate("ready-reset-preset");
        if (Host)
        {
            for (int p = 15; p >= 12; p--)
            {
                Click(Arrow(FindRow("Step", "总人数"), MinusCaption).transform);
                int target = p;
                yield return Until("restore players " + target, () => Setting<int>("qol", "Room", "Players") == target);
            }
            foreach (string label in new[] { Traps, Poison, FastPoison })
            {
                Click(RowSwitch(FindRow("Toggle", label)));
                string captured = label;
                yield return Until("restore " + captured, () => Value(captured, ToggleText(false)));
            }
        }
        yield return Until("reset-preset", () => Snapshot == original && MatchView(true, true), 5);
        NavigationOnly(true);
        string[] presetKeys =
        {
            "ratlab.qol/Room/Players", "ratlab.qol/Room/Players", "ratlab.qol/Room/Players", "ratlab.qol/Room/Players",
            "ratlab.advanced/Match/Traps", "ratlab.advanced/Match/PoisonAlarm", "ratlab.advanced/Match/FastPoison"
        };
        Require(Host ? _writes == before + presetKeys.Length && Changed.Skip(before).SequenceEqual(presetKeys)
            : _writes == 0 && ReadOnly && ConfigDefaults(), "isolated root reset reset-preset");
        Dump("reset-preset");
        string presetDigest = Digest(Snapshot);
        Log($"reset stage=reset-preset roles=True tasks=True writes={_writes - before} readonly={ReadOnly} sha256={presetDigest}");
        yield return Gate("reset-preset", presetDigest);
        Require(PeerData("reset-preset") == presetDigest, "matching root reset reset-preset");

        // Turn Enabled off -> matches tasks-only, then Tasks off -> matches neither.
        foreach (var (stage, roles, tasks, expected) in new[]
        {
            ("reset-tasks", false, true, tasksOnly),
            ("reset-neither", false, false, neither)
        })
        {
            before = _writes;
            yield return Gate("ready-" + stage);
            if (Host)
                Click(RowSwitch(FindRow("Head", tasks ? RolesEnabledTitle : TaskTitle)));
            yield return Until(stage, () => Snapshot == expected && MatchView(roles, tasks) &&
                SplitSnapshot(SnapshotRows, roles, tasks), 5);
            NavigationOnly(true);
            string expectedKey = "ratlab.advanced/Match/" + (tasks ? "Enabled" : "Tasks");
            Require(Host ? _writes == before + 1 && Changed.Last() == expectedKey &&
                Setting<bool>("advanced", "Match", "Enabled") == roles && Setting<bool>("advanced", "Match", "Tasks") == tasks
                : _writes == 0 && ReadOnly && ConfigDefaults(), "isolated root reset " + stage);
            Dump(stage);
            string digest = Digest(Snapshot);
            Log($"reset stage={stage} roles={roles} tasks={tasks} writes={_writes - before} readonly={ReadOnly} sha256={digest}");
            yield return Gate(stage, digest);
            Require(PeerData(stage) == digest, "matching root reset " + stage);
        }
    }

    private static IEnumerable<Func<bool>> ExerciseModes()
    {
        string original = Snapshot, tasksOnly = null;
        yield return OpenTab("match", () => MatchView(true, true));
        foreach (var (stage, key, roles, tasks) in RuleModes)
        {
            int writes = _writes;
            yield return Gate("ready-" + stage);
            if (Host)
                Click(RowSwitch(FindRow("Head", key == "Enabled" ? RolesEnabledTitle : TaskTitle)));
            yield return Until(stage, () => MatchView(roles, tasks) && SplitSnapshot(SnapshotRows, roles, tasks), 5);
            NavigationOnly(true);
            Dump(stage);
            Picture(stage);
            foreach (var wait in InspectRuleDetails(roles, tasks))
                yield return wait;
            Require(Host ? _writes == writes + 1 && Changed.Last() == "ratlab.advanced/Match/" + key &&
                Setting<bool>("advanced", "Match", "Enabled") == roles && Setting<bool>("advanced", "Match", "Tasks") == tasks
                : _writes == 0 && ConfigDefaults(), "independent root switch " + stage);
            Log($"rules stage={stage} roles={roles} tasks={tasks} readonly={ReadOnly}");
            yield return Gate(stage, RecordSnapshot(stage));
            Require(PeerData(stage) == Digest(Snapshot), "matching rules " + stage);
            if (stage == "tasks-only")
                tasksOnly = Snapshot;
            if (stage == "neither")
                foreach (var wait in CheckTabReset(original, tasksOnly, Snapshot))
                    yield return wait;
            if (_maps)
                foreach (var wait in ExerciseMaps(stage, roles, tasks))
                    yield return wait;
        }
        Require(MatchView(true, true) && ConfigDefaults(), "all room rules restored");
    }
}
