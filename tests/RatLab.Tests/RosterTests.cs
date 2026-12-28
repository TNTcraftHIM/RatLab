using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests;

public class RosterTests
{
    [Fact]
    public void JobAndChefCodesMatchV15IncludingTheHostOnlyWildcard()
    {
        Job[] jobs = { Job.None, Job.Scout, Job.Trickster, Job.Fighter, Job.Chef, Job.Ghost,
            Job.Glider, Job.Shaman, Job.Medium, Job.Magician, Job.Puppeteer, Job.Mole, Job.Wildcard };
        Assert.Equal(jobs, Enum.GetValues<Job>());
        for (int code = 0; code < jobs.Length; code++)
            Assert.Equal(code, (int)jobs[code]);
        ChefStyle[] styles = { ChefStyle.Listen, ChefStyle.Scarecrow, ChefStyle.Cloak, ChefStyle.Dash,
            ChefStyle.Ticket, ChefStyle.Shepherd, ChefStyle.Bowler, ChefStyle.None };
        Assert.Equal(styles, Enum.GetValues<ChefStyle>());
        for (int code = 0; code < styles.Length; code++)
            Assert.Equal(code, (int)styles[code]);
    }

    [Fact]
    public void ProtocolV15HasTheExpectedFixedLayout()
    {
        Assert.Equal("ratlab.advanced.v15", Session.Channel);
        Assert.False(RuntimeHelpers.IsReferenceOrContainsReferences<Frame>());
        Assert.Equal(0, (int)Phase.Off);
        Assert.Equal(1, (int)Phase.Match);
        Assert.Equal(typeof(byte), Enum.GetUnderlyingType(typeof(CloakPhase)));
        CloakPhase[] phases = { CloakPhase.None, CloakPhase.Entering, CloakPhase.Hidden, CloakPhase.Leaving };
        Assert.Equal(phases, Enum.GetValues<CloakPhase>());
        for (int code = 0; code < phases.Length; code++)
            Assert.Equal(code, (int)phases[code]);
        // 模拟传输按 Marshal 布局读写，NGO 直接复制托管内存。两种长度需同时满足协议。
        Assert.Equal(214, Marshal.SizeOf<Frame>());
        Assert.Equal(218, sizeof(uint) + Unsafe.SizeOf<Frame>());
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
        Offset(68, nameof(Frame.HiddenActor));
        Offset(76, nameof(Frame.HiddenUntil));
        Offset(84, nameof(Frame.BreathWait));
        Offset(88, nameof(Frame.BreathCharge));
        Offset(92, nameof(Frame.Energy));
        Offset(96, nameof(Frame.Style));
        Offset(100, nameof(Frame.Layout));
        Offset(104, nameof(Frame.Struggle));
        Offset(108, nameof(Frame.MoveWait));
        Offset(112, nameof(Frame.CageSite));
        Offset(116, nameof(Frame.CloakActor));
        Offset(124, nameof(Frame.CloakAt));
        Offset(132, nameof(Frame.Cloak));
        Offset(133, nameof(Frame.Ovens));
        Offset(137, nameof(Frame.RotationAt));
        Offset(145, nameof(Frame.Tuning));
        Offset(181, nameof(Frame.CarryBoost));
        Offset(182, nameof(Frame.PuppetActor));
        Offset(190, nameof(Frame.PuppetShell));
        Offset(198, nameof(Frame.GoalLockUntil));
        Offset(206, nameof(Frame.MoleOwnerPlusOne));

        Assert.False(RuntimeHelpers.IsReferenceOrContainsReferences<MoleView>());
        Assert.Equal(32, sizeof(uint) + Unsafe.SizeOf<MoleView>());
    }

    [Fact]
    public void TuningUsesOneBytePerSettingInProtocolOrder()
    {
        Assert.False(RuntimeHelpers.IsReferenceOrContainsReferences<Tuning>());
        Assert.Equal(36, Marshal.SizeOf<Tuning>());
        string[] fields =
        {
            nameof(Tuning.TricksterCd), nameof(Tuning.Boost), nameof(Tuning.Acceleration), nameof(Tuning.DecoyTenths),
            nameof(Tuning.FighterCd), nameof(Tuning.Stamina), nameof(Tuning.EscapePresses), nameof(Tuning.GlideCost),
            nameof(Tuning.GlideDescentTenths), nameof(Tuning.Scout), nameof(Tuning.ScoutRest), nameof(Tuning.ScoutRecharge),
            nameof(Tuning.Spirit), nameof(Tuning.SpiritRest), nameof(Tuning.SpiritRecharge), nameof(Tuning.ThunderCd),
            nameof(Tuning.SwapCd), nameof(Tuning.SwapCost), nameof(Tuning.ChefCd), nameof(Tuning.ChefMidCd),
            nameof(Tuning.ChefLargeCd), nameof(Tuning.Scarecrow),
            nameof(Tuning.WarningTenths), nameof(Tuning.EchoTenths), nameof(Tuning.BreathSeconds), nameof(Tuning.BreathCd),
            nameof(Tuning.CageCd), nameof(Tuning.RecallWindupTenths), nameof(Tuning.RecallRecoveryTenths),
            nameof(Tuning.WallCost), nameof(Tuning.RotationSeconds), nameof(Tuning.GlideSpeed), nameof(Tuning.GlideSprint),
            nameof(Tuning.PuppetCost), nameof(Tuning.PuppetDrainTenths), nameof(Tuning.PuppetCd)
        };
        Assert.Equal(Marshal.SizeOf<Tuning>(), fields.Length);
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
    public void CastLayoutIsUnchanged()
    {
        Assert.Equal(7, (int)EffectKind.Breath);
        Assert.Equal(8, (int)EffectKind.Echo);
        Assert.Equal(9, (int)EffectKind.RecallStart);
        Assert.Equal(10, (int)EffectKind.RecallLand);
        Assert.Equal(11, (int)EffectKind.RecallBlocked);
        Assert.Equal(12, (int)EffectKind.Dash);
        Assert.Equal(13, (int)EffectKind.Ticket);
        Assert.Equal(14, (int)EffectKind.Torn);
        Assert.Equal(15, (int)EffectKind.Bowling);
        Assert.Equal(15, Enum.GetValues<EffectKind>().Length);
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
