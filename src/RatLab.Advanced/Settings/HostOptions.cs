using System.Collections.Generic;
using BepInEx.Configuration;
using RatLab.API;

namespace RatLab.Advanced;

/// <summary>房间内只改下一局的配置。名额与实际抽到的职业由开局时的房主决定。</summary>
internal sealed class HostOptions
{
    private const int DefaultSlots = 3, MaxSlots = 9;
    private const int DefaultGoalLockSeconds = 15, MaxGoalLockSeconds = 60;

    private sealed class Option
    {
        private readonly ConfigEntry<bool> _setting;
        private readonly string _title;
        private readonly bool _initial;

        internal Option(ConfigFile config, string section, string key, string title, bool initial = true)
        {
            _title = title;
            _initial = initial;
            _setting = config.Bind(section, key, initial, title);
        }

        internal bool Enabled => _setting.Value;

        internal void Draw(Panel panel, bool reset = false)
        {
            bool value = panel.Toggle(_title, reset ? _initial : Enabled);
            if (value != Enabled)
                _setting.Value = value;
        }
    }

    private readonly SkillOptions _skills;
    public Tuning Skills => _skills.Snapshot();
    private readonly Dictionary<Job, Option> _rats;
    private readonly Dictionary<ChefStyle, Option> _chefs;
    private readonly ConfigEntry<int> _slots, _goalLockSeconds;
    private readonly Option _all, _enabled, _shuffle, _ritual, _goalLock, _extra, _breath, _cage, _carry;

    public HostOptions(ConfigFile config)
    {
        _skills = new SkillOptions(config);
        _slots = config.Bind("Match", "SkillSlots", DefaultSlots, $"技能鼠名额，0 至 {MaxSlots}。其余老鼠保留普通身份。");
        _all = new Option(config, "Match", "FillRoles", "全员职业", false);
        _enabled = new Option(config, "Match", "Enabled", "进阶对抗", false);
        _shuffle = new Option(config, "Match", "ShuffleGoals", "随机任务点");
        _ritual = new Option(config, "Match", "ShuffleRitual", "随机复活法阵");
        _goalLock = new Option(config, "Match", "GoalLock", "任务锁定", false);
        _goalLockSeconds = config.Bind("Match", "GoalLockSeconds", DefaultGoalLockSeconds,
            new ConfigDescription("任务锁定时长（秒）", new AcceptableValueRange<int>(1, MaxGoalLockSeconds)));
        _extra = new Option(config, "Match", "ExtraTasks", "额外任务", false);
        _cage = new Option(config, "Match", "MoveEmptyCage", "厨师可搬空笼", false);
        _breath = new Option(config, "Chef", "Breath", "屏息");
        _carry = new Option(config, "Chef", "QuickCarry", "大房抱鼠加速");

        Option Rat(Job job, string name) => new(config, "Rats", job.ToString(), name);
        _rats = new()
        {
            [Job.Trickster] = Rat(Job.Trickster, "诈骗师"),
            [Job.Fighter] = Rat(Job.Fighter, "格斗者"),
            [Job.Puppeteer] = Rat(Job.Puppeteer, "傀儡师"),
            [Job.Scout] = Rat(Job.Scout, "侦察员"),
            [Job.Glider] = Rat(Job.Glider, "飞鼠"),
            [Job.Wildcard] = Rat(Job.Wildcard, "百变鼠"),
            [Job.Medium] = Rat(Job.Medium, "通灵师"),
            [Job.Shaman] = Rat(Job.Shaman, "萨满"),
            [Job.Magician] = Rat(Job.Magician, "魔术师")
        };
        _chefs = new()
        {
            [ChefStyle.Listen] = new Option(config, "Chef", "Listen", "敲锅听声"),
            [ChefStyle.Scarecrow] = new Option(config, "Chef", "Scarecrow", "稻草人"),
            [ChefStyle.Cloak] = new Option(config, "Chef", "Cloak", "隐身鬼"),
            [ChefStyle.Dash] = new Option(config, "Chef", "Dash", "飞扑"),
            [ChefStyle.Ticket] = new Option(config, "Chef", "Ticket", "小票封条")
        };
    }

    public int Slots => System.Math.Min(MaxSlots, System.Math.Max(0, _slots.Value));
    public bool Fill => _all.Enabled;
    public bool Requested => _enabled.Enabled;
    public bool Shuffle => _shuffle.Enabled;
    public bool Ritual => _ritual.Enabled;
    public int GoalLockSeconds => _goalLock.Enabled
        ? System.Math.Min(MaxGoalLockSeconds, System.Math.Max(1, _goalLockSeconds.Value)) : 0;
    public bool ExtraTasks => _extra.Enabled;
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
        panel.Page("老鼠职业", Rats);
        panel.Page("厨师流派", Chefs);
        panel.Page("地图与任务", Map);
        _skills.Draw(panel);
        panel.Note("开局自动生效，所有人请使用同版");
    }

    private void Rats(Panel panel)
    {
        panel.Note(Fill ? "仅诈骗师、飞鼠和侦察员可重复" : "只抽已开启的职业，缺位补普通鼠");
        bool reset = DrawOptions(panel, _rats.Values);
        _all.Draw(panel, reset);
        if (Fill)
            return;
        int slots = panel.Step("技能鼠上限", reset ? DefaultSlots : Slots, 0, MaxSlots);
        if (_slots.Value != slots)
            _slots.Value = slots;
    }

    private void Chefs(Panel panel)
    {
        var skills = Skills;
        panel.Note("单厨随机抽一种，全关则无主技");
        bool reset = panel.Button("恢复本页默认");
        _chefs[ChefStyle.Listen].Draw(panel, reset);
        panel.Note($"预警 {skills.WarningTenths / 10f:0.#} 秒，全图标出仍在跑的鼠");
        _chefs[ChefStyle.Scarecrow].Draw(panel, reset);
        panel.Note($"假人留 {skills.Scarecrow} 秒，再按一次折返");
        _chefs[ChefStyle.Cloak].Draw(panel, reset);
        panel.Note("两声钟隐身，三声钟显形，无冷却");
        _chefs[ChefStyle.Dash].Draw(panel, reset);
        panel.Note($"蓄力 {DashRules.Windup:0.#} 秒，直扑最多 {DashRules.Distance:0.#} 米，停下再抓");
        _chefs[ChefStyle.Ticket].Draw(panel, reset);
        panel.Note($"封条留 {TicketRules.Seconds:0.#} 秒，鼠或物品碰破会提示");
        panel.Note("厨师通用");
        _carry.Draw(panel, reset);
        panel.Note("6 / 8 / 12 鼠起，抱鼠时快 15% / 25% / 35%");
        _breath.Draw(panel, reset);
        panel.Note($"空手趴下 0.6 秒，隐藏心跳最多 {skills.BreathSeconds} 秒");
        _cage.Draw(panel, reset);
        panel.Note("空手对准空笼门，长按交互键换笼位");
    }

    private void Map(Panel panel)
    {
        bool reset = panel.Button("恢复本页默认");
        _shuffle.Draw(panel, reset);
        _ritual.Draw(panel, reset);
        _goalLock.Draw(panel, reset);
        if (reset && _goalLockSeconds.Value != DefaultGoalLockSeconds)
            _goalLockSeconds.Value = DefaultGoalLockSeconds;
        if (_goalLock.Enabled)
        {
            int seconds = panel.Step("任务锁定 秒", GoalLockSeconds, 1, MaxGoalLockSeconds);
            if (seconds != _goalLockSeconds.Value)
                _goalLockSeconds.Value = seconds;
        }
        panel.Note("完成一项主线后，其他主线暂时锁定。");
        panel.Note("任务信息可读，最后一项照常结算。");
        _extra.Draw(panel, reset);
        panel.Note("双炉齐鸣 · 两地同时开机");
        panel.Note("附加挑战，不改变原版胜负");
    }

    private static bool DrawOptions(Panel panel, IEnumerable<Option> options)
    {
        bool reset = panel.Button("恢复本页默认");
        foreach (var option in options)
            option.Draw(panel, reset);
        return reset;
    }
}
