using System;
using BepInEx.Configuration;
using RatLab.API;

namespace RatLab.Advanced;

/// <summary>房间内只改下一局的配置。名额与实际抽到的职业由开局时的房主决定。</summary>
internal sealed class HostOptions
{
    internal static readonly TextTable Text = new(typeof(HostOptions), "settings");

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

        internal bool Draw(Panel panel)
        {
            bool initial = (bool)_setting.DefaultValue;
            bool value = _detail == null ? panel.Toggle(_labels.Label(_title), Enabled, initial) :
                panel.Feature(_labels, _title, Enabled, initial, _detail);
            if (value != Enabled)
                _setting.Value = value;
            return value;
        }
    }

    private readonly SkillOptions _skills;
    public Tuning Skills => _skills.Snapshot();
    public TarotOdds CardOdds => _skills.Cards.Snapshot();
    private readonly Option _enabled, _tasks;
    private readonly Option _walls, _equipment, _safe;
    private readonly Option _ovens, _toilets, _heist, _paper, _relight, _flour, _napkins;
    private readonly Option _poisonAlarm, _fastPoison, _cageHunger;
    private readonly Option _all, _shuffle, _ritual, _randomPhone, _goalLock, _expandedGoals;
    private readonly Option _traps, _poisonTraps, _cageCheck, _cage, _carry, _taskKick;

    public HostOptions(ConfigFile config)
    {
        _skills = new SkillOptions(config);
        _all = new Option(config, "Match", "FillRoles", "host.fill");
        _enabled = new Option(config, "Match", "Enabled", "host.enabled", detail: Roles);
        _tasks = new Option(config, "Match", "Tasks", "host.tasks", detail: TaskState);
        _shuffle = new Option(config, "Match", "ShuffleGoals", "host.goals", detail: SiteRange);
        _walls = new Option(config, "Match", "ShuffleWalls", "map.walls");
        _equipment = new Option(config, "Match", "ShuffleEquipment", "map.equipment");
        _safe = new Option(config, "Match", "ShuffleSafe", "map.safe");
        _ritual = new Option(config, "Match", "ShuffleRitual", "host.ritual");
        _randomPhone = new Option(config, "Match", "RandomPhone", "host.random-phone");
        _goalLock = new Option(config, "Match", "GoalLock", "host.lock");
        _expandedGoals = new Option(config, "Match", "ExpandedGoals", "host.expanded-goals", detail: GoalChoices);
        _ovens = new Option(config, "Match", "GoalOvens", "pool.ovens");
        _toilets = new Option(config, "Match", "GoalToilets", "pool.toilets");
        _heist = new Option(config, "Match", "GoalHeist", "pool.heist");
        _paper = new Option(config, "Match", "GoalPaper", "pool.paper");
        _relight = new Option(config, "Match", "GoalRelight", "pool.relight");
        _flour = new Option(config, "Match", "GoalFlour", "pool.flour");
        _napkins = new Option(config, "Match", "GoalNapkins", "pool.napkins");
        _traps = new Option(config, "Match", "Traps", "host.traps");
        _poisonTraps = new Option(config, "Match", "PoisonTraps", "host.poison-traps");
        _cageCheck = new Option(config, "Match", "CageCheck", "host.cage-check");
        _poisonAlarm = new Option(config, "Match", "PoisonAlarm", "host.poison-alarm");
        _fastPoison = new Option(config, "Match", "FastPoison", "host.fast-poison");
        _cage = new Option(config, "Match", "MoveEmptyCage", "host.cage");
        _cageHunger = new Option(config, "Match", "CageHunger", "host.cage-hunger");
        _carry = new Option(config, "Chef", "QuickCarry", "host.carry");
        _taskKick = new Option(config, "Chef", "TaskKick", "host.task-kick");
    }

    public bool Fill => _all.Enabled;
    public bool Requested => _enabled.Enabled;
    public bool Tasks => _tasks.Enabled;
    public bool Shuffle => Tasks && _shuffle.Enabled;
    public FixedSites Keep => (_walls.Enabled ? FixedSites.None : FixedSites.Walls) |
        (_equipment.Enabled ? FixedSites.None : FixedSites.Equipment) |
        (_safe.Enabled ? FixedSites.None : FixedSites.Safe);
    public bool Ritual => Tasks && _ritual.Enabled;
    public bool RandomPhone => Tasks && _randomPhone.Enabled;
    public int GoalLockSeconds => Tasks && _goalLock.Enabled ? GoalLockRules.BaseSeconds : 0;
    public bool ExpandedGoals => Tasks && _expandedGoals.Enabled;
    public GoalPool AllowedGoals => !ExpandedGoals ? GoalPool.None :
        (_ovens.Enabled ? GoalPool.Ovens : GoalPool.None) |
        (_toilets.Enabled ? GoalPool.Toilets : GoalPool.None) |
        (_heist.Enabled ? GoalPool.Heist : GoalPool.None) |
        (_paper.Enabled ? GoalPool.Paper : GoalPool.None) |
        (_relight.Enabled ? GoalPool.Relight : GoalPool.None) |
        (_flour.Enabled ? GoalPool.Flour : GoalPool.None) |
        (_napkins.Enabled ? GoalPool.Napkins : GoalPool.None);
    public bool TrapsEnabled => Requested && _traps.Enabled;
    public bool PoisonTraps => TrapsEnabled && _poisonTraps.Enabled;
    public int PoisonSeconds => _skills.PoisonSeconds.Value;
    public bool CageCheck => Requested && _cageCheck.Enabled;
    public bool PoisonAlarmEnabled => Requested && _poisonAlarm.Enabled;
    public bool FastPoison => Requested && _fastPoison.Enabled;
    public bool QuickCarry => Requested && _carry.Enabled;
    public bool TaskKick => _taskKick.Enabled;
    public bool MovingCage => Requested && _cage.Enabled;
    public bool CageHungerEnabled => Requested && _cageHunger.Enabled;
    public bool Allows(Job job) => RoleRuntime.Of(job) is { } role && RoleRuntime.Offers(role);
    public bool Allows(ChefStyle style) => RoleRuntime.Of(style) is { } role && RoleRuntime.Offers(role);

    // 四个页签各一段。本局页的笼子和受伤两组，房间模块也往里放自己的行。
    public void Draw(Panel panel)
    {
        panel.Tab(Panel.TabMatch, Match);
        panel.Tab(Panel.TabRats, Rats);
        panel.Tab(Panel.TabChef, Chefs);
        panel.Tab(Panel.TabTasks, TaskRules);

        // 固定任务卡只放内置项。页签外的内容在「更多」的可滚动详情里显示。
        var extra = RatLab.API.Tasks.All;
        if (extra.Count == 0)
            return;
        if (!ExpandedGoals)
            panel.Note(Text.Label("pool.enable"));
        panel.Mute(!ExpandedGoals);
        foreach (var task in extra)
        {
            var setting = task.Enabled;
            bool value = panel.Feature(task.Id, task.Words.Label(task.Name), setting.Value, (bool)setting.DefaultValue,
                detail => detail.Note(task.Words.Label(task.Name + ".detail")));
            if (value != setting.Value)
                setting.Value = value;
        }
    }

    private void Match(Panel panel)
    {
        _enabled.Draw(panel);
        _tasks.Draw(panel);
        panel.Group("cage", cage =>
        {
            cage.Mute(!Requested);
            _cageCheck.Draw(cage);
            _cageHunger.Draw(cage);
        });
        panel.Group("harm", harm =>
        {
            harm.Mute(!Requested);
            _traps.Draw(harm);
            // 抹药靠鼠夹，药效秒数只在抹药开着时出现。
            harm.Mute(!TrapsEnabled);
            _poisonTraps.Draw(harm);
            if (_poisonTraps.Enabled)
                _skills.PoisonSeconds.Draw(harm);
            harm.Mute(!Requested);
            _poisonAlarm.Draw(harm);
            _fastPoison.Draw(harm);
        });
    }

    private static Caption JobLabel(Job job) => RoleRuntime.Of(job) is { } role
        ? role.Words.Label(role.Name) : Words.Names.Label(Words.JobKey(job));

    private void Roles(Panel panel)
    {
        _all.Draw(panel);
        if (RatPreview(panel) is { } preview)
            panel.Note(preview);
    }

    private static void TaskState(Panel panel)
    {
        if (Round.GoalsReplaced(preview: true))
            panel.Note(Text.Label("home.challenge"));
    }

    private void Rats(Panel panel)
    {
        panel.Mute(!Requested);
        RoleOptions.Draw(panel, RoleSide.Rats, _skills.More);
    }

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
        if (Fill && rats > pool && repeat > 0)
            return repeat == 1 ? Text.Label("rats.single", rats, JobLabel(repeatJob), rats - pool + 1)
                : Text.Label("rats.repeat-pool", rats, rats - pool, repeat);
        int drawn = Math.Min(rats, Fill ? pool : Math.Min(JobDraw.AutoSlots(rats), pool));
        // 只有全池都上场且没有可重复职业时，百变鼠才一定借不到技能。
        bool empty = drawn == pool && repeat == 0 && Allows(Job.Wildcard);
        return Text.Label(empty ? "rats.empty" : "rats.draw", drawn, rats - drawn);
    }

    private void Chefs(Panel panel)
    {
        panel.Mute(!Requested);
        panel.Page(Text, "page.common", Common);
        RoleOptions.Draw(panel, RoleSide.Chef);
    }

    private void Common(Panel panel)
    {
        _carry.Draw(panel);
        _cage.Draw(panel);
        panel.Mute(!MovingCage);
        _skills.CageCooldown.Draw(panel);
        // 两个总开关开着一个，就能破坏进度。
        panel.Mute(!Requested && !Tasks);
        _taskKick.Draw(panel);
        panel.Note(Text.Label("chef.task-kick"));
        panel.Mute(!Requested);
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
        int selected = 0, total = 0;
        void Count(bool enabled)
        {
            total++;
            if (enabled)
                selected++;
        }
        Count(_ovens.Draw(panel));
        Count(_toilets.Draw(panel));
        Count(_heist.Draw(panel));
        Count(_paper.Draw(panel));
        Count(_relight.Draw(panel));
        Count(_flour.Draw(panel));
        Count(_napkins.Draw(panel));
        var extra = RatLab.API.Tasks.All;
        if (extra.Count == 0)
            return;
        foreach (var task in extra)
            Count(task.Enabled.Value);
        panel.Note(Text.Label("pool.total", selected, total));
    }

    private void TaskRules(Panel panel)
    {
        panel.Mute(!Tasks);
        _expandedGoals.Draw(panel);
        _shuffle.Draw(panel);
        panel.Card("extras", extras =>
        {
            _ritual.Draw(extras);
            _randomPhone.Draw(extras);
            _goalLock.Draw(extras);
        });
    }
}
