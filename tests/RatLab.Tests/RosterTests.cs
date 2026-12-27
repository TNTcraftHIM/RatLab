using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests;

public class RosterTests
{
    private static readonly ulong[] Players = { 0, 17, 93 };

    [Fact]
    public void AnOldEpochAndAClientClaimingToBeChefAreRejected()
    {
        var roster = new Roster();
        Assert.False(roster.Confirm(0, 17, Job.Scout));
        roster.Reset(7);
        Assert.False(roster.Confirm(6, 17, Job.Trickster));
        Assert.False(roster.Confirm(7, 17, Job.Chef));
        Assert.False(roster.Confirm(7, 17, (Job)255));
        Assert.Equal(Job.None, roster.Choice(17));
    }

    [Fact]
    public void OnlyTheSixRatIdsCanBeConfirmed()
    {
        var roster = new Roster();
        roster.Reset(7);
        var choices = new[] { Job.Scout, Job.Trickster, Job.Fighter, Job.Glider, Job.Shaman, Job.Medium };
        Assert.Equal(new[] { 1, 2, 3, 6, 7, 8 }, System.Array.ConvertAll(choices, job => (int)job));
        foreach (var job in choices)
        {
            Assert.True(roster.Confirm(7, 17, job));
            Assert.Equal(job, roster.Choice(17));
        }
        foreach (var invalid in new[] { Job.None, Job.Chef, Job.Ghost, (Job)10, (Job)255 })
            Assert.False(roster.Confirm(7, 17, invalid));
        Assert.Equal(Job.Medium, roster.Choice(17));
    }

    [Fact]
    public void AnUnrelatedIdCannotMakeUpForAMissingPlayer()
    {
        var roster = new Roster();
        roster.Reset(7);
        roster.Confirm(7, 0, Job.Scout);
        roster.Confirm(7, 17, Job.Trickster);
        roster.Confirm(7, 700, Job.Fighter);
        Assert.Equal(2, roster.Confirmed(Players));
        Assert.False(roster.Start(Players));
        Assert.False(roster.Confirm(7, 93, Job.Fighter));
        Assert.False(roster.Start(Players));
    }

    [Fact]
    public void TheLastConfirmedPreferenceIsFrozenUntilNextLobby()
    {
        var roster = Ready();
        roster.Confirm(7, 17, Job.Fighter);
        Assert.True(roster.Start(Players));
        Assert.False(roster.Confirm(7, 17, Job.Scout));
        Assert.Equal(Job.Fighter, roster.Choice(17));
        roster.Reset(8);
        Assert.False(roster.Running);
        Assert.Equal(0, roster.Confirmed(Players));
        Assert.False(roster.Confirm(7, 17, Job.Scout));
        Assert.True(roster.Confirm(8, 17, Job.Scout));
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
        roster.CheckMembership(new ulong[] { 0, 93 });
        Assert.False(roster.Running);
    }

    [Fact]
    public void AHostAloneCannotActivateTheMode()
    {
        Assert.False(Ready().Start(new ulong[] { 0 }));
    }

    [Fact]
    public void ProtocolV4HasTheExpectedFixedLayout()
    {
        Assert.Equal("ratlab.advanced.v4", Session.Channel);
        Assert.False(RuntimeHelpers.IsReferenceOrContainsReferences<Frame>());
        Assert.Equal(116, Marshal.SizeOf<Frame>());
        Assert.Equal(0, Marshal.OffsetOf<Frame>(nameof(Frame.Actor)).ToInt32());
        Assert.Equal(8, Marshal.OffsetOf<Frame>(nameof(Frame.BoostUntil)).ToInt32());
        Assert.Equal(16, Marshal.OffsetOf<Frame>(nameof(Frame.Phase)).ToInt32());
        Assert.Equal(20, Marshal.OffsetOf<Frame>(nameof(Frame.Job)).ToInt32());
        Assert.Equal(24, Marshal.OffsetOf<Frame>(nameof(Frame.Confirmed)).ToInt32());
        Assert.Equal(28, Marshal.OffsetOf<Frame>(nameof(Frame.Players)).ToInt32());
        Assert.Equal(32, Marshal.OffsetOf<Frame>(nameof(Frame.EscapeLock)).ToInt32());
        Assert.Equal(36, Marshal.OffsetOf<Frame>(nameof(Frame.Wait)).ToInt32());
        Assert.Equal(40, Marshal.OffsetOf<Frame>(nameof(Frame.GripLock)).ToInt32());
        Assert.Equal(44, Marshal.OffsetOf<Frame>(nameof(Frame.Cooldown)).ToInt32());
        Assert.Equal(48, Marshal.OffsetOf<Frame>(nameof(Frame.Mode)).ToInt32());
        Assert.Equal(52, Marshal.OffsetOf<Frame>(nameof(Frame.Cue)).ToInt32());
        Assert.Equal(56, Marshal.OffsetOf<Frame>(nameof(Frame.Sequence)).ToInt32());
        Assert.Equal(60, Marshal.OffsetOf<Frame>(nameof(Frame.X)).ToInt32());
        Assert.Equal(64, Marshal.OffsetOf<Frame>(nameof(Frame.Y)).ToInt32());
        Assert.Equal(68, Marshal.OffsetOf<Frame>(nameof(Frame.Z)).ToInt32());
        Assert.Equal(72, Marshal.OffsetOf<Frame>(nameof(Frame.CueUntil)).ToInt32());
        Assert.Equal(80, Marshal.OffsetOf<Frame>(nameof(Frame.HiddenActor)).ToInt32());
        Assert.Equal(88, Marshal.OffsetOf<Frame>(nameof(Frame.HiddenUntil)).ToInt32());
        Assert.Equal(96, Marshal.OffsetOf<Frame>(nameof(Frame.BreathWait)).ToInt32());
        Assert.Equal(100, Marshal.OffsetOf<Frame>(nameof(Frame.BreathCharge)).ToInt32());
        Assert.Equal(104, Marshal.OffsetOf<Frame>(nameof(Frame.StormUntil)).ToInt32());
        Assert.Equal(112, Marshal.OffsetOf<Frame>(nameof(Frame.Energy)).ToInt32());
    }

    private static Roster Ready()
    {
        var roster = new Roster();
        roster.Reset(7);
        foreach (ulong id in Players)
            roster.Confirm(7, id, Job.Scout);
        return roster;
    }
}
