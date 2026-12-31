using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using RatLab.Advanced;
using Unity.Netcode;
using Xunit;

namespace RatLab.Tests;

public class RosterTests
{
    [Fact]
    public void JobAndChefCodesAppendTarotAndGamblerAndKeepTheHostOnlyWildcard()
    {
        Job[] jobs = { Job.None, Job.Scout, Job.Trickster, Job.Fighter, Job.Chef, Job.Ghost,
            Job.Glider, Job.Shaman, Job.Medium, Job.Magician, Job.Puppeteer, Job.Mole, Job.Wildcard, Job.Wisp,
            Job.Tarot };
        Assert.Equal(jobs, Enum.GetValues<Job>());
        for (int code = 0; code < jobs.Length; code++)
            Assert.Equal(code, (int)jobs[code]);
        ChefStyle[] styles = { ChefStyle.Listen, ChefStyle.Scarecrow, ChefStyle.Cloak,
            ChefStyle.Shepherd, ChefStyle.Hunter, ChefStyle.None, ChefStyle.Gunslinger, ChefStyle.Exile,
            ChefStyle.Gambler };
        Assert.Equal(styles, Enum.GetValues<ChefStyle>());
        for (int code = 0; code < styles.Length; code++)
            Assert.Equal(code, (int)styles[code]);
    }

    [Fact]
    public void CardRolesAreEnabledByDefault()
    {
        Assert.True(JobDraw.EnabledByDefault(Job.Tarot));
        Assert.True(JobDraw.EnabledByDefault(ChefStyle.Gambler));
    }

    [Fact]
    public void TheVersionedChannelKeepsItsPhaseAndCueCodes()
    {
        Assert.Equal("ratlab.advanced." + BuildInfo.Version, Session.Channel);
        Assert.Equal(Session.Channel, TestProtocol.Channel);
        Assert.Equal("ratlab.advanced.v53", TestProtocol.PreviousChannel);
        Assert.Equal(0, (int)Phase.Off);
        Assert.Equal(1, (int)Phase.Match);
        Assert.Equal(2, (int)Phase.Tasks);
        Assert.Equal(1, (byte)TaskFeatures.Cables);
        Assert.Equal(2, (byte)TaskFeatures.Bottle);
        Assert.Equal(4, (byte)TaskFeatures.Notes);
        Assert.Equal(typeof(byte), Enum.GetUnderlyingType(typeof(CloakPhase)));
        CloakPhase[] phases = { CloakPhase.None, CloakPhase.Entering, CloakPhase.Hidden, CloakPhase.Leaving };
        Assert.Equal(phases, Enum.GetValues<CloakPhase>());
        for (int code = 0; code < phases.Length; code++)
            Assert.Equal(code, (int)phases[code]);
        Cue[] cues = { Cue.None, Cue.Windup, Cue.Heard, Cue.Miss, Cue.Detected,
            Cue.Quiet, Cue.FollowWindup, Cue.Rooted, Cue.Watched, Cue.MoleDown, Cue.Listening };
        Assert.Equal(cues, Enum.GetValues<Cue>());
        for (int code = 0; code < cues.Length; code++)
            Assert.Equal(code, (int)cues[code]);
        Assert.Equal(typeof(int), Enum.GetUnderlyingType(typeof(OvenProgress)));
        OvenProgress[] tasks = { OvenProgress.Off, OvenProgress.Idle, OvenProgress.Kitchen, OvenProgress.Storage, OvenProgress.Done };
        Assert.Equal(tasks, Enum.GetValues<OvenProgress>());
        for (int code = 0; code < tasks.Length; code++)
            Assert.Equal(code, (int)tasks[code]);
    }

    [Fact]
    public void EveryMessageBodyIsPackedWithoutGaps()
    {
        // NGO 直接复制托管内存，模拟传输按 Marshal 布局读写。字段之间不留空，两种写法才是同一串字节。
        static int Packed(Type type)
        {
            if (type.IsEnum)
                type = Enum.GetUnderlyingType(type);
            if (type.IsPrimitive)
                return Marshal.SizeOf(type);
            int size = 0;
            foreach (var field in type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
            {
                Assert.Equal(size, Marshal.OffsetOf(type, field.Name).ToInt32());
                size += Packed(field.FieldType);
            }
            Assert.Equal(size, Marshal.SizeOf(type));
            return size;
        }
        static void Body<T>() where T : unmanaged, INetworkSerializeByMemcpy => Assert.Equal(Unsafe.SizeOf<T>(), Packed(typeof(T)));
        Body<StateMessage>();
        Body<TaskFrame>();
        Body<Tuning>();
        Body<Cast>();
        Body<GambleNotice>();
        Body<TarotResult>();
        Body<PressMessage>();
        Body<MoleView>();
        Body<ExileReport>();
        Body<GambleReady>();
        Body<CareRequest>();
        Body<SnareRequest>();
        Body<CageReport>();
        Body<ScoutSignal>();
    }

    [Fact]
    public void CardAndGambleCodesKeepTheirOrder()
    {
        Assert.Equal(typeof(byte), Enum.GetUnderlyingType(typeof(TarotCard)));
        Assert.Equal(typeof(byte), Enum.GetUnderlyingType(typeof(GambleSide)));
        Assert.Equal(typeof(int), Enum.GetUnderlyingType(typeof(GambleResult)));
        Assert.Equal(1, (int)GambleSide.Chef);
        Assert.Equal(2, (int)GambleSide.Rat);
        GambleResult[] results = [GambleResult.Pending, GambleResult.Hit, GambleResult.Miss,
            GambleResult.Timeout, GambleResult.Cancelled, GambleResult.Preparing, GambleResult.Lifting,
            GambleResult.Chasing, GambleResult.Escaped];
        Assert.Equal(results, Enum.GetValues<GambleResult>());
        for (int i = 0; i < results.Length; i++)
            Assert.Equal(i, (int)results[i]);
    }

    [Fact]
    public void ExileCodesKeepTheirOrder()
    {
        Assert.Equal(typeof(byte), Enum.GetUnderlyingType(typeof(ExileKind)));
        ExileKind[] kinds = { ExileKind.None, ExileKind.Rope, ExileKind.Order };
        Assert.Equal(kinds, Enum.GetValues<ExileKind>());
        for (int i = 0; i < kinds.Length; i++)
            Assert.Equal(i, (int)kinds[i]);
        Assert.Equal(typeof(byte), Enum.GetUnderlyingType(typeof(ExileEvent)));
        ExileEvent[] events = { ExileEvent.None, ExileEvent.Entered, ExileEvent.Miss,
            ExileEvent.Won, ExileEvent.Fell, ExileEvent.Cancelled };
        Assert.Equal(events, Enum.GetValues<ExileEvent>());
        for (int i = 0; i < events.Length; i++)
            Assert.Equal(i, (int)events[i]);
    }

    [Fact]
    public void DuelPhasesKeepTheirOrder()
    {
        Assert.Equal(typeof(byte), Enum.GetUnderlyingType(typeof(DuelPhase)));
        DuelPhase[] phases = { DuelPhase.None, DuelPhase.Active, DuelPhase.Won, DuelPhase.Lost, DuelPhase.Cancelled };
        Assert.Equal(phases, Enum.GetValues<DuelPhase>());
        for (int code = 0; code < phases.Length; code++)
            Assert.Equal(code, (int)phases[code]);
    }

    [Fact]
    public void TuningUsesOneBytePerSettingInProtocolOrder()
    {
        string[] fields =
        {
            nameof(Tuning.TricksterCd), nameof(Tuning.SixDecoyBoostSeconds), nameof(Tuning.Acceleration),
            nameof(Tuning.SixDecoyTenths),
            nameof(Tuning.FighterCd), nameof(Tuning.Stamina), nameof(Tuning.FighterTugs), nameof(Tuning.FighterStunTenths), nameof(Tuning.GlideCost),
            nameof(Tuning.GlideDescentTenths), nameof(Tuning.Scout), nameof(Tuning.ScoutRest), nameof(Tuning.ScoutRecharge),
            nameof(Tuning.Spirit), nameof(Tuning.SpiritRest), nameof(Tuning.SpiritRecharge), nameof(Tuning.ThunderCd),
            nameof(Tuning.SwapCd), nameof(Tuning.SwapCost), nameof(Tuning.ChefCd), nameof(Tuning.ChefMidCd),
            nameof(Tuning.ChefLargeCd), nameof(Tuning.Scarecrow),
            nameof(Tuning.WarningTenths), nameof(Tuning.EchoTenths), nameof(Tuning.BreathSeconds), nameof(Tuning.BreathCd),
            nameof(Tuning.CageCd), nameof(Tuning.RecallWindupTenths),
            nameof(Tuning.WallCost), nameof(Tuning.RotationSeconds), nameof(Tuning.GlideSpeed), nameof(Tuning.GlideSprint),
            nameof(Tuning.PuppetCost), nameof(Tuning.PuppetDrainTenths), nameof(Tuning.PuppetCd),
            nameof(Tuning.HuntSeconds), nameof(Tuning.HuntSpeed), nameof(Tuning.HuntPressure),
            nameof(Tuning.CloakCd), nameof(Tuning.CloakEnterTenths), nameof(Tuning.CloakExitTenths),
            nameof(Tuning.CloakSlow), nameof(Tuning.CloakSpeed), nameof(Tuning.DuelSeconds),
            nameof(Tuning.DuelShots), nameof(Tuning.DuelStunTenths), nameof(Tuning.ExileSeconds),
            nameof(Tuning.ExileMissCost), nameof(Tuning.WispOpacity),
            nameof(Tuning.MoleSwapTenths), nameof(Tuning.MoleFood), nameof(Tuning.MoleBoost),
            nameof(Tuning.ListenScanTenths), nameof(Tuning.ListenFollow), nameof(Tuning.ListenCastTenths),
            nameof(Tuning.ListenRootTenths), nameof(Tuning.ListenExtraCd), nameof(Tuning.HuntIntervalTenths),
            nameof(Tuning.HuntMarkerTenths), nameof(Tuning.PatrolSpeedTenths), nameof(Tuning.PatrolChaseTenths),
            nameof(Tuning.GunRecallCd), nameof(Tuning.TarotCooldown), nameof(Tuning.GambleRange),
            nameof(Tuning.GambleSeconds), nameof(Tuning.GambleCooldown), nameof(Tuning.ExileRingTenths),
            nameof(Tuning.ExileStayTenths)
        };
        Assert.Equal(Marshal.SizeOf<Tuning>(), fields.Length);
        Assert.Equal(8, Tuning.Defaults.FighterTugs);
        Assert.Equal(2, SkillRanges.FighterTugs.Min);
        Assert.Equal(30, SkillRanges.FighterTugs.Max);
        Assert.Equal(2, SkillRanges.FighterTugs.Step);
        Assert.Equal(10, Tuning.Defaults.FighterStunTenths);
        Assert.Equal(5, SkillRanges.FighterStunTenths.Min);
        Assert.Equal(20, SkillRanges.FighterStunTenths.Max);
        Assert.Equal(5, SkillRanges.FighterStunTenths.Step);
        Assert.Equal(6, Tuning.Defaults.ScoutRest);
        Assert.Equal(6, Tuning.Defaults.ScoutRecharge);
        Assert.Equal(0, Tuning.Defaults.SpiritRest);
        Assert.Equal(3, Tuning.Defaults.SpiritRecharge);
        Assert.Equal(30, Tuning.Defaults.MoleSwapTenths);
        Assert.Equal(10, SkillRanges.MoleSwapTenths.Min);
        Assert.Equal(100, SkillRanges.MoleSwapTenths.Max);
        Assert.Equal(90, Tuning.Defaults.GunRecallCd);
        Assert.Equal(30, SkillRanges.GunRecallCd.Min);
        Assert.Equal(180, SkillRanges.GunRecallCd.Max);
        for (int i = 0; i < fields.Length; i++)
        {
            Assert.Equal(typeof(byte), typeof(Tuning).GetField(fields[i])?.FieldType);
            Assert.Equal(i, Marshal.OffsetOf<Tuning>(fields[i]).ToInt32());
        }
    }

    [Fact]
    public void GlidingUsesSeparateBaseAndSprintBonuses()
    {
        var tuning = Tuning.Defaults;
        Assert.Equal(25, tuning.GlideSpeed);
        Assert.Equal(45, tuning.GlideSprint);
    }

    [Fact]
    public void PuppeteerDefaultsIncludeInitialCostExtraDrainAndCooldown()
    {
        var tuning = Tuning.Defaults;
        Assert.Equal(5, tuning.PuppetCost);
        Assert.Equal(10, tuning.PuppetDrainTenths);
        Assert.Equal(20, tuning.PuppetCd);
    }

    [Fact]
    public void CastCodesAreContiguous()
    {
        EffectKind[] kinds = { EffectKind.Rat, EffectKind.Scarecrow, EffectKind.Swapped, EffectKind.Swapping,
            EffectKind.NoSwap, EffectKind.ThunderDrop, EffectKind.Breath, EffectKind.Echo, EffectKind.RecallStart,
            EffectKind.RecallLand, EffectKind.RecallBlocked, EffectKind.Tug, EffectKind.Trap,
            EffectKind.Alert, EffectKind.ChefChoice, EffectKind.ShepherdJump, EffectKind.MoleMark, EffectKind.PoisonAlarm,
            EffectKind.Patrol, EffectKind.ExileFailed, EffectKind.NoCageSite, EffectKind.ExileReturned, EffectKind.Bowl,
            EffectKind.SnarePrompt, EffectKind.WardenEnd, EffectKind.WardenHold,
            EffectKind.Away, EffectKind.ExileRing, EffectKind.FighterStun };
        Assert.Equal(kinds, Enum.GetValues<EffectKind>());
        for (int index = 0; index < kinds.Length; index++)
            Assert.Equal(index + 1, (int)kinds[index]);
    }
}
