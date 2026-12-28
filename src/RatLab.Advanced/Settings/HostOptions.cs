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
    private const int DefaultGoalLockSeconds = 30, MaxGoalLockSeconds = 60;

    private sealed class Option
    {
        private readonly ConfigEntry<bool> _setting;
        private readonly string _title;
        private readonly TextTable _labels;
        private readonly bool _initial;
        private readonly Action<Panel> _detail;

        internal Option(ConfigFile config, string section, string key, string title, bool initial = true,
            Action<Panel> detail = null, TextTable labels = null)
        {
            _title = title;
            _labels = labels ?? Text;
            _initial = initial;
            _detail = detail;
            _setting = config.Bind(section, key, initial, _labels[title]);
        }

        internal bool Enabled => _setting.Value;

        internal void Restore()
        {
            if (Enabled != _initial)
                _setting.Value = _initial;
        }

        internal void Draw(Panel panel, bool reset = false)
        {
            bool current = reset ? _initial : Enabled;
            bool value = _detail == null ? panel.Toggle(_labels[_title], current) :
                panel.Feature(_labels, _title, current, _detail);
            if (value != Enabled)
                _setting.Value = value;
        }
    }

    private readonly SkillOptions _skills;
    public Tuning Skills => _skills.Snapshot();
    private readonly Dictionary<Job, Option> _rats;
    private readonly Dictionary<ChefStyle, Option> _chefs;
    private readonly ConfigEntry<int> _slots, _goalLockSeconds;
    private readonly Option _walls, _equipment, _safe;
    private readonly Option _ovens, _toilets, _doors;
    private readonly Option _all, _enabled, _shuffle, _ritual, _goalLock, _expandedGoals, _traps, _puzzles, _breath, _cage, _carry;

    public HostOptions(ConfigFile config)
    {
        _skills = new SkillOptions(config);
        _rats = JobDraw.Roles.ToDictionary(job => job,
            job => new Option(config, "Rats", job.ToString(), Words.JobKey(job),
                detail: p => _skills.Rat(p, job), labels: Words.Names));
        _chefs = JobDraw.Styles.ToDictionary(style => style,
            style => new Option(config, "Chef", style.ToString(), Words.StyleKey(style),
                detail: p => _skills.Chef(p, style), labels: Words.Names));
        _slots = config.Bind("Match", "SkillSlots", DefaultSlots, Text.Format("host.slot-description", _rats.Count));
        _all = new Option(config, "Match", "FillRoles", "host.fill", false);
        _enabled = new Option(config, "Match", "Enabled", "host.enabled", false);
        _shuffle = new Option(config, "Match", "ShuffleGoals", "host.goals", detail: SiteRange);
        _walls = new Option(config, "Match", "ShuffleWalls", "map.walls");
        _equipment = new Option(config, "Match", "ShuffleEquipment", "map.equipment");
        _safe = new Option(config, "Match", "ShuffleSafe", "map.safe");
        _ritual = new Option(config, "Match", "ShuffleRitual", "host.ritual");
        _goalLock = new Option(config, "Match", "GoalLock", "host.lock", false);
        _goalLockSeconds = config.Bind("Match", "GoalLockSeconds", DefaultGoalLockSeconds,
            new ConfigDescription(Text["host.lock-description"], new AcceptableValueRange<int>(1, MaxGoalLockSeconds)));
        _expandedGoals = new Option(config, "Match", "ExpandedGoals", "host.expanded-goals", detail: GoalChoices);
        _ovens = new Option(config, "Match", "GoalOvens", "pool.ovens");
        _toilets = new Option(config, "Match", "GoalToilets", "pool.toilets");
        _doors = new Option(config, "Match", "GoalDoors", "pool.doors");
        _traps = new Option(config, "Match", "Traps", "host.traps");
        _puzzles = new Option(config, "Match", "Puzzles", "host.puzzles");
        _cage = new Option(config, "Match", "MoveEmptyCage", "host.cage", false);
        _breath = new Option(config, "Chef", "Breath", "host.breath");
        _carry = new Option(config, "Chef", "QuickCarry", "host.carry");
    }

    public int Slots => Math.Min(_rats.Count, Math.Max(0, _slots.Value));
    public bool Fill => _all.Enabled;
    public bool Requested => _enabled.Enabled;
    public bool Shuffle => _shuffle.Enabled;
    public FixedSites Keep => (_walls.Enabled ? FixedSites.None : FixedSites.Walls) |
        (_equipment.Enabled ? FixedSites.None : FixedSites.Equipment) |
        (_safe.Enabled ? FixedSites.None : FixedSites.Safe);
    public bool Ritual => _ritual.Enabled;
    public int WatchTenths => _skills.Watch.Value;
    public int ShoveTenths => _skills.Shove.Value;
    public int ThrowStunTenths => _skills.ThrowStun.Value;
    public int GoalLockSeconds => _goalLock.Enabled
        ? Math.Min(MaxGoalLockSeconds, Math.Max(1, _goalLockSeconds.Value)) : 0;
    public bool ExpandedGoals => _expandedGoals.Enabled;
    public GoalPool AllowedGoals => (_ovens.Enabled ? GoalPool.Ovens : GoalPool.None) |
        (_toilets.Enabled ? GoalPool.Toilets : GoalPool.None) |
        (_doors.Enabled ? GoalPool.Doors : GoalPool.None);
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
        panel.Note(Text["home.notice"]);
        _all.Draw(panel);
        if (!Fill)
        {
            int slots = panel.Step(Text["rats.slots"], Slots, 0, _rats.Count);
            if (slots != Slots)
                _slots.Value = slots;
        }
        panel.Note(RatPreview(panel) ?? (Fill
            ? Text.Format("rats.repeat", Words.JobName(Job.Trickster), Words.JobName(Job.Glider), Words.JobName(Job.Scout))
            : Text["rats.pool"]));
        panel.Page(Text, "page.rats", Rats);
        panel.Page(Text, "page.chefs", Chefs);
        panel.Page(Text, "page.common", Common);
        panel.Page(Text, "page.map", Map);
        if (panel.Button(Text["page.reset"]))
        {
            _enabled.Restore();
            _all.Restore();
            if (_slots.Value != DefaultSlots)
                _slots.Value = DefaultSlots;
        }
        _skills.BalanceUpdate(panel);
    }

    private void Rats(Panel panel)
    {
        bool reset = panel.Button(Text["page.reset"]);
        foreach (var option in _rats.Values)
            option.Draw(panel, reset);
        panel.Note(RatPreview(panel) ?? Text["role.open"]);
    }

    // 只数单厨局中一定能发出的名额，不抽签、不猜玩家身份。
    private string RatPreview(Panel panel)
    {
        if (!panel.Hosting || panel.Present < 2)
            return null;
        if (!Requested)
            return Text["rats.off"];
        int rats = panel.Present - 1;
        int enabled = 0, pool = 0, repeat = 0;
        Job repeatJob = Job.None;
        foreach (var pair in _rats)
        {
            if (!pair.Value.Enabled)
                continue;
            enabled++;
            if (rats == 1 && JobDraw.NeedsTeammate(pair.Key))
                continue;
            pool++;
            if (JobDraw.CanRepeat(pair.Key))
            {
                repeat++;
                repeatJob = pair.Key;
            }
        }
        if (pool == 0)
            return enabled == 0 ? Text.Format("rats.closed", rats) : Text["rats.solo"];
        if (!Fill && Slots == 0)
            return Text.Format("rats.zero", rats);
        if (Fill && rats > pool && repeat > 0)
            return repeat == 1 ? Text.Format("rats.single", rats, Words.JobName(repeatJob), rats - pool + 1)
                : Text.Format("rats.repeat-pool", rats, rats - pool, repeat);
        int drawn = Math.Min(rats, Fill ? pool : Math.Min(Slots, pool));
        // 只有全池都上场且没有可重复职业时，百变鼠才一定借不到技能。
        bool empty = drawn == pool && repeat == 0 && Allows(Job.Wildcard);
        return Text.Format(empty ? "rats.empty" : "rats.draw", drawn, rats - drawn);
    }

    private void Chefs(Panel panel)
    {
        panel.Note(Text["chef.draw"]);
        bool reset = panel.Button(Text["page.reset"]);
        foreach (var option in _chefs.Values)
            option.Draw(panel, reset);
    }

    private void Common(Panel panel)
    {
        bool reset = panel.Button(Text["page.reset"]);
        panel.Note(Text["skill.chef-note"]);
        _skills.Cooldowns(panel, reset);
        _carry.Draw(panel, reset);
        panel.Note(Text["chef.carry"]);
        _breath.Draw(panel, reset);
        panel.Note(Text.Format("chef.breath", RatLab.Advanced.Breath.Windup));
        _skills.BreathDuration.Draw(panel, reset);
        _skills.BreathCooldown.Draw(panel, reset);
        _cage.Draw(panel, reset);
        panel.Note(Text["chef.cage"]);
        _skills.CageCooldown.Draw(panel, reset);
    }

    private string ScopeSummary => Shuffle ? Text.Format("map.sites", Seating.Count(Keep)) : Text["map.original"];

    private void SiteRange(Panel panel)
    {
        bool reset = panel.Button(Text["page.reset"]);
        panel.Note(Text["map.tables"]);
        _walls.Draw(panel, reset);
        _equipment.Draw(panel, reset);
        panel.Note(Text["map.pairs"]);
        if (_equipment.Enabled)
            _safe.Draw(panel, reset);
        else
            panel.Note(Text["map.safe-fixed"]);
        panel.Note(ScopeSummary);
    }

    private void GoalChoices(Panel panel)
    {
        bool reset = panel.Button(Text["page.reset"]);
        panel.Note(Text["pool.draw"]);
        _ovens.Draw(panel, reset);
        panel.Note(Text["pool.ovens-note"]);
        _toilets.Draw(panel, reset);
        panel.Note(Text.Format("pool.toilets-note", TaskProgress.PerToilet));
        _doors.Draw(panel, reset);
        panel.Note(Text.Format("pool.doors-note", TaskProgress.DoorSeconds));
        panel.Note(GoalSummary);
    }

    private string GoalSummary => !ExpandedGoals ? Text["pool.off"] :
        AllowedGoals == GoalPool.None ? Text["pool.empty"] :
        Text.Format("map.goals", (_ovens.Enabled ? 1 : 0) + (_toilets.Enabled ? 1 : 0) + (_doors.Enabled ? 1 : 0));

    private void Map(Panel panel)
    {
        bool reset = panel.Button(Text["page.reset"]);
        _shuffle.Draw(panel, reset);
        panel.Note(ScopeSummary);
        _ritual.Draw(panel, reset);
        _expandedGoals.Draw(panel, reset);
        panel.Note(GoalSummary);
        _goalLock.Draw(panel, reset);
        if (reset && _goalLockSeconds.Value != DefaultGoalLockSeconds)
            _goalLockSeconds.Value = DefaultGoalLockSeconds;
        if (_goalLock.Enabled)
        {
            int seconds = panel.Step(Text["map.lock-time"], GoalLockSeconds, 1, MaxGoalLockSeconds);
            if (seconds != GoalLockSeconds)
                _goalLockSeconds.Value = seconds;
        }
        panel.Note(Text["map.lock-trigger"]);
        _traps.Draw(panel, reset);
        panel.Note(Text.Format("map.traps", SnareRules.Distance));
        _puzzles.Draw(panel, reset);
        panel.Note(Text["map.puzzles"]);
    }
}
