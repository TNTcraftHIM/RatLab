using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BepInEx.Configuration;
using RatLab.Advanced;
using RatLab.API;

internal static partial class Scenarios
{
    private static ConfigEntry<int> HostTimer(string key) =>
        (ConfigEntry<int>)_advanced.Config.Items[("Match", key)];

    // Enter on the module home with both systems enabled. Restore that preset before the gameplay scenarios.
    private static void CheckIndependentTaskPages(TextTable text)
    {
        var roles = MatchOption("Enabled");
        var tasks = MatchOption("Tasks");
        string range = text.Format("map.sites", 384);
        string pool = text.Format("map.goals", 3);
        bool Inactive() => UiProbe.Notes.Contains(text["tasks.off"]) && !UiProbe.Notes.Contains(text["tasks.solo"]) &&
            !UiProbe.Notes.Any(note => note.Contains("套摆位") || note.Contains("/3"));

        Require(Draw("原版任务增强") && roles.Value && !tasks.Value, "turning tasks off leaves roles on");
        OpenFeature("原版任务增强");
        Require(Inactive(), "disabled tasks do not advertise active layouts or a selected task count");
        OpenFeature("随机任务点");
        Require(Inactive() && UiProbe.Toggles.Count == 3, "the saved layout range remains editable while tasks are off");
        BackToPage("原版任务增强");
        OpenFeature("扩展任务池");
        Require(Inactive() && Draw("扩展任务优先") && MatchOption("GoalPriority").Value &&
            Draw("堵住男女厕马桶") && Inactive() && !MatchOption("GoalToilets").Value && !tasks.Value,
            "preparing a task pool does not enable tasks");
        BackToPage("原版任务增强");
        Require(!UiProbe.Buttons.Contains("任务内容"), "disabling tasks does not expose the experimental page");
        BackToPage("职业与任务");
        Require(Draw("原版任务增强") && roles.Value && tasks.Value,
            "start the module reset with both switches on so either missing reset is observable");
        Require(Draw("恢复本页默认") && !roles.Value && !tasks.Value &&
            MatchOption("GoalPriority").Value && !MatchOption("GoalToilets").Value && MatchOption("MoveEmptyCage").Value,
            "home reset switches both systems off without rewriting their child settings");
        Require(Draw("原版任务增强") && !roles.Value && tasks.Value && UiProbe.Notes.Contains(text["tasks.solo"]),
            "task-only mode shows the participant version requirement on the module home");
        OpenFeature("原版任务增强");
        Require(UiProbe.Notes.Contains(text["tasks.solo"]) && UiProbe.Notes.Contains(range) &&
            UiProbe.Notes.Contains(text.Format("map.goals", 2)) && !UiProbe.Notes.Contains(pool),
            "task-only mode uses the saved pair of tasks and full layout range");
        OpenFeature("扩展任务池");
        Require(UiProbe.Toggles["扩展任务优先"] && !UiProbe.Toggles["堵住男女厕马桶"] && Draw("堵住男女厕马桶") &&
            UiProbe.Notes.Contains(pool) && !roles.Value && MatchOption("GoalToilets").Value && MatchOption("GoalOvens").Value,
            "adding toilets preserves microwaves and keeps roles disabled");
        Require(Draw("两台微波炉同时运转") && Draw(HeistChinese) && !MatchOption("GoalHeist").Value &&
            Draw("恢复本页默认") && MatchOption("GoalHeist").Value && !MatchOption("GoalPriority").Value &&
            MatchOption("GoalToilets").Value && MatchOption("GoalOvens").Value && !roles.Value && tasks.Value,
            "resetting the pool restores all three cards with priority off");
        BackToPage("原版任务增强");
        BackToPage("职业与任务");
        Require(Draw("职业对抗") && roles.Value && tasks.Value && !UiProbe.Notes.Contains(text["tasks.solo"]),
            "enabling roles again preserves tasks and removes the task-only notice");
    }

    // Independent page contract. The harness uses actual settings captions, then
    // checks the BepInEx key changed by each click and the value sent on match start.
    private readonly struct Preset
    {
        internal readonly string Page, Key, Caption;
        internal readonly int Initial, Min, Max, Scale;
        internal bool HostOnly => Key == "WatchTenths";
        internal ConfigEntry<int> Entry => HostOnly ? HostTimer(Key) : Skill(Key);
        internal int Step => Key == nameof(Tuning.FighterTugs) ? 2 : 1;
        internal int Edited => Initial + (Initial == Max ? -Step : Step);

        internal Preset(string page, string key, string caption, int initial, int min, int max, int scale = 1)
        {
            Page = page;
            Key = key;
            Caption = caption;
            Initial = initial;
            Min = min;
            Max = max;
            Scale = scale;
        }
    }

    private static readonly Preset[] Presets =
    {
        new("欺诈师", nameof(Tuning.TricksterCd), "skill.decoy-cd", 30, 5, 120),
        new("欺诈师", nameof(Tuning.SixDecoyTenths), "skill.decoy", 30, 5, 100, 10),
        new("欺诈师", nameof(Tuning.SixDecoyBoostSeconds), "skill.boost", 3, 1, 10),
        new("欺诈师", nameof(Tuning.Acceleration), "skill.acceleration", 35, 5, 100),
        new("格斗家", nameof(Tuning.FighterCd), "skill.fighter-cd", 45, 5, 120),
        new("格斗家", nameof(Tuning.Stamina), "skill.stamina", 4, 1, 15),
        new("格斗家", nameof(Tuning.FighterTugs), "skill.escape", 10, 2, 30),
        new("傀儡师", nameof(Tuning.PuppetCost), "skill.mask-cost", 5, 1, 30),
        new("傀儡师", nameof(Tuning.PuppetDrainTenths), "skill.mask-drain", 10, 1, 50, 10),
        new("傀儡师", nameof(Tuning.PuppetCd), "skill.puppet-cd", 20, 5, 120),
        new("侦察员", nameof(Tuning.Scout), "skill.scan", 4, 2, 15),
        new("侦察员", nameof(Tuning.ScoutRest), "skill.scan-rest", 12, 1, 60),
        new("侦察员", nameof(Tuning.ScoutRecharge), "skill.scan-refill", 6, 1, 20),
        new("飞鼠", nameof(Tuning.GlideCost), "skill.glide-cost", 18, 5, 100),
        new("飞鼠", nameof(Tuning.GlideDescentTenths), "skill.glide-drop", 6, 3, 30, 10),
        new("飞鼠", nameof(Tuning.GlideSpeed), "skill.glide-speed", 25, 0, 100),
        new("飞鼠", nameof(Tuning.GlideSprint), "skill.glide-sprint", 45, 0, 100),
        new("飞鼠", nameof(Tuning.WallCost), "skill.kick-cost", 25, 10, 60),
        new("百变鼠", nameof(Tuning.RotationSeconds), "skill.rotation", 30, 10, 90),
        new("通灵师", nameof(Tuning.Spirit), "skill.spirit", 16, 4, 30),
        new("通灵师", nameof(Tuning.SpiritRest), "skill.spirit-rest", 10, 1, 60),
        new("通灵师", nameof(Tuning.SpiritRecharge), "skill.spirit-refill", 3, 1, 20),
        new("萨满", nameof(Tuning.ThunderCd), "skill.thunder-cd", 90, 10, 180),
        new("魔术师", nameof(Tuning.SwapCd), "skill.swap-cd", 20, 5, 120),
        new("魔术师", nameof(Tuning.SwapCost), "skill.swap-cost", 15, 0, 60),
        new("回声者", nameof(Tuning.WarningTenths), "skill.warning", 18, 3, 30, 10),
        new("回声者", nameof(Tuning.EchoTenths), "skill.echo", 15, 5, 100, 10),
        new("守望者", nameof(Tuning.Scarecrow), "skill.scarecrow", 10, 1, 20),
        new("守望者", "WatchTenths", "chef.watch", 6, 2, 20, 10),
        new("守望者", nameof(Tuning.RecallWindupTenths), "skill.recall-windup", 8, 3, 30, 10),
        new("追猎者", nameof(Tuning.HuntSeconds), "skill.hunt-time", 20, 2, 20),
        new("追猎者", nameof(Tuning.HuntSpeed), "skill.hunt-speed", 25, 5, 60),
        new("追猎者", nameof(Tuning.HuntPressure), "skill.hunt-pressure", 15, 0, 20),
        new("厨师通用", nameof(Tuning.ChefCd), "skill.chef-cd", 30, 5, 120),
        new("厨师通用", nameof(Tuning.ChefMidCd), "skill.chef-mid-cd", 26, 5, 120),
        new("厨师通用", nameof(Tuning.ChefLargeCd), "skill.chef-large-cd", 22, 5, 120),
        new("厨师通用", nameof(Tuning.BreathSeconds), "skill.breath", 5, 1, 15),
        new("厨师通用", nameof(Tuning.BreathCd), "skill.breath-cd", 20, 5, 120),
        new("厨师通用", nameof(Tuning.CageCd), "skill.cage-cd", 60, 5, 180)
    };

    private static readonly (string Page, string Key)[] RatPages =
    {
        ("欺诈师", "Trickster"), ("格斗家", "Fighter"), ("傀儡师", "Puppeteer"),
        ("侦察员", "Scout"), ("飞鼠", "Glider"), ("百变鼠", "Wildcard"), ("幽影鼠", "Wisp"),
        ("通灵师", "Medium"), ("萨满", "Shaman"), ("魔术师", "Magician")
    };

    private static readonly (string Page, string Key)[] ChefPages =
    {
        ("回声者", "Listen"), ("守望者", "Scarecrow"), ("隐行者", "Cloak"),
        ("牧羊人", "Shepherd"), ("追猎者", "Hunter"), ("枪手", "Gunslinger"), ("放逐者", "Exile")
    };

    private static void CheckBalancePreset(TextTable text)
    {
        var old = new[] { ("GlideCost", 25), ("GlideDescentTenths", 9), ("Spirit", 10), ("SpiritRest", 12),
            ("SpiritRecharge", 4), ("EchoTenths", 25), ("WarningTenths", 10), ("Scarecrow", 6) };
        string button = text["skill.rebalance"];
        Require(button == "应用本版平衡（8 项）" && !UiProbe.Buttons.Contains(button),
            "the balance action stays hidden with the default eight values");
        foreach (var (key, value) in old)
            Skill(key).Value = value;
        Skill("FighterCd").Value = 33;
        HostTimer("WatchTenths").Value = 12;
        Draw();
        Require(old.All(p => Skill(p.Item1).Value == p.Item2) && UiProbe.Notes.Contains(text["skill.rebalance-scope"]),
            "opening the module describes the opt-in balance preset without changing imported values");
        Require(Draw(button) && old.All(p => Skill(p.Item1).Value == (byte)typeof(Tuning).GetField(p.Item1).GetValue(Tuning.Defaults)) &&
            Skill("FighterCd").Value == 33 && HostTimer("WatchTenths").Value == 12,
            "the preset restores all eight inputs and leaves unrelated rat and host values alone");
        Draw();
        Require(!UiProbe.Buttons.Contains(button), "a customized non-preset timer does not offer the balance action");
        Skill(nameof(Tuning.Scarecrow)).Value = 11;
        Require(Draw(button) && Skill(nameof(Tuning.Scarecrow)).Value == 10 && Skill("FighterCd").Value == 33,
            "a single edited scarecrow duration can be restored separately");
        Skill("FighterCd").Value = 45;
        HostTimer("WatchTenths").Value = 6;
    }

    private static void CheckSkillPages()
    {
        var text = new TextTable(_advanced.GetType(), "settings");
        var fields = typeof(Tuning).GetFields(BindingFlags.Instance | BindingFlags.Public);
        Require(Presets.Length == 39 && Presets.Select(p => p.Key).Distinct().Count() == 39 &&
            Presets.Count(p => p.HostOnly) == 1 && fields.Length == 38 &&
            fields.All(f => Presets.Any(p => !p.HostOnly && p.Key == f.Name && p.Initial == (byte)f.GetValue(Tuning.Defaults))) &&
            Presets.All(p => p.Entry.Value == p.Initial), "the matrix covers the 38 wire values and one host-only setting once each");
        OpenRolesPage();
        CheckBalancePreset(text);
        var seen = new HashSet<string>();
        void Page(string title)
        {
            var controls = Presets.Where(p => p.Page == title).ToArray();
            Require(UiProbe.Steps.Count == controls.Length && UiProbe.Scales.Count == controls.Length &&
                controls.All(p => UiProbe.Steps.ContainsKey(text[p.Caption]) && UiProbe.Scales[text[p.Caption]] == p.Scale) &&
                !UiProbe.Steps.ContainsKey("挣脱按键次数") && !UiProbe.Steps.ContainsKey("落地禁抓"),
                $"{title} shows only its own numeric controls in the right units");
            if (controls.Length == 0)
            {
                Require(title is "隐行者" or "牧羊人" or "幽影鼠" or "枪手" or "放逐者" &&
                    !Draw("恢复本页默认") && UiProbe.Notes.Count >= 2,
                    $"{title} offers an explanation without a meaningless reset");
                if (title == "枪手")
                    Require(UiProbe.Notes.Contains(text.Format("chef.gunslinger", 10, 3, 3)) &&
                        UiProbe.Notes.Any(note => note.Contains("10") && note.Contains("3 发") && note.Contains("掉枪并眩晕 3 秒")),
                        "the Chinese description states the duel limits, gun drop and three-second stun");
                if (title == "放逐者")
                    Require(UiProbe.Notes.Contains(text.Format("chef.exile", 30)) &&
                        UiProbe.Notes.Contains(text["chef.exile-return"]) && text["chef.exile-return"].Contains("20%") &&
                        UiProbe.Notes.Any(note => note.Contains("30") && note.Contains("跳缝") && note.Contains("方向挑战")),
                        "the Chinese Exiler detail names both courses and the shared deadline");
                return;
            }
            foreach (var preset in controls)
            {
                string name = text[preset.Caption];
                var entry = preset.Entry;
                var neighbors = Presets.Where(p => p.Key != preset.Key).ToDictionary(p => p.Key, p => p.Entry.Value);
                Require(seen.Add(preset.Key) && UiProbe.Steps[name] == preset.Initial && entry.Value == preset.Initial &&
                    Draw(name + (preset.Edited > preset.Initial ? "+" : "-")) && entry.Value == preset.Edited &&
                    Presets.Where(p => p.Key != preset.Key).All(p => p.Entry.Value == neighbors[p.Key]),
                    $"{title}/{preset.Key} is reachable once and changes by its configured step");
                entry.Value = preset.Min;
                Require(!Draw(name + "-") && entry.Value == preset.Min && Draw(name + "+") && entry.Value == preset.Min + preset.Step,
                    $"{title}/{preset.Key} respects its lower bound");
                entry.Value = preset.Max;
                Require(!Draw(name + "+") && entry.Value == preset.Max && Draw(name + "-") && entry.Value == preset.Max - preset.Step,
                    $"{title}/{preset.Key} respects its upper bound");
                entry.Value = preset.Edited;
            }
            var outside = Presets.Where(p => p.Page != title).ToDictionary(p => p.Key, p => p.Entry.Value);
            Require(Draw("恢复本页默认") && controls.All(p => p.Entry.Value == p.Initial && UiProbe.Steps[text[p.Caption]] == p.Initial) &&
                Presets.Where(p => p.Page != title).All(p => p.Entry.Value == outside[p.Key]),
                $"{title} restores its own values only, leaving all other edited pages untouched");
            foreach (var p in controls)
                Require(Draw(text[p.Caption] + (p.Edited > p.Initial ? "+" : "-")) && p.Entry.Value == p.Edited,
                    $"{title}/{p.Key} saves an edit after reset");
        }

        void Group(string parent, string section, (string Page, string Key)[] roles)
        {
            OpenPage(parent);
            Require(UiProbe.Toggles.Count == roles.Length && UiProbe.Steps.Count == 0 &&
                UiProbe.Buttons.SetEquals(roles.Select(p => p.Page + " ›").Concat(new[] { "恢复本页默认", "返回职业对抗" })),
                $"{parent} exposes each quick switch and one distinct detail link");
            foreach (var (title, key) in roles)
            {
                var toggle = (ConfigEntry<bool>)_advanced.Config.Items[(section, key)];
                bool original = toggle.Value;
                var neighbors = UiProbe.Toggles.Where(p => p.Key != title).ToArray();
                Require(Draw(title) && toggle.Value != original && UiProbe.Notes.Contains(parent) &&
                    neighbors.All(pair => UiProbe.Toggles[pair.Key] == pair.Value), $"{title} toggles only its own role");
                if (toggle.Value)
                    Require(Draw(title) && !toggle.Value, $"disable {title} before editing");
                OpenFeature(title);
                Page(title);
                BackToPage(parent);
                Require(!toggle.Value && !UiProbe.Toggles[title] && (!original || Draw(title) && toggle.Value),
                    $"{title} edits do not enable the role and its quick switch restores the original state");
            }
            BackToPage("职业对抗");
        }
        Group("老鼠职业", "Rats", RatPages);
        Group("厨师流派", "Chef", ChefPages);
        OpenPage("厨师通用");
        Require(Draw("屏息") && !UiProbe.Toggles["屏息"] && !UiProbe.Toggles["厨师可搬空笼"] &&
            Draw("大房抱鼠加速") && !UiProbe.Toggles["大房抱鼠加速"], "all chef utilities can be disabled before editing");
        Page("厨师通用");
        Require(seen.Count == 39 && Presets.All(p => p.Entry.Value == p.Edited) &&
            UiProbe.Toggles["屏息"] && UiProbe.Toggles["大房抱鼠加速"] && !UiProbe.Toggles["厨师可搬空笼"],
            "all 39 presets retain independent edits after the utility-only reset");
        BackToPage("职业对抗");
        BackToPage("职业与任务");
        OpenFeature("原版任务增强");
        Require(Draw("任务锁定") && Draw("任务锁定（秒）+") && Draw("任务锁定") &&
            HostTimer("GoalLockSeconds").Value == 31 && !UiProbe.Steps.ContainsKey("任务锁定（秒）") &&
            Draw("恢复本页默认") && HostTimer("GoalLockSeconds").Value == 30 &&
            Presets.All(p => p.Entry.Value == p.Edited), "map reset restores a hidden lock timer and no skill values");
        BackToPage("职业与任务");
        OpenFeature("职业对抗");
        OpenPage("老鼠职业");
        Require(Draw("欺诈师") && Draw("幽影鼠") && !JobSwitch(Job.Wisp).Value && Draw("恢复本页默认") &&
            UiProbe.Toggles.Count == 10 && UiProbe.Toggles.Values.All(on => on) && JobSwitch(Job.Wisp).Value &&
            Presets.All(p => p.Entry.Value == p.Edited), "the role list reset restores all ten roles and leaves all details alone");
        Require(Draw("百变鼠") && !JobSwitch(Job.Wildcard).Value, "restore the earlier wildcard exclusion");
        BackToPage("职业对抗");
        BackToPage("职业与任务");
        BackToRules();

        // Compare actual snapshots, not just the config dictionary. Perturb every
        // field so a missing binding cannot hide behind its opening default.
        object edited = Tuning.Defaults;
        foreach (var field in fields)
            field.SetValue(edited, (byte)Presets.Single(p => p.Key == field.Name).Edited);
        StartRound(487.25f);
        Require(Last(Chef).Tuning.Equals(edited) && Game.RatControllers.All(rat => Last(rat).Tuning.Equals(edited)),
            "all 38 edits survive lobby navigation and reach every player's opening frame");
        foreach (var preset in Presets)
            preset.Entry.Value = preset.Initial;
        Require(Presets.Where(p => p.HostOnly).All(p =>
            (int)_advanced.GetType().GetProperty(p.Key, BindingFlags.NonPublic | BindingFlags.Static).GetValue(null) == p.Edited),
            "the host captured the alert time before the in-match config edit");
        EnterLobby(487.5f);
    }
}
