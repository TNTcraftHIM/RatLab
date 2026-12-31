using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Bootstrap;
using HarmonyLib;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    private const string RulesTitle = "职业与任务", RoleTitle = "职业对抗", TaskTitle = "任务异化";
    private const string RolePath = "ratlab.advanced/host.enabled", TaskPath = "ratlab.advanced/host.tasks";
    private const string RatsPath = "ratlab.advanced/page.rats", ChefsPath = "ratlab.advanced/page.chefs";
    private const string Preview = "按当前人数，抽到职业 1 只，普通鼠 0 只。";
    private const string RolesOff = "职业对抗已关，开局不抽鼠职。";
    private const string TasksOff = "任务异化已关。可先设置，开启后生效。";
    private static string TasksSolo => Catalog["tasks.solo"].Chinese;
    private static string TasksHome => Catalog["home.tasks"].Chinese;
    private static string RulesNotice => Catalog["home.notice"].Chinese;
    private static string BothOff => Catalog["home.both-off"].Chinese;
    private static string Paused => Catalog["home.challenge"].Chinese;
    private const string EscapeTitle = "挣脱所需按键（次）";
    private const string Wisp = "幽影", Traps = "鼠夹与受伤", Poison = "毒饵警报", FastPoison = "快速下药";
    private const string Tarot = "塔罗师", Gambler = "赌徒";
    private const string MoveCage = "厨师可搬空笼", CageHunger = "笼内饥饿加速";
    private const string Sites = "随机任务点", Phone = "随机电话号码", Pool = "扩展任务池", Content = "任务内容";
    private const string Priority = "扩展任务优先", Ovens = "两台微波炉同时运转", Toilets = "堵住男女厕马桶", Heist = "偷走戒指和预订牌";
    private const string Relight = "回头点灯", CageTiming = "开笼时机判定";
    private static readonly (string Key, string Title, bool Default)[] TaskSwitches =
    {
        ("ExpandedGoals", Pool, true),
        ("GoalPriority", Priority, false), ("GoalOvens", Ovens, true), ("GoalToilets", Toilets, true),
        ("GoalHeist", Heist, true), ("GoalRelight", Relight, false),
        ("ShuffleGoals", Sites, true), ("RandomPhone", Phone, true)
    };
    // Walk the four combinations one switch at a time, ending on the original settings.
    private static readonly (string Stage, string Key, bool Roles, bool Tasks)[] RuleModes =
    {
        ("tasks-only", "Enabled", false, true), ("neither", "Tasks", false, false),
        ("roles-only", "Enabled", true, false), ("combined", "Tasks", true, true)
    };
    // Ten role switches or steps and each task setting change once, then return to their original values.
    // The host also resets both root switches together, then turns each back off.
    private static int RuleWrites => 2 * (10 + TaskSwitches.Length) + RuleModes.Length + 4;

    private static bool SplitSnapshot(string[] rows, bool roles, bool tasks, bool challenge = false) =>
        BalanceSnapshot(rows, false) &&
        rows.Contains($"F\t{RolePath}\t{RoleTitle}\t{(roles ? 1 : 0)}") &&
        rows.Contains($"P\t{RatsPath}\t老鼠职业") && rows.Contains($"P\t{ChefsPath}\t厨师流派") &&
        rows.Contains($"F\t{TaskPath}\t{TaskTitle}\t{(tasks ? 1 : 0)}") &&
        rows.Where(row => row.StartsWith($"F\t{TaskPath}/", StringComparison.Ordinal))
            .Select(row => row.Split('\t')[1]).SequenceEqual(new[] { TaskPath + "/host.expanded-goals", TaskPath + "/host.goals" }) &&
        rows.Count(r => r == "D\t" + RulesNotice) == (!challenge && (roles || tasks) ? 1 : 0) &&
        rows.Count(r => r == "D\t" + BothOff) == (!challenge && !roles && !tasks ? 1 : 0) &&
        rows.Count(r => r == "D\t" + Paused) == (challenge ? 4 : 0) &&
        rows.Count(r => r == "D\t" + Preview) == (!challenge && roles ? 2 : 0) &&
        rows.Count(r => r == "D\t" + RolesOff) == (!challenge && !roles ? 2 : 0) &&
        // Challenges replace the task page intro. Both child pages still explain disabled presets.
        rows.Count(r => r == "D\t" + TasksOff) == (tasks ? 0 : challenge ? 2 : 3) &&
        // TaskRules is recorded before the parent resumes drawing its own summary.
        rows.Count(r => r == "D\t" + TasksSolo) == (!challenge && tasks && !roles ? 2 : 0) &&
        rows.Count(r => r == "D\t" + TasksHome) == (!challenge && tasks && !roles ? 0 : 1) &&
        !rows.Any(row => row.StartsWith($"P\t{TaskPath}/", StringComparison.Ordinal));

    private static bool PauseNotice(bool challenge) => challenge ? ReadableNote(Paused) : !FindRow("Note", Paused);

    private static bool RulePage(bool roles, bool tasks, bool challenge = false, bool current = false) => Page(RulesTitle) &&
        BalanceView(current) &&
        Feature(RoleTitle, roles) && Feature(TaskTitle, tasks) && Rows.Count(r => r.name == FeatureKind) == 2 &&
        PauseNotice(challenge) && (bool)FindRow("Note", BothOff) == (!challenge && !roles && !tasks) &&
        (bool)FindRow("Note", RulesNotice) == (!challenge && (roles || tasks)) &&
        (challenge || ReadableNote(roles || tasks ? RulesNotice : BothOff)) &&
        (bool)FindRow("Button", Catalog["page.reset"].Chinese) == Host && NoteFromCatalog("home.roles") &&
        (bool)FindRow("Note", TasksSolo) == (!challenge && tasks && !roles) &&
        (bool)FindRow("Note", TasksHome) == (challenge || !tasks || roles) &&
        FindRow("Button", "老鼠职业") && FindRow("Button", "厨师流派") &&
        !Rows.Any(r => r.name is "Toggle" or "Step" or "Value") && !FindRow("Button", "厨师通用");

    private static bool Combined() => RulePage(true, true);
    private static bool RolesEnabled() => RolePage(true);
    private static bool RolePreview(bool on, bool challenge) =>
        PauseNotice(challenge) && (bool)FindRow("Note", Preview) == (!challenge && on) &&
        (bool)FindRow("Note", RolesOff) == (!challenge && !on);
    private static bool RolePage(bool on, bool challenge = false, bool poison = false, bool timing = true, bool fast = false) =>
        Page(RoleTitle, RulesTitle) && RolePreview(on, challenge) &&
        !Rows.Any(BalanceRow) &&
        Value("全员职业", ToggleText(false)) && Value("技能鼠上限", "3", true) && Value(Traps, ToggleText(false)) &&
        NoteFromCatalog("map.traps") && NoteFromCatalog("map.heal") &&
        Value(CageTiming, ToggleText(timing)) && NoteFromCatalog("map.cage-check") &&
        Value(Poison, ToggleText(poison)) && NoteFromCatalog("map.poison-alarm") &&
        Value(FastPoison, ToggleText(fast)) && NoteFromCatalog("map.fast-poison") &&
        VisibleRows.Where(r => r.name is "Toggle" or "Value").SelectMany(Texts)
            .Where(t => t == Displayed(CageTiming) || t == Displayed(Poison) || t == Displayed(FastPoison))
            .SequenceEqual(new[] { Displayed(CageTiming), Displayed(Poison), Displayed(FastPoison) }) &&
        !FindRow("Button", "老鼠职业") && !FindRow("Button", "厨师流派") && FindRow("Button", "厨师通用") &&
        !Rows.Any(r => r.name == FeatureKind) && !FindRow("Button", Content);

    private static bool CommonPage(bool hunger, bool move = true) => Page("厨师通用", RoleTitle) &&
        FindRow("Button", "基础冷却") && Rows.Count(r => r.name is "Toggle" or "Step" or "Value") == 7 &&
        Value("大房抱鼠加速", ToggleText(true)) && NoteFromCatalog("chef.cage") &&
        Value("屏息", ToggleText(true)) && Value(MoveCage, ToggleText(move)) &&
        Value(CageHunger, ToggleText(hunger)) && NoteFromCatalog("chef.cage-hunger");

    private static bool TaskRowsInOrder()
    {
        var titles = new[] { Pool, Sites, "随机复活法阵", Phone, "任务锁定" }.Select(Displayed).ToArray();
        return VisibleRows.Where(r => r.name == FeatureKind || r.name == (Host ? "Toggle" : "Value"))
            .SelectMany(Texts).Where(titles.Contains).SequenceEqual(titles);
    }

    private static bool TaskPage(bool sites = true, bool phone = true, bool pool = true) =>
        Page(TaskTitle, RulesTitle) && Feature(Pool, pool) && Feature(Sites, sites) && !FindRow("Button", Content) &&
        TaskRowsInOrder() &&
        Value("随机复活法阵", ToggleText(true)) && Value(Phone, ToggleText(phone)) &&
        NoteFromCatalog("map.random-phone") && Value("任务锁定", ToggleText(false)) &&
        NoteFromCatalog("map.lock-trigger") &&
        !FindRow(Host ? "Toggle" : "Value", Traps) && !FindRow(Host ? "Toggle" : "Value", Poison) &&
        !FindRow(Host ? "Toggle" : "Value", FastPoison) &&
        Rows.Count(r => r.name == (Host ? "Toggle" : "Value")) == 3 && Rows.Count(r => r.name == FeatureKind) == 2;

    private static int ShuffledPlans()
    {
        // The host enabled every group. Compare the visible count to this build's complete table.
        // The missing-plugin guest can only inspect the received note.
        const string tag = "@map.sites,";
        var note = Snapshot.Split('\n').Select(line => line.Split('\t')).FirstOrDefault(fields =>
            fields.Length == 3 && fields[0] == "D" && fields[2].StartsWith(tag, StringComparison.Ordinal));
        if (note == null || !int.TryParse(note[2].Substring(tag.Length), out int count) ||
            count <= 0 || !NoteFromCatalog("map.sites", count))
            return 0;
        if (Host)
        {
            var advanced = Chainloader.PluginInfos["ratlab.advanced"].Instance.GetType().Assembly;
            var seating = advanced.GetType("RatLab.Advanced.Seating", true);
            if ((int)AccessTools.Field(seating, "Plans").GetValue(null) != count)
                return 0;
        }
        return count;
    }

    private static bool SitePage() => Rows.Count(r => r.name == (Host ? "Toggle" : "Value")) == 3 &&
        Value("警报器和接线盒", ToggleText(true)) && Value("咖啡机、电视、酒瓶和微波炉", ToggleText(true)) &&
        Value("保险箱和密码纸", ToggleText(true));

    private static bool PoolPage(string changed = null, bool tasks = true)
    {
        int selected = new[] { "GoalOvens", "GoalToilets", "GoalHeist", "GoalRelight" }
            .Count(key => MatchOption(key).Value);
        return Page(Pool, TaskTitle) &&
            Rows.Count(r => r.name == (Host ? "Toggle" : "Value")) == 5 && NoteFromCatalog("pool.draw") &&
            Value(Priority, ToggleText(changed == "GoalPriority")) && NoteFromCatalog("pool.priority-note") &&
            Value(Ovens, ToggleText(changed != "GoalOvens")) && NoteFromCatalog("pool.ovens-note") &&
            Value(Toilets, ToggleText(changed != "GoalToilets")) && NoteFromCatalog("pool.toilets-note", 4) &&
            Value(Heist, ToggleText(changed != "GoalHeist")) && NoteFromCatalog("pool.heist-note") &&
            Value(Relight, ToggleText(changed != "GoalRelight")) && NoteFromCatalog("pool.relight-note") &&
            (tasks ? NoteFromCatalog("map.goals", selected) : ReadableNote(TasksOff));
    }
    private static bool FighterPage(int presses) => Page("格斗家", "老鼠职业") && NoteFromCatalog("job.fighter") &&
        Rows.Count(r => r.name == (Host ? "Step" : "Value")) == 3 &&
        Value("爆发与挣脱冷却（秒）", "45", true) && Value("冲刺免耗时长（秒）", "4", true) &&
        Value(EscapeTitle, presses.ToString(), true);

    private static IEnumerable<Func<bool>> ExerciseFighter()
    {
        yield return Open("老鼠职业", Rats);
        yield return OpenDetails("格斗家", "老鼠职业", () => FighterPage(10));
        NavigationOnly(true);
        foreach (bool increase in new[] { true, false })
        {
            string stage = increase ? "FighterTugs-increased" : "FighterTugs-restored";
            int presses = increase ? 12 : 10;
            int before = _writes;
            yield return Gate("ready-" + stage);
            if (Host)
                Click(Arrow(FindRow("Step", EscapeTitle), increase ? "+" : "-").transform);
            yield return Until(stage, () => FighterPage(presses) &&
                SnapshotRows.Contains($"N\t{EscapeTitle}\t{presses}\t1"), 5);
            NavigationOnly(true);
            Require(Host ? _writes == before + 1 && Changed.Last() == "ratlab.advanced/Skills/FighterTugs" &&
                Setting<int>("advanced", "Skills", "FighterTugs") == presses : ReadOnly && _writes == 0 && ConfigDefaults(),
                "independent fighter step " + stage);
            Dump(stage);
            if (increase)
                Picture(stage);
            yield return Gate(stage, RecordSnapshot(stage));
            Require(PeerData(stage) == Digest(Snapshot), "matching fighter presses " + stage);
        }
        yield return Back("老鼠职业", Rats);
        yield return Back(RulesTitle, Combined);
        Require(ConfigDefaults() && _writes == (Host ? 4 : 0), "fighter presses restored");
    }

    private static IEnumerable<Func<bool>> CheckTaskDetails()
    {
        NavigationOnly(true);
        Require(TaskPage(), "two independent task feature rows");
        Dump("tasks");
        Picture("tasks");
        yield return OpenDetails(Pool, TaskTitle, () => PoolPage());
        NavigationOnly(true);
        Require(_writes == 0 && ConfigDefaults(), "four tasks selected and priority off");
        Dump("pool");
        Picture("pool");
        if (EnglishRules)
            foreach (var wait in CheckLanguageSwitch("pool", () => PoolPage()))
                yield return wait;
        yield return Back(TaskTitle, () => TaskPage());
        yield return OpenDetails(Sites, TaskTitle, SitePage);
        NavigationOnly(true);
        int plans = ShuffledPlans();
        Require(_writes == 0 && plans > 0, "three shuffle choices and complete table");
        Log($"shuffle plans={plans}");
        Dump("sites");
        Picture("sites");
        yield return Back(TaskTitle, () => TaskPage());
    }

    private static IEnumerable<Func<bool>> ExerciseSwitches()
    {
        yield return OpenDetails(RoleTitle, RulesTitle, RolesEnabled);
        foreach (var wait in ToggleSwitch("CageCheck", CageTiming, true, enabled => RolePage(true, timing: enabled)))
            yield return wait;
        foreach (var wait in ToggleSwitch("PoisonAlarm", Poison, false, enabled => RolePage(true, poison: enabled)))
            yield return wait;
        foreach (var wait in ToggleSwitch("FastPoison", FastPoison, false, enabled => RolePage(true, fast: enabled)))
            yield return wait;
        yield return Open("厨师通用", () => CommonPage(true));
        foreach (var wait in ToggleSwitch("MoveEmptyCage", MoveCage, true, enabled => CommonPage(true, enabled)))
            yield return wait;
        foreach (var wait in ToggleSwitch("CageHunger", CageHunger, true, enabled => CommonPage(enabled)))
            yield return wait;
        yield return Back(RoleTitle, RolesEnabled);
        yield return Back(RulesTitle, Combined);
        yield return Open("老鼠职业", Rats);
        foreach (var wait in ToggleSwitch("Wisp", Wisp, false, enabled => RatPage(enabled), RatsPath + "/job.wisp", "Rats"))
            yield return wait;
        foreach (var wait in ToggleSwitch("Tarot", Tarot, true, enabled => RatPage(false, tarot: enabled),
            RatsPath + "/job.tarot", "Rats"))
            yield return wait;
        yield return Back(RulesTitle, Combined);
        yield return Open("厨师流派", () => Chefs(false));
        foreach (var wait in ToggleSwitch("Gambler", Gambler, true, enabled => Chefs(false, gambler: enabled),
            ChefsPath + "/style.gambler", "Chef"))
            yield return wait;
        yield return Back(RulesTitle, Combined);
        yield return OpenDetails(TaskTitle, RulesTitle, () => TaskPage());
        foreach (var (key, title, initial) in TaskSwitches)
        {
            if (key == "GoalPriority")
                yield return OpenDetails(Pool, TaskTitle, () => PoolPage());
            if (key == "ShuffleGoals")
                yield return Back(TaskTitle, () => TaskPage());
            string path = key switch
            {
                "ShuffleGoals" => TaskPath + "/host.goals",
                "ExpandedGoals" => TaskPath + "/host.expanded-goals",
                _ => null
            };
            bool Visible(bool enabled) => key switch
            {
                "ShuffleGoals" => TaskPage(sites: enabled),
                "RandomPhone" => TaskPage(phone: enabled),
                "ExpandedGoals" => TaskPage(pool: enabled),
                _ => PoolPage(enabled == initial ? null : key)
            };
            foreach (var wait in ToggleSwitch(key, title, initial, Visible, path))
                yield return wait;
        }
        yield return Back(RulesTitle, Combined);
    }

    private static IEnumerable<Func<bool>> ToggleSwitch(string key, string title, bool initial, Func<bool, bool> visible,
        string path = null, string section = "Match")
    {
        foreach (bool restore in new[] { false, true })
        {
            int before = _writes;
            bool enabled = restore == initial;
            string stage = key + (restore ? "-restored" : "-changed");
            yield return Gate("ready-" + stage);
            if (Host)
                Click(FindRow(path == null ? "Toggle" : "Feature", title).Find("Switch"));
            string kind = path == null ? "B" : "F\t" + path;
            string record = kind + "\t" + title + (enabled ? "\t1" : "\t0");
            yield return Until(stage, () => SnapshotRows.Contains(record) && visible(enabled), 5);
            NavigationOnly(true);
            bool poolSwitch = key is "GoalPriority" or "GoalOvens" or "GoalToilets" or "GoalHeist" or "GoalRelight";
            if (poolSwitch)
                Require(SplitSnapshot(SnapshotRows, true, true) &&
                    SnapshotRows.Contains($"F\t{TaskPath}/host.expanded-goals\t{Pool}\t1"), "goal leaves master on " + stage);
            if (poolSwitch || key is "PoisonAlarm" or "FastPoison" or "MoveEmptyCage" or "CageHunger" or "Wisp" or "Tarot" or "Gambler" or
                "RandomPhone" or "CageCheck")
            {
                Dump(stage);
                if (!restore)
                    Picture(stage);
            }
            Require(Host ? _writes == before + 1 && Changed.Last() == $"ratlab.advanced/{section}/{key}" &&
                Setting<bool>("advanced", section, key) == enabled : _writes == 0 && ConfigDefaults(), "isolated switch " + stage);
            yield return Gate(stage, RecordSnapshot(stage));
            Require(PeerData(stage) == Digest(Snapshot), "matching switch " + stage);
        }
    }

    private static IEnumerable<Func<bool>> InspectRuleDetails(bool roles, bool tasks, bool challenge = false)
    {
        yield return OpenDetails(RoleTitle, RulesTitle, () => RolePage(roles, challenge));
        NavigationOnly(true);
        yield return Back(RulesTitle, () => RulePage(roles, tasks, challenge));
        yield return Open("老鼠职业", () => Rats() && RolePreview(roles, challenge));
        NavigationOnly(true);
        yield return Back(RulesTitle, () => RulePage(roles, tasks, challenge));
        yield return Open("厨师流派", () => Chefs(false));
        NavigationOnly(true);
        yield return Back(RulesTitle, () => RulePage(roles, tasks, challenge));
        yield return OpenDetails(TaskTitle, RulesTitle, () => TaskPage() &&
            PauseNotice(challenge) && (bool)FindRow("Note", TasksOff) == (!challenge && !tasks) &&
            (bool)FindRow("Note", TasksSolo) == (!challenge && tasks && !roles));
        NavigationOnly(true);
        yield return OpenDetails(Pool, TaskTitle, () => PoolPage(tasks: tasks));
        NavigationOnly(true);
        yield return Back(TaskTitle, () => TaskPage());
        yield return Back(RulesTitle, () => RulePage(roles, tasks, challenge));
    }

    private static IEnumerable<Func<bool>> CheckRootReset(string original, string tasksOnly, string neither)
    {
        // Compare each step with a previously captured state, including every unrelated setting.
        foreach (var (stage, roles, tasks, expected) in new[]
        {
            ("reset-both", true, true, original),
            ("reset-tasks", false, true, tasksOnly),
            ("reset-neither", false, false, neither)
        })
        {
            int before = _writes;
            yield return Gate("ready-" + stage);
            if (Host)
                Click(roles ? FindRow("Button", Catalog["page.reset"].Chinese) :
                    FindRow("Feature", tasks ? RoleTitle : TaskTitle).Find("Switch"));
            yield return Until(stage, () => Snapshot == expected && RulePage(roles, tasks) &&
                SplitSnapshot(SnapshotRows, roles, tasks), 5);
            NavigationOnly(true);
            string[] keys = roles ? new[] { "Enabled", "Tasks" } : new[] { tasks ? "Enabled" : "Tasks" };
            Require(Host ? _writes == before + keys.Length &&
                Changed.Skip(before).SequenceEqual(keys.Select(key => "ratlab.advanced/Match/" + key)) &&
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
        foreach (var (stage, key, roles, tasks) in RuleModes)
        {
            int writes = _writes;
            yield return Gate("ready-" + stage);
            if (Host)
                Click(FindRow("Feature", key == "Enabled" ? RoleTitle : TaskTitle).Find("Switch"));
            yield return Until(stage, () => RulePage(roles, tasks) && SplitSnapshot(SnapshotRows, roles, tasks), 5);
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
                foreach (var wait in CheckRootReset(original, tasksOnly, Snapshot))
                    yield return wait;
            if (_maps)
            {
                yield return Back();
                foreach (var wait in ExerciseMaps(stage, roles, tasks))
                    yield return wait;
                yield return Open(RulesTitle, () => RulePage(roles, tasks));
            }
        }
        Require(Combined() && ConfigDefaults(), "all room rules restored");
    }
}
