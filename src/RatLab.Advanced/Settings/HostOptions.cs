using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using RatLab.API;

namespace RatLab.Advanced;

/// <summary>房间内只改下一局的配置。名额与实际抽到的职业由开局时的房主决定。</summary>
internal sealed class HostOptions
{
    internal static readonly TextTable Text = new(typeof(HostOptions), "settings");

    private const int DefaultSlots = 3;
    private const int MinWatch = 2, MaxWatch = 20;
    private const int DefaultGoalLockSeconds = 15, MaxGoalLockSeconds = 60;

    private sealed class Option
    {
        private readonly ConfigEntry<bool> _setting;
        private readonly Func<string> _title;
        private readonly bool _initial;

        internal Option(ConfigFile config, string section, string key, Func<string> title, bool initial = true)
        {
            _title = title;
            _initial = initial;
            _setting = config.Bind(section, key, initial, title());
        }

        internal bool Enabled => _setting.Value;

        internal void Draw(Panel panel, bool reset = false)
        {
            bool value = panel.Toggle(_title(), reset ? _initial : Enabled);
            if (value != Enabled)
                _setting.Value = value;
        }
    }

    private readonly SkillOptions _skills;
    public Tuning Skills => _skills.Snapshot();
    private readonly Dictionary<Job, Option> _rats;
    private readonly Dictionary<ChefStyle, Option> _chefs;
    private readonly ConfigEntry<int> _slots, _goalLockSeconds, _watchTenths;
    private readonly Option _all, _enabled, _shuffle, _ritual, _goalLock, _expandedGoals, _traps, _puzzles, _breath, _cage, _carry;

    public HostOptions(ConfigFile config)
    {
        _skills = new SkillOptions(config);
        _rats = JobDraw.Roles.ToDictionary(job => job,
            job => new Option(config, "Rats", job.ToString(), () => Words.JobName(job)));
        _slots = config.Bind("Match", "SkillSlots", DefaultSlots, Text.Format("host.slot-description", _rats.Count));
        _all = new Option(config, "Match", "FillRoles", () => Text["host.fill"], false);
        _enabled = new Option(config, "Match", "Enabled", () => Text["host.enabled"], false);
        _shuffle = new Option(config, "Match", "ShuffleGoals", () => Text["host.goals"]);
        _ritual = new Option(config, "Match", "ShuffleRitual", () => Text["host.ritual"]);
        _goalLock = new Option(config, "Match", "GoalLock", () => Text["host.lock"], false);
        _goalLockSeconds = config.Bind("Match", "GoalLockSeconds", DefaultGoalLockSeconds,
            new ConfigDescription(Text["host.lock-description"], new AcceptableValueRange<int>(1, MaxGoalLockSeconds)));
        _expandedGoals = new Option(config, "Match", "ExpandedGoals", () => Text["host.expanded-goals"], true);
        _traps = new Option(config, "Match", "Traps", () => Text["host.traps"]);
        _puzzles = new Option(config, "Match", "Puzzles", () => Text["host.puzzles"]);
        _cage = new Option(config, "Match", "MoveEmptyCage", () => Text["host.cage"], false);
        _breath = new Option(config, "Chef", "Breath", () => Text["host.breath"]);
        _carry = new Option(config, "Chef", "QuickCarry", () => Text["host.carry"]);

        // 报警时机只由房主判定，客机沿用现有的个人预警截止时间。
        _watchTenths = config.Bind("Match", nameof(Plugin.WatchTenths), Sentry.DefaultWatchTenths,
            new ConfigDescription(Text.Format("skill.tenths", Text["chef.watch"]), new AcceptableValueRange<int>(MinWatch, MaxWatch)));
        _chefs = JobDraw.Styles.ToDictionary(style => style,
            style => new Option(config, "Chef", style.ToString(), () => Words.StyleName(style)));
    }

    public int Slots => Math.Min(_rats.Count, Math.Max(0, _slots.Value));
    public bool Fill => _all.Enabled;
    public bool Requested => _enabled.Enabled;
    public bool Shuffle => _shuffle.Enabled;
    public bool Ritual => _ritual.Enabled;
    public int WatchTenths => Math.Min(MaxWatch, Math.Max(MinWatch, _watchTenths.Value));
    public int GoalLockSeconds => _goalLock.Enabled
        ? System.Math.Min(MaxGoalLockSeconds, System.Math.Max(1, _goalLockSeconds.Value)) : 0;
    public bool ExpandedGoals => _expandedGoals.Enabled;
    public bool TrapsEnabled => _traps.Enabled;
    public bool PuzzleVariants => _puzzles.Enabled;
    public bool QuickCarry => _carry.Enabled;
    public bool Breath => _breath.Enabled;
    public bool MovingCage => _cage.Enabled;
    public bool Allows(Job job) => _rats[job].Enabled;
    public bool Allows(ChefStyle style) => _chefs[style].Enabled;

    public void Draw(Panel panel)
    {
        _enabled.Draw(panel);
        if (!Requested)
            return;
        panel.Page(Text, "page.rats", Rats);
        panel.Page(Text, "page.chefs", Chefs);
        panel.Page(Text, "page.map", Map);
        _skills.Draw(panel);
        panel.Note(Text["home.notice"]);
    }

    private void Rats(Panel panel)
    {
        panel.Note(Fill
            ? Text.Format("rats.repeat", Words.JobName(Job.Trickster), Words.JobName(Job.Glider), Words.JobName(Job.Scout))
            : Text["rats.pool"]);
        bool reset = DrawOptions(panel, _rats.Values);
        _all.Draw(panel, reset);
        if (Fill)
            return;
        int slots = panel.Step(Text["rats.slots"], reset ? DefaultSlots : Slots, 0, _rats.Count);
        if (slots != Slots)
            _slots.Value = slots;
    }

    private void Chefs(Panel panel)
    {
        var skills = Skills;
        panel.Note(Text["chef.draw"]);
        bool reset = panel.Button(Text["page.reset"]);
        _chefs[ChefStyle.Listen].Draw(panel, reset);
        panel.Note(Text.Format("chef.listen", skills.WarningTenths / 10f));
        _chefs[ChefStyle.Scarecrow].Draw(panel, reset);
        panel.Note(Text.Format("chef.scarecrow", skills.Scarecrow));
        int watch = panel.Step(Text["chef.watch"], reset ? Sentry.DefaultWatchTenths : WatchTenths, MinWatch, MaxWatch, 10);
        if (watch != _watchTenths.Value)
            _watchTenths.Value = watch;
        _chefs[ChefStyle.Cloak].Draw(panel, reset);
        panel.Note(Text["chef.cloak"]);
        _chefs[ChefStyle.Shepherd].Draw(panel, reset);
        panel.Note(Text["chef.shepherd"]);
        panel.Note(Text.Format("chef.mole-food", Shepherd.MealReduction));
        _chefs[ChefStyle.Bowler].Draw(panel, reset);
        panel.Note(Text["chef.bowler"]);
        _chefs[ChefStyle.Hunter].Draw(panel, reset);
        panel.Note(Text.Format("chef.hunter", skills.HuntSeconds));
        panel.Note(Text["chef.common"]);
        _carry.Draw(panel, reset);
        panel.Note(Text["chef.carry"]);
        _breath.Draw(panel, reset);
        panel.Note(Text.Format("chef.breath", skills.BreathSeconds));
        _cage.Draw(panel, reset);
        panel.Note(Text["chef.cage"]);
    }

    private void Map(Panel panel)
    {
        bool reset = panel.Button(Text["page.reset"]);
        _shuffle.Draw(panel, reset);
        panel.Note(Text["map.sites"]);
        _ritual.Draw(panel, reset);
        _traps.Draw(panel, reset);
        panel.Note(Text.Format("map.traps", SnareRules.Distance));
        _puzzles.Draw(panel, reset);
        panel.Note(Text["map.puzzles"]);
        _goalLock.Draw(panel, reset);
        if (reset && _goalLockSeconds.Value != DefaultGoalLockSeconds)
            _goalLockSeconds.Value = DefaultGoalLockSeconds;
        if (_goalLock.Enabled)
        {
            int seconds = panel.Step(Text["map.lock-time"], GoalLockSeconds, 1, MaxGoalLockSeconds);
            if (seconds != _goalLockSeconds.Value)
                _goalLockSeconds.Value = seconds;
        }
        panel.Note(Text["map.lock-trigger"]);
        panel.Note(Text["map.lock-final"]);
        _expandedGoals.Draw(panel, reset);
        panel.Note(Text["map.goals"]);
        panel.Note(Text["map.draw"]);
    }

    private static bool DrawOptions(Panel panel, IEnumerable<Option> options)
    {
        bool reset = panel.Button(Text["page.reset"]);
        foreach (var option in options)
            option.Draw(panel, reset);
        return reset;
    }
}
