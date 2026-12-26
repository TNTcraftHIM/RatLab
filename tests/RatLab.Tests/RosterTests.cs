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
    public void ProtocolV1HasTheExpectedFixedLayout()
    {
        Assert.False(RuntimeHelpers.IsReferenceOrContainsReferences<Frame>());
        Assert.Equal(56, Marshal.SizeOf<Frame>());
        Assert.Equal(16, Marshal.OffsetOf<Frame>(nameof(Frame.Phase)).ToInt32());
        Assert.Equal(52, Marshal.OffsetOf<Frame>(nameof(Frame.CageLocation)).ToInt32());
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
