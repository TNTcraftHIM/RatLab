using System.Collections.Generic;
using BepInEx.Configuration;
using RatLab.API;

namespace RatLab.Advanced;

/// <summary>房间内只改下一局的配置。名额与实际抽到的职业由开局时的房主决定。</summary>
internal sealed class HostOptions
{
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
    private readonly ConfigEntry<int> _slots;
    private readonly Option _all, _enabled, _shuffle, _ritual, _extra, _breath, _cage;

    public HostOptions(ConfigFile config)
    {
        _skills = new SkillOptions(config);
        _slots = config.Bind("Match", "SkillSlots", 3, "技能鼠名额，0 至 7。其余老鼠保留普通身份。");
        _all = new Option(config, "Match", "FillRoles", "全员职业", false);
        _enabled = new Option(config, "Match", "Enabled", "进阶对抗", false);
        _shuffle = new Option(config, "Match", "ShuffleGoals", "随机任务点");
        _ritual = new Option(config, "Match", "ShuffleRitual", "随机复活法阵");
        _extra = new Option(config, "Match", "ExtraTasks", "额外任务", false);
        _cage = new Option(config, "Match", "MoveEmptyCage", "厨师可搬空笼", false);
        _breath = new Option(config, "Chef", "Breath", "屏息");

        Option Rat(Job job, string name) => new(config, "Rats", job.ToString(), name);
        _rats = new()
        {
            [Job.Trickster] = Rat(Job.Trickster, "诈骗师"),
            [Job.Fighter] = Rat(Job.Fighter, "格斗者"),
            [Job.Scout] = Rat(Job.Scout, "侦察员"),
            [Job.Glider] = Rat(Job.Glider, "飞鼠"),
            [Job.Shaman] = Rat(Job.Shaman, "萨满"),
            [Job.Medium] = Rat(Job.Medium, "通灵师"),
            [Job.Magician] = Rat(Job.Magician, "魔术师")
        };
        _chefs = new()
        {
            [ChefStyle.Listen] = new Option(config, "Chef", "Listen", "敲锅听声"),
            [ChefStyle.Scarecrow] = new Option(config, "Chef", "Scarecrow", "稻草人"),
            [ChefStyle.Hunt] = new Option(config, "Chef", "Hunt", "追猎")
        };
    }

    public int Slots => System.Math.Min(7, System.Math.Max(0, _slots.Value));
    public bool Fill => _all.Enabled;
    public bool Requested => _enabled.Enabled;
    public bool Shuffle => _shuffle.Enabled;
    public bool Ritual => _ritual.Enabled;
    public bool ExtraTasks => _extra.Enabled;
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
        if (!panel.Hosting)
        {
            panel.Note("设置自动保存，开局时生效");
            return;
        }
        var players = GameManager.instance.NetworkManager.ConnectedClientsIds;
        int count = Session.Members.Confirmed(players);
        panel.Note(Session.Members.Ready(players)
            ? $"全部确认 {count}/{players.Count} · 可开局"
            : $"已确认 {count}/{players.Count} · 暂不开职业");
    }

    private void Rats(Panel panel)
    {
        panel.Note(Fill ? "仅诈骗师、飞鼠和侦察员可重复" : "只抽已开启的职业，缺位补普通鼠");
        bool reset = DrawOptions(panel, _rats.Values);
        _all.Draw(panel, reset);
        if (Fill)
            return;
        int slots = panel.Step("技能鼠上限", reset ? 3 : Slots, 0, 7);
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
        panel.Note($"留下假人，心跳声留在原地 {skills.Scarecrow} 秒");
        _chefs[ChefStyle.Hunt].Draw(panel, reset);
        panel.Note($"盯住 {skills.HuntTenths / 10f:0.#} 秒，隔墙追踪 {skills.Track} 秒。失手可重试");
        panel.Note("厨师通用");
        _breath.Draw(panel, reset);
        panel.Note($"空手趴下 0.6 秒，隐藏心跳最多 {skills.BreathSeconds} 秒");
        _cage.Draw(panel, reset);
        panel.Note("空手靠近关好的空笼，按 G 随机换笼位");
    }

    private void Map(Panel panel)
    {
        bool reset = panel.Button("恢复本页默认");
        _shuffle.Draw(panel, reset);
        _ritual.Draw(panel, reset);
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
