using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests;

public class RosterTests
{
    private static readonly ulong[] Players = { 0, 17, 93 };

    [Fact]
    public void OnlyTheCurrentNonzeroEpochCanConfirmAPlayer()
    {
        var roster = new Roster();
        Assert.False(roster.Confirm(0, 17));
        roster.Reset(7);
        Assert.False(roster.Confirm(6, 17));
        Assert.False(roster.Confirm(8, 17));
        Assert.False(roster.Contains(17));
        Assert.True(roster.Confirm(7, 17));
        Assert.True(roster.Confirm(7, 17));
        Assert.True(roster.Contains(17));
        Assert.Equal(1, roster.Confirmed(Players));
        roster.Forget(17);
        Assert.False(roster.Contains(17));
        Assert.True(roster.Confirm(7, 17));
    }

    [Fact]
    public void AnUnrelatedIdCannotMakeUpForAMissingPlayer()
    {
        var roster = new Roster();
        roster.Reset(7);
        roster.Confirm(7, 0);
        roster.Confirm(7, 17);
        roster.Confirm(7, 700);
        Assert.Equal(2, roster.Confirmed(Players));
        Assert.False(roster.Ready(Players));
        Assert.False(roster.Start(Players));
        Assert.True(roster.Locked);
        Assert.False(roster.Confirm(7, 93));
        Assert.False(roster.Start(new ulong[] { 0, 17 }));
    }

    [Fact]
    public void StartingLocksTheRosterUntilTheNextLobby()
    {
        var roster = Ready();
        Assert.True(roster.Ready(Players));
        Assert.True(roster.Start(Players));
        Assert.True(roster.Locked);
        Assert.False(roster.Confirm(7, 17));
        Assert.False(roster.Confirm(7, 4));
        roster.Reset(8);
        Assert.False(roster.Locked);
        Assert.False(roster.Running);
        Assert.Equal(0, roster.Confirmed(Players));
        Assert.False(roster.Confirm(7, 17));
        Assert.True(roster.Confirm(8, 17));
    }

    [Fact]
    public void ADepartureIsAllowedButAnUnknownJoinStopsAbilitiesForThisRound()
    {
        var roster = Ready();
        roster.Start(Players);
        roster.Forget(17);
        roster.CheckMembership(new ulong[] { 0, 93 });
        Assert.True(roster.Running);
        roster.CheckMembership(new ulong[] { 0, 93, 4 });
        Assert.False(roster.Running);
        Assert.False(roster.Confirm(7, 4));
        roster.CheckMembership(new ulong[] { 0, 93 });
        Assert.False(roster.Running);
    }

    [Fact]
    public void AHostAloneCannotStartOrContinueTheRound()
    {
        ulong[] alone = { 0 };
        Assert.False(Ready().Start(alone));
        var roster = Ready();
        Assert.True(roster.Start(Players));
        roster.CheckMembership(alone);
        Assert.False(roster.Running);
    }

    [Fact]
    public void JobCodesStayStableOnTheWire()
    {
        Job[] jobs = { Job.None, Job.Scout, Job.Trickster, Job.Fighter, Job.Chef, Job.Ghost,
            Job.Glider, Job.Shaman, Job.Medium, Job.Magician };
        Assert.Equal(jobs, Enum.GetValues<Job>());
        for (int code = 0; code < jobs.Length; code++)
            Assert.Equal(code, (int)jobs[code]);
    }

    [Fact]
    public void ProtocolV9HasTheExpectedFixedLayout()
    {
        Assert.Equal("ratlab.advanced.v9", Session.Channel);
        Assert.False(RuntimeHelpers.IsReferenceOrContainsReferences<Frame>());
        Assert.Equal(177, Marshal.SizeOf<Frame>());
        static void Offset(int expected, string field) => Assert.Equal(expected, Marshal.OffsetOf<Frame>(field).ToInt32());

        Offset(0, nameof(Frame.Actor));
        Offset(8, nameof(Frame.BoostUntil));
        Offset(16, nameof(Frame.Phase));
        Offset(20, nameof(Frame.Job));
        Offset(24, nameof(Frame.Confirmed));
        Offset(28, nameof(Frame.Players));
        Offset(32, nameof(Frame.EscapeLock));
        Offset(36, nameof(Frame.Wait));
        Offset(40, nameof(Frame.GripLock));
        Offset(44, nameof(Frame.Cooldown));
        Offset(48, nameof(Frame.Cue));
        Offset(52, nameof(Frame.Sequence));
        Offset(56, nameof(Frame.X));
        Offset(60, nameof(Frame.Y));
        Offset(64, nameof(Frame.Z));
        Offset(68, nameof(Frame.CueUntil));
        Offset(76, nameof(Frame.HiddenActor));
        Offset(84, nameof(Frame.HiddenUntil));
        Offset(92, nameof(Frame.BreathWait));
        Offset(96, nameof(Frame.BreathCharge));
        Offset(100, nameof(Frame.Energy));
        Offset(104, nameof(Frame.Style));
        Offset(108, nameof(Frame.Layout));
        Offset(112, nameof(Frame.Struggle));
        Offset(116, nameof(Frame.MoveWait));
        Offset(120, nameof(Frame.CageSite));
        Offset(124, nameof(Frame.HuntTarget));
        Offset(132, nameof(Frame.HuntUntil));
        Offset(140, nameof(Frame.HuntPhase));
        Offset(144, nameof(Frame.Ovens));
        Offset(148, nameof(Frame.Tuning));
    }

    [Fact]
    public void TuningUsesOneBytePerSettingInProtocolOrder()
    {
        Assert.False(RuntimeHelpers.IsReferenceOrContainsReferences<Tuning>());
        Assert.Equal(29, Marshal.SizeOf<Tuning>());
        string[] fields =
        {
            nameof(Tuning.TricksterCd), nameof(Tuning.Boost), nameof(Tuning.Acceleration), nameof(Tuning.DecoyTenths),
            nameof(Tuning.FighterCd), nameof(Tuning.Stamina), nameof(Tuning.EscapePresses), nameof(Tuning.GlideCost),
            nameof(Tuning.GlideDescentTenths), nameof(Tuning.Scout), nameof(Tuning.ScoutRest), nameof(Tuning.ScoutRecharge),
            nameof(Tuning.Spirit), nameof(Tuning.SpiritRest), nameof(Tuning.SpiritRecharge), nameof(Tuning.ThunderCd),
            nameof(Tuning.SwapCd), nameof(Tuning.SwapCost), nameof(Tuning.ChefCd), nameof(Tuning.ChefMidCd),
            nameof(Tuning.ChefLargeCd), nameof(Tuning.HuntTenths), nameof(Tuning.Track), nameof(Tuning.Scarecrow),
            nameof(Tuning.WarningTenths), nameof(Tuning.EchoTenths), nameof(Tuning.BreathSeconds), nameof(Tuning.BreathCd),
            nameof(Tuning.CageCd)
        };
        for (int i = 0; i < fields.Length; i++)
        {
            Assert.Equal(typeof(byte), typeof(Tuning).GetField(fields[i])?.FieldType);
            Assert.Equal(i, Marshal.OffsetOf<Tuning>(fields[i]).ToInt32());
        }
    }

    [Fact]
    public void CastLayoutIsUnchanged()
    {
        Assert.Equal(7, (int)EffectKind.Breath);
        Assert.Equal(8, (int)EffectKind.Echo);
        Assert.False(RuntimeHelpers.IsReferenceOrContainsReferences<Cast>());
        Assert.Equal(36, Marshal.SizeOf<Cast>());
        Assert.Equal(0, Marshal.OffsetOf<Cast>(nameof(Cast.Kind)).ToInt32());
        Assert.Equal(4, Marshal.OffsetOf<Cast>(nameof(Cast.Actor)).ToInt32());
        Assert.Equal(12, Marshal.OffsetOf<Cast>(nameof(Cast.Start)).ToInt32());
        Assert.Equal(20, Marshal.OffsetOf<Cast>(nameof(Cast.X)).ToInt32());
        Assert.Equal(24, Marshal.OffsetOf<Cast>(nameof(Cast.Y)).ToInt32());
        Assert.Equal(28, Marshal.OffsetOf<Cast>(nameof(Cast.Z)).ToInt32());
        Assert.Equal(32, Marshal.OffsetOf<Cast>(nameof(Cast.Yaw)).ToInt32());
    }

    private static Roster Ready()
    {
        var roster = new Roster();
        roster.Reset(7);
        foreach (ulong id in Players)
            roster.Confirm(7, id);
        return roster;
    }
}
