using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using RatLab.API;

namespace RatLab.Advanced;

/// <summary>设置按使用者归页。开局只复制同步项，房主专用的参数仍保存在 Match。</summary>
internal sealed class SkillOptions
{
    private static TextTable Text => HostOptions.Text;

    internal readonly struct Slider
    {
        private readonly string _title, _lead;
        private readonly ConfigEntry<int> _entry;
        private readonly int _initial, _min, _max, _scale, _step;
        private readonly Action<byte> _set;

        internal Slider(ConfigFile config, string key, string title, byte initial, int min, int max,
            int scale, Action<byte> set = null, string lead = null, int step = 1, int? preset = null)
        {
            _title = title;
            _lead = lead;
            _initial = initial;
            _min = min;
            _max = max;
            _scale = scale;
            _step = step;
            _set = set;
            _entry = config.Bind(set == null ? "Match" : "Skills", key, (int)initial, new ConfigDescription(
                scale == 10 ? Text.Format("skill.tenths", Text[title]) : Text[title], new AcceptableValueRange<int>(min, max)));
            if (preset is int saved && saved != _entry.Value)
                _entry.Value = saved;
        }

        internal bool Changed => _entry.Value != _initial;
        internal void Restore()
        {
            if (Changed)
                _entry.Value = _initial;
        }

        // 格斗家的门槛以按键次数存储，手填奇数只计完整的两次一组。
        internal byte Value => (byte)(_min + (Math.Max(_min, Math.Min(_max, _entry.Value)) - _min) / _step * _step);
        internal void Read() => _set(Value);

        internal void Draw(Panel panel, bool reset)
        {
            if (_lead != null)
                panel.Note(Text.Label(_lead));
            int shown = reset ? _initial : Value;
            int value = panel.Step(Text.Label(_title), shown, _min, _max, _scale);
            if (value != shown || (reset && Changed))
                _entry.Value = shown + Math.Sign(value - shown) * _step;
        }
    }

    internal readonly Slider Watch;
    internal readonly Slider BreathDuration, BreathCooldown, CageCooldown;
    private readonly Dictionary<Job, Slider[]> _rats = new();
    private readonly Dictionary<ChefStyle, Slider[]> _chefs = new();
    private readonly Slider[] _cooldowns;
    private readonly List<Slider> _synced = new(), _rebalanced = new();
    private Tuning _values = Tuning.Defaults;

    internal SkillOptions(ConfigFile config)
    {
        // 只读旧预设，不给新配置写入旧键。先绑定本版默认，再带过手调值，避免配置注释把手调值写成默认。
        var previous = new ConfigFile(config.ConfigFilePath, false) { SaveOnConfigSet = false };
        Slider Bind(string key, string title, byte initial, int min, int max, Action<byte> set, int scale = 1,
            bool rebalanced = false, string lead = null, int step = 1, int? preset = null)
        {
            if (preset.HasValue)
                preset = previous.Bind("Skills", key, preset.Value, "").Value;
            var setting = new Slider(config, key, title, initial, min, max, scale, set, lead, step, preset);
            _synced.Add(setting);
            if (rebalanced)
                _rebalanced.Add(setting);
            return setting;
        }

        Watch = new Slider(config, nameof(Plugin.WatchTenths), "chef.watch", Sentry.DefaultWatchTenths, 2, 20, 10);

        int decoy = previous.Bind("Skills", "DecoyTenths", 22, "").Value;
        int boost = previous.Bind("Skills", "Boost", 2, "").Value;
        _rats[Job.Trickster] = new[]
        {
            Bind(nameof(Tuning.TricksterCd), "skill.decoy-cd",
                _values.TricksterCd, 5, 120, n => _values.TricksterCd = n),
            Bind(nameof(Tuning.SixDecoyTenths), "skill.decoy",
                _values.SixDecoyTenths, 5, 100, n => _values.SixDecoyTenths = n, 10, preset: decoy == 22 ? null : decoy),
            Bind(nameof(Tuning.SixDecoyBoostSeconds), "skill.boost",
                _values.SixDecoyBoostSeconds, 1, 10, n => _values.SixDecoyBoostSeconds = n,
                lead: "job.trickster.boost", preset: boost == 2 ? null : boost),
            Bind(nameof(Tuning.Acceleration), "skill.acceleration",
                _values.Acceleration, 5, 100, n => _values.Acceleration = n)
        };
        _rats[Job.Fighter] = new[]
        {
            Bind(nameof(Tuning.FighterCd), "skill.fighter-cd",
                _values.FighterCd, 5, 120, n => _values.FighterCd = n),
            Bind(nameof(Tuning.Stamina), "skill.stamina",
                _values.Stamina, 1, 15, n => _values.Stamina = n),
            Bind(nameof(Tuning.FighterTugs), "skill.escape", _values.FighterTugs,
                Tuning.FighterTugsMin, Tuning.FighterTugsMax, n => _values.FighterTugs = n, step: 2)
        };
        _rats[Job.Puppeteer] = new[]
        {
            Bind(nameof(Tuning.PuppetCost), "skill.mask-cost",
                _values.PuppetCost, Tuning.PuppetCostMin, Tuning.PuppetCostMax, n => _values.PuppetCost = n),
            Bind(nameof(Tuning.PuppetDrainTenths), "skill.mask-drain",
                _values.PuppetDrainTenths, Tuning.PuppetDrainTenthsMin, Tuning.PuppetDrainTenthsMax,
                n => _values.PuppetDrainTenths = n, 10),
            Bind(nameof(Tuning.PuppetCd), "skill.puppet-cd",
                _values.PuppetCd, Tuning.PuppetCdMin, Tuning.PuppetCdMax, n => _values.PuppetCd = n)
        };
        _rats[Job.Scout] = new[]
        {
            Bind(nameof(Tuning.Scout), "skill.scan",
                _values.Scout, 2, 15, n => _values.Scout = n),
            Bind(nameof(Tuning.ScoutRest), "skill.scan-rest",
                _values.ScoutRest, 1, 60, n => _values.ScoutRest = n),
            Bind(nameof(Tuning.ScoutRecharge), "skill.scan-refill",
                _values.ScoutRecharge, 1, 20, n => _values.ScoutRecharge = n)
        };
        _rats[Job.Glider] = new[]
        {
            Bind(nameof(Tuning.GlideCost), "skill.glide-cost",
                _values.GlideCost, 5, 100, n => _values.GlideCost = n, rebalanced: true),
            Bind(nameof(Tuning.GlideDescentTenths), "skill.glide-drop",
                _values.GlideDescentTenths, 3, 30, n => _values.GlideDescentTenths = n, 10, rebalanced: true),
            Bind(nameof(Tuning.GlideSpeed), "skill.glide-speed",
                _values.GlideSpeed, 0, 100, n => _values.GlideSpeed = n),
            Bind(nameof(Tuning.GlideSprint), "skill.glide-sprint",
                _values.GlideSprint, 0, 100, n => _values.GlideSprint = n),
            Bind(nameof(Tuning.WallCost), "skill.kick-cost",
                _values.WallCost, 10, 60, n => _values.WallCost = n, lead: "job.glider.wall")
        };
        _rats[Job.Wildcard] = new[]
        {
            Bind(nameof(Tuning.RotationSeconds), "skill.rotation",
                _values.RotationSeconds, 10, 90, n => _values.RotationSeconds = n)
        };
        _rats[Job.Medium] = new[]
        {
            Bind(nameof(Tuning.Spirit), "skill.spirit",
                _values.Spirit, 4, 30, n => _values.Spirit = n, rebalanced: true),
            Bind(nameof(Tuning.SpiritRest), "skill.spirit-rest",
                _values.SpiritRest, 1, 60, n => _values.SpiritRest = n, rebalanced: true),
            Bind(nameof(Tuning.SpiritRecharge), "skill.spirit-refill",
                _values.SpiritRecharge, 1, 20, n => _values.SpiritRecharge = n, rebalanced: true)
        };
        _rats[Job.Shaman] = new[]
        {
            Bind(nameof(Tuning.ThunderCd), "skill.thunder-cd",
                _values.ThunderCd, 10, 180, n => _values.ThunderCd = n)
        };
        _rats[Job.Magician] = new[]
        {
            Bind(nameof(Tuning.SwapCd), "skill.swap-cd",
                _values.SwapCd, 5, 120, n => _values.SwapCd = n),
            Bind(nameof(Tuning.SwapCost), "skill.swap-cost",
                _values.SwapCost, 0, 60, n => _values.SwapCost = n)
        };

        _chefs[ChefStyle.Listen] = new[]
        {
            Bind(nameof(Tuning.WarningTenths), "skill.warning",
                _values.WarningTenths, 3, 30, n => _values.WarningTenths = n, 10, rebalanced: true),
            Bind(nameof(Tuning.EchoTenths), "skill.echo",
                _values.EchoTenths, 5, 100, n => _values.EchoTenths = n, 10, rebalanced: true)
        };
        _chefs[ChefStyle.Scarecrow] = new[]
        {
            Bind(nameof(Tuning.Scarecrow), "skill.scarecrow",
                _values.Scarecrow, 1, 20, n => _values.Scarecrow = n, rebalanced: true),
            Watch,
            Bind(nameof(Tuning.RecallWindupTenths), "skill.recall-windup",
                _values.RecallWindupTenths, 3, 30, n => _values.RecallWindupTenths = n, 10, lead: "chef.return")
        };
        _chefs[ChefStyle.Hunter] = new[]
        {
            Bind(nameof(Tuning.HuntSeconds), "skill.hunt-time",
                _values.HuntSeconds, Tuning.HuntSecondsMin, Tuning.HuntSecondsMax, n => _values.HuntSeconds = n),
            Bind(nameof(Tuning.HuntSpeed), "skill.hunt-speed",
                _values.HuntSpeed, Tuning.HuntSpeedMin, Tuning.HuntSpeedMax, n => _values.HuntSpeed = n),
            Bind(nameof(Tuning.HuntPressure), "skill.hunt-pressure",
                _values.HuntPressure, Tuning.HuntPressureMin, Tuning.HuntPressureMax, n => _values.HuntPressure = n)
        };

        _cooldowns = new[]
        {
            Bind(nameof(Tuning.ChefCd), "skill.chef-cd",
                _values.ChefCd, 5, 120, n => _values.ChefCd = n),
            Bind(nameof(Tuning.ChefMidCd), "skill.chef-mid-cd",
                _values.ChefMidCd, 5, 120, n => _values.ChefMidCd = n),
            Bind(nameof(Tuning.ChefLargeCd), "skill.chef-large-cd",
                _values.ChefLargeCd, 5, 120, n => _values.ChefLargeCd = n)
        };
        BreathDuration = Bind(nameof(Tuning.BreathSeconds), "skill.breath",
            _values.BreathSeconds, 1, 15, n => _values.BreathSeconds = n);
        BreathCooldown = Bind(nameof(Tuning.BreathCd), "skill.breath-cd",
            _values.BreathCd, 5, 120, n => _values.BreathCd = n);
        CageCooldown = Bind(nameof(Tuning.CageCd), "skill.cage-cd",
            _values.CageCd, 5, 180, n => _values.CageCd = n);
    }

    internal Tuning Snapshot()
    {
        foreach (var slider in _synced)
            slider.Read();
        return _values;
    }

    internal void BalanceUpdate(Panel panel)
    {
        if (!_rebalanced.Exists(s => s.Changed))
            return;
        panel.Note(Text.Label("skill.rebalance-scope"));
        if (panel.Button(Text["skill.rebalance"]))
            foreach (var setting in _rebalanced)
                setting.Restore();
    }

    internal void Cooldowns(Panel panel, bool reset)
    {
        foreach (var slider in _cooldowns)
            slider.Draw(panel, reset);
    }

    internal void Rat(Panel panel, Job job)
    {
        string key = Words.JobKey(job);
        if (job == Job.Wisp)
        {
            panel.Note(Text.Label(key, WispRules.MinOpacity * 100, WispRules.FullSpeed));
            panel.Note(Text.Label("job.wisp.note"));
            return;
        }
        Page(panel, _rats[job], Text.Label(key));
        if (job == Job.Scout)
            panel.Note(Text.Label("job.scout.alert"));
    }

    internal void Chef(Panel panel, ChefStyle style)
    {
        string key = Words.ChefNoteKey(style);
        switch (style)
        {
            case ChefStyle.Cloak:
                panel.Note(Text.Label(key, CloakRules.Cooldown));
                return;
            case ChefStyle.Shepherd:
                panel.Note(Text.Label(key, ShepherdSwap.Seconds));
                panel.Note(Text.Label("chef.mole-food", Shepherd.MealReduction));
                return;
            case ChefStyle.Gunslinger:
                panel.Note(Text.Label(key, DuelState.Seconds, DuelState.Shots, DuelState.StunSeconds));
                return;
            case ChefStyle.Exile:
                panel.Note(Text.Label(key, ExileState.Seconds));
                panel.Note(Text.Label("chef.exile-return"));
                return;
        }
        Page(panel, _chefs[style], Text.Label(key));
        if (style == ChefStyle.Hunter)
        {
            panel.Note(Text.Label("chef.hunter.analysis"));
            panel.Note(Text.Label("skill.hunt-note", HuntRules.MaxTier));
        }
    }

    private static void Page(Panel panel, Slider[] entries, Caption note)
    {
        panel.Note(note);
        bool reset = panel.Button(Text["page.reset"]);
        foreach (var entry in entries)
            entry.Draw(panel, reset);
    }
}
