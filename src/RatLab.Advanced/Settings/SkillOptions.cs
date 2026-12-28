using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using RatLab.API;

namespace RatLab.Advanced;

/// <summary>大厅编辑配置；开局复制一次，游戏期间只读快照。</summary>
internal sealed class SkillOptions
{
    private readonly struct Slider
    {
        private readonly string _title;
        private readonly ConfigEntry<int> _entry;
        private readonly int _initial, _min, _max, _scale;
        private readonly Action<byte> _set;

        internal Slider(ConfigFile config, string key, string title, byte initial, int min, int max, int scale, Action<byte> set)
        {
            _title = title;
            _initial = initial;
            _min = min;
            _max = max;
            _scale = scale;
            _set = set;
            _entry = config.Bind("Skills", key, (int)initial, new ConfigDescription(
                title + (scale == 10 ? "（十分之一单位）" : ""), new AcceptableValueRange<int>(min, max)));
        }

        internal bool Changed => _entry.Value != _initial;
        internal void Restore() => _entry.Value = _initial;

        internal void Read() => _set((byte)Math.Max(_min, Math.Min(_max, _entry.Value)));

        internal void Draw(Panel panel, bool reset)
        {
            int value = panel.Step(_title, reset ? _initial : _entry.Value, _min, _max, _scale);
            if (value != _entry.Value)
                _entry.Value = value;
        }
    }

    private Tuning _values = Tuning.Defaults;
    private readonly Slider[] _chase, _support, _chef;
    private readonly List<Slider> _rebalanced = new();

    internal SkillOptions(ConfigFile config)
    {
        Slider Bind(string key, string title, byte initial, int min, int max, Action<byte> set, int scale = 1,
            bool rebalanced = false)
        {
            var setting = new Slider(config, key, title, initial, min, max, scale, set);
            if (rebalanced)
                _rebalanced.Add(setting);
            return setting;
        }
        _chase = new[]
        {
            Bind(nameof(Tuning.TricksterCd), "分身冷却", _values.TricksterCd, 5, 120, n => _values.TricksterCd = n),
            Bind(nameof(Tuning.Boost), "冲刺加速时长", _values.Boost, 1, 10, n => _values.Boost = n),
            Bind(nameof(Tuning.Acceleration), "冲刺加速度（%）", _values.Acceleration, 5, 100, n => _values.Acceleration = n),
            Bind(nameof(Tuning.DecoyTenths), "分身时长", _values.DecoyTenths, 5, 100, n => _values.DecoyTenths = n, 10),
            Bind(nameof(Tuning.FighterCd), "格斗共用冷却", _values.FighterCd, 5, 120, n => _values.FighterCd = n),
            Bind(nameof(Tuning.Stamina), "无限体力时长", _values.Stamina, 1, 15, n => _values.Stamina = n),
            Bind(nameof(Tuning.EscapePresses), "挣脱按键次数", _values.EscapePresses, 1, 30, n => _values.EscapePresses = n),
            Bind(nameof(Tuning.GlideCost), "滑翔耗体 %/秒", _values.GlideCost, 5, 100, n => _values.GlideCost = n, rebalanced: true),
            Bind(nameof(Tuning.GlideDescentTenths), "滑翔下降速度", _values.GlideDescentTenths, 3, 30, n => _values.GlideDescentTenths = n, 10, rebalanced: true),
            Bind(nameof(Tuning.GlideSpeed), "滑翔水平加速 %", _values.GlideSpeed, 0, 100, n => _values.GlideSpeed = n),
            Bind(nameof(Tuning.GlideSprint), "滑翔冲刺追加 %", _values.GlideSprint, 0, 100, n => _values.GlideSprint = n),
            Bind(nameof(Tuning.WallCost), "蹬墙耗体 %", _values.WallCost, 10, 60, n => _values.WallCost = n),
            Bind(nameof(Tuning.PuppetCost), "套上耗饱食 %", _values.PuppetCost,
                Tuning.PuppetCostMin, Tuning.PuppetCostMax, n => _values.PuppetCost = n),
            Bind(nameof(Tuning.PuppetDrainTenths), "额外耗饱食 %/秒", _values.PuppetDrainTenths,
                Tuning.PuppetDrainTenthsMin, Tuning.PuppetDrainTenthsMax, n => _values.PuppetDrainTenths = n, 10),
            Bind(nameof(Tuning.PuppetCd), "傀儡师冷却", _values.PuppetCd,
                Tuning.PuppetCdMin, Tuning.PuppetCdMax, n => _values.PuppetCd = n)
        };
        _support = new[]
        {
            Bind(nameof(Tuning.Scout), "侦察储备", _values.Scout, 2, 15, n => _values.Scout = n),
            Bind(nameof(Tuning.ScoutRest), "侦察回充前冷却", _values.ScoutRest, 1, 60, n => _values.ScoutRest = n),
            Bind(nameof(Tuning.ScoutRecharge), "侦察回充 1 秒需", _values.ScoutRecharge, 1, 20, n => _values.ScoutRecharge = n),
            Bind(nameof(Tuning.Spirit), "离体储备", _values.Spirit, 4, 30, n => _values.Spirit = n, rebalanced: true),
            Bind(nameof(Tuning.SpiritRest), "离体回充前冷却", _values.SpiritRest, 1, 60, n => _values.SpiritRest = n, rebalanced: true),
            Bind(nameof(Tuning.SpiritRecharge), "离体回充 1 秒需", _values.SpiritRecharge, 1, 20, n => _values.SpiritRecharge = n, rebalanced: true),
            Bind(nameof(Tuning.ThunderCd), "落雷冷却", _values.ThunderCd, 10, 180, n => _values.ThunderCd = n),
            Bind(nameof(Tuning.SwapCd), "换位冷却", _values.SwapCd, 5, 120, n => _values.SwapCd = n),
            Bind(nameof(Tuning.SwapCost), "换位耗饱食 %", _values.SwapCost, 0, 60, n => _values.SwapCost = n),
            Bind(nameof(Tuning.RotationSeconds), "百变鼠轮换", _values.RotationSeconds, 10, 90, n => _values.RotationSeconds = n)
        };
        _chef = new[]
        {
            Bind(nameof(Tuning.ChefCd), "1–7鼠冷却", _values.ChefCd, 5, 120, n => _values.ChefCd = n),
            Bind(nameof(Tuning.ChefMidCd), "8–11鼠冷却", _values.ChefMidCd, 5, 120, n => _values.ChefMidCd = n),
            Bind(nameof(Tuning.ChefLargeCd), "12+鼠冷却", _values.ChefLargeCd, 5, 120, n => _values.ChefLargeCd = n),
            Bind(nameof(Tuning.Scarecrow), "稻草人时长", _values.Scarecrow, 1, 20, n => _values.Scarecrow = n),
            Bind(nameof(Tuning.RecallWindupTenths), "折返读条", _values.RecallWindupTenths, 3, 30, n => _values.RecallWindupTenths = n, 10),
            Bind(nameof(Tuning.RecallRecoveryTenths), "落地禁抓", _values.RecallRecoveryTenths, 3, 30, n => _values.RecallRecoveryTenths = n, 10),
            Bind(nameof(Tuning.WarningTenths), "敲锅预警", _values.WarningTenths, 3, 30, n => _values.WarningTenths = n, 10, rebalanced: true),
            Bind(nameof(Tuning.EchoTenths), "听声标记", _values.EchoTenths, 5, 100, n => _values.EchoTenths = n, 10, rebalanced: true),
            Bind(nameof(Tuning.BreathSeconds), "屏息时长", _values.BreathSeconds, 1, 15, n => _values.BreathSeconds = n),
            Bind(nameof(Tuning.BreathCd), "屏息冷却", _values.BreathCd, 5, 120, n => _values.BreathCd = n),
            Bind(nameof(Tuning.CageCd), "搬笼冷却", _values.CageCd, 5, 180, n => _values.CageCd = n)
        };
    }

    internal Tuning Snapshot()
    {
        foreach (var slider in _chase)
            slider.Read();
        foreach (var slider in _support)
            slider.Read();
        foreach (var slider in _chef)
            slider.Read();
        return _values;
    }

    internal void Draw(Panel panel)
    {
        panel.Page("追逐参数", p => Page(p, _chase));
        panel.Page("侦察与支援参数", p => Page(p, _support));
        panel.Page("厨师参数", p => Page(p, _chef, "隐身鬼无冷却，其余按鼠数分档"));
        if (_rebalanced.Exists(s => s.Changed) && panel.Button("应用本版平衡"))
            foreach (var setting in _rebalanced)
                setting.Restore();
    }

    private static void Page(Panel panel, Slider[] entries, string note = "时间单位为秒，下一局生效")
    {
        bool reset = panel.Button("恢复本页默认");
        panel.Note(note);
        foreach (var entry in entries)
            entry.Draw(panel, reset);
    }
}
