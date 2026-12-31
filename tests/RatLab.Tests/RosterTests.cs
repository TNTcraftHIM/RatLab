using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using RatLab.Advanced;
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
    public void TheVersionedChannelUsesTheSameFrameLayoutForRolesAndRoundEnd()
    {
        Assert.Equal("ratlab.advanced." + BuildInfo.Version, Session.Channel);
        Assert.Equal(Session.Channel, TestProtocol.Channel);
        Assert.Equal("ratlab.advanced.v53", TestProtocol.PreviousChannel);
        Assert.False(RuntimeHelpers.IsReferenceOrContainsReferences<Frame>());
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
        // 模拟传输按 Marshal 布局读写，NGO 直接复制托管内存。两种长度需同时满足协议。
        Assert.Equal(380, Marshal.SizeOf<Frame>());
        Assert.Equal(384, sizeof(uint) + Unsafe.SizeOf<Frame>());
        static void Offset(int expected, string field) => Assert.Equal(expected, Marshal.OffsetOf<Frame>(field).ToInt32());

        Offset(0, nameof(Frame.Actor));
        Offset(8, nameof(Frame.BoostUntil));
        Offset(16, nameof(Frame.Phase));
        Offset(20, nameof(Frame.Job));
        Offset(24, nameof(Frame.EscapeLock));
        Offset(28, nameof(Frame.Wait));
        Offset(32, nameof(Frame.GripLock));
        Offset(36, nameof(Frame.Cooldown));
        Offset(40, nameof(Frame.Cue));
        Offset(44, nameof(Frame.Sequence));
        Offset(48, nameof(Frame.X));
        Offset(52, nameof(Frame.Y));
        Offset(56, nameof(Frame.Z));
        Offset(60, nameof(Frame.CueUntil));
        Offset(68, nameof(Frame.WispActorPlusOne));
        Assert.Equal(typeof(ulong), typeof(Frame).GetField(nameof(Frame.WispActorPlusOne))?.FieldType);
        Offset(76, nameof(Frame.HiddenUntil));
        Offset(84, nameof(Frame.BreathWait));
        Offset(88, nameof(Frame.BreathCharge));
        Offset(92, nameof(Frame.Energy));
        Offset(96, nameof(Frame.Style));
        Offset(100, nameof(Frame.Layout));
        Offset(104, nameof(Frame.Struggle));
        Assert.Equal(typeof(int), typeof(Frame).GetField(nameof(Frame.Struggle))?.FieldType);
        Offset(108, nameof(Frame.MoveWait));
        Offset(112, nameof(Frame.CageSite));
        Offset(116, nameof(Frame.CloakActor));
        Offset(124, nameof(Frame.CloakAt));
        Offset(132, nameof(Frame.Cloak));
        Offset(133, nameof(Frame.TaskProgress));
        Assert.Equal(typeof(int), typeof(Frame).GetField(nameof(Frame.TaskProgress))?.FieldType);
        Offset(137, nameof(Frame.RotationAt));
        Offset(145, nameof(Frame.Tuning));
        Offset(213, nameof(Frame.CarryBoost));
        Offset(214, nameof(Frame.PuppetActor));
        Offset(222, nameof(Frame.PuppetShell));
        Offset(230, nameof(Frame.GoalLockUntil));
        Offset(238, nameof(Frame.MoleOwnerPlusOne));
        Offset(246, nameof(Frame.HuntUntil));
        Offset(254, nameof(Frame.HuntTier));
        Offset(255, nameof(Frame.TrapMeters));
        Offset(259, nameof(Frame.Features));
        Offset(260, nameof(Frame.Duel));
        Offset(326, nameof(Frame.Exile));
        Offset(371, nameof(Frame.GunRecallUntil));
        Assert.Equal(typeof(double), typeof(Frame).GetField(nameof(Frame.GunRecallUntil))?.FieldType);
        Offset(379, nameof(Frame.CageMultiplier));
        Assert.Equal(typeof(byte), typeof(Frame).GetField(nameof(Frame.CageMultiplier))?.FieldType);

        Assert.Equal(typeof(int), Enum.GetUnderlyingType(typeof(OvenProgress)));
        OvenProgress[] tasks = { OvenProgress.Off, OvenProgress.Idle, OvenProgress.Kitchen, OvenProgress.Storage, OvenProgress.Done };
        Assert.Equal(tasks, Enum.GetValues<OvenProgress>());
        for (int code = 0; code < tasks.Length; code++)
            Assert.Equal(code, (int)tasks[code]);

        Assert.False(RuntimeHelpers.IsReferenceOrContainsReferences<MoleView>());
        Assert.Equal(32, sizeof(uint) + Unsafe.SizeOf<MoleView>());
    }

    [Fact]
    public void RoleAndTaskMessagesUseDistinctPackedLayouts()
    {
        static void Layout<T>(int bytes, params (string Name, int Offset)[] fields) where T : unmanaged
        {
            Assert.Equal(bytes, sizeof(uint) + Unsafe.SizeOf<T>());
            Assert.Equal(bytes, sizeof(uint) + Marshal.SizeOf<T>());
            foreach (var field in fields)
                Assert.Equal(field.Offset, Marshal.OffsetOf<T>(field.Name).ToInt32());
        }
        Layout<CareRequest>(30, (nameof(CareRequest.Actor), 0), (nameof(CareRequest.Target), 8),
            (nameof(CareRequest.Start), 16), (nameof(CareRequest.Action), 24), (nameof(CareRequest.Detail), 25));
        Layout<SnareRequest>(17, (nameof(SnareRequest.Actor), 0), (nameof(SnareRequest.Turn), 8),
            (nameof(SnareRequest.Direction), 12));
        Layout<CageReport>(21, (nameof(CageReport.Actor), 0), (nameof(CageReport.Door), 8),
            (nameof(CageReport.Result), 16));
        Layout<PuppetRequest>(52, (nameof(PuppetRequest.Actor), 0), (nameof(PuppetRequest.Target), 8),
            (nameof(PuppetRequest.At), 16), (nameof(PuppetRequest.X), 24), (nameof(PuppetRequest.Y), 28),
            (nameof(PuppetRequest.Z), 32), (nameof(PuppetRequest.Dx), 36), (nameof(PuppetRequest.Dy), 40),
            (nameof(PuppetRequest.Dz), 44));
        Layout<TarotRequest>(28, (nameof(TarotRequest.Caster), 0), (nameof(TarotRequest.Target), 8),
            (nameof(TarotRequest.At), 16));
        Layout<TarotResult>(39, (nameof(TarotResult.Caster), 0), (nameof(TarotResult.Target), 8),
            (nameof(TarotResult.Until), 16), (nameof(TarotResult.Card), 24), (nameof(TarotResult.Reveal), 25),
            (nameof(TarotResult.Partner), 26), (nameof(TarotResult.ShareDelta), 34));
        Assert.Equal(typeof(ulong), typeof(TarotResult).GetField(nameof(TarotResult.Partner))?.FieldType);
        Assert.Equal(typeof(sbyte), typeof(TarotResult).GetField(nameof(TarotResult.ShareDelta))?.FieldType);
        Layout<GambleReady>(16, (nameof(GambleReady.Turn), 0), (nameof(GambleReady.Actor), 4));
        Layout<GambleNotice>(54, (nameof(GambleNotice.Turn), 0), (nameof(GambleNotice.Until), 4),
            (nameof(GambleNotice.Actor), 12), (nameof(GambleNotice.Side), 20), (nameof(GambleNotice.Bowl), 21),
            (nameof(GambleNotice.Result), 22), (nameof(GambleNotice.Left), 26), (nameof(GambleNotice.Middle), 34),
            (nameof(GambleNotice.Right), 42));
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
    public void TaskFrameIsThirtyThreeBytesIncludingTheEpoch()
    {
        Assert.False(RuntimeHelpers.IsReferenceOrContainsReferences<TaskFrame>());
        Assert.Equal(29, Marshal.SizeOf<TaskFrame>());
        Assert.Equal(33, sizeof(uint) + Unsafe.SizeOf<TaskFrame>());
        static void Offset(int expected, string field) => Assert.Equal(expected, Marshal.OffsetOf<TaskFrame>(field).ToInt32());
        Offset(0, nameof(TaskFrame.Phase));
        Offset(4, nameof(TaskFrame.Actor));
        Offset(12, nameof(TaskFrame.Layout));
        Offset(16, nameof(TaskFrame.TaskProgress));
        Offset(20, nameof(TaskFrame.GoalLockUntil));
        Offset(28, nameof(TaskFrame.Features));
    }

    [Fact]
    public void ScoutSightIsTwentyNineBytesIncludingTheEpoch()
    {
        Assert.False(RuntimeHelpers.IsReferenceOrContainsReferences<ScoutSignal>());
        Assert.Equal(25, Marshal.SizeOf<ScoutSignal>());
        Assert.Equal(29, sizeof(uint) + Unsafe.SizeOf<ScoutSignal>());
        Assert.Equal(0, Marshal.OffsetOf<ScoutSignal>(nameof(ScoutSignal.Chef)).ToInt32());
        Assert.Equal(8, Marshal.OffsetOf<ScoutSignal>(nameof(ScoutSignal.Rat)).ToInt32());
        Assert.Equal(16, Marshal.OffsetOf<ScoutSignal>(nameof(ScoutSignal.SampledAt)).ToInt32());
        Assert.Equal(24, Marshal.OffsetOf<ScoutSignal>(nameof(ScoutSignal.Seen)).ToInt32());
        Assert.Equal(typeof(byte), typeof(ScoutSignal).GetField(nameof(ScoutSignal.Seen))?.FieldType);
    }

    [Fact]
    public void ExileStateAndReportHaveDistinctFixedWireLayouts()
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

        Assert.False(RuntimeHelpers.IsReferenceOrContainsReferences<ExileState>());
        Assert.Equal(45, Marshal.SizeOf<ExileState>());
        Assert.Equal(45, Unsafe.SizeOf<ExileState>());
        static void State(int offset, string field) => Assert.Equal(offset, Marshal.OffsetOf<ExileState>(field).ToInt32());
        State(0, nameof(ExileState.Kind));
        State(1, nameof(ExileState.Seed));
        State(5, nameof(ExileState.Chef));
        State(13, nameof(ExileState.Rat));
        State(21, nameof(ExileState.Until));
        State(29, nameof(ExileState.RatX));
        State(33, nameof(ExileState.RatY));
        State(37, nameof(ExileState.RatZ));
        State(41, nameof(ExileState.RatYaw));

        Assert.False(RuntimeHelpers.IsReferenceOrContainsReferences<ExileReport>());
        Assert.Equal(18, Marshal.SizeOf<ExileReport>());
        Assert.Equal(22, sizeof(uint) + Unsafe.SizeOf<ExileReport>());
        static void Report(int offset, string field) => Assert.Equal(offset, Marshal.OffsetOf<ExileReport>(field).ToInt32());
        Report(0, nameof(ExileReport.Rat));
        Report(8, nameof(ExileReport.Until));
        Report(16, nameof(ExileReport.Event));
        Report(17, nameof(ExileReport.Misses));
    }

    [Fact]
    public void DuelPhasesStateAndRequestMatchV28()
    {
        Assert.Equal(typeof(byte), Enum.GetUnderlyingType(typeof(DuelPhase)));
        DuelPhase[] phases = { DuelPhase.None, DuelPhase.Active, DuelPhase.Won, DuelPhase.Lost, DuelPhase.Cancelled };
        Assert.Equal(phases, Enum.GetValues<DuelPhase>());
        for (int code = 0; code < phases.Length; code++)
            Assert.Equal(code, (int)phases[code]);

        Assert.False(RuntimeHelpers.IsReferenceOrContainsReferences<DuelState>());
        Assert.Equal(66, Marshal.SizeOf<DuelState>());
        Assert.Equal(66, Unsafe.SizeOf<DuelState>());
        static void State(int offset, string field) => Assert.Equal(offset, Marshal.OffsetOf<DuelState>(field).ToInt32());
        State(0, nameof(DuelState.Phase));
        State(1, nameof(DuelState.Chef));
        State(9, nameof(DuelState.Rat));
        State(17, nameof(DuelState.Gun));
        State(25, nameof(DuelState.Until));
        State(33, nameof(DuelState.ChefX));
        State(37, nameof(DuelState.ChefY));
        State(41, nameof(DuelState.ChefZ));
        State(45, nameof(DuelState.ChefYaw));
        State(49, nameof(DuelState.RatX));
        State(53, nameof(DuelState.RatY));
        State(57, nameof(DuelState.RatZ));
        State(61, nameof(DuelState.RatYaw));
        State(65, nameof(DuelState.Ammo));

        Assert.False(RuntimeHelpers.IsReferenceOrContainsReferences<DuelRequest>());
        Assert.Equal(41, Marshal.SizeOf<DuelRequest>());
        Assert.Equal(45, sizeof(uint) + Unsafe.SizeOf<DuelRequest>());
        static void Request(int offset, string field) => Assert.Equal(offset, Marshal.OffsetOf<DuelRequest>(field).ToInt32());
        Request(0, nameof(DuelRequest.Target));
        Request(8, nameof(DuelRequest.X));
        Request(12, nameof(DuelRequest.Y));
        Request(16, nameof(DuelRequest.Z));
        Request(20, nameof(DuelRequest.Dx));
        Request(24, nameof(DuelRequest.Dy));
        Request(28, nameof(DuelRequest.Dz));
        Request(32, nameof(DuelRequest.Shot));
        Request(33, nameof(DuelRequest.Until));
    }

    [Fact]
    public void TuningUsesOneBytePerSettingInProtocolOrder()
    {
        Assert.False(RuntimeHelpers.IsReferenceOrContainsReferences<Tuning>());
        Assert.Equal(68, Marshal.SizeOf<Tuning>());
        Assert.Equal(68, Unsafe.SizeOf<Tuning>());
        string[] fields =
        {
            nameof(Tuning.TricksterCd), nameof(Tuning.SixDecoyBoostSeconds), nameof(Tuning.Acceleration),
            nameof(Tuning.SixDecoyTenths),
            nameof(Tuning.FighterCd), nameof(Tuning.Stamina), nameof(Tuning.FighterTugs), nameof(Tuning.GlideCost),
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
    public void CastCodesAreContiguousAndThePacketLayoutIsUnchanged()
    {
        EffectKind[] kinds = { EffectKind.Rat, EffectKind.Scarecrow, EffectKind.Swapped, EffectKind.Swapping,
            EffectKind.NoSwap, EffectKind.ThunderDrop, EffectKind.Breath, EffectKind.Echo, EffectKind.RecallStart,
            EffectKind.RecallLand, EffectKind.RecallBlocked, EffectKind.Tug, EffectKind.Trap,
            EffectKind.Alert, EffectKind.ChefChoice, EffectKind.ShepherdJump, EffectKind.MoleMark, EffectKind.PoisonAlarm,
            EffectKind.Patrol, EffectKind.ExileFailed, EffectKind.NoCageSite, EffectKind.ExileReturned, EffectKind.Bowl,
            EffectKind.SnarePrompt, EffectKind.WardenEnd, EffectKind.WardenHold,
            EffectKind.Away,
            EffectKind.ExileRing };
        Assert.Equal(kinds, Enum.GetValues<EffectKind>());
        for (int index = 0; index < kinds.Length; index++)
            Assert.Equal(index + 1, (int)kinds[index]);
        Assert.False(RuntimeHelpers.IsReferenceOrContainsReferences<Cast>());
        Assert.Equal(36, Marshal.SizeOf<Cast>());
        Assert.Equal(40, sizeof(uint) + Unsafe.SizeOf<Cast>());
        Assert.Equal(0, Marshal.OffsetOf<Cast>(nameof(Cast.Kind)).ToInt32());
        Assert.Equal(4, Marshal.OffsetOf<Cast>(nameof(Cast.Actor)).ToInt32());
        Assert.Equal(12, Marshal.OffsetOf<Cast>(nameof(Cast.Start)).ToInt32());
        Assert.Equal(20, Marshal.OffsetOf<Cast>(nameof(Cast.X)).ToInt32());
        Assert.Equal(24, Marshal.OffsetOf<Cast>(nameof(Cast.Y)).ToInt32());
        Assert.Equal(28, Marshal.OffsetOf<Cast>(nameof(Cast.Z)).ToInt32());
        Assert.Equal(32, Marshal.OffsetOf<Cast>(nameof(Cast.Yaw)).ToInt32());
    }
}
