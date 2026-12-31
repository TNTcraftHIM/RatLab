using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using BepInEx.Configuration;
using RatLab.Advanced;
using RatLab.API;

internal static partial class Scenarios
{
    private static void CheckConfigBinding()
    {
        if (_config != null)
            CheckDisabledConfigDependency();
        foreach (bool autosave in new[] { true, false })
        {
            var file = new ConfigFile { SaveOnConfigSet = autosave };
            file.Saved[("Match", "Enabled")] = true;
            void Bind(ConfigFile config)
            {
                config.Bind("Match", "Enabled", false, "");
                config.Bind("Match", "Tasks", false, "");
            }
            file.BindOptions(Bind);
            file.BindOptions(Bind);
            var enabled = (ConfigEntry<bool>)file.Items[("Match", "Enabled")];
            Require(file.SaveOnConfigSet == autosave && file.Saves == (autosave ? 1 : 0) &&
                enabled.Value && !enabled.DefaultValue && file.Saved.ContainsKey(("Match", "Tasks")) == autosave,
                "rebinding the same keys cannot save again or replace a preset");
            enabled.Value = false;
            Require(file.Saves == (autosave ? 2 : 0) && (bool)file.Saved[("Match", "Enabled")] == !autosave,
                "later edits use the original save policy");

            var interrupted = new ConfigFile { SaveOnConfigSet = autosave };
            var error = new InvalidOperationException("interrupted bind");
            try
            {
                interrupted.BindOptions(config =>
                {
                    config.Bind("Match", "Enabled", false, "");
                    throw error;
                });
                throw new InvalidOperationException("binding failure was swallowed");
            }
            catch (InvalidOperationException caught) when (caught == error)
            {
                Require(interrupted.SaveOnConfigSet == autosave && interrupted.Saves == 0 && interrupted.Saved.Count == 0,
                    "a failed bind restores autosave without persisting partial defaults");
            }
        }
    }

    private static void CheckDisabledConfigDependency()
    {
        // Keep a live renderer while another copy tries to start against a disabled API.
        var candidate = (BepInEx.BaseUnityPlugin)Activator.CreateInstance(_config.GetType());
        int clears = UiProbe.LobbyNoteClears;
        bool active = _api.enabled;
        try
        {
            _api.enabled = false;
            Invoke(candidate, "Awake");
            throw new InvalidOperationException("Config did not report the disabled API.");
        }
        catch (TargetInvocationException failure) when (failure.InnerException?.InnerException is InvalidOperationException logged)
        {
            // The Unity stand-in throws from LogException so the original dependency failure is observable.
            Require(!candidate.enabled && logged.Message.Contains("ratlab.config") &&
                logged.InnerException?.Message.Contains(Panel.Id) == true,
                "a failed Config startup identifies both modules and disables the new instance");
        }
        finally
        {
            _api.enabled = active;
            Invoke(candidate, "OnDestroy");
        }
        Require(_config.isActiveAndEnabled && UiProbe.LobbyNoteClears == clears &&
            !HarmonyLib.Harmony.HasAnyPatches("ratlab.config"),
            "a rejected Config cannot replace or dispose the original renderer or install patches");
    }

    private static ConfigEntry<int> HostTimer(string key) =>
        (ConfigEntry<int>)_advanced.Config.Items[("Match", key)];

    // The Tasks tab is one sheet: the extra pool and its five choices, the shuffled sites and their three groups,
    // then the three extras.
    private static void CheckTaskOrder()
    {
        var text = new TextTable(_advanced.GetType(), "settings");
        var toggles = new[]
        {
            "host.expanded-goals", "pool.ovens", "pool.toilets", "pool.heist", "pool.relight", "pool.priority",
            "host.goals", "map.walls", "map.equipment", "map.safe", "host.ritual", "host.random-phone", "host.lock"
        }.Select(key => text[key]).ToArray();
        Require(UiProbe.PageRows.Where(UiProbe.Toggles.ContainsKey).SequenceEqual(toggles),
            "the extra task pool comes first, then the shuffled sites, each followed by its own choices, then the extras");
    }

    // Enter on the module home with both systems enabled. Restore that preset before the gameplay scenarios.
    private static void RequireBothOffNotice(TextTable text)
    {
        string roles = text["host.enabled"], tasks = text["host.tasks"];
        string note = text["home.both-off"], reset = text["page.reset"];
        Require(!UiProbe.Toggles[roles] && !UiProbe.Toggles[tasks] && UiProbe.Notes.Contains(note) &&
            note.Contains(roles) && note.Contains(tasks) && note.Contains(reset) &&
            !UiProbe.Notes.Contains(text["home.notice"]) && !UiProbe.Notes.Contains(text["home.challenge"]) &&
            !UiProbe.Notes.Contains(text["tasks.solo"]) && UiProbe.Buttons.Contains(reset) == !Panel.ReadOnly,
            "the disabled preset names both switches and the host's reset action in the current language");
    }

    private static void CheckIndependentTaskPages(TextTable text)
    {
        var roles = MatchOption("Enabled");
        var tasks = MatchOption("Tasks");
        string range = text.Format("map.sites", 384);
        string pool = text.Format("map.goals", 3);
        bool Inactive() => UiProbe.Notes.Contains(text["tasks.off"]) && !UiProbe.Notes.Contains(text["tasks.solo"]) &&
            !UiProbe.Notes.Contains(range) && !UiProbe.Notes.Any(note => note.Contains("/4"));

        OpenFeature("职业对抗");
        Require(UiProbe.Toggles["开笼时机判定"] && UiProbe.Notes.Contains(text["map.cage-check"]) &&
            Draw("开笼时机判定") && !MatchOption("CageCheck").Value && roles.Value && tasks.Value,
            "the host can turn off cage timing independently of either master");
        Require(UiProbe.Toggles["快速下药"] && UiProbe.Notes.Contains(text["map.fast-poison"]) &&
            MatchOption("FastPoison").Value && MatchOption("PoisonAlarm").Value,
            "the host starts both poison aids independently");
        BackToPage("职业与任务");
        Require(Draw("任务异化") && roles.Value && !tasks.Value, "turning tasks off leaves roles on");
        Draw();
        Require(UiProbe.Notes.Contains(text["home.notice"]) && !UiProbe.Notes.Contains(text["home.both-off"]),
            "roles alone keep the normal version notice");
        OpenFeature("任务异化");
        Require(Inactive(), "disabled tasks do not advertise active layouts or a selected task count");
        OpenFeature("随机任务点");
        Require(Inactive() && UiProbe.Toggles.Count == 3, "the saved layout range remains editable while tasks are off");
        BackToPage("任务异化");
        OpenFeature("扩展任务池");
        Require(Inactive() && Draw("扩展任务优先") && MatchOption("GoalPriority").Value &&
            Draw("堵住男女厕马桶") && Inactive() && !MatchOption("GoalToilets").Value && !tasks.Value,
            "preparing a task pool does not enable tasks");
        BackToPage("任务异化");
        Require(!UiProbe.Buttons.Contains("任务内容"), "disabling tasks does not expose the experimental page");
        BackToPage("职业与任务");
        Require(Draw("职业对抗") && !roles.Value && !tasks.Value,
            "start the module reset with both switches off so either missing reset is observable");
        int saves = _advanced.Config.Saves;
        Draw();
        RequireBothOffNotice(text);
        const string id = "example.both-off-challenge";
        var modules = BepInEx.Bootstrap.Chainloader.PluginInfos;
        modules.Add(id, new BepInEx.PluginInfo { Instance = new GoalPlugin { Selected = true } });
        try
        {
            Draw();
            Require(UiProbe.Notes.Contains(text["home.challenge"]) && !UiProbe.Notes.Contains(text["home.both-off"]) &&
                !UiProbe.Notes.Contains(text["home.notice"]), "a selected challenge takes precedence over both disabled switches");
        }
        finally
        {
            modules.Remove(id);
        }
        SokLoc.instance.CurrentLanguage = "English";
        Draw();
        RequireBothOffNotice(text);
        SokLoc.instance.CurrentLanguage = "Chinese (Simplified)";
        Draw();
        Require(!roles.Value && !tasks.Value && _advanced.Config.Saves == saves,
            "previewing a challenge and switching languages do not enable or save either option");
        Require(Draw("恢复本页默认") && roles.Value && tasks.Value &&
            !MatchOption("CageCheck").Value && MatchOption("FastPoison").Value &&
            MatchOption("GoalPriority").Value && !MatchOption("GoalToilets").Value && MatchOption("MoveEmptyCage").Value,
            "home reset enables both systems without rewriting their child settings");
        Require(Draw("职业对抗") && !roles.Value && tasks.Value && UiProbe.Notes.Contains(text["tasks.solo"]) &&
            UiProbe.Notes.Contains(text["home.notice"]) && !UiProbe.Notes.Contains(text["home.both-off"]) &&
            text["home.notice"].Contains("全员同版") &&
            text["tasks.solo"].Contains("角色沿用原版"),
            "the module home distinguishes the version requirement from task-only play with native roles");
        OpenFeature("任务异化");
        Require(UiProbe.Notes.Contains(text["tasks.solo"]) && UiProbe.Notes.Contains(range),
            "task-only mode keeps its task-only note and full layout range");
        Require(!UiProbe.Toggles.ContainsKey("开笼时机判定") && !UiProbe.Toggles.ContainsKey("快速下药"),
            "task-only mode hides role-only controls");
        Require(UiProbe.Notes.Contains(text.Format("map.goals", 2)) && !UiProbe.Notes.Contains(pool),
            "task-only mode shows the two current task candidates");
        int summary = UiProbe.PageRows.IndexOf(text.Format("map.goals", 2));
        Require(UiProbe.PageRows.IndexOf("扩展任务池") < summary && summary < UiProbe.PageRows.IndexOf("随机任务点") &&
            UiProbe.PageRows.IndexOf("随机任务点") < UiProbe.PageRows.IndexOf(range) &&
            UiProbe.PageRows.IndexOf(range) < UiProbe.PageRows.IndexOf("随机复活法阵"),
            "task count and layout count follow their respective switches");
        OpenFeature("扩展任务池");
        Require(UiProbe.Toggles["扩展任务优先"] && !UiProbe.Toggles["堵住男女厕马桶"] && Draw("堵住男女厕马桶") &&
            UiProbe.Notes.Contains(pool) && !roles.Value && MatchOption("GoalToilets").Value && MatchOption("GoalOvens").Value,
            "adding toilets preserves microwaves and keeps roles disabled");
        MatchOption("GoalOvens").Value = MatchOption("GoalHeist").Value = MatchOption("GoalRelight").Value = false;
        Require(!MatchOption("GoalOvens").Value && !MatchOption("GoalHeist").Value && !MatchOption("GoalRelight").Value,
            "selected task details can be disabled");
        Require(Draw("恢复本页默认") && MatchOption("GoalHeist").Value && !MatchOption("GoalRelight").Value &&
            !MatchOption("GoalPriority").Value && MatchOption("GoalToilets").Value && MatchOption("GoalOvens").Value &&
            !roles.Value && tasks.Value, "resetting the pool restores three approved cards with relight off and priority off");
        BackToPage("任务异化");
        Require(Draw("恢复本页默认") && !MatchOption("CageCheck").Value && MatchOption("FastPoison").Value && tasks.Value && !roles.Value,
            "task settings preserve both role-only timing preferences");
        BackToPage("职业与任务");
        OpenFeature("职业对抗");
        Require(!UiProbe.Toggles["开笼时机判定"] && UiProbe.Toggles["快速下药"] && Draw("恢复本页默认") &&
            MatchOption("CageCheck").Value && MatchOption("FastPoison").Value && tasks.Value && !roles.Value,
            "the role detail reset restores both timing defaults without enabling roles");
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
        internal int Step => Key switch
        {
            nameof(Tuning.FighterTugs) => 2,
            nameof(Tuning.ExileRingTenths) or nameof(Tuning.FighterStunTenths) => 5,
            _ => 1
        };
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

    private static readonly Preset[] AllPresets = SkillPresets();
    // A ported role takes its sliders along to its own section. Its bytes in Tuning stay until every role has moved.
    private static Preset[] Presets => AllPresets.Where(p => Registered(p.Page) == null).ToArray();
    private static FieldInfo[] TuningSettings => typeof(Tuning).GetFields(BindingFlags.Instance | BindingFlags.Public)
        .Where(f => !AllPresets.Any(p => p.Key == f.Name && Registered(p.Page) != null)).ToArray();

    private static Preset[] SkillPresets()
    {
        var options = new List<Preset>
        {
            new(nameof(Job.Trickster), nameof(Tuning.TricksterCd), "skill.decoy-cd", 30, 5, 120),
            new(nameof(Job.Trickster), nameof(Tuning.SixDecoyTenths), "skill.decoy", 30, 5, 100, 10),
            new(nameof(Job.Trickster), nameof(Tuning.SixDecoyBoostSeconds), "skill.boost", 3, 1, 10),
            new(nameof(Job.Trickster), nameof(Tuning.Acceleration), "skill.acceleration", 35, 5, 100),
            new(nameof(Job.Fighter), nameof(Tuning.FighterCd), "skill.fighter-cd", 45, 5, 120),
            new(nameof(Job.Fighter), nameof(Tuning.Stamina), "skill.stamina", 4, 1, 15),
            new(nameof(Job.Fighter), nameof(Tuning.FighterTugs), "skill.escape", 8, 2, 30),
            new(nameof(Job.Fighter), nameof(Tuning.FighterStunTenths), "skill.fighter-stun", 10, 5, 20, 10),
            new(nameof(Job.Puppeteer), nameof(Tuning.PuppetCost), "skill.mask-cost", 5, 1, 30),
            new(nameof(Job.Puppeteer), nameof(Tuning.PuppetDrainTenths), "skill.mask-drain", 10, 1, 50, 10),
            new(nameof(Job.Puppeteer), nameof(Tuning.PuppetCd), "skill.puppet-cd", 20, 5, 120),
            new(nameof(Job.Scout), nameof(Tuning.Scout), "skill.scan", 4, 2, 15),
            new(nameof(Job.Scout), nameof(Tuning.ScoutRest), "skill.scan-rest", 6, 0, 60),
            new(nameof(Job.Scout), nameof(Tuning.ScoutRecharge), "skill.scan-refill", 6, 1, 20),
            new(nameof(Job.Glider), nameof(Tuning.GlideCost), "skill.glide-cost", 18, 5, 100),
            new(nameof(Job.Glider), nameof(Tuning.GlideDescentTenths), "skill.glide-drop", 6, 3, 30, 10),
            new(nameof(Job.Glider), nameof(Tuning.GlideSpeed), "skill.glide-speed", 25, 0, 100),
            new(nameof(Job.Glider), nameof(Tuning.GlideSprint), "skill.glide-sprint", 45, 0, 100),
            new(nameof(Job.Glider), nameof(Tuning.WallCost), "skill.kick-cost", 25, 10, 60),
            new(nameof(Job.Wildcard), nameof(Tuning.RotationSeconds), "skill.rotation", 30, 10, 90),
            new(nameof(Job.Medium), nameof(Tuning.Spirit), "skill.spirit", 16, 4, 30),
            new(nameof(Job.Medium), nameof(Tuning.SpiritRest), "skill.spirit-rest", 0, 0, 60),
            new(nameof(Job.Medium), nameof(Tuning.SpiritRecharge), "skill.spirit-refill", 3, 1, 20),
            new(nameof(Job.Shaman), nameof(Tuning.ThunderCd), "skill.thunder-cd", 90, 10, 180),
            new(nameof(Job.Magician), nameof(Tuning.SwapCd), "skill.swap-cd", 20, 5, 120),
            new(nameof(Job.Magician), nameof(Tuning.SwapCost), "skill.swap-cost", 15, 0, 60),
            new(nameof(ChefStyle.Listen), nameof(Tuning.WarningTenths), "skill.warning", 5, 3, 30, 10),
            new(nameof(ChefStyle.Listen), nameof(Tuning.EchoTenths), "skill.echo", 15, 5, 100, 10),
            new(nameof(ChefStyle.Scarecrow), nameof(Tuning.Scarecrow), "skill.scarecrow", 15, 1, 20),
            new(nameof(ChefStyle.Scarecrow), "WatchTenths", "chef.watch", 6, 2, 20, 10),
            new(nameof(ChefStyle.Scarecrow), nameof(Tuning.RecallWindupTenths), "skill.recall-windup", 8, 3, 30, 10),
            new(nameof(ChefStyle.Hunter), nameof(Tuning.HuntSeconds), "skill.hunt-time", 20, 2, 20),
            new(nameof(ChefStyle.Hunter), nameof(Tuning.HuntSpeed), "skill.hunt-speed", 25, 5, 60),
            new(nameof(ChefStyle.Hunter), nameof(Tuning.HuntPressure), "skill.hunt-pressure", 15, 0, 20),
            new("page.cooldowns", nameof(Tuning.ChefCd), "skill.chef-cd", 30, 5, 120),
            new("page.cooldowns", nameof(Tuning.ChefMidCd), "skill.chef-mid-cd", 26, 5, 120),
            new("page.cooldowns", nameof(Tuning.ChefLargeCd), "skill.chef-large-cd", 22, 5, 120),
            new("page.common", nameof(Tuning.BreathSeconds), "skill.breath", 5, 1, 15),
            new("page.common", nameof(Tuning.BreathCd), "skill.breath-cd", 20, 5, 120),
            new("page.common", nameof(Tuning.CageCd), "skill.cage-cd", 60, 5, 180)
        };

        // The new fields share the same range constants as the rules. Pair their wire
        // order with the expected captions, independently of the display order.
        var byOffset = typeof(Tuning).GetFields(BindingFlags.Instance | BindingFlags.Public)
            .ToDictionary(f => Marshal.OffsetOf<Tuning>(f.Name).ToInt32());
        int offset = 39;
        void Page(string owner, params string[] captions)
        {
            foreach (string caption in captions)
            {
                var field = byOffset[offset++];
                var range = (SkillRange)typeof(SkillRanges).GetField(field.Name,
                    BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
                options.Add(new Preset(owner, field.Name, "skill." + caption, (byte)field.GetValue(Tuning.Defaults),
                    range.Min, range.Max, field.Name.EndsWith("Tenths", StringComparison.Ordinal) ? 10 : 1));
            }
        }
        Page(nameof(ChefStyle.Cloak), "cloak-cd", "cloak-enter", "cloak-exit", "cloak-slow", "cloak-speed");
        Page(nameof(ChefStyle.Gunslinger), "duel-time", "duel-shots", "duel-stun");
        Page(nameof(ChefStyle.Exile), "exile-time", "exile-cost");
        Page(nameof(Job.Wisp), "wisp-opacity");
        Page(nameof(ChefStyle.Shepherd), "mole-swap", "mole-food", "mole-boost");
        Page(nameof(ChefStyle.Listen), "listen-scan");
        Page("page.listen-follow", "listen-follow", "listen-cast", "listen-root", "listen-extra-cd");
        Page(nameof(ChefStyle.Hunter), "hunt-interval", "hunt-marker");
        Page(nameof(ChefStyle.Scarecrow), "patrol-speed", "patrol-chase");
        options.Add(new Preset(nameof(ChefStyle.Gunslinger), nameof(Tuning.GunRecallCd), "skill.gun-recall-cd", 90, 30, 180));
        options.Add(new Preset(nameof(Job.Tarot), nameof(Tuning.TarotCooldown), "skill.tarot-cd", 30, 10, 120));
        options.Add(new Preset(nameof(ChefStyle.Gambler), nameof(Tuning.GambleRange), "skill.gamble-range", 6, 2, 12));
        options.Add(new Preset(nameof(ChefStyle.Gambler), nameof(Tuning.GambleSeconds), "skill.gamble-time", 6, 2, 10));
        options.Add(new Preset(nameof(ChefStyle.Gambler), nameof(Tuning.GambleCooldown), "skill.gamble-cd", 30, 15, 120));
        options.Add(new Preset(nameof(ChefStyle.Exile), nameof(Tuning.ExileRingTenths), "skill.exile-ring", 20, 10, 40, 10));
        options.Add(new Preset(nameof(ChefStyle.Exile), nameof(Tuning.ExileStayTenths), "skill.exile-stay", 5, 0, 10, 10));
        return options.ToArray();
    }

    private static (string Page, string Key)[] RolePages(bool rats)
    {
        var names = new TextTable(_advanced.GetType(), "roles");
        var keys = rats ? JobDraw.Roles.Select(job => job.ToString()) : JobDraw.Styles.Select(style => style.ToString());
        string prefix = rats ? "job." : "style.";
        return keys.Select(key => (names[prefix + key.ToLowerInvariant()], key)).ToArray();
    }

    // Each group must use the same translated card names and effective percentages at either end.
    private static void CheckOddsPages(TextTable text, string parent, bool guest)
    {
        var names = new TextTable(_advanced.GetType(), "tarot");
        string Name(TarotCard card) => names[card.ToString().ToLowerInvariant() + ".name"];
        string title = text["page.odds"], reset = text["odds.reset"];
        int saves = _advanced.Config.Saves;
        OpenPage(title);
        Require(UiProbe.Notes.Contains(text["odds.help"]) && UiProbe.Buttons.Contains(reset) == !guest,
            "the odds page explains automatic redistribution and exposes reset only on the host");
        var groups = new[]
        {
            ("page.odds-rare", new[] { TarotCard.Hierophant, TarotCard.World, TarotCard.Death, TarotCard.Angel, TarotCard.Fool }),
            ("page.odds-food", new[] { TarotCard.Sun, TarotCard.Moon, TarotCard.WheelUp, TarotCard.WheelDown, TarotCard.Lovers }),
            ("page.odds-move", new[] { TarotCard.HangedMan, TarotCard.Magician, TarotCard.Star, TarotCard.Devil, TarotCard.Tower })
        };
        foreach (var (page, cards) in groups)
        {
            OpenPage(text[page]);
            Require(UiProbe.Steps.Count == cards.Length && UiProbe.Notes.Contains(text.Format("odds.free", guest ? 95 : 100)),
                $"{page} contains five card percentages and the automatic balance");
            foreach (var card in cards)
            {
                string name = Name(card), release = text.Format("odds.release", name);
                int percent = guest ? CustomChance(card) : Tickets.Count(t => t == card);
                Require(UiProbe.Steps[name] == percent && UiProbe.Scales[name] == 1 && Chance(card).Value == TarotOdds.Auto,
                    $"{page} shows the effective {card} percentage and leaves the local automatic value intact");
                if (guest)
                {
                    Require(!Draw(name + "+") && !Draw(name + "-") && !Draw(release) && !Draw(reset) &&
                        _advanced.Config.Saves == saves && Chance(card).Value == TarotOdds.Auto,
                        $"the guest cannot edit, release or reset {card}");
                    continue;
                }
                Require(Draw(name + "+") && Chance(card).Value == percent + 1 &&
                    Cards.All(c => c == card || Chance(c).Value == TarotOdds.Auto),
                    $"a one-point edit fixes only {card}");
                Draw();
                Require(Draw(release) && Chance(card).Value == TarotOdds.Auto, $"release returns {card} to automatic");
                Draw();
            }
            BackToPage(title);
        }
        if (guest)
        {
            BackToPage(parent);
            return;
        }
        OpenPage(text["page.odds-rare"]);
        string angel = Name(TarotCard.Angel), death = Name(TarotCard.Death);
        Require(Draw(angel + "+") && Draw(angel + "+") && Draw(angel + "+") &&
            Draw(death + "-") && Draw(death + "-") && !Draw(death + "-") &&
            Chance(TarotCard.Angel).Value == 5 && Chance(TarotCard.Death).Value == 0,
            "the host can set Angel to five and exclude Death without crossing zero");
        BackToPage(title);
        OpenPage(text["page.odds-move"]);
        Require(UiProbe.Steps[Name(TarotCard.Magician)] == 15 && UiProbe.Steps[Name(TarotCard.Star)] == 12,
            "Magician gives up one point while Star keeps its twelve automatic tickets");
        BackToPage(title);
        BackToPage(parent);
        Require(Draw(text["page.reset"]) && Chance(TarotCard.Angel).Value == 5 && Chance(TarotCard.Death).Value == 0,
            "resetting the Tarot Reader cooldown leaves nested card choices intact");
        OpenPage(title);
        Chance(TarotCard.Sun).Value = 100;
        Draw();
        Require(UiProbe.Notes.Contains(text["odds.invalid"]) && Chance(TarotCard.Sun).Value == 100 &&
            Chance(TarotCard.Angel).Value == 5, "an overfull saved preset warns without silently replacing any value");
        Require(Draw(reset) && Cards.All(card => Chance(card).Value == TarotOdds.Auto) &&
            UiProbe.Notes.Contains(text["odds.help"]), "the explicit reset restores all fifteen automatic settings");
        BackToPage(parent);
    }

    private static void CheckBalancePreset(TextTable text)
    {
        var old = new[] { ("GlideCost", 25), ("GlideDescentTenths", 9), ("Spirit", 10), ("SpiritRest", 10), ("ScoutRest", 12),
            ("SpiritRecharge", 4), ("EchoTenths", 25), ("WarningTenths", 10), ("Scarecrow", 6),
            ("ListenScanTenths", 15), ("ListenRootTenths", 6), (nameof(Tuning.GambleSeconds), 8),
            (nameof(Tuning.FighterTugs), 10), (nameof(Tuning.DuelStunTenths), 30) };
        string button = text["skill.rebalance"];
        string current = text["skill.rebalance-current"], scope = text["skill.rebalance-scope"];
        bool NearTop(string row) => UiProbe.PageRows.IndexOf(row) is 0 or 1 &&
            UiProbe.PageRows.IndexOf(row) < UiProbe.PageRows.IndexOf(text["host.enabled"] + " ›");
        bool UpToDate() => NearTop(current) && UiProbe.Notes.Contains(current) &&
            !UiProbe.Buttons.Contains(button) && !UiProbe.Notes.Contains(scope);
        Require(button == "应用本版平衡（14 项）" && UpToDate(),
            "the current balance appears above the role and task switches on the module home");
        var roles = MatchOption("Enabled");
        var tasks = MatchOption("Tasks");
        var original = (roles.Value, tasks.Value);
        if (roles.Value)
            Require(Draw(text["host.enabled"]), "disable roles before testing a saved balance");
        if (tasks.Value)
            Require(Draw(text["host.tasks"]), "disable tasks before testing a saved balance");
        foreach (var (key, value) in old)
            Skill(key).Value = value;
        var others = Presets.Where(p => !p.HostOnly && old.All(entry => entry.Item1 != p.Key)).ToArray();
        foreach (var other in others)
            other.Entry.Value = other.Edited;
        HostTimer("WatchTenths").Value = 12;
        int saves = _advanced.Config.Saves;
        Draw();
        RequireBothOffNotice(text);
        var reopened = new ConfigFile(_advanced.Config.ConfigFilePath, false) { SaveOnConfigSet = false };
        OpenOptions(reopened);
        Require(!((ConfigEntry<bool>)reopened.Items[("Match", "Enabled")]).Value &&
            !((ConfigEntry<bool>)reopened.Items[("Match", "Tasks")]).Value && reopened.Saves == 0 &&
            old.All(p => ((ConfigEntry<int>)reopened.Items[("Skills", p.Item1)]).Value == p.Item2),
            "reopening the saved preset preserves both disabled switches and all fourteen previous skill values");
        Require(old.All(p => Skill(p.Item1).Value == p.Item2) && _advanced.Config.Saves == saves &&
            NearTop(button) && UiProbe.Buttons.Contains(button) && UiProbe.Notes.Contains(scope) &&
            !UiProbe.Notes.Contains(current), "the home offers a single explicit update before either switch and preserves imported values");
        OpenFeature("职业对抗");
        Require(!UiProbe.Buttons.Contains(button) && !UiProbe.Notes.Contains(scope) &&
            !UiProbe.Notes.Contains(current) && !Draw(button) && _advanced.Config.Saves == saves,
            "the role detail cannot repeat or invoke the home balance action");
        BackToPage("职业与任务");
        Require(Draw(button) && !roles.Value && !tasks.Value &&
            old.All(p => Skill(p.Item1).Value == (byte)typeof(Tuning).GetField(p.Item1).GetValue(Tuning.Defaults)) &&
            others.Length == _advanced.Config.Items.Keys.Count(key => key.Section == "Skills") - old.Length &&
            others.All(p => p.Entry.Value == p.Edited) && HostTimer("WatchTenths").Value == 12 &&
            Skill(nameof(Tuning.ScoutRest)).Value == 6 && Skill(nameof(Tuning.SpiritRest)).Value == 0 &&
            Skill(nameof(Tuning.ListenScanTenths)).Value == 25 && Skill(nameof(Tuning.ListenRootTenths)).Value == 12 &&
            Skill(nameof(Tuning.GambleSeconds)).Value == 6 && Skill(nameof(Tuning.FighterTugs)).Value == 8 &&
            Skill(nameof(Tuning.DuelStunTenths)).Value == 15,
            "applying balance restores fourteen values and leaves both switches, every other skill setting and the alert delay alone");
        Draw();
        RequireBothOffNotice(text);
        Require(UpToDate(), "customizing only unrelated timers keeps the current status visible");
        Skill(nameof(Tuning.GambleSeconds)).Value = 8;
        Require(Draw(text["page.reset"]) && roles.Value && tasks.Value && Skill(nameof(Tuning.GambleSeconds)).Value == 8 &&
            others.All(p => p.Entry.Value == p.Edited) && HostTimer("WatchTenths").Value == 12,
            "resetting the home page enables both modes without applying the balance update");
        Draw();
        Require(UiProbe.Notes.Contains(text["home.notice"]) && !UiProbe.Notes.Contains(text["home.both-off"]) &&
            NearTop(button) && Draw(button) && Skill(nameof(Tuning.GambleSeconds)).Value == 6,
            "the refreshed home still offers an explicit balance update for the saved eight-second guessing time");
        foreach (var (key, prior) in old)
        {
            Skill(key).Value = prior;
            Draw();
            Require(NearTop(button) && Draw(button) && Skill(key).Value == Skill(key).DefaultValue,
                $"the old {key} alone enables the home action and resets to its new default");
        }
        foreach (var other in others)
            other.Entry.Value = other.Initial;
        HostTimer("WatchTenths").Value = 6;
        (roles.Value, tasks.Value) = original;
        Draw();
    }

    // Feed the edited values back through the same reader used on plugin startup.
    // The smoke fixture models the saved BepInEx entries in memory.
    private static void CheckSavedSkills()
    {
        var file = new ConfigFile();
        foreach (var p in Presets)
            file.Saved[(p.HostOnly ? "Match" : "Skills", p.Key)] = p.Entry.Value;
        var reopened = OpenOptions(file);
        var type = reopened.GetType();
        Require(Cards.All(card => ((ConfigEntry<int>)file.Items[("Tarot", card.ToString())]).Value == TarotOdds.Auto),
            "an older file without a Tarot section receives automatic probabilities for all cards");
        file.Saved[("Tarot", "Angel")] = 5;
        file.Saved[("Tarot", "Death")] = 0;
        var loaded = new ConfigFile(file, false);
        OpenOptions(loaded);
        Require(((ConfigEntry<int>)loaded.Items[("Tarot", "Angel")]).Value == 5 &&
            ((ConfigEntry<int>)loaded.Items[("Tarot", "Death")]).Value == 0,
            "a new settings reader preserves explicit five-percent and zero-percent entries");
        var skills = type.GetProperty("Skills");
        var fields = skills.PropertyType.GetFields(BindingFlags.Instance | BindingFlags.Public);
        var previous = new ConfigFile();
        var savedValues = new[] { (nameof(Tuning.WarningTenths), 18, 5), (nameof(Tuning.ListenScanTenths), 15, 25),
            (nameof(Tuning.ListenRootTenths), 6, 12), (nameof(Tuning.ScoutRest), 12, 6), (nameof(Tuning.SpiritRest), 10, 0),
            (nameof(Tuning.GambleSeconds), 8, 6), (nameof(Tuning.FighterTugs), 10, 8),
            (nameof(Tuning.DuelStunTenths), 30, 15) };
        foreach (var (key, prior, _) in savedValues)
            previous.Saved[("Skills", key)] = prior;
        var imported = OpenOptions(previous);
        foreach (var (key, prior, current) in savedValues)
        {
            var saved = (ConfigEntry<int>)previous.Items[("Skills", key)];
            Require(saved.Value == prior && (int)previous.Saved[("Skills", key)] == prior && saved.DefaultValue == current &&
                (byte)skills.PropertyType.GetField(key).GetValue(skills.GetValue(imported)) == prior,
                $"saved {key} is retained until the host explicitly restores the new balance");
        }
        foreach (var p in Presets)
        {
            var entry = (ConfigEntry<int>)file.Items[(p.HostOnly ? "Match" : "Skills", p.Key)];
            Require(entry.Value == p.Edited && entry.DefaultValue == p.Initial,
                $"{p.Key} reopens with its edit and retains the factory reset value");
            // Editing one entry at a time catches swapped bindings with identical defaults.
            entry.Value = p.Initial;
            var values = skills.GetValue(reopened);
            Require(fields.All(field => (byte)field.GetValue(values) ==
                ((ConfigEntry<int>)file.Items[("Skills", field.Name)]).Value) &&
                (int)type.GetProperty("WatchTenths").GetValue(reopened) ==
                ((ConfigEntry<int>)file.Items[("Match", "WatchTenths")]).Value,
                $"resetting {p.Key} after reloading changes only the corresponding snapshot value");
        }
    }

    private static void CheckSkillPages()
    {
        var text = new TextTable(_advanced.GetType(), "settings");
        var fields = TuningSettings;
        Require(Presets.Length == fields.Length + 1 && Presets.Select(p => p.Key).Distinct().Count() == Presets.Length &&
            Presets.Count(p => p.HostOnly) == 1 &&
            fields.All(f => Presets.Any(p => !p.HostOnly && p.Key == f.Name && p.Initial == (byte)f.GetValue(Tuning.Defaults))) &&
            Presets.All(p => p.Entry.Value == p.Initial && p.Entry.DefaultValue == p.Initial),
            "each tuning field and the host-only alert threshold have one panel control with the expected default");
        OpenPage("职业与任务");
        CheckBalancePreset(text);
        var seen = new HashSet<string>();
        void Page(string title)
        {
            var controls = Presets.Where(p => p.Page == title).ToArray();
            Require(controls.Length > 0 && UiProbe.Steps.Count == controls.Length && UiProbe.Scales.Count == controls.Length &&
                controls.All(p => UiProbe.Steps.ContainsKey(text[p.Caption]) && UiProbe.Scales[text[p.Caption]] == p.Scale) &&
                UiProbe.Notes.Count > 1 && !UiProbe.Steps.ContainsKey("挣脱按键次数") && !UiProbe.Steps.ContainsKey("落地禁抓"),
                $"{title} has a description and its own numeric controls in the right units");
            if (title == nameof(ChefStyle.Gunslinger))
                Require(UiProbe.Notes.Contains(text.Format("chef.gunslinger", 10, 3, 1.5)) &&
                    UiProbe.Notes.Any(note => note.Contains("召回") && note.Contains("10") && note.Contains("3 发") && note.Contains("2 发普通子弹") &&
                        note.Contains("掉枪并眩晕 1.5 秒")) && UiProbe.Steps[text["skill.gun-recall-cd"]] == 90 &&
                    UiProbe.Steps[text["skill.duel-stun"]] == 15,
                    "the Chinese description separates the gun recall cooldown from the duel limits and stun");
            if (title == nameof(ChefStyle.Exile))
                Require(UiProbe.Notes.Contains(text.Format("chef.exile", 30)) &&
                    UiProbe.Notes.Contains(text.Format("chef.exile-return", 20)) &&
                    UiProbe.Notes.Any(note => note.Contains("30") && note.Contains("跳缝") && note.Contains("方向挑战")),
                    "the Chinese Exiler detail names both courses and the shared deadline");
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
                UiProbe.Buttons.SetEquals(roles.Select(p => p.Page + " ›").Concat(new[] { "恢复本页默认", "返回职业与任务" })),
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
                if (key == nameof(Job.Tarot))
                    CheckOddsPages(text, title, guest: false);
                if (key == nameof(ChefStyle.Listen))
                {
                    OpenPage(text["page.listen-follow"]);
                    Page("page.listen-follow");
                    BackToPage(title);
                }
                Page(key);
                BackToPage(parent);
                Require(!toggle.Value && !UiProbe.Toggles[title] && (!original || Draw(title) && toggle.Value),
                    $"{title} edits do not enable the role and its quick switch restores the original state");
            }
            BackToPage("职业与任务");
        }
        Group("老鼠职业", "Rats", RolePages(rats: true));
        Group("厨师流派", "Chef", RolePages(rats: false));
        OpenFeature("职业对抗");
        OpenPage("厨师通用");
        Require(Draw("笼内饥饿加速") && Draw("屏息") && Draw("厨师可搬空笼") && Draw("大房抱鼠加速"),
            "change all four utility switches before resetting the nested page");
        var utilities = Presets.Where(p => p.Page == "page.common").ToArray();
        foreach (var p in utilities)
            Require(Draw(text[p.Caption] + "+") && p.Entry.Value == p.Edited, $"edit {p.Key} before the cooldown reset");
        OpenPage("基础冷却");
        Page("page.cooldowns");
        BackToPage("厨师通用");
        Require(!UiProbe.Toggles["屏息"] && !UiProbe.Toggles["大房抱鼠加速"] && !UiProbe.Toggles["厨师可搬空笼"] &&
            !UiProbe.Toggles["笼内饥饿加速"], "resetting the three base cooldowns preserves all four utility switches");
        foreach (var p in utilities)
            Require(UiProbe.Steps[text[p.Caption]] == p.Edited && Draw(text[p.Caption] + "-"),
                $"the utility page still shows the edited {p.Key} after a cooldown reset");
        Page("page.common");
        Require(seen.Count == Presets.Length && Presets.All(p => p.Entry.Value == p.Edited) &&
            UiProbe.Toggles["屏息"] && UiProbe.Toggles["大房抱鼠加速"] && UiProbe.Toggles["厨师可搬空笼"] &&
            UiProbe.Toggles["笼内饥饿加速"] && MatchOption("CageHunger").Value,
            "all role, style and utility presets retain independent edits after the utility-only reset");
        BackToPage("职业对抗");
        BackToPage("职业与任务");
        OpenFeature("任务异化");
        Require(text["map.lock-time"] == "7 只鼠锁定（秒）" && Draw("任务锁定") && Draw(text["map.lock-time"] + "+") && Draw("任务锁定") &&
            HostTimer("GoalLockSeconds").Value == 31 && !UiProbe.Steps.ContainsKey(text["map.lock-time"]) &&
            Draw("恢复本页默认") && HostTimer("GoalLockSeconds").Value == 30 &&
            Presets.All(p => p.Entry.Value == p.Edited), "map reset restores a hidden lock timer and no skill values");
        BackToPage("职业与任务");
        OpenPage("老鼠职业");
        Require(Draw("欺诈师") && Draw("幽影") && !JobSwitch(Job.Wisp).Value &&
            Draw("塔罗师") && !JobSwitch(Job.Tarot).Value && Draw("恢复本页默认") && UiProbe.Toggles.Count == 11 &&
            UiProbe.Toggles.Values.All(on => on) && JobSwitch(Job.Wisp).Value && JobSwitch(Job.Tarot).Value &&
            Presets.All(p => p.Entry.Value == p.Edited),
            "the role list reset restores eleven active roles and leaves all details alone");
        Require(Draw("百变鼠") && !JobSwitch(Job.Wildcard).Value, "restore the earlier wildcard exclusion");
        BackToPage("职业与任务");
        BackToRules();

        CheckSavedSkills();
        // Compare actual snapshots, not just the config dictionary. Perturb every
        // field so a missing binding cannot hide behind its opening default.
        object edited = Tuning.Defaults;
        foreach (var field in fields)
            field.SetValue(edited, (byte)Presets.Single(p => p.Key == field.Name).Edited);
        StartRound(487.25f);
        Require(Locked().Equals(edited),
            "all skill edits survive lobby navigation and reach every player's opening frame");
        foreach (var preset in Presets)
            preset.Entry.Value = preset.Initial;
        Require(Presets.Where(p => p.HostOnly).All(p =>
            (int)_advanced.GetType().GetProperty(p.Key, BindingFlags.NonPublic | BindingFlags.Static).GetValue(null) == p.Edited),
            "the host captured the alert time before the in-match config edit");
        Tick(487.375f);
        Require(Locked().Equals(edited),
            "restoring the preset in a running match leaves the active tuning unchanged");
        EnterLobby(487.5f);
        StartRound(487.75f);
        Require(Locked().Equals(Tuning.Defaults),
            "the restored defaults reach the host and all rats on the next draw");
        EnterLobby(487.875f);
    }
}
