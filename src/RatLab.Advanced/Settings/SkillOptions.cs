using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using RatLab.API;

namespace RatLab.Advanced;

/// <summary>大厅编辑配置；开局复制一次，游戏期间只读快照。</summary>
internal sealed class SkillOptions
{
    private static TextTable Text => HostOptions.Text;

    internal readonly struct Slider
    {
        private readonly Func<string> _title;
        private readonly ConfigEntry<int> _entry;
        private readonly int _initial, _min, _max, _scale;
        private readonly Action<byte> _set;

        internal Slider(ConfigFile config, string key, Func<string> title, byte initial, int min, int max,
            int scale, Action<byte> set = null)
        {
            _title = title;
            _initial = initial;
            _min = min;
            _max = max;
            _scale = scale;
            _set = set;
            _entry = config.Bind(set == null ? "Match" : "Skills", key, (int)initial, new ConfigDescription(
                scale == 10 ? Text.Format("skill.tenths", title()) : title(), new AcceptableValueRange<int>(min, max)));
        }

        internal bool Changed => _entry.Value != _initial;
        internal void Restore() => _entry.Value = _initial;

        internal byte Value => (byte)Math.Max(_min, Math.Min(_max, _entry.Value));
        internal void Read() => _set(Value);

        internal void Draw(Panel panel, bool reset)
        {
            int value = panel.Step(_title(), reset ? _initial : _entry.Value, _min, _max, _scale);
            if (value != _entry.Value)
                _entry.Value = value;
        }
    }

    // 这些数值由房主判定，客机看原生效果、预警和房间设置，无须每帧发送。
    internal readonly Slider Watch, ThrowStun, Shove;

    private Tuning _values = Tuning.Defaults;
    private readonly Slider[] _chase, _support, _chef, _rush, _hunt;
    private readonly List<Slider> _rebalanced = new();

    internal SkillOptions(ConfigFile config)
    {
        Slider Bind(string key, Func<string> title, byte initial, int min, int max, Action<byte> set, int scale = 1,
            bool rebalanced = false)
        {
            var setting = new Slider(config, key, title, initial, min, max, scale, set);
            if (rebalanced)
                _rebalanced.Add(setting);
            return setting;
        }
        Watch = new Slider(config, nameof(Plugin.WatchTenths), () => Text["chef.watch"], Sentry.DefaultWatchTenths, 2, 20, 10);
        ThrowStun = new Slider(config, nameof(Plugin.ThrowStunTenths), () => Text["chef.throw-stun"], BowlingRules.DefaultStunTenths, 10, 60, 10);
        Shove = new Slider(config, nameof(Plugin.ShoveTenths), () => Text["skill.push-distance"],
            RushRules.DefaultShoveTenths, RushRules.MinShoveTenths, RushRules.MaxShoveTenths, 10);
        _chase = new[]
        {
            Bind(nameof(Tuning.TricksterCd), () => Text["skill.decoy-cd"],
                _values.TricksterCd, 5, 120, n => _values.TricksterCd = n),
            Bind(nameof(Tuning.Boost), () => Text["skill.boost"],
                _values.Boost, 1, 10, n => _values.Boost = n),
            Bind(nameof(Tuning.Acceleration), () => Text["skill.acceleration"],
                _values.Acceleration, 5, 100, n => _values.Acceleration = n),
            Bind(nameof(Tuning.DecoyTenths), () => Text["skill.decoy"],
                _values.DecoyTenths, 5, 100, n => _values.DecoyTenths = n, 10),
            Bind(nameof(Tuning.FighterCd), () => Text["skill.fighter-cd"],
                _values.FighterCd, 5, 120, n => _values.FighterCd = n),
            Bind(nameof(Tuning.Stamina), () => Text["skill.stamina"],
                _values.Stamina, 1, 15, n => _values.Stamina = n),
            Bind(nameof(Tuning.GlideCost), () => Text["skill.glide-cost"],
                _values.GlideCost, 5, 100, n => _values.GlideCost = n, rebalanced: true),
            Bind(nameof(Tuning.GlideDescentTenths), () => Text["skill.glide-drop"],
                _values.GlideDescentTenths, 3, 30, n => _values.GlideDescentTenths = n, 10, rebalanced: true),
            Bind(nameof(Tuning.GlideSpeed), () => Text["skill.glide-speed"],
                _values.GlideSpeed, 0, 100, n => _values.GlideSpeed = n),
            Bind(nameof(Tuning.GlideSprint), () => Text["skill.glide-sprint"],
                _values.GlideSprint, 0, 100, n => _values.GlideSprint = n),
            Bind(nameof(Tuning.WallCost), () => Text["skill.kick-cost"],
                _values.WallCost, 10, 60, n => _values.WallCost = n),
            Bind(nameof(Tuning.PuppetCost), () => Text["skill.mask-cost"],
                _values.PuppetCost, Tuning.PuppetCostMin, Tuning.PuppetCostMax, n => _values.PuppetCost = n),
            Bind(nameof(Tuning.PuppetDrainTenths), () => Text["skill.mask-drain"],
                _values.PuppetDrainTenths, Tuning.PuppetDrainTenthsMin, Tuning.PuppetDrainTenthsMax,
                n => _values.PuppetDrainTenths = n, 10),
            Bind(nameof(Tuning.PuppetCd), () => Text.Format("skill.puppet-cd", Words.JobName(Job.Puppeteer)),
                _values.PuppetCd, Tuning.PuppetCdMin, Tuning.PuppetCdMax, n => _values.PuppetCd = n)
        };
        _support = new[]
        {
            Bind(nameof(Tuning.Scout), () => Text["skill.scan"],
                _values.Scout, 2, 15, n => _values.Scout = n),
            Bind(nameof(Tuning.ScoutRest), () => Text["skill.scan-rest"],
                _values.ScoutRest, 1, 60, n => _values.ScoutRest = n),
            Bind(nameof(Tuning.ScoutRecharge), () => Text["skill.scan-refill"],
                _values.ScoutRecharge, 1, 20, n => _values.ScoutRecharge = n),
            Bind(nameof(Tuning.Spirit), () => Text["skill.spirit"],
                _values.Spirit, 4, 30, n => _values.Spirit = n, rebalanced: true),
            Bind(nameof(Tuning.SpiritRest), () => Text["skill.spirit-rest"],
                _values.SpiritRest, 1, 60, n => _values.SpiritRest = n, rebalanced: true),
            Bind(nameof(Tuning.SpiritRecharge), () => Text["skill.spirit-refill"],
                _values.SpiritRecharge, 1, 20, n => _values.SpiritRecharge = n, rebalanced: true),
            Bind(nameof(Tuning.ThunderCd), () => Text["skill.thunder-cd"],
                _values.ThunderCd, 10, 180, n => _values.ThunderCd = n),
            Bind(nameof(Tuning.SwapCd), () => Text["skill.swap-cd"],
                _values.SwapCd, 5, 120, n => _values.SwapCd = n),
            Bind(nameof(Tuning.SwapCost), () => Text["skill.swap-cost"],
                _values.SwapCost, 0, 60, n => _values.SwapCost = n),
            Bind(nameof(Tuning.RotationSeconds), () => Text.Format("skill.rotation", Words.JobName(Job.Wildcard)),
                _values.RotationSeconds, 10, 90, n => _values.RotationSeconds = n)
        };
        _chef = new[]
        {
            Bind(nameof(Tuning.ChefCd), () => Text["skill.chef-cd"],
                _values.ChefCd, 5, 120, n => _values.ChefCd = n),
            Bind(nameof(Tuning.ChefMidCd), () => Text["skill.chef-mid-cd"],
                _values.ChefMidCd, 5, 120, n => _values.ChefMidCd = n),
            Bind(nameof(Tuning.ChefLargeCd), () => Text["skill.chef-large-cd"],
                _values.ChefLargeCd, 5, 120, n => _values.ChefLargeCd = n),
            Bind(nameof(Tuning.Scarecrow), () => Text["skill.scarecrow"],
                _values.Scarecrow, 1, 20, n => _values.Scarecrow = n, rebalanced: true),
            Bind(nameof(Tuning.RecallWindupTenths), () => Text["skill.recall-windup"],
                _values.RecallWindupTenths, 3, 30, n => _values.RecallWindupTenths = n, 10),
            Bind(nameof(Tuning.WarningTenths), () => Text["skill.warning"],
                _values.WarningTenths, 3, 30, n => _values.WarningTenths = n, 10, rebalanced: true),
            Bind(nameof(Tuning.EchoTenths), () => Text["skill.echo"],
                _values.EchoTenths, 5, 100, n => _values.EchoTenths = n, 10, rebalanced: true),
            Bind(nameof(Tuning.BreathSeconds), () => Text["skill.breath"],
                _values.BreathSeconds, 1, 15, n => _values.BreathSeconds = n),
            Bind(nameof(Tuning.BreathCd), () => Text["skill.breath-cd"],
                _values.BreathCd, 5, 120, n => _values.BreathCd = n),
            Bind(nameof(Tuning.CageCd), () => Text["skill.cage-cd"],
                _values.CageCd, 5, 180, n => _values.CageCd = n)
        };
        _rush = new[]
        {
            Bind(nameof(Tuning.StrongCd), () => Text["skill.strong-cd"],
                _values.StrongCd, Tuning.StrongCdMin, Tuning.StrongCdMax, n => _values.StrongCd = n),
            Bind(nameof(Tuning.StrongCost), () => Text["skill.strong-cost"],
                _values.StrongCost, Tuning.StrongCostMin, Tuning.StrongCostMax, n => _values.StrongCost = n),
            Bind(nameof(Tuning.StrongTugs), () => Text["skill.escape"],
                _values.StrongTugs, 1, 30, n => _values.StrongTugs = n),
            Bind(nameof(Tuning.PullCost), () => Text["skill.pull-cost"],
                _values.PullCost, Tuning.PullCostMin, Tuning.PullCostMax, n => _values.PullCost = n)
        };
        _hunt = new[]
        {
            Bind(nameof(Tuning.HuntSeconds), () => Text["skill.hunt-time"],
                _values.HuntSeconds, Tuning.HuntSecondsMin, Tuning.HuntSecondsMax, n => _values.HuntSeconds = n),
            Bind(nameof(Tuning.HuntSpeed), () => Text["skill.hunt-speed"],
                _values.HuntSpeed, Tuning.HuntSpeedMin, Tuning.HuntSpeedMax, n => _values.HuntSpeed = n),
            Bind(nameof(Tuning.HuntPressure), () => Text["skill.hunt-pressure"],
                _values.HuntPressure, Tuning.HuntPressureMin, Tuning.HuntPressureMax, n => _values.HuntPressure = n)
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
        foreach (var slider in _rush)
            slider.Read();
        foreach (var slider in _hunt)
            slider.Read();
        return _values;
    }

    internal void Draw(Panel panel)
    {
        panel.Page(Text, "page.chase", p => Page(p, _chase));
        panel.Page(Text, "page.support", p => Page(p, _support));
        panel.Page(Text, "page.chef-skills", p => Page(p, _chef, Text["skill.chef-note"]));
        panel.Page(Text, "page.rush-hunt", RushAndHunt);
        if (_rebalanced.Exists(s => s.Changed) && panel.Button(Text["skill.rebalance"]))
            foreach (var setting in _rebalanced)
                setting.Restore();
    }

    private void RushAndHunt(Panel panel)
    {
        bool reset = panel.Button(Text["page.reset"]);
        panel.Note(Text["skill.note"]);
        panel.Note(Text.Format("skill.strong-note", Words.JobName(Job.Strongman)));
        foreach (var entry in _rush)
            entry.Draw(panel, reset);
        Shove.Draw(panel, reset);
        int needed = Struggle.PowerNeeded(Snapshot());
        panel.Note(needed > Tuning.MaxPower
            ? Text.Format("skill.tug-limit", needed, Tuning.MaxPower)
            : Text.Format("skill.rush-note", needed));
        panel.Note(Text.Format("skill.hunt-note", Words.StyleName(ChefStyle.Hunter), HuntRules.MaxTier));
        foreach (var entry in _hunt)
            entry.Draw(panel, reset);
        panel.Note(Text["skill.pressure-note"]);
        panel.Note(Text.Format("skill.rescue-note", Words.JobName(Job.Mole)));
    }

    private static void Page(Panel panel, Slider[] entries, string note = null)
    {
        bool reset = panel.Button(Text["page.reset"]);
        panel.Note(note ?? Text["skill.note"]);
        foreach (var entry in entries)
            entry.Draw(panel, reset);
    }
}
