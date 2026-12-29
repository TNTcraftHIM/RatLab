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
        private readonly bool _resetValue;
        private readonly Action<Panel> _detail;

        internal Option(ConfigFile config, string section, string key, string title, bool initial = true,
            Action<Panel> detail = null, TextTable labels = null, bool? resetValue = null)
        {
            _title = title;
            _labels = labels ?? Text;
            _resetValue = resetValue ?? initial;
            _detail = detail;
            _setting = config.Bind(section, key, initial, _labels[title]);
        }

        internal bool Enabled => _setting.Value;

        internal void Draw(Panel panel, bool reset = false)
        {
            bool current = reset ? _resetValue : Enabled;
            bool value = _detail == null ? panel.Toggle(_labels.Label(_title), current) :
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
    private readonly Option _enabled, _tasks;
    private readonly Option _walls, _equipment, _safe;
    private readonly Option _priority, _ovens, _toilets, _doors, _candles, _pour, _sinks;
    private readonly Option _puzzles, _cables, _bottle, _sum;
    private readonly Option _poisonAlarm;
    private readonly Option _all, _shuffle, _ritual, _goalLock, _expandedGoals, _traps, _breath, _cage, _carry;

    public HostOptions(ConfigFile config)
    {
        _skills = new SkillOptions(config);
        _rats = JobDraw.Roles.ToDictionary(job => job,
            job => new Option(config, "Rats", job.ToString(), Words.JobKey(job), initial: JobDraw.EnabledByDefault(job),
                detail: p => _skills.Rat(p, job), labels: Words.Names));
        _chefs = JobDraw.Styles.ToDictionary(style => style,
            style => new Option(config, "Chef", style.ToString(), Words.StyleKey(style), initial: JobDraw.EnabledByDefault(style),
                detail: p => _skills.Chef(p, style), labels: Words.Names));
        _slots = config.Bind("Match", "SkillSlots", DefaultSlots, Text.Format("host.slot-description", _rats.Count));
        _all = new Option(config, "Match", "FillRoles", "host.fill", false);
        _enabled = new Option(config, "Match", "Enabled", "host.enabled", detail: Roles, initial: false);
        // 旧配置没有 Tasks 时仅在首次绑定沿用原开关。后续独立保存，手动重置时两项都关。
        _tasks = new Option(config, "Match", "Tasks", "host.tasks", detail: TaskRules, initial: _enabled.Enabled, resetValue: false);
        _shuffle = new Option(config, "Match", "ShuffleGoals", "host.goals", detail: SiteRange);
        _walls = new Option(config, "Match", "ShuffleWalls", "map.walls");
        _equipment = new Option(config, "Match", "ShuffleEquipment", "map.equipment");
        _safe = new Option(config, "Match", "ShuffleSafe", "map.safe");
        _ritual = new Option(config, "Match", "ShuffleRitual", "host.ritual");
        _goalLock = new Option(config, "Match", "GoalLock", "host.lock", false);
        _goalLockSeconds = config.Bind("Match", "GoalLockSeconds", DefaultGoalLockSeconds,
            new ConfigDescription(Text["host.lock-description"], new AcceptableValueRange<int>(1, MaxGoalLockSeconds)));
        _expandedGoals = new Option(config, "Match", "ExpandedGoals", "host.expanded-goals", detail: GoalChoices);
        _priority = new Option(config, "Match", "GoalPriority", "pool.priority", false);
        _ovens = new Option(config, "Match", "GoalOvens", "pool.ovens");
        _toilets = new Option(config, "Match", "GoalToilets", "pool.toilets");
        _doors = new Option(config, "Match", "GoalDoors", "pool.doors");
        _candles = new Option(config, "Match", "GoalCandles", "pool.candles", false);
        _pour = new Option(config, "Match", "GoalPour", "pool.pour", false);
        _sinks = new Option(config, "Match", "GoalSinks", "pool.sinks", false);
        _traps = new Option(config, "Match", "Traps", "host.traps");
        _poisonAlarm = new Option(config, "Match", "PoisonAlarm", "host.poison-alarm", false);
        _puzzles = new Option(config, "Match", "Puzzles", "host.puzzles");
        _cables = new Option(config, "Match", "ShuffleCables", "host.cables", false);
        _bottle = new Option(config, "Match", "BottleWeight", "host.bottle", false);
        _sum = new Option(config, "Match", "SafeSum", "host.sum", false);
        _cage = new Option(config, "Match", "MoveEmptyCage", "host.cage", false);
        _breath = new Option(config, "Chef", "Breath", "host.breath");
        _carry = new Option(config, "Chef", "QuickCarry", "host.carry");
    }

    public int Slots => Math.Min(_rats.Count, Math.Max(0, _slots.Value));
    public bool Fill => _all.Enabled;
    public bool Requested => _enabled.Enabled;
    public bool Tasks => _tasks.Enabled;
    public bool Shuffle => Tasks && _shuffle.Enabled;
    public FixedSites Keep => (_walls.Enabled ? FixedSites.None : FixedSites.Walls) |
        (_equipment.Enabled ? FixedSites.None : FixedSites.Equipment) |
        (_safe.Enabled ? FixedSites.None : FixedSites.Safe);
    public bool Ritual => Tasks && _ritual.Enabled;
    public int WatchTenths => _skills.Watch.Value;
    private int LockDuration => Math.Min(MaxGoalLockSeconds, Math.Max(1, _goalLockSeconds.Value));
    public int GoalLockSeconds => Tasks && _goalLock.Enabled ? LockDuration : 0;
    public bool ExpandedGoals => Tasks && _expandedGoals.Enabled;
    public bool GoalPriority => ExpandedGoals && _priority.Enabled;
    public GoalPool AllowedGoals => !ExpandedGoals ? GoalPool.None :
        (_ovens.Enabled ? GoalPool.Ovens : GoalPool.None) |
        (_toilets.Enabled ? GoalPool.Toilets : GoalPool.None) |
        (_doors.Enabled ? GoalPool.Doors : GoalPool.None) |
        (_candles.Enabled ? GoalPool.Candles : GoalPool.None) |
        (_pour.Enabled ? GoalPool.Pour : GoalPool.None) |
        (_sinks.Enabled ? GoalPool.Sinks : GoalPool.None);
    public bool TrapsEnabled => Requested && _traps.Enabled;
    public bool PoisonAlarmEnabled => Requested && _poisonAlarm.Enabled;
    public bool PuzzleVariants => Tasks && _puzzles.Enabled;
    internal TaskFeatures Features => !Tasks ? TaskFeatures.None :
        (_cables.Enabled ? TaskFeatures.Cables : TaskFeatures.None) |
        (_bottle.Enabled ? TaskFeatures.Bottle : TaskFeatures.None) |
        (_sum.Enabled ? TaskFeatures.Notes : TaskFeatures.None);
    public bool QuickCarry => Requested && _carry.Enabled;
    public bool Breath => Requested && _breath.Enabled;
    public bool MovingCage => Requested && _cage.Enabled;
    public bool Allows(Job job) => _rats[job].Enabled;
    public bool Allows(ChefStyle style) => _chefs[style].Enabled;

    public void Draw(Panel panel)
    {
        bool challenge = Round.GoalsReplaced(preview: true);
        panel.Note(Text.Label(challenge ? "home.challenge" : "home.notice"));
        bool reset = panel.Button(Text["page.reset"]);
        _enabled.Draw(panel, reset);
        panel.Note(Text.Label("home.roles"));
        _tasks.Draw(panel, reset);
        panel.Note(Text.Label(!challenge && Tasks && !Requested ? "tasks.solo" : "home.tasks"));
    }

    private static Caption JobLabel(Job job) => Words.Names.Label(Words.JobKey(job));

    private void Roles(Panel panel)
    {
        bool reset = panel.Button(Text["page.reset"]);
        _all.Draw(panel, reset);
        if (!Fill)
        {
            int slots = panel.Step(Text.Label("rats.slots"), reset ? DefaultSlots : Slots, 0, _rats.Count);
            if (slots != Slots)
                _slots.Value = slots;
        }
        panel.Note(RatPreview(panel) ?? (Fill
            ? Text.Label("rats.repeat", JobLabel(Job.Trickster), JobLabel(Job.Glider), JobLabel(Job.Scout))
            : Text.Label("rats.pool")));
        panel.Page(Text, "page.rats", Rats);
        panel.Page(Text, "page.chefs", Chefs);
        panel.Page(Text, "page.common", Common);
        _traps.Draw(panel, reset);
        panel.Note(Text.Label("map.traps", SnareRules.Distance));
        panel.Note(Text.Label("map.heal"));
        _poisonAlarm.Draw(panel, reset);
        panel.Note(Text.Label("map.poison-alarm"));
        _skills.BalanceUpdate(panel);
    }

    private void Rats(Panel panel)
    {
        bool reset = panel.Button(Text["page.reset"]);
        foreach (var option in _rats.Values)
            option.Draw(panel, reset);
        panel.Note(RatPreview(panel) ?? Text.Label("role.open"));
    }

    // 只数单厨局中一定能发出的名额，不抽签、不猜玩家身份。
    private Caption? RatPreview(Panel panel)
    {
        if (Round.GoalsReplaced(preview: true))
            return Text.Label("home.challenge");
        if (!panel.Hosting || panel.Present < 2)
            return null;
        if (!Requested)
            return Text.Label("rats.off");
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
            return enabled == 0 ? Text.Label("rats.closed", rats) : Text.Label("rats.solo");
        if (!Fill && Slots == 0)
            return Text.Label("rats.zero", rats);
        if (Fill && rats > pool && repeat > 0)
            return repeat == 1 ? Text.Label("rats.single", rats, JobLabel(repeatJob), rats - pool + 1)
                : Text.Label("rats.repeat-pool", rats, rats - pool, repeat);
        int drawn = Math.Min(rats, Fill ? pool : Math.Min(Slots, pool));
        // 只有全池都上场且没有可重复职业时，百变鼠才一定借不到技能。
        bool empty = drawn == pool && repeat == 0 && Allows(Job.Wildcard);
        return Text.Label(empty ? "rats.empty" : "rats.draw", drawn, rats - drawn);
    }

    private void Chefs(Panel panel)
    {
        panel.Note(Text.Label("chef.draw"));
        bool reset = panel.Button(Text["page.reset"]);
        foreach (var option in _chefs.Values)
            option.Draw(panel, reset);
    }

    private void Common(Panel panel)
    {
        bool reset = panel.Button(Text["page.reset"]);
        panel.Note(Text.Label("skill.chef-note"));
        _skills.Cooldowns(panel, reset);
        _carry.Draw(panel, reset);
        panel.Note(Text.Label("chef.carry"));
        _breath.Draw(panel, reset);
        panel.Note(Text.Label("chef.breath", RatLab.Advanced.Breath.Windup));
        _skills.BreathDuration.Draw(panel, reset);
        _skills.BreathCooldown.Draw(panel, reset);
        _cage.Draw(panel, reset);
        panel.Note(Text.Label("chef.cage"));
        _skills.CageCooldown.Draw(panel, reset);
    }

    private Caption ScopeSummary => !Tasks ? Text.Label("tasks.off") :
        Shuffle ? Text.Label("map.sites", Seating.Count(Keep)) : Text.Label("map.original");

    private void SiteRange(Panel panel)
    {
        bool reset = panel.Button(Text["page.reset"]);
        panel.Note(Text.Label("map.tables"));
        _walls.Draw(panel, reset);
        _equipment.Draw(panel, reset);
        panel.Note(Text.Label("map.pairs"));
        if (_equipment.Enabled)
            _safe.Draw(panel, reset);
        else
            panel.Note(Text.Label("map.safe-fixed"));
        panel.Note(ScopeSummary);
    }

    private void GoalChoices(Panel panel)
    {
        bool reset = panel.Button(Text["page.reset"]);
        panel.Note(Text.Label("pool.draw"));
        _priority.Draw(panel, reset);
        panel.Note(Text.Label("pool.priority-note"));
        _ovens.Draw(panel, reset);
        panel.Note(Text.Label("pool.ovens-note"));
        _toilets.Draw(panel, reset);
        panel.Note(Text.Label("pool.toilets-note", TaskProgress.PerToilet));
        _doors.Draw(panel, reset);
        panel.Note(Text.Label("pool.doors-note", TaskProgress.DoorSeconds));
        _candles.Draw(panel, reset);
        panel.Note(Text.Label("pool.candles-note"));
        _pour.Draw(panel, reset);
        panel.Note(Text.Label("pool.pour-note", MeteredPour.MinMarks, MeteredPour.MaxMarks, MeteredPour.SipMarks));
        _sinks.Draw(panel, reset);
        panel.Note(Text.Label("pool.sinks-note", FaucetHold.Seconds));
        panel.Note(GoalSummary);
    }

    private Caption GoalSummary => !Tasks ? Text.Label("tasks.off") : !ExpandedGoals ? Text.Label("pool.off") :
        AllowedGoals == GoalPool.None ? Text.Label("pool.empty") :
        Text.Label("map.goals", (_ovens.Enabled ? 1 : 0) + (_toilets.Enabled ? 1 : 0) +
            (_doors.Enabled ? 1 : 0) + (_candles.Enabled ? 1 : 0) + (_pour.Enabled ? 1 : 0) + (_sinks.Enabled ? 1 : 0));

    private void TaskRules(Panel panel)
    {
        bool reset = panel.Button(Text["page.reset"]);
        if (Round.GoalsReplaced(preview: true))
            panel.Note(Text.Label("home.challenge"));
        else if (!Tasks)
            panel.Note(Text.Label("tasks.off"));
        else if (!Requested)
            panel.Note(Text.Label("tasks.solo"));
        _shuffle.Draw(panel, reset);
        if (Tasks)
            panel.Note(ScopeSummary);
        _ritual.Draw(panel, reset);
        _expandedGoals.Draw(panel, reset);
        if (Tasks)
            panel.Note(GoalSummary);
        _goalLock.Draw(panel, reset);
        if (reset && _goalLockSeconds.Value != DefaultGoalLockSeconds)
            _goalLockSeconds.Value = DefaultGoalLockSeconds;
        if (_goalLock.Enabled)
        {
            int seconds = panel.Step(Text.Label("map.lock-time"), LockDuration, 1, MaxGoalLockSeconds);
            if (seconds != LockDuration)
                _goalLockSeconds.Value = seconds;
        }
        panel.Note(Text.Label("map.lock-trigger"));
        panel.Page(Text, "page.content", Content);
    }

    private void Content(Panel panel)
    {
        bool reset = panel.Button(Text["page.reset"]);
        if (!Tasks)
            panel.Note(Text.Label("tasks.off"));
        _puzzles.Draw(panel, reset);
        panel.Note(Text.Label("map.puzzles"));
        panel.Note(Text.Label("content.version"));
        _cables.Draw(panel, reset);
        panel.Note(Text.Label("content.cables"));
        _bottle.Draw(panel, reset);
        panel.Note(Text.Label("content.bottle"));
        _sum.Draw(panel, reset);
        panel.Note(Text.Label("content.sum"));
    }
}
