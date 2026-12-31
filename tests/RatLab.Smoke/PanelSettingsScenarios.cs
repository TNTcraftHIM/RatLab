using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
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

    // Enter on the Match tab with both systems off. Both host and guest see the roles-off preview,
    // the pins and the change note, while only the host receives the reset actions.
    private static void RequireBothOffNotice(TextTable text)
    {
        Recount();
        string roles = text["host.enabled"], tasks = text["host.tasks"];
        string match = BoardText["tab.match"], off = BoardText["value.off"], on = BoardText["value.on"];
        Require(UiProbe.Tab == match && !UiProbe.Toggles[roles] && !UiProbe.Toggles[tasks] &&
            UiProbe.Pins[roles] == 1 && UiProbe.Pins[tasks] == 1 &&
            UiProbe.Notes.Contains(text["rats.off"]) && !UiProbe.Notes.Contains(text["home.challenge"]) &&
            UiProbe.ChangedTabs.Contains(match) &&
            UiProbe.Changes.Contains(BoardText.Format("board.was", $"{match} · {roles}", off, on)) &&
            UiProbe.Changes.Contains(BoardText.Format("board.was", $"{match} · {tasks}", off, on)) &&
            UiProbe.Buttons.Contains(BoardText["board.reset-tab"]) == !Panel.ReadOnly &&
            UiProbe.Buttons.Contains(BoardText["board.reset-all"]) == !Panel.ReadOnly,
            "the disabled preset pins both switches, keeps the roles-off preview and exposes resets only on the host");
    }

    private static void CheckIndependentTaskPages(TextTable text)
    {
        var roles = MatchOption("Enabled");
        var tasks = MatchOption("Tasks");
        ConfigEntry<bool> rescue = null, sudoku = null;
        ConfigEntry<int> seats = null;
        bool hadRescue = false, hadSudoku = false;
        int hadSeats = 0;
        if (_qol != null)
        {
            rescue = (ConfigEntry<bool>)_qol.Config.Items[("Cage", "Rescue")];
            sudoku = (ConfigEntry<bool>)_qol.Config.Items[("Cage", "Sudoku")];
            seats = (ConfigEntry<int>)_qol.Config.Items[("Room", "Players")];
            (hadRescue, hadSudoku, hadSeats) = (rescue.Value, sudoku.Value, seats.Value);
        }
        try
        {
            OpenTab("match");
            Require(UiProbe.Toggles["开笼时机判定"] && Draw("开笼时机判定") &&
                !MatchOption("CageCheck").Value && roles.Value && tasks.Value,
                "the host can turn off cage timing independently of either master");
            Require(UiProbe.Toggles["快速下药"] && UiProbe.Toggles["毒饵警报"] &&
                MatchOption("FastPoison").Value && MatchOption("PoisonAlarm").Value,
                "the host starts both poison aids independently");
            Require(Draw("任务异化") && roles.Value && !tasks.Value, "turning tasks off leaves roles on");
            Draw();
            Require(UiProbe.Notes.Contains(text.Format("rats.draw", 3, 1)) &&
                !UiProbe.Notes.Contains(text["rats.off"]) && !UiProbe.Notes.Contains(text["home.challenge"]),
                "roles alone keep the normal rat preview");
            OpenTab("tasks");
            CheckTaskOrder();
            Require(UiProbe.Toggles["警报器和接线盒"] && UiProbe.Toggles["咖啡机、电视、酒瓶和微波炉"] &&
                UiProbe.Toggles["保险箱和密码纸"], "the saved layout range remains editable while tasks are off");
            Require(Draw("扩展任务优先") && MatchOption("GoalPriority").Value &&
                Draw("堵住男女厕马桶") && !MatchOption("GoalToilets").Value && !tasks.Value,
                "preparing a task pool does not enable tasks");
            Require(!UiProbe.Buttons.Contains("任务内容"), "disabling tasks does not expose the experimental page");
            OpenTab("match");
            Require(Draw("职业对抗") && !roles.Value && !tasks.Value,
                "start the tab reset with both switches off so either missing reset is observable");
            int saves = _advanced.Config.Saves;
            RequireBothOffNotice(text);
            const string id = "example.both-off-challenge";
            var modules = BepInEx.Bootstrap.Chainloader.PluginInfos;
            modules.Add(id, new BepInEx.PluginInfo { Instance = new GoalPlugin { Selected = true } });
            try
            {
                Draw();
                Require(UiProbe.Notes.Contains(text["home.challenge"]) && !UiProbe.Notes.Contains(text["rats.off"]),
                    "a selected challenge takes precedence over both disabled switches");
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
            ResetTab();
            Require(roles.Value && tasks.Value &&
                MatchOption("CageCheck").Value && MatchOption("FastPoison").Value && MatchOption("PoisonAlarm").Value &&
                MatchOption("GoalPriority").Value && !MatchOption("GoalToilets").Value && MatchOption("MoveEmptyCage").Value &&
                !UiProbe.ChangedTabs.Contains(BoardText["tab.match"]) && UiProbe.ChangedTabs.Contains(BoardText["tab.tasks"]),
                "resetting the Match tab enables both systems and restores cage timing without rewriting task or chef settings");
            Require(Draw("职业对抗") && !roles.Value && tasks.Value &&
                Draw("开笼时机判定") && !MatchOption("CageCheck").Value &&
                UiProbe.Notes.Contains(text["rats.off"]) && !UiProbe.Notes.Contains(text["home.challenge"]),
                "task-only play turns off rat roles while leaving tasks active");
            OpenTab("tasks");
            CheckTaskOrder();
            Require(!UiProbe.Toggles.ContainsKey("开笼时机判定") && !UiProbe.Toggles.ContainsKey("快速下药"),
                "the Tasks tab keeps role-only controls off the sheet");
            Require(UiProbe.Toggles["扩展任务优先"] && !UiProbe.Toggles["堵住男女厕马桶"] && Draw("堵住男女厕马桶") &&
                !roles.Value && MatchOption("GoalToilets").Value && MatchOption("GoalOvens").Value,
                "adding toilets preserves microwaves and keeps roles disabled");
            MatchOption("GoalOvens").Value = MatchOption("GoalHeist").Value = MatchOption("GoalRelight").Value = false;
            Require(!MatchOption("GoalOvens").Value && !MatchOption("GoalHeist").Value && !MatchOption("GoalRelight").Value,
                "selected task details can be disabled");
            ResetTab();
            Require(MatchOption("GoalHeist").Value && !MatchOption("GoalRelight").Value &&
                !MatchOption("GoalPriority").Value && MatchOption("GoalToilets").Value && MatchOption("GoalOvens").Value &&
                !MatchOption("CageCheck").Value && MatchOption("FastPoison").Value && tasks.Value && !roles.Value &&
                !UiProbe.ChangedTabs.Contains(BoardText["tab.tasks"]) && UiProbe.ChangedTabs.Contains(BoardText["tab.match"]),
                "resetting the Tasks tab restores three approved cards with relight and priority off while preserving Match preferences");
            OpenTab("match");
            Require(!UiProbe.Toggles["开笼时机判定"] && UiProbe.Toggles["快速下药"] &&
                !UiProbe.Toggles["职业对抗"] && UiProbe.Toggles["任务异化"],
                "Match retains its disabled roles and cage timing after the Tasks tab reset");
            Require(Draw("职业对抗") && roles.Value && tasks.Value && !MatchOption("CageCheck").Value,
                "enabling roles again preserves tasks and cage timing");
            Draw();
            Require(!UiProbe.Notes.Contains(text["rats.off"]) && UiProbe.Notes.Contains(text.Format("rats.draw", 3, 1)),
                "enabling roles again restores the rat preview");
            ResetTab();
            Require(MatchOption("CageCheck").Value && MatchOption("FastPoison").Value && roles.Value && tasks.Value &&
                UiProbe.Footer == null && !UiProbe.FooterPin,
                "the Match tab reset restores cage timing and clears all board changes");
        }
        finally
        {
            if (_qol != null)
            {
                rescue.Value = hadRescue;
                sudoku.Value = hadSudoku;
                seats.Value = hadSeats;
                Draw();
            }
        }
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

        // The newer fields share the same range constants as the rules. Look up each
        // field by name so porting a role out of Tuning never shifts later entries.
        void AddField(string owner, string name, string caption)
        {
            var field = typeof(Tuning).GetField(name, BindingFlags.Instance | BindingFlags.Public);
            if (field == null)
                return;
            var range = (SkillRange)typeof(SkillRanges).GetField(field.Name,
                BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
            options.Add(new Preset(owner, field.Name, "skill." + caption, (byte)field.GetValue(Tuning.Defaults),
                range.Min, range.Max, field.Name.EndsWith("Tenths", StringComparison.Ordinal) ? 10 : 1));
        }
        AddField(nameof(ChefStyle.Cloak), nameof(Tuning.CloakCd), "cloak-cd");
        AddField(nameof(ChefStyle.Cloak), nameof(Tuning.CloakEnterTenths), "cloak-enter");
        AddField(nameof(ChefStyle.Cloak), nameof(Tuning.CloakExitTenths), "cloak-exit");
        AddField(nameof(ChefStyle.Cloak), nameof(Tuning.CloakSlow), "cloak-slow");
        AddField(nameof(ChefStyle.Cloak), nameof(Tuning.CloakSpeed), "cloak-speed");
        AddField(nameof(ChefStyle.Gunslinger), nameof(Tuning.DuelSeconds), "duel-time");
        AddField(nameof(ChefStyle.Gunslinger), nameof(Tuning.DuelShots), "duel-shots");
        AddField(nameof(ChefStyle.Gunslinger), nameof(Tuning.DuelStunTenths), "duel-stun");
        AddField(nameof(ChefStyle.Exile), nameof(Tuning.ExileSeconds), "exile-time");
        AddField(nameof(ChefStyle.Exile), nameof(Tuning.ExileMissCost), "exile-cost");
        AddField(nameof(Job.Wisp), nameof(Tuning.WispOpacity), "wisp-opacity");
        AddField(nameof(ChefStyle.Shepherd), nameof(Tuning.MoleSwapTenths), "mole-swap");
        AddField(nameof(ChefStyle.Shepherd), nameof(Tuning.MoleFood), "mole-food");
        AddField(nameof(ChefStyle.Shepherd), nameof(Tuning.MoleBoost), "mole-boost");
        AddField(nameof(ChefStyle.Listen), nameof(Tuning.ListenScanTenths), "listen-scan");
        AddField("page.listen-follow", nameof(Tuning.ListenFollow), "listen-follow");
        AddField("page.listen-follow", nameof(Tuning.ListenCastTenths), "listen-cast");
        AddField("page.listen-follow", nameof(Tuning.ListenRootTenths), "listen-root");
        AddField("page.listen-follow", nameof(Tuning.ListenExtraCd), "listen-extra-cd");
        AddField(nameof(ChefStyle.Hunter), nameof(Tuning.HuntIntervalTenths), "hunt-interval");
        AddField(nameof(ChefStyle.Hunter), nameof(Tuning.HuntMarkerTenths), "hunt-marker");
        AddField(nameof(ChefStyle.Scarecrow), nameof(Tuning.PatrolSpeedTenths), "patrol-speed");
        AddField(nameof(ChefStyle.Scarecrow), nameof(Tuning.PatrolChaseTenths), "patrol-chase");
        options.Add(new Preset(nameof(ChefStyle.Gunslinger), nameof(Tuning.GunRecallCd), "skill.gun-recall-cd", 90, 30, 180));
        options.Add(new Preset(nameof(Job.Tarot), nameof(Tuning.TarotCooldown), "skill.tarot-cd", 30, 10, 120));
        options.Add(new Preset(nameof(ChefStyle.Gambler), nameof(Tuning.GambleRange), "skill.gamble-range", 6, 2, 12));
        options.Add(new Preset(nameof(ChefStyle.Gambler), nameof(Tuning.GambleSeconds), "skill.gamble-time", 6, 2, 10));
        options.Add(new Preset(nameof(ChefStyle.Gambler), nameof(Tuning.GambleCooldown), "skill.gamble-cd", 30, 15, 120));
        options.Add(new Preset(nameof(ChefStyle.Exile), nameof(Tuning.ExileRingTenths), "skill.exile-ring", 20, 10, 40, 10));
        options.Add(new Preset(nameof(ChefStyle.Exile), nameof(Tuning.ExileStayTenths), "skill.exile-stay", 5, 0, 10, 10));
        return options.ToArray();
    }

    private static int EditedValue(RoleNumber number) =>
        number.Initial + (number.Initial == number.Max ? -number.Step : number.Step);

    // Built-in display order from RoleList: Vanguard, Ranger, Support, keeping ported roles in place.
    private static readonly string[] RatOrder =
    {
        nameof(Job.Trickster), nameof(Job.Fighter), nameof(Job.Puppeteer),
        nameof(Job.Scout), nameof(Job.Glider), nameof(Job.Wildcard), nameof(Job.Wisp),
        nameof(Job.Medium), nameof(Job.Shaman), nameof(Job.Magician), nameof(Job.Tarot)
    };

    private static (string Page, string Key)[] RolePages(bool rats)
    {
        var names = new TextTable(_advanced.GetType(), "roles");
        var keys = rats
            ? JobDraw.Roles.Select(job => job.ToString()).OrderBy(key =>
            {
                int index = Array.IndexOf(RatOrder, key);
                return index < 0 ? int.MaxValue : index;
            })
            : JobDraw.Styles.Select(style => style.ToString());
        string prefix = rats ? "job." : "style.";
        return keys.Select(key => (Registered(key) is { } role ? role.Words[role.Name] : names[prefix + key.ToLowerInvariant()], key)).ToArray();
    }

    // Each group renders inline in the Tarot Reader pane with translated card names and effective percentages at either end.
    private static void CheckOddsPages(TextTable text, string parent, bool guest)
    {
        var names = new TextTable(_advanced.GetType(), "tarot");
        string Name(TarotCard card) => names[card.ToString().ToLowerInvariant() + ".name"];
        string reset = text["odds.reset"];
        int saves = _advanced.Config.Saves;
        Require(UiProbe.Pane == parent && UiProbe.Notes.Contains(text["odds.help"]) && UiProbe.Buttons.Contains(reset) == !guest,
            "the Tarot pane explains automatic redistribution and exposes reset only on the host");
        var groups = new[]
        {
            ("page.odds-rare", new[] { TarotCard.Hierophant, TarotCard.World, TarotCard.Death, TarotCard.Angel, TarotCard.Fool }),
            ("page.odds-food", new[] { TarotCard.Sun, TarotCard.Moon, TarotCard.WheelUp, TarotCard.WheelDown, TarotCard.Lovers }),
            ("page.odds-move", new[] { TarotCard.HangedMan, TarotCard.Magician, TarotCard.Star, TarotCard.Devil, TarotCard.Tower })
        };
        Require(UiProbe.Steps.Count == 1 + Cards.Length &&
            UiProbe.Notes.Count(note => note == text.Format("odds.free", guest ? 95 : 100)) == groups.Length,
            "the Tarot pane shows its cooldown, all fifteen card percentages and the automatic balance per group");
        int lastHeading = -1;
        foreach (var (page, cards) in groups)
        {
            int heading = UiProbe.PageRows.IndexOf(text[page]);
            Require(heading > lastHeading, $"{page} appears inline in the expected group order");
            lastHeading = heading;
            foreach (var card in cards)
            {
                string name = Name(card), release = text.Format("odds.release", name);
                int percent = guest ? CustomChance(card) : Tickets.Count(t => t == card);
                Require(UiProbe.PageRows.IndexOf(name) > heading &&
                    UiProbe.Steps[name] == percent && UiProbe.Scales[name] == 1 && Chance(card).Value == TarotOdds.Auto,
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
        }
        if (guest)
            return;
        string angel = Name(TarotCard.Angel), death = Name(TarotCard.Death);
        Require(Draw(angel + "+") && Draw(angel + "+") && Draw(angel + "+") &&
            Draw(death + "-") && Draw(death + "-") && !Draw(death + "-") &&
            Chance(TarotCard.Angel).Value == 5 && Chance(TarotCard.Death).Value == 0,
            "the host can set Angel to five and exclude Death without crossing zero");
        Draw();
        Require(UiProbe.Steps[Name(TarotCard.Magician)] == 15 && UiProbe.Steps[Name(TarotCard.Star)] == 12,
            "Magician gives up one point while Star keeps its twelve automatic tickets");
        var toggle = JobSwitch(Job.Tarot);
        var cooldown = Skill("tarot.cooldown");
        bool wasEnabled = toggle.Value;
        int wasCooldown = cooldown.Value;
        cooldown.Value = cooldown.DefaultValue + 1;
        ResetEntry();
        Require(cooldown.Value == cooldown.DefaultValue && toggle.Value &&
            Cards.All(card => Chance(card).Value == TarotOdds.Auto),
            "resetting the Tarot Reader entry restores its cooldown, switch and fixed card chances to automatic");
        toggle.Value = wasEnabled;
        cooldown.Value = wasCooldown;
        Chance(TarotCard.Angel).Value = 5;
        Chance(TarotCard.Sun).Value = 100;
        Draw();
        Require(UiProbe.Notes.Contains(text["odds.invalid"]) && Chance(TarotCard.Sun).Value == 100 &&
            Chance(TarotCard.Angel).Value == 5, "an overfull saved preset warns without silently replacing any value");
        Require(Draw(reset) && Cards.All(card => Chance(card).Value == TarotOdds.Auto) &&
            UiProbe.Notes.Contains(text["odds.help"]), "the explicit reset restores all fifteen automatic settings");
    }

    private static void CheckBalancePreset(TextTable text)
    {
        var old = new[] { ("GlideCost", 25), ("GlideDescentTenths", 9), ("Spirit", 10), ("SpiritRest", 10), ("ScoutRest", 12),
            ("SpiritRecharge", 4), ("EchoTenths", 25), ("WarningTenths", 10), ("Scarecrow", 6),
            ("ListenScanTenths", 15), ("ListenRootTenths", 6), (nameof(Tuning.GambleSeconds), 8),
            (nameof(Tuning.FighterTugs), 10), (nameof(Tuning.DuelStunTenths), 30) };
        var unportedNames = new HashSet<string>(TuningSettings.Select(f => f.Name));
        var unportedOld = old.Where(entry => unportedNames.Contains(entry.Item1)).ToArray();
        var roles = MatchOption("Enabled");
        var tasks = MatchOption("Tasks");
        var slots = HostTimer("SkillSlots");
        var wildcard = JobSwitch(Job.Wildcard);
        var original = (roles.Value, tasks.Value, slots.Value, wildcard.Value);
        ConfigEntry<bool> rescue = null, sudoku = null;
        ConfigEntry<int> seats = null;
        bool hadRescue = false, hadSudoku = false;
        int hadSeats = 0;
        if (_qol != null)
        {
            rescue = (ConfigEntry<bool>)_qol.Config.Items[("Cage", "Rescue")];
            sudoku = (ConfigEntry<bool>)_qol.Config.Items[("Cage", "Sudoku")];
            seats = (ConfigEntry<int>)_qol.Config.Items[("Room", "Players")];
            (hadRescue, hadSudoku, hadSeats) = (rescue.Value, sudoku.Value, seats.Value);
        }
        try
        {
            OpenTab("match");
            Require(!UiProbe.Buttons.Contains(text["skill.rebalance"]) &&
                !UiProbe.Notes.Contains(text["skill.rebalance-current"]) &&
                !UiProbe.Notes.Contains(text["skill.rebalance-scope"]),
                "the Match tab replaces the retired balance button with the board's own change note and resets");
            if (roles.Value)
                Require(Draw(text["host.enabled"]), "disable roles before testing a saved preset");
            if (tasks.Value)
                Require(Draw(text["host.tasks"]), "disable tasks before testing a saved preset");
            foreach (var (key, value) in unportedOld)
                Skill(key).Value = value;
            Skill("scout.rest").Value = 12;
            var others = Presets.Where(p => !p.HostOnly && unportedOld.All(entry => entry.Item1 != p.Key)).ToArray();
            foreach (var other in others)
                other.Entry.Value = other.Edited;
            HostTimer("WatchTenths").Value = 12;
            int saves = _advanced.Config.Saves;
            RequireBothOffNotice(text);
            int expectedChanges = 2 + (slots.Value != 3 ? 1 : 0) + (!wildcard.Value ? 1 : 0) + Presets.Length + 1 +
                (_qol == null ? 0 : (rescue.Value ? 1 : 0) + (sudoku.Value ? 1 : 0) + (UiProbe.Steps["总人数"] != 16 ? 1 : 0));
            Require(UiProbe.Footer == BoardText.Format("board.changed", expectedChanges) && UiProbe.FooterPin &&
                UiProbe.Changes.Count == 13 &&
                UiProbe.Changes[12] == BoardText.Format("board.more-changes", expectedChanges - 12) &&
                UiProbe.ChangedTabs.Contains(BoardText["tab.match"]) &&
                UiProbe.ChangedTabs.Contains(BoardText["tab.rats"]) &&
                UiProbe.ChangedTabs.Contains(BoardText["tab.chef"]),
                "the change note caps at twelve lines, reports the remainder and flags every modified tab");
            var reopened = new ConfigFile(_advanced.Config.ConfigFilePath, false) { SaveOnConfigSet = false };
            OpenOptions(reopened);
            Require(!((ConfigEntry<bool>)reopened.Items[("Match", "Enabled")]).Value &&
                !((ConfigEntry<bool>)reopened.Items[("Match", "Tasks")]).Value && reopened.Saves == 0 &&
                unportedOld.All(p => ((ConfigEntry<int>)reopened.Items[("Skills", p.Item1)]).Value == p.Item2) &&
                Skill("scout.rest").Value == 12 && _advanced.Config.Saves == saves,
                "reopening the saved preset preserves both disabled switches and all previous skill values without saving");
            ResetTab();
            Require(roles.Value && tasks.Value && slots.Value == 3 &&
                others.Length == _advanced.Config.Items.Keys.Count(key => key.Section == "Skills") - unportedOld.Length &&
                unportedOld.All(p => Skill(p.Item1).Value == p.Item2) && Skill("scout.rest").Value == 12 &&
                others.All(p => p.Entry.Value == p.Edited) && HostTimer("WatchTenths").Value == 12 &&
                !UiProbe.ChangedTabs.Contains(BoardText["tab.match"]) &&
                UiProbe.ChangedTabs.Contains(BoardText["tab.rats"]) && UiProbe.ChangedTabs.Contains(BoardText["tab.chef"]),
                "resetting the Match tab restores both switches and the rat cap without changing any skill values");
            Require(Draw(text["host.enabled"]) && Draw(text["host.tasks"]) && !roles.Value && !tasks.Value,
                "disable both switches again before testing the board-wide reset");
            ResetAll();
            Require(roles.Value && tasks.Value && slots.Value == 3 && wildcard.Value &&
                unportedOld.All(p => Skill(p.Item1).Value == (byte)typeof(Tuning).GetField(p.Item1).GetValue(Tuning.Defaults)) &&
                Skill("scout.rest").Value == Skill("scout.rest").DefaultValue &&
                others.All(p => p.Entry.Value == p.Initial) && HostTimer("WatchTenths").Value == 6 &&
                Skill(nameof(Tuning.SpiritRest)).Value == 0 && Skill(nameof(Tuning.ListenScanTenths)).Value == 25 &&
                Skill(nameof(Tuning.ListenRootTenths)).Value == 12 && Skill(nameof(Tuning.GambleSeconds)).Value == 6 &&
                Skill(nameof(Tuning.FighterTugs)).Value == 8 && Skill(nameof(Tuning.DuelStunTenths)).Value == 15 &&
                UiProbe.Footer == null && !UiProbe.FooterPin && UiProbe.ChangedTabs.Count == 0 &&
                UiProbe.Changes.SequenceEqual(new[] { BoardText["board.no-changes"] }),
                "resetting everything restores all switches, skill values and host timers across every tab");
        }
        finally
        {
            (roles.Value, tasks.Value, slots.Value, wildcard.Value) = original;
            if (_qol != null)
            {
                rescue.Value = hadRescue;
                sudoku.Value = hadSudoku;
                seats.Value = hadSeats;
            }
            Draw();
        }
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
        var tuningNames = new HashSet<string>(TuningSettings.Select(f => f.Name));
        var fields = skills.PropertyType.GetFields(BindingFlags.Instance | BindingFlags.Public)
            .Where(field => tuningNames.Contains(field.Name)).ToArray();
        var previous = new ConfigFile();
        var savedValues = new[] { (nameof(Tuning.WarningTenths), 18, 5), (nameof(Tuning.ListenScanTenths), 15, 25),
            (nameof(Tuning.ListenRootTenths), 6, 12), (nameof(Tuning.ScoutRest), 12, 6), (nameof(Tuning.SpiritRest), 10, 0),
            (nameof(Tuning.GambleSeconds), 8, 6), (nameof(Tuning.FighterTugs), 10, 8),
            (nameof(Tuning.DuelStunTenths), 30, 15) }.Where(entry => tuningNames.Contains(entry.Item1)).ToArray();
        foreach (var (key, prior, _) in savedValues)
            previous.Saved[("Skills", key)] = prior;
        var imported = OpenOptions(previous);
        foreach (var (key, prior, current) in savedValues)
        {
            var saved = (ConfigEntry<int>)previous.Items[("Skills", key)];
            Require(saved.Value == prior && (int)previous.Saved[("Skills", key)] == prior && saved.DefaultValue == current &&
                (byte)skills.PropertyType.GetField(key).GetValue(skills.GetValue(imported)) == prior,
                $"saved {key} is retained until the host explicitly resets it");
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
        foreach (var role in Roles.All)
            for (int i = 0; i < role.Numbers.Count; i++)
            {
                var number = role.Numbers[i];
                var entry = role.Settings[i];
                int edited = EditedValue(number);
                Require(entry.Value == edited && entry.DefaultValue == number.Initial &&
                    (int)_advanced.Config.Saved[(role.Name, number.Key)] == edited,
                    $"registered {role.Name}.{number.Key} persists its edit and retains its factory default");
            }
    }

    private static void CheckSkillPages()
    {
        var text = new TextTable(_advanced.GetType(), "settings");
        var fields = TuningSettings;
        Require(Presets.Length == fields.Length + 1 && Presets.Select(p => p.Key).Distinct().Count() == Presets.Length &&
            Presets.Count(p => p.HostOnly) == 1 &&
            fields.All(f => Presets.Any(p => !p.HostOnly && p.Key == f.Name && p.Initial == (byte)f.GetValue(Tuning.Defaults))) &&
            Presets.All(p => p.Entry.Value == p.Initial && p.Entry.DefaultValue == p.Initial) &&
            Roles.All.All(role => Enumerable.Range(0, role.Numbers.Count).All(i =>
                role.Settings[i].Value == role.Numbers[i].Initial && role.Settings[i].DefaultValue == role.Numbers[i].Initial)),
            "each tuning field, registered role number and host-only alert threshold has one panel control with the expected default");
        CheckBalancePreset(text);

        var seen = new HashSet<string>();
        var seenRegistered = new HashSet<string>();
        Dictionary<string, int> SnapshotAll()
        {
            var values = Presets.ToDictionary(p => p.Key, p => p.Entry.Value);
            foreach (var role in Roles.All)
                for (int i = 0; i < role.Numbers.Count; i++)
                    values.Add($"{role.Name}.{role.Numbers[i].Key}", role.Settings[i].Value);
            return values;
        }

        void CheckControls(string owner,
            (string Key, string Name, ConfigEntry<int> Entry, int Initial, int Min, int Max, int Scale, int Step, int Edited)[] controls,
            HashSet<string> tracker, int extraSteps = 0, ConfigEntry<bool> disabledSwitch = null)
        {
            Require(controls.Length > 0 && UiProbe.Steps.Count == controls.Length + extraSteps &&
                UiProbe.Scales.Count == controls.Length + extraSteps &&
                controls.All(c => UiProbe.Steps.ContainsKey(c.Name) && UiProbe.Scales[c.Name] == c.Scale) &&
                !UiProbe.Steps.ContainsKey("挣脱按键次数") && !UiProbe.Steps.ContainsKey("落地禁抓"),
                $"{owner} exposes its own numeric controls in the right units");
            foreach (var control in controls)
            {
                var neighbors = SnapshotAll();
                Require(tracker.Add(control.Key) && UiProbe.Steps[control.Name] == control.Initial &&
                    control.Entry.Value == control.Initial &&
                    Draw(control.Name + (control.Edited > control.Initial ? "+" : "-")) &&
                    control.Entry.Value == control.Edited &&
                    SnapshotAll().Where(pair => pair.Key != control.Key).All(pair => pair.Value == neighbors[pair.Key]) &&
                    (disabledSwitch == null || !disabledSwitch.Value),
                    $"{owner}/{control.Key} is reachable once and changes by its configured step");
                control.Entry.Value = control.Min;
                Require(!Draw(control.Name + "-") && control.Entry.Value == control.Min &&
                    Draw(control.Name + "+") && control.Entry.Value == control.Min + control.Step,
                    $"{owner}/{control.Key} respects its lower bound");
                control.Entry.Value = control.Max;
                Require(!Draw(control.Name + "+") && control.Entry.Value == control.Max &&
                    Draw(control.Name + "-") && control.Entry.Value == control.Max - control.Step,
                    $"{owner}/{control.Key} respects its upper bound");
                control.Entry.Value = control.Edited;
                Require(disabledSwitch == null || !disabledSwitch.Value,
                    $"{owner}/{control.Key} edits do not enable a disabled role");
            }
            var ownKeys = new HashSet<string>(controls.Select(c => c.Key));
            var outside = SnapshotAll().Where(pair => !ownKeys.Contains(pair.Key))
                .ToDictionary(pair => pair.Key, pair => pair.Value);
            ResetEntry();
            Require(controls.All(c => c.Entry.Value == c.Initial && UiProbe.Steps[c.Name] == c.Initial) &&
                (disabledSwitch == null || disabledSwitch.Value == disabledSwitch.DefaultValue) &&
                SnapshotAll().Where(pair => !ownKeys.Contains(pair.Key)).All(pair => pair.Value == outside[pair.Key]),
                $"{owner} restores its own values only, leaving all other edited entries untouched");
            Recount();
            Require(!UiProbe.Buttons.Contains(BoardText["board.reset"]),
                $"a reset {owner} entry clears its own reset action");
            if (disabledSwitch != null)
                Require(Draw(UiProbe.Pane) && !disabledSwitch.Value, $"disable {owner} before re-editing");
            foreach (var control in controls)
                Require(Draw(control.Name + (control.Edited > control.Initial ? "+" : "-")) &&
                    control.Entry.Value == control.Edited && (disabledSwitch == null || !disabledSwitch.Value),
                    $"{owner}/{control.Key} saves an edit after reset");
        }

        void Group(string tab, string section, (string Page, string Key)[] roles, string leadingItem = null)
        {
            OpenTab(tab);
            var expectedItems = leadingItem == null
                ? roles.Select(role => role.Page)
                : new[] { leadingItem }.Concat(roles.Select(role => role.Page));
            Require(UiProbe.Listing && UiProbe.Items.SequenceEqual(expectedItems),
                $"{tab} lists every expected entry in order");
            foreach (var (title, key) in roles)
            {
                var registered = Registered(key);
                var toggle = registered?.Enabled ?? (ConfigEntry<bool>)_advanced.Config.Items[(section, key)];
                bool original = toggle.Value;
                Pick(title);
                Require(UiProbe.Toggles.Count == roles.Length, $"{tab}/{title} exposes only the list switches");
                var neighbors = UiProbe.Toggles.Where(p => p.Key != title).ToArray();
                Require(Draw(title) && toggle.Value != original && UiProbe.Pane == title &&
                    neighbors.All(pair => UiProbe.Toggles[pair.Key] == pair.Value), $"{title} toggles only its own role");
                if (toggle.Value)
                    Require(Draw(title) && !toggle.Value, $"disable {title} before editing");
                Draw();
                if (key == nameof(Job.Tarot))
                    CheckOddsPages(text, title, guest: false);
                if (registered != null)
                {
                    string noteKey = registered.Name + ".note";
                    if (registered.Words.Contains(noteKey))
                        Require(UiProbe.Notes.Contains(registered.Words[noteKey]), $"{title} shows its usage note");
                    var controls = Enumerable.Range(0, registered.Numbers.Count).Select(i =>
                    {
                        var n = registered.Numbers[i];
                        string full = $"{registered.Name}.{n.Key}";
                        return (full, registered.Words[full], registered.Settings[i],
                            n.Initial, n.Min, n.Max, n.Scale, n.Step, EditedValue(n));
                    }).ToArray();
                    CheckControls(key, controls, seenRegistered,
                        extraSteps: key == nameof(Job.Tarot) ? Cards.Length : 0, disabledSwitch: toggle);
                }
                else
                {
                    Require(UiProbe.Notes.Count == 1, $"{title} shows one usage note above its numbers");
                    if (key == nameof(ChefStyle.Gunslinger))
                        Require(UiProbe.Notes.Contains(text.Format("chef.gunslinger", 10, 3, 1.5)) &&
                            UiProbe.Notes.Any(note => note.Contains("召回") && note.Contains("10") && note.Contains("3 发") &&
                                note.Contains("2 发普通子弹") && note.Contains("掉枪并眩晕 1.5 秒")) &&
                            UiProbe.Steps[text["skill.gun-recall-cd"]] == 90 && UiProbe.Steps[text["skill.duel-stun"]] == 15,
                            "the Chinese description separates the gun recall cooldown from the duel limits and stun");
                    if (key == nameof(ChefStyle.Listen))
                        Require(UiProbe.Notes.Contains(text.Format("chef.listen", 2.5f)) &&
                            UiProbe.PageRows.Contains(text["page.listen-follow"]),
                            "Echo embeds the second strike controls inline below its scan timers");
                    var controls = Presets.Where(p => p.Page == key ||
                        (key == nameof(ChefStyle.Listen) && p.Page == "page.listen-follow"))
                        .Select(p => (p.Key, text[p.Caption], p.Entry, p.Initial, p.Min, p.Max, p.Scale, p.Step, p.Edited))
                        .ToArray();
                    CheckControls(key, controls, seen, disabledSwitch: toggle);
                }
                Require(!toggle.Value && !UiProbe.Toggles[title] && (!original || (Draw(title) && toggle.Value)),
                    $"{title} edits do not enable the role and its quick switch restores the original state");
            }
        }

        Group("rats", "Rats", RolePages(rats: true));
        Group("chef", "Chef", RolePages(rats: false), leadingItem: text["page.common"]);

        OpenTab("match");
        Require(Draw("笼内饥饿加速") && !MatchOption("CageHunger").Value,
            "turn off cage hunger on Match before resetting Chef utilities");
        OpenTab("chef");
        Pick(text["page.common"]);
        Require(UiProbe.PageRows.Contains(text["page.cooldowns"]) &&
            UiProbe.Toggles["屏息"] && UiProbe.Toggles["厨师可搬空笼"] && UiProbe.Toggles["大房抱鼠加速"] &&
            !UiProbe.Toggles.ContainsKey("笼内饥饿加速"),
            "Chef utilities embeds Base cooldowns inline and leaves cage hunger on Match");
        Require(Draw("屏息") && Draw("厨师可搬空笼") && Draw("大房抱鼠加速") &&
            !UiProbe.Toggles["屏息"] && !UiProbe.Toggles["厨师可搬空笼"] && !UiProbe.Toggles["大房抱鼠加速"],
            "change all three chef utility switches before resetting the entry");
        var utilityControls = Presets.Where(p => p.Page is "page.common" or "page.cooldowns")
            .Select(p => (p.Key, text[p.Caption], p.Entry, p.Initial, p.Min, p.Max, p.Scale, p.Step, p.Edited))
            .ToArray();
        CheckControls("page.common", utilityControls, seen);
        Require(UiProbe.Toggles["屏息"] && UiProbe.Toggles["大房抱鼠加速"] && UiProbe.Toggles["厨师可搬空笼"] &&
            !MatchOption("CageHunger").Value,
            "resetting Chef utilities restores its switches and timers without touching cage hunger on Match");
        OpenTab("match");
        Require(Draw("笼内饥饿加速") && MatchOption("CageHunger").Value, "restore cage hunger on Match");
        int totalRegistered = Roles.All.Sum(role => role.Numbers.Count);
        Require(seen.Count == Presets.Length && seenRegistered.Count == totalRegistered &&
            Presets.All(p => p.Entry.Value == p.Edited) &&
            Roles.All.All(role => Enumerable.Range(0, role.Numbers.Count).All(i =>
                role.Settings[i].Value == EditedValue(role.Numbers[i]))),
            "all role, style, registered role and utility presets retain independent edits after the utility reset");

        OpenTab("tasks");
        string lockTime = text["map.lock-time"];
        Require(lockTime == "7 只鼠锁定（秒）" && Draw("任务锁定") && Draw(lockTime + "+") && Draw("任务锁定") &&
            HostTimer("GoalLockSeconds").Value == 31 && !UiProbe.Steps.ContainsKey(lockTime),
            "disabling task lock hides its edited duration without discarding it");
        Require(Draw("任务锁定") && UiProbe.Steps[lockTime] == 31 && Draw("随机复活法阵") && !MatchOption("ShuffleRitual").Value,
            "re-enabling task lock shows the edited duration alongside other task edits");
        ResetTab();
        Require(!MatchOption("GoalLock").Value && !UiProbe.Steps.ContainsKey(lockTime) && MatchOption("ShuffleRitual").Value &&
            HostTimer("GoalLockSeconds").Value == 30 &&
            Presets.All(p => p.Entry.Value == p.Edited) &&
            Roles.All.All(role => Enumerable.Range(0, role.Numbers.Count).All(i =>
                role.Settings[i].Value == EditedValue(role.Numbers[i]))),
            "the Tasks tab reset restores task switches and hidden lock duration while leaving all skill values alone");

        OpenTab("rats");
        string allOn = new TextTable(_config.GetType(), "config")["board.all-on"];
        Require(Draw("欺诈师") && !JobSwitch(Job.Trickster).Value && Draw("幽影") && !JobSwitch(Job.Wisp).Value &&
            Draw("塔罗师") && !JobSwitch(Job.Tarot).Value && Draw(allOn),
            "disable three rat roles and invoke the bulk all-on key");
        Draw();
        Require(UiProbe.Toggles.Count == 11 && UiProbe.Toggles.Values.All(on => on) &&
            JobSwitch(Job.Trickster).Value && JobSwitch(Job.Wisp).Value &&
            JobSwitch(Job.Tarot).Value && JobSwitch(Job.Wildcard).Value &&
            Presets.All(p => p.Entry.Value == p.Edited) &&
            Roles.All.All(role => Enumerable.Range(0, role.Numbers.Count).All(i =>
                role.Settings[i].Value == EditedValue(role.Numbers[i]))),
            "all-on restores all eleven rat switches and leaves all details alone");
        Require(Draw("百变鼠") && !JobSwitch(Job.Wildcard).Value, "restore the earlier wildcard exclusion");

        CheckSavedSkills();
        // Compare actual snapshots, not just the config dictionary. Perturb every
        // field so a missing binding cannot hide behind its opening default.
        object edited = Tuning.Defaults;
        foreach (var field in fields)
            field.SetValue(edited, (byte)Presets.Single(p => p.Key == field.Name).Edited);
        StartRound(487.25f);
        Require(Locked().Equals(edited) &&
            Roles.All.Where(role => role.Enabled.Value).All(role =>
                role.Numbers.All(n => Locked($"{role.Name}.{n.Key}") == EditedValue(n))),
            "all skill edits survive lobby navigation and reach every player's opening frame");
        foreach (var preset in Presets)
            preset.Entry.Value = preset.Initial;
        foreach (var role in Roles.All)
            for (int i = 0; i < role.Numbers.Count; i++)
                role.Settings[i].Value = role.Numbers[i].Initial;
        Require(Presets.Where(p => p.HostOnly).All(p =>
            (int)_advanced.GetType().GetProperty(p.Key, BindingFlags.NonPublic | BindingFlags.Static).GetValue(null) == p.Edited),
            "the host captured the alert time before the in-match config edit");
        Tick(487.375f);
        Require(Locked().Equals(edited) &&
            Roles.All.Where(role => role.Enabled.Value).All(role =>
                role.Numbers.All(n => Locked($"{role.Name}.{n.Key}") == EditedValue(n))),
            "restoring the preset in a running match leaves the active tuning unchanged");
        EnterLobby(487.5f);
        StartRound(487.75f);
        Require(Locked().Equals(Tuning.Defaults) &&
            Roles.All.Where(role => role.Enabled.Value).All(role =>
                role.Numbers.All(n => Locked($"{role.Name}.{n.Key}") == n.Initial)),
            "the restored defaults reach the host and all rats on the next draw");
        EnterLobby(487.875f);
    }
}
