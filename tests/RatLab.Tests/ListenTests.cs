using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests;

[Collection("Host tuning")]
public class ListenTests
{
    [Theory]
    [InlineData(5, 1, 2, 1, 0, 2.3, 3.3, 2.5, 2.6, 30)]
    [InlineData(40, 15, 20, 30, 30, 5.8, 20.8, 7.8, 10.8, 60)]
    public void HostLimitsControlTheScanFollowUpRootAndCooldown(byte scan, byte follow, byte cast, byte root,
        byte extra, double scanEnd, double followEnd, double castEnd, double rootEnd, float cooldown)
    {
        var previous = Tuning.Current;
        try
        {
            Tuning.Current.ListenScanTenths = scan;
            Tuning.Current.ListenFollow = follow;
            Tuning.Current.ListenCastTenths = cast;
            Tuning.Current.ListenRootTenths = root;
            Tuning.Current.ListenExtraCd = extra;
            var pulse = new Listen();
            var clock = new ChefCooldown(7);
            Assert.True(pulse.TryBegin(0));
            clock.Spend(0);
            Assert.True(pulse.Advance(pulse.Until));
            Assert.Equal(scanEnd, pulse.Until, 5);
            Assert.False(pulse.TryBegin(scanEnd - .001, true));
            Assert.True(pulse.Advance(pulse.Until));
            Assert.Equal(followEnd, pulse.FollowUntil, 5);
            Assert.False(pulse.CanFollow(pulse.FollowUntil));
            Assert.True(pulse.TryBegin(scanEnd, true));
            clock.Extend(Listen.ExtraCooldown);
            Assert.Equal(cooldown, clock.Remaining(0));
            Assert.Equal(castEnd, pulse.Until, 5);
            Assert.False(pulse.Advance(castEnd - .001));
            Assert.True(pulse.Advance(pulse.Until));
            Assert.Equal(rootEnd, pulse.Feedback(false, true).Until, 5);
            Assert.Equal(castEnd + 1.5, pulse.Feedback(true, true).Until, 5);
            Assert.False(pulse.Expired(System.Math.Min(pulse.RootUntil, pulse.Until), true));
            Assert.True(pulse.Expired(System.Math.Max(pulse.RootUntil, pulse.Until), true));
        }
        finally
        {
            Tuning.Current = previous;
        }
    }

    [Fact]
    public void OnlyTheScanBetweenWarningAndFollowUpListensForSteps()
    {
        var clock = new Listen();
        Assert.True(clock.TryBegin(0));
        Assert.Equal(1.8, clock.Until, 5);
        Assert.False(clock.Advance(clock.Until - .001));
        Assert.Equal((Cue.Windup, clock.Until), clock.Feedback(false, false));
        Assert.True(clock.Advance(clock.Until));
        Assert.True(clock.Pending);
        Assert.Equal(3.3, clock.Until, 5);
        Assert.Equal((Cue.Listening, clock.Until), clock.Feedback(false, false));
        Assert.Equal((Cue.Detected, clock.FollowUntil), clock.Feedback(false, true));
        Assert.Equal((Cue.Listening, clock.Until), clock.Feedback(true, true));
        Assert.False(clock.Advance(clock.Until - .001));
        Assert.False(clock.TryBegin(3, true));
        Assert.False(clock.TryBegin(3));
        Assert.True(clock.Advance(clock.Until));
        Assert.False(clock.Pending);
        Assert.False(clock.Advance(3.3));
        Assert.Equal(4.8, clock.Until, 5);
        Assert.Equal(9.3, clock.FollowUntil, 5);
        Assert.Equal((Cue.Heard, clock.FollowUntil), clock.Feedback(true, true));
        Assert.Equal((Cue.Detected, clock.FollowUntil), clock.Feedback(false, true));
        Assert.Equal((Cue.Quiet, clock.Until), clock.Feedback(false, false));
        Assert.Equal((Cue.Miss, clock.Until), clock.Feedback(true, false));
        Assert.True(clock.Expired(clock.Until, false));
        Assert.False(clock.Expired(clock.Until, true));
        Assert.True(clock.Expired(clock.FollowUntil, true));
    }

    [Fact]
    public void ReplacingTheListenerCancelsThePulseWithoutReusingItsSequence()
    {
        var clock = new Listen();
        Assert.True(clock.TryBegin(0));
        Assert.True(clock.Advance(1.8));
        clock.Cancel();
        Assert.False(clock.Pending);
        Assert.False(clock.Advance(3.3));
        Assert.False(clock.TryBegin(4, true));
        Assert.True(clock.TryBegin(30));
        Assert.Equal(2, clock.Sequence);
        Assert.True(clock.Advance(31.8));
        Assert.True(clock.Advance(33.3));
        Assert.True(clock.TryBegin(34, true));
        clock.Cancel();
        Assert.True(clock.Follow);
        Assert.False(clock.Advance(34.5));
        Assert.Equal(0, clock.RootUntil);
    }

    [Fact]
    public void AStallAcrossTheEntireScanCannotReopenOrExtendIt()
    {
        var clock = new Listen();
        Assert.True(clock.TryBegin(0));
        Assert.False(clock.TryBegin(35));
        Assert.Equal(1, clock.Sequence);
        Assert.True(clock.Advance(35));
        Assert.Equal(Cue.None, clock.Stage);
        Assert.Equal(4.8, clock.Until, 5);
        Assert.True(clock.Expired(35, false));
        Assert.False(clock.CanFollow(35));
        Assert.False(clock.Advance(36));
        Assert.True(clock.TryBegin(37));
    }

    [Fact]
    public void CanRepeatThroughoutLongRounds()
    {
        var clock = new Listen();
        for (int cast = 0; cast < 20; cast++)
        {
            double now = cast * 30;
            Assert.True(clock.TryBegin(now));
            Assert.Equal(cast + 1, clock.Sequence);
            Assert.True(clock.Pending);
            Assert.True(clock.Advance(now + 1.8));
            Assert.Equal(Cue.Listening, clock.Stage);
            Assert.True(clock.Advance(now + 3.3));
            Assert.Equal(Cue.None, clock.Stage);
        }
    }

    [Fact]
    public void FollowStartsAtScanEndAndOnlyConsumesOneAdditionalPress()
    {
        var pulse = new Listen();
        Assert.False(pulse.TryBegin(1, true));
        Assert.True(pulse.TryBegin(2));
        Assert.False(pulse.TryBegin(3, true));
        Assert.True(pulse.Advance(4));
        Assert.Equal(5.3, pulse.Until, 5);
        Assert.False(pulse.CanFollow(5));
        Assert.True(pulse.Advance(5.4));
        Assert.Equal(11.3, pulse.FollowUntil, 5);
        Assert.False(pulse.TryBegin(pulse.FollowUntil, true));
        Assert.True(pulse.TryBegin(11.2, true));
        Assert.Equal(2, pulse.Sequence);
        Assert.Equal(Cue.FollowWindup, pulse.Stage);
        Assert.Equal(11.6, pulse.Until, 5);
        Assert.False(pulse.TryBegin(11.3, true));
        Assert.False(pulse.Advance(11.59));
        Assert.True(pulse.Advance(11.61));
        Assert.Equal(12.21, pulse.RootUntil, 5);
        Assert.Equal(13.11, pulse.Until, 5);
        Assert.Equal((Cue.Rooted, pulse.Until), pulse.Feedback(true, true));
        Assert.Equal((Cue.Rooted, pulse.RootUntil), pulse.Feedback(false, true));
        Assert.False(pulse.Expired(pulse.RootUntil, true));
        Assert.True(pulse.Expired(pulse.Until, true));
        Assert.False(pulse.TryBegin(12, true));
        Assert.True(pulse.TryBegin(31));
        Assert.False(pulse.Follow);
    }

    [Theory]
    [InlineData(true, 0f, 0f, false)]
    [InlineData(true, .03f, .03f, false)]
    [InlineData(true, 0f, -.05f, false)]
    [InlineData(true, -.051f, 0f, true)]
    [InlineData(true, .04f, .04f, true)]
    [InlineData(true, .5f, 0f, true)]
    [InlineData(true, 4f, -8f, true)]
    [InlineData(false, 4f, -8f, false)]
    [InlineData(true, float.NaN, 0f, false)]
    [InlineData(true, 0f, float.PositiveInfinity, false)]
    public void GroundedStepsIncludeSlowWalkingAndIgnoreJitter(bool grounded, float x, float z, bool expected)
    {
        Assert.Equal(expected, Listen.Footstep(grounded, x, z));
    }

    [Fact]
    public void FollowAddsTimeToTheOriginalCooldown()
    {
        var clock = new ChefCooldown(7);
        clock.Spend(10);
        clock.Extend(Listen.ExtraCooldown);
        Assert.Equal(30, clock.Remaining(15));
        Assert.True(clock.Ready(45, true));
    }

    [Theory]
    [InlineData(0f, 0f, false)]
    [InlineData(0.499f, 0f, false)]
    [InlineData(0f, -0.5f, false)]
    [InlineData(-0.501f, 0f, true)]
    [InlineData(0f, 1f, true)]
    [InlineData(-0.4f, 0.4f, true)]
    [InlineData(4f, -8f, true)]
    public void OnlyHorizontalMotionAboveHalfAUnitIsAudible(float x, float z, bool expected)
    {
        Assert.Equal(expected, Listen.Audible(x, z));
    }
}
