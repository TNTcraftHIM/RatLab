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
    private const int DefaultGoalLockSeconds = 30;

    private sealed class Option
    {
        private readonly ConfigEntry<bool> _setting;
        private readonly string _title;
        private readonly TextTable _labels;
        private readonly Action<Panel> _detail;

        internal Option(ConfigFile config, string section, string key, string title, bool initial = true,
            Action<Panel> detail = null, TextTable labels = null)
        {
            _title = title;
            _labels = labels ?? Text;
            _detail = detail;
            _setting = config.Bind(section, key, initial, _labels[title]);
        }

        internal bool Enabled => _setting.Value;

        internal void Draw(Panel panel)
        {
            bool initial = (bool)_setting.DefaultValue;
            bool value = _detail == null ? panel.Toggle(_labels.Label(_title), Enabled, initial) :
                panel.Feature(_labels, _title, Enabled, initial, _detail);
            if (value != Enabled)
                _setting.Value = value;
        }
    }

    private readonly SkillOptions _skills;
    public Tuning Skills => _skills.Snapshot();
    public TarotOdds CardOdds => _skills.Cards.Snapshot();
    private readonly Dictionary<Job, Option> _rats;
    private readonly Dictionary<ChefStyle, Option> _chefs;
    // 同一批开关按职业名再记一份，名单按名字排位置。
    private readonly Dictionary<string, Action<Panel>> _ratRows, _chefRows;
    private readonly ConfigEntry<int> _slots, _goalLockSeconds;
    private readonly Option _enabled, _tasks;
    private readonly Option _walls, _equipment, _safe;
    private readonly Option _priority, _ovens, _toilets, _heist, _relight;
    private readonly Option _poisonAlarm, _fastPoison, _cageHunger;
    private readonly Option _all, _shuffle, _ritual, _randomPhone, _goalLock, _expandedGoals;
    private readonly Option _traps, _poisonTraps, _cageCheck, _breath, _cage, _carry;

    public HostOptions(ConfigFile config)
    {
        _skills = new SkillOptions(config);
        // 这时还没有登记过的职业。它们的开关和数值在自己插件的配置文件里，画在名单最后。
        _rats = JobDraw.Roles.ToDictionary(job => job,
            job => new Option(config, "Rats", job.ToString(), Words.JobKey(job), initial: JobDraw.EnabledByDefault(job),
                detail: p => _skills.Rat(p, job), labels: Words.Names));
        _chefs = JobDraw.Styles.ToDictionary(style => style,
            style => new Option(config, "Chef", style.ToString(), Words.StyleKey(style), initial: JobDraw.EnabledByDefault(style),
                detail: p => _skills.Chef(p, style), labels: Words.Names));
        _ratRows = _rats.ToDictionary(pair => pair.Key.ToString().ToLowerInvariant(), pair => (Action<Panel>)pair.Value.Draw);
        _chefRows = _chefs.ToDictionary(pair => pair.Key.ToString().ToLowerInvariant(), pair => (Action<Panel>)pair.Value.Draw);
        _slots = config.Bind("Match", "SkillSlots", DefaultSlots, Text.Format("host.slot-description", JobDraw.Roles.Count));
        _all = new Option(config, "Match", "FillRoles", "host.fill", false);
        _enabled = new Option(config, "Match", "Enabled", "host.enabled", detail: Roles);
        _tasks = new Option(config, "Match", "Tasks", "host.tasks", detail: TaskState);
        _shuffle = new Option(config, "Match", "ShuffleGoals", "host.goals", detail: SiteRange);
        _walls = new Option(config, "Match", "ShuffleWalls", "map.walls");
        _equipment = new Option(config, "Match", "ShuffleEquipment", "map.equipment");
        _safe = new Option(config, "Match", "ShuffleSafe", "map.safe");
        _ritual = new Option(config, "Match", "ShuffleRitual", "host.ritual");
        _randomPhone = new Option(config, "Match", "RandomPhone", "host.random-phone");
        _goalLock = new Option(config, "Match", "GoalLock", "host.lock", false);
        _goalLockSeconds = config.Bind("Match", "GoalLockSeconds", DefaultGoalLockSeconds,
            new ConfigDescription(Text["host.lock-description"], new AcceptableValueRange<int>(1, GoalLockRules.MaxSeconds)));
        _expandedGoals = new Option(config, "Match", "ExpandedGoals", "host.expanded-goals", detail: GoalChoices);
        _priority = new Option(config, "Match", "GoalPriority", "pool.priority", false);
        _ovens = new Option(config, "Match", "GoalOvens", "pool.ovens");
        _toilets = new Option(config, "Match", "GoalToilets", "pool.toilets");
        _heist = new Option(config, "Match", "GoalHeist", "pool.heist");
        _relight = new Option(config, "Match", "GoalRelight", "pool.relight", false);
        _traps = new Option(config, "Match", "Traps", "host.traps");
        _poisonTraps = new Option(config, "Match", "PoisonTraps", "host.poison-traps");
        _cageCheck = new Option(config, "Match", "CageCheck", "host.cage-check");
        _poisonAlarm = new Option(config, "Match", "PoisonAlarm", "host.poison-alarm");
        _fastPoison = new Option(config, "Match", "FastPoison", "host.fast-poison");
        _cage = new Option(config, "Match", "MoveEmptyCage", "host.cage");
        _cageHunger = new Option(config, "Match", "CageHunger", "host.cage-hunger");
        _breath = new Option(config, "Chef", "Breath", "host.breath");
        _carry = new Option(config, "Chef", "QuickCarry", "host.carry");
    }

    public int Slots => Math.Min(JobDraw.Roles.Count, Math.Max(0, _slots.Value));
    public bool Fill => _all.Enabled;
    public bool Requested => _enabled.Enabled;
    public bool Tasks => _tasks.Enabled;
    public bool Shuffle => Tasks && _shuffle.Enabled;
    public FixedSites Keep => (_walls.Enabled ? FixedSites.None : FixedSites.Walls) |
        (_equipment.Enabled ? FixedSites.None : FixedSites.Equipment) |
        (_safe.Enabled ? FixedSites.None : FixedSites.Safe);
    public bool Ritual => Tasks && _ritual.Enabled;
    public bool RandomPhone => Tasks && _randomPhone.Enabled;
    public int WatchTenths => _skills.Watch.Value;
    public int GoalLockSeconds => Tasks && _goalLock.Enabled ? _goalLockSeconds.Value : 0;
    public bool ExpandedGoals => Tasks && _expandedGoals.Enabled;
    public bool GoalPriority => ExpandedGoals && _priority.Enabled;
    public GoalPool AllowedGoals => !ExpandedGoals ? GoalPool.None :
        (_ovens.Enabled ? GoalPool.Ovens : GoalPool.None) |
        (_toilets.Enabled ? GoalPool.Toilets : GoalPool.None) |
        (_heist.Enabled ? GoalPool.Heist : GoalPool.None) |
        (_relight.Enabled ? GoalPool.Relight : GoalPool.None);
    public bool TrapsEnabled => Requested && _traps.Enabled;
    public bool PoisonTraps => TrapsEnabled && _poisonTraps.Enabled;
    public int PoisonSeconds => _skills.PoisonSeconds.Value;
    public bool CageCheck => Requested && _cageCheck.Enabled;
    public bool PoisonAlarmEnabled => Requested && _poisonAlarm.Enabled;
    public bool FastPoison => Requested && _fastPoison.Enabled;
    public bool QuickCarry => Requested && _carry.Enabled;
    public bool Breath => Requested && _breath.Enabled;
    public bool MovingCage => Requested && _cage.Enabled;
    public bool CageHungerEnabled => Requested && _cageHunger.Enabled;
    public bool Allows(Job job) => RoleRuntime.Of(job) is { } role ? RoleRuntime.Offers(role) : _rats[job].Enabled;
    public bool Allows(ChefStyle style) => RoleRuntime.Of(style) is { } role ? RoleRuntime.Offers(role) : _chefs[style].Enabled;

    // 四个页签各一段。本局页的笼子和受伤两组，房间模块也往里放自己的行。
    public void Draw(Panel panel)
    {
        panel.Tab(Panel.TabMatch, Match);
        panel.Tab(Panel.TabRats, Rats);
        panel.Tab(Panel.TabChef, Chefs);
        panel.Tab(Panel.TabTasks, TaskRules);
    }

    private void Match(Panel panel)
    {
        _enabled.Draw(panel);
        _tasks.Draw(panel);
        panel.Group("cage", cage =>
        {
            _cageCheck.Draw(cage);
            _cageHunger.Draw(cage);
        });
        panel.Group("harm", harm =>
        {
            _traps.Draw(harm);
            // 抹药靠鼠夹，药效秒数只在抹药开着时出现。
            _poisonTraps.Draw(harm);
            if (_poisonTraps.Enabled)
                _skills.PoisonSeconds.Draw(harm);
            _poisonAlarm.Draw(harm);
            _fastPoison.Draw(harm);
        });
    }

    private static Caption JobLabel(Job job) => RoleRuntime.Of(job) != null
        ? new Caption(Words.JobName(job)) : Words.Names.Label(Words.JobKey(job));

    private void Roles(Panel panel)
    {
        if (!Fill)
        {
            int slots = panel.Step(Text.Label("rats.slots"), Slots, 0, JobDraw.Roles.Count, 1, 1, DefaultSlots);
            if (slots != Slots)
                _slots.Value = slots;
        }
        _all.Draw(panel);
        if (RatPreview(panel) is { } preview)
            panel.Note(preview);
    }

    private static void TaskState(Panel panel)
    {
        if (Round.GoalsReplaced(preview: true))
            panel.Note(Text.Label("home.challenge"));
    }

    private void Rats(Panel panel) => RoleOptions.Draw(panel, RoleSide.Rats, _ratRows, _skills.More);

    // 只数单厨局中一定能发出的名额，不抽签、不猜玩家身份。
    private Caption? RatPreview(Panel panel)
    {
        if (Round.GoalsReplaced(preview: true))
            return Text.Label("home.challenge");
        if (!panel.Hosting || panel.ConnectedClientCount < 2)
            return null;
        if (!Requested)
            return Text.Label("rats.off");
        int rats = panel.ConnectedClientCount - 1;
        int enabled = 0, pool = 0, repeat = 0;
        Job repeatJob = Job.None;
        foreach (var job in JobDraw.Roles)
        {
            if (!Allows(job))
                continue;
            enabled++;
            if (!JobDraw.FitsRatCount(job, rats))
                continue;
            pool++;
            if (JobDraw.CanRepeat(job))
            {
                repeat++;
                repeatJob = job;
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
        panel.Page(Text, "page.common", Common);
        RoleOptions.Draw(panel, RoleSide.Chef, _chefRows);
    }

    private void Common(Panel panel)
    {
        _carry.Draw(panel);
        _breath.Draw(panel);
        _skills.BreathDuration.Draw(panel);
        _skills.BreathCooldown.Draw(panel);
        _cage.Draw(panel);
        _skills.CageCooldown.Draw(panel);
        panel.Page(Text, "page.cooldowns", _skills.Cooldowns);
    }

    private void SiteRange(Panel panel)
    {
        _walls.Draw(panel);
        _equipment.Draw(panel);
        if (_equipment.Enabled)
            _safe.Draw(panel);
        else
            panel.Note(Text.Label("map.safe-fixed"));
    }

    private void GoalChoices(Panel panel)
    {
        _ovens.Draw(panel);
        _toilets.Draw(panel);
        _heist.Draw(panel);
        _relight.Draw(panel);
        _priority.Draw(panel);
    }

    private void TaskRules(Panel panel)
    {
        _expandedGoals.Draw(panel);
        _shuffle.Draw(panel);
        panel.Card("extras", extras =>
        {
            _ritual.Draw(extras);
            _randomPhone.Draw(extras);
            _goalLock.Draw(extras);
            if (!_goalLock.Enabled)
                return;
            int seconds = extras.Step(Text.Label("map.lock-time"), _goalLockSeconds.Value, 1, GoalLockRules.MaxSeconds, 1, 1,
                DefaultGoalLockSeconds);
            if (seconds != _goalLockSeconds.Value)
                _goalLockSeconds.Value = seconds;
        });
    }
}
