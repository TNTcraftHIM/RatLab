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
        private readonly int _initial, _scale;
        private readonly SkillRange _range;
        private readonly Action<byte> _set;

        internal Slider(ConfigFile config, string key, string title, byte initial, SkillRange range,
            int scale, Action<byte> set = null, string lead = null, int? preset = null)
        {
            _title = title;
            _lead = lead;
            _initial = initial;
            _range = range;
            _scale = scale;
            _set = set;
            _entry = config.Bind(set == null ? "Match" : "Skills", key, (int)initial, new ConfigDescription(
                scale == 10 ? Text.Format("skill.tenths", Text[title]) : Text[title], new AcceptableValueRange<int>(range.Min, range.Max)));
            if (preset is int saved && saved != _entry.Value)
                _entry.Value = saved;
        }

        internal bool Changed => _entry.Value != _initial;
        internal void Restore()
        {
            if (Changed)
                _entry.Value = _initial;
        }

        internal byte Value => _range.Normalize(_entry.Value);
        internal void Read() => _set?.Invoke(Value);

        internal void Draw(Panel panel, bool reset)
        {
            if (_lead != null)
                panel.Note(Text.Label(_lead));
            int shown = reset ? _initial : Value;
            int value = panel.Step(Text.Label(_title), shown, _range.Min, _range.Max, _scale);
            if (value != shown || (reset && Changed))
                _entry.Value = shown + Math.Sign(value - shown) * _range.Step;
        }
    }

    internal readonly Slider Watch;
    internal readonly Slider BreathDuration, BreathCooldown, CageCooldown;
    private readonly Dictionary<Job, Slider[]> _rats = new();
    private readonly Dictionary<ChefStyle, Slider[]> _chefs = new();
    private readonly Slider[] _cooldowns, _follow;
    private readonly List<Slider> _synced = new(), _rebalanced = new();
    private Tuning _values = Tuning.Defaults;

    internal SkillOptions(ConfigFile config)
    {
        // 只读旧预设，不给新配置写入旧键。先绑定本版默认，再带过手调值，避免配置注释把手调值写成默认。
        var previous = new ConfigFile(config.ConfigFilePath, false) { SaveOnConfigSet = false };
        Slider Bind(string key, string title, byte initial, SkillRange range, Action<byte> set, int scale = 1,
            bool rebalanced = false, string lead = null, int? preset = null)
        {
            if (preset.HasValue)
                preset = previous.Bind("Skills", key, preset.Value, "").Value;
            var setting = new Slider(config, key, title, initial, range, scale, set, lead, preset);
            _synced.Add(setting);
            if (rebalanced)
                _rebalanced.Add(setting);
            return setting;
        }

        Watch = new Slider(config, nameof(Plugin.WatchTenths), "chef.watch", Sentry.DefaultWatchTenths, new SkillRange(2, 20), 10);

        int decoy = previous.Bind("Skills", "DecoyTenths", 22, "").Value;
        int boost = previous.Bind("Skills", "Boost", 2, "").Value;
        _rats[Job.Trickster] = new[]
        {
            Bind(nameof(Tuning.TricksterCd), "skill.decoy-cd",
                _values.TricksterCd, SkillRanges.TricksterCd, n => _values.TricksterCd = n),
            Bind(nameof(Tuning.SixDecoyTenths), "skill.decoy",
                _values.SixDecoyTenths, SkillRanges.SixDecoyTenths, n => _values.SixDecoyTenths = n, 10, preset: decoy == 22 ? null : decoy),
            Bind(nameof(Tuning.SixDecoyBoostSeconds), "skill.boost",
                _values.SixDecoyBoostSeconds, SkillRanges.SixDecoyBoostSeconds, n => _values.SixDecoyBoostSeconds = n,
                lead: "job.trickster.boost", preset: boost == 2 ? null : boost),
            Bind(nameof(Tuning.Acceleration), "skill.acceleration",
                _values.Acceleration, SkillRanges.Acceleration, n => _values.Acceleration = n)
        };
        _rats[Job.Fighter] = new[]
        {
            Bind(nameof(Tuning.FighterCd), "skill.fighter-cd",
                _values.FighterCd, SkillRanges.FighterCd, n => _values.FighterCd = n),
            Bind(nameof(Tuning.Stamina), "skill.stamina",
                _values.Stamina, SkillRanges.Stamina, n => _values.Stamina = n),
            Bind(nameof(Tuning.FighterTugs), "skill.escape",
                _values.FighterTugs, SkillRanges.FighterTugs, n => _values.FighterTugs = n)
        };
        _rats[Job.Puppeteer] = new[]
        {
            Bind(nameof(Tuning.PuppetCost), "skill.mask-cost",
                _values.PuppetCost, SkillRanges.PuppetCost, n => _values.PuppetCost = n),
            Bind(nameof(Tuning.PuppetDrainTenths), "skill.mask-drain",
                _values.PuppetDrainTenths, SkillRanges.PuppetDrainTenths, n => _values.PuppetDrainTenths = n, 10),
            Bind(nameof(Tuning.PuppetCd), "skill.puppet-cd",
                _values.PuppetCd, SkillRanges.PuppetCd, n => _values.PuppetCd = n)
        };
        _rats[Job.Packer] = new[]
        {
            Bind(nameof(Tuning.PackSeconds), "skill.pack-time",
                _values.PackSeconds, SkillRanges.PackSeconds, n => _values.PackSeconds = n),
            Bind(nameof(Tuning.PackCooldown), "skill.pack-cd",
                _values.PackCooldown, SkillRanges.PackCooldown, n => _values.PackCooldown = n)
        };
        _rats[Job.Scout] = new[]
        {
            Bind(nameof(Tuning.Scout), "skill.scan",
                _values.Scout, SkillRanges.Scout, n => _values.Scout = n),
            Bind(nameof(Tuning.ScoutRest), "skill.scan-rest",
                _values.ScoutRest, SkillRanges.ScoutRest, n => _values.ScoutRest = n, rebalanced: true),
            Bind(nameof(Tuning.ScoutRecharge), "skill.scan-refill",
                _values.ScoutRecharge, SkillRanges.ScoutRecharge, n => _values.ScoutRecharge = n)
        };
        _rats[Job.Glider] = new[]
        {
            Bind(nameof(Tuning.GlideCost), "skill.glide-cost",
                _values.GlideCost, SkillRanges.GlideCost, n => _values.GlideCost = n, rebalanced: true),
            Bind(nameof(Tuning.GlideDescentTenths), "skill.glide-drop",
                _values.GlideDescentTenths, SkillRanges.GlideDescentTenths, n => _values.GlideDescentTenths = n, 10, rebalanced: true),
            Bind(nameof(Tuning.GlideSpeed), "skill.glide-speed",
                _values.GlideSpeed, SkillRanges.GlideSpeed, n => _values.GlideSpeed = n),
            Bind(nameof(Tuning.GlideSprint), "skill.glide-sprint",
                _values.GlideSprint, SkillRanges.GlideSprint, n => _values.GlideSprint = n),
            Bind(nameof(Tuning.WallCost), "skill.kick-cost",
                _values.WallCost, SkillRanges.WallCost, n => _values.WallCost = n, lead: "job.glider.wall")
        };
        _rats[Job.Wildcard] = new[]
        {
            Bind(nameof(Tuning.RotationSeconds), "skill.rotation",
                _values.RotationSeconds, SkillRanges.RotationSeconds, n => _values.RotationSeconds = n)
        };
        _rats[Job.Wisp] = new[]
        {
            Bind(nameof(Tuning.WispOpacity), "skill.wisp-opacity",
                _values.WispOpacity, SkillRanges.WispOpacity, n => _values.WispOpacity = n),
            Bind(nameof(Tuning.WispFullTenths), "skill.wisp-full",
                _values.WispFullTenths, SkillRanges.WispFullTenths, n => _values.WispFullTenths = n, 10)
        };
        _rats[Job.Medium] = new[]
        {
            Bind(nameof(Tuning.Spirit), "skill.spirit",
                _values.Spirit, SkillRanges.Spirit, n => _values.Spirit = n, rebalanced: true),
            Bind(nameof(Tuning.SpiritRest), "skill.spirit-rest",
                _values.SpiritRest, SkillRanges.SpiritRest, n => _values.SpiritRest = n, rebalanced: true),
            Bind(nameof(Tuning.SpiritRecharge), "skill.spirit-refill",
                _values.SpiritRecharge, SkillRanges.SpiritRecharge, n => _values.SpiritRecharge = n, rebalanced: true)
        };
        _rats[Job.Shaman] = new[]
        {
            Bind(nameof(Tuning.ThunderCd), "skill.thunder-cd",
                _values.ThunderCd, SkillRanges.ThunderCd, n => _values.ThunderCd = n)
        };
        _rats[Job.Magician] = new[]
        {
            Bind(nameof(Tuning.SwapCd), "skill.swap-cd",
                _values.SwapCd, SkillRanges.SwapCd, n => _values.SwapCd = n),
            Bind(nameof(Tuning.SwapCost), "skill.swap-cost",
                _values.SwapCost, SkillRanges.SwapCost, n => _values.SwapCost = n)
        };
        _rats[Job.Tarot] = new[]
        {
            Bind(nameof(Tuning.TarotCooldown), "skill.tarot-cd",
                _values.TarotCooldown, SkillRanges.TarotCooldown, n => _values.TarotCooldown = n)
        };

        _chefs[ChefStyle.Listen] = new[]
        {
            Bind(nameof(Tuning.WarningTenths), "skill.warning",
                _values.WarningTenths, SkillRanges.WarningTenths, n => _values.WarningTenths = n, 10, rebalanced: true),
            Bind(nameof(Tuning.ListenScanTenths), "skill.listen-scan",
                _values.ListenScanTenths, SkillRanges.ListenScanTenths, n => _values.ListenScanTenths = n, 10, rebalanced: true),
            Bind(nameof(Tuning.EchoTenths), "skill.echo",
                _values.EchoTenths, SkillRanges.EchoTenths, n => _values.EchoTenths = n, 10, rebalanced: true)
        };
        _follow = new[]
        {
            Bind(nameof(Tuning.ListenFollow), "skill.listen-follow",
                _values.ListenFollow, SkillRanges.ListenFollow, n => _values.ListenFollow = n),
            Bind(nameof(Tuning.ListenCastTenths), "skill.listen-cast",
                _values.ListenCastTenths, SkillRanges.ListenCastTenths, n => _values.ListenCastTenths = n, 10),
            Bind(nameof(Tuning.ListenRootTenths), "skill.listen-root",
                _values.ListenRootTenths, SkillRanges.ListenRootTenths, n => _values.ListenRootTenths = n, 10, rebalanced: true),
            Bind(nameof(Tuning.ListenExtraCd), "skill.listen-extra-cd",
                _values.ListenExtraCd, SkillRanges.ListenExtraCd, n => _values.ListenExtraCd = n)
        };
        _chefs[ChefStyle.Scarecrow] = new[]
        {
            Bind(nameof(Tuning.Scarecrow), "skill.scarecrow",
                _values.Scarecrow, SkillRanges.Scarecrow, n => _values.Scarecrow = n, rebalanced: true),
            Bind(nameof(Tuning.PatrolSpeedTenths), "skill.patrol-speed",
                _values.PatrolSpeedTenths, SkillRanges.PatrolSpeedTenths, n => _values.PatrolSpeedTenths = n, 10),
            Bind(nameof(Tuning.PatrolChaseTenths), "skill.patrol-chase",
                _values.PatrolChaseTenths, SkillRanges.PatrolChaseTenths, n => _values.PatrolChaseTenths = n, 10),
            Watch,
            Bind(nameof(Tuning.RecallWindupTenths), "skill.recall-windup",
                _values.RecallWindupTenths, SkillRanges.RecallWindupTenths, n => _values.RecallWindupTenths = n, 10, lead: "chef.return")
        };
        _chefs[ChefStyle.Cloak] = new[]
        {
            Bind(nameof(Tuning.CloakCd), "skill.cloak-cd",
                _values.CloakCd, SkillRanges.CloakCd, n => _values.CloakCd = n),
            Bind(nameof(Tuning.CloakEnterTenths), "skill.cloak-enter",
                _values.CloakEnterTenths, SkillRanges.CloakEnterTenths, n => _values.CloakEnterTenths = n, 10),
            Bind(nameof(Tuning.CloakExitTenths), "skill.cloak-exit",
                _values.CloakExitTenths, SkillRanges.CloakExitTenths, n => _values.CloakExitTenths = n, 10),
            Bind(nameof(Tuning.CloakSlow), "skill.cloak-slow",
                _values.CloakSlow, SkillRanges.CloakSlow, n => _values.CloakSlow = n),
            Bind(nameof(Tuning.CloakSpeed), "skill.cloak-speed",
                _values.CloakSpeed, SkillRanges.CloakSpeed, n => _values.CloakSpeed = n)
        };
        _chefs[ChefStyle.Shepherd] = new[]
        {
            Bind(nameof(Tuning.MoleSwapTenths), "skill.mole-swap",
                _values.MoleSwapTenths, SkillRanges.MoleSwapTenths, n => _values.MoleSwapTenths = n, 10),
            Bind(nameof(Tuning.MoleFood), "skill.mole-food",
                _values.MoleFood, SkillRanges.MoleFood, n => _values.MoleFood = n),
            Bind(nameof(Tuning.MoleBoost), "skill.mole-boost",
                _values.MoleBoost, SkillRanges.MoleBoost, n => _values.MoleBoost = n)
        };
        _chefs[ChefStyle.Hunter] = new[]
        {
            Bind(nameof(Tuning.HuntSeconds), "skill.hunt-time",
                _values.HuntSeconds, SkillRanges.HuntSeconds, n => _values.HuntSeconds = n),
            Bind(nameof(Tuning.HuntSpeed), "skill.hunt-speed",
                _values.HuntSpeed, SkillRanges.HuntSpeed, n => _values.HuntSpeed = n),
            Bind(nameof(Tuning.HuntPressure), "skill.hunt-pressure",
                _values.HuntPressure, SkillRanges.HuntPressure, n => _values.HuntPressure = n),
            Bind(nameof(Tuning.HuntIntervalTenths), "skill.hunt-interval",
                _values.HuntIntervalTenths, SkillRanges.HuntIntervalTenths, n => _values.HuntIntervalTenths = n, 10),
            Bind(nameof(Tuning.HuntMarkerTenths), "skill.hunt-marker",
                _values.HuntMarkerTenths, SkillRanges.HuntMarkerTenths, n => _values.HuntMarkerTenths = n, 10)
        };
        _chefs[ChefStyle.Gunslinger] = new[]
        {
            Bind(nameof(Tuning.DuelSeconds), "skill.duel-time",
                _values.DuelSeconds, SkillRanges.DuelSeconds, n => _values.DuelSeconds = n),
            Bind(nameof(Tuning.DuelShots), "skill.duel-shots",
                _values.DuelShots, SkillRanges.DuelShots, n => _values.DuelShots = n),
            Bind(nameof(Tuning.DuelStunTenths), "skill.duel-stun",
                _values.DuelStunTenths, SkillRanges.DuelStunTenths, n => _values.DuelStunTenths = n, 10),
            Bind(nameof(Tuning.GunRecallCd), "skill.gun-recall-cd",
                _values.GunRecallCd, SkillRanges.GunRecallCd, n => _values.GunRecallCd = n)
        };
        _chefs[ChefStyle.Exile] = new[]
        {
            Bind(nameof(Tuning.ExileSeconds), "skill.exile-time",
                _values.ExileSeconds, SkillRanges.ExileSeconds, n => _values.ExileSeconds = n),
            Bind(nameof(Tuning.ExileMissCost), "skill.exile-cost",
                _values.ExileMissCost, SkillRanges.ExileMissCost, n => _values.ExileMissCost = n)
        };
        _chefs[ChefStyle.Doorman] = new[]
        {
            Bind(nameof(Tuning.CurtainWindow), "skill.curtain-window",
                _values.CurtainWindow, SkillRanges.CurtainWindow, n => _values.CurtainWindow = n),
            Bind(nameof(Tuning.CurtainSeconds), "skill.curtain-time",
                _values.CurtainSeconds, SkillRanges.CurtainSeconds, n => _values.CurtainSeconds = n),
            Bind(nameof(Tuning.CurtainCooldown), "skill.curtain-cd",
                _values.CurtainCooldown, SkillRanges.CurtainCooldown, n => _values.CurtainCooldown = n)
        };
        _chefs[ChefStyle.Gambler] = new[]
        {
            Bind(nameof(Tuning.GambleRange), "skill.gamble-range",
                _values.GambleRange, SkillRanges.GambleRange, n => _values.GambleRange = n),
            Bind(nameof(Tuning.GambleSeconds), "skill.gamble-time",
                _values.GambleSeconds, SkillRanges.GambleSeconds, n => _values.GambleSeconds = n),
            Bind(nameof(Tuning.GambleCooldown), "skill.gamble-cd",
                _values.GambleCooldown, SkillRanges.GambleCooldown, n => _values.GambleCooldown = n)
        };

        _cooldowns = new[]
        {
            Bind(nameof(Tuning.ChefCd), "skill.chef-cd",
                _values.ChefCd, SkillRanges.ChefCd, n => _values.ChefCd = n),
            Bind(nameof(Tuning.ChefMidCd), "skill.chef-mid-cd",
                _values.ChefMidCd, SkillRanges.ChefMidCd, n => _values.ChefMidCd = n),
            Bind(nameof(Tuning.ChefLargeCd), "skill.chef-large-cd",
                _values.ChefLargeCd, SkillRanges.ChefLargeCd, n => _values.ChefLargeCd = n)
        };
        BreathDuration = Bind(nameof(Tuning.BreathSeconds), "skill.breath",
            _values.BreathSeconds, SkillRanges.BreathSeconds, n => _values.BreathSeconds = n);
        BreathCooldown = Bind(nameof(Tuning.BreathCd), "skill.breath-cd",
            _values.BreathCd, SkillRanges.BreathCd, n => _values.BreathCd = n);
        CageCooldown = Bind(nameof(Tuning.CageCd), "skill.cage-cd",
            _values.CageCd, SkillRanges.CageCd, n => _values.CageCd = n);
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

    internal void Cooldowns(Panel panel)
    {
        panel.Note(Text.Label("skill.chef-note"));
        Page(panel, _cooldowns);
    }

    internal void Rat(Panel panel, Job job)
    {
        string key = Words.JobKey(job);
        if (job != Job.Wisp)
            panel.Note(Text.Label(key));
        Page(panel, _rats[job]);
        if (job == Job.Wisp)
        {
            float fullSpeed = _values.WispFullTenths / 10f;
            panel.Note(_values.WispOpacity == 0 ? Text.Label("job.wisp.still", fullSpeed) :
                Text.Label(key, _values.WispOpacity, fullSpeed));
            panel.Note(Text.Label("job.wisp.note"));
        }
        else if (job == Job.Scout)
            panel.Note(Text.Label("job.scout.alert"));
    }

    internal void Chef(Panel panel, ChefStyle style)
    {
        string key = Words.ChefNoteKey(style);
        if (style == ChefStyle.Scarecrow)
            panel.Note(Text.Label(key));
        Page(panel, _chefs[style]);
        switch (style)
        {
            case ChefStyle.Listen:
                panel.Note(Text.Label(key, _values.ListenScanTenths / 10f));
                panel.Page(Text, "page.listen-follow", Follow);
                break;
            case ChefStyle.Cloak:
                panel.Note(Text.Label(key, _values.CloakCd, _values.CloakEnterTenths / 10f, _values.CloakExitTenths / 10f));
                panel.Note(Text.Label("chef.cloak-move", CloakRules.BurstSeconds, CloakRules.BurstSpeed));
                break;
            case ChefStyle.Shepherd:
                panel.Note(Text.Label(key, _values.MoleSwapTenths / 10f));
                panel.Note(Text.Label("chef.mole-food", _values.MoleFood));
                break;
            case ChefStyle.Hunter:
                panel.Note(Text.Label(key, _values.HuntIntervalTenths / 10f));
                panel.Note(Text.Label("skill.hunt-note", HuntRules.MaxTier));
                break;
            case ChefStyle.Gunslinger:
                panel.Note(Text.Label(key, _values.DuelSeconds, _values.DuelShots, _values.DuelStunTenths / 10f));
                break;
            case ChefStyle.Exile:
                panel.Note(Text.Label(key, _values.ExileSeconds));
                panel.Note(Text.Label("chef.exile-return", _values.ExileMissCost));
                break;
            case ChefStyle.Doorman:
                panel.Note(Text.Label(key, _values.CurtainWindow, _values.CurtainSeconds));
                break;
            case ChefStyle.Gambler:
                panel.Note(Text.Label(key, _values.GambleRange, _values.GambleSeconds));
                break;
        }
    }

    private void Follow(Panel panel)
    {
        Page(panel, _follow);
        panel.Note(Text.Label("chef.listen-follow", _values.ListenFollow));
    }

    private static void Page(Panel panel, Slider[] entries)
    {
        bool reset = panel.Button(Text["page.reset"]);
        foreach (var entry in entries)
        {
            entry.Draw(panel, reset);
            // 详情随本次点击或重置更新。只读回本页预设，不改变本局的 Tuning.Current。
            entry.Read();
        }
    }
}
