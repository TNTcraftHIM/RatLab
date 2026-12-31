using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests;

[Collection("Host tuning")]
public class ListenTests
{
    private static readonly ListenTimings DefaultTimings = new(
        windup: .5f, scanSeconds: 2.5f, followWindow: 6f, followWindup: .4f, rootSeconds: 1.2f, markerSeconds: 1.5f);

    [Theory]
    [InlineData(5, 5, 1, 2, 1, 0, 1, 2, 1.2, 1.3, 30)]
    [InlineData(18, 15, 6, 4, 6, 5, 3.3, 9.3, 3.7, 4.3, 35)]
    [InlineData(5, 15, 6, 4, 6, 5, 2, 8, 2.4, 3, 35)]
    [InlineData(5, 25, 6, 4, 12, 5, 3, 9, 3.4, 4.6, 35)]
    [InlineData(5, 40, 15, 20, 30, 30, 4.5, 19.5, 6.5, 9.5, 60)]
    public void HostLimitsControlTheScanFollowUpRootAndCooldown(byte warning, byte scan, byte follow, byte cast, byte root,
        byte extra, double scanEnd, double followEnd, double castEnd, double rootEnd, float cooldown)
    {
        var timings = new ListenTimings(warning / 10f, scan / 10f, follow, cast / 10f, root / 10f, 1.5f);
        var pulse = new Listen(timings);
        var clock = new ChefCooldown(7);
        Assert.True(pulse.TryBegin(0));
        clock.Spend(0);
        Assert.True(pulse.Advance(pulse.Until));
        Assert.Equal(scanEnd, pulse.Until, 5);
        Assert.False(pulse.TryFollow(scanEnd - .001, hit: false));
        Assert.True(pulse.CanFollow(scanEnd - .001, hit: true));
        Assert.True(pulse.Advance(pulse.Until));
        Assert.Equal(followEnd, pulse.FollowUntil, 5);
        Assert.False(pulse.CanFollow(pulse.FollowUntil, hit: true));
        Assert.True(pulse.TryFollow(scanEnd, hit: true));
        clock.Extend(extra);
        Assert.Equal(cooldown, clock.Remaining(0));
        Assert.Equal(castEnd, pulse.Until, 5);
        Assert.False(pulse.Advance(castEnd - .001));
        Assert.True(pulse.Advance(pulse.Until));
        Assert.Equal(rootEnd, pulse.Feedback(false, true).Until, 5);
        Assert.Equal(castEnd + 1.5, pulse.Feedback(true, true).Until, 5);
        Assert.False(pulse.Expired(System.Math.Min(pulse.RootUntil, pulse.Until), true));
        Assert.True(pulse.Expired(System.Math.Max(pulse.RootUntil, pulse.Until), true));
    }

    [Fact]
    public void ListenUsesOnlyTheTimingsPassedAtStart()
    {
        var previous = Tuning.Current;
        try
        {
            Tuning.Current = previous with
            {
                WarningTenths = 30,
                ListenScanTenths = 40,
                ListenFollow = 15,
                ListenCastTenths = 20,
                ListenRootTenths = 30,
                EchoTenths = 100
            };
            var pulse = new Listen(new ListenTimings(.4f, 1.2f, 3f, .3f, .8f, 2f));
            Assert.True(pulse.TryBegin(10));
            Assert.Equal(10.4, pulse.Until, 5);
            Assert.True(pulse.Advance(pulse.Until));
            Assert.Equal(11.6, pulse.Until, 5);
            Assert.Equal(14.6, pulse.FollowUntil, 5);
            Assert.True(pulse.TryFollow(12, hit: true));
            Assert.Equal(12.3, pulse.Until, 5);
            Assert.True(pulse.Advance(pulse.Until));
            Assert.Equal(13.1, pulse.RootUntil, 5);
            Assert.Equal(14.3, pulse.Until, 5);
        }
        finally
        {
            Tuning.Current = previous;
        }
    }

    [Fact]
    public void OnlyTheScanBetweenWarningAndFollowUpListensForSteps()
    {
        var clock = new Listen(DefaultTimings);
        Assert.True(clock.TryBegin(0));
        Assert.Equal(.5, clock.Until);
        Assert.False(clock.Advance(.499));
        Assert.Equal((Cue.Windup, clock.Until), clock.Feedback(false, false));
        Assert.True(clock.Advance(.5));
        Assert.True(clock.Pending);
        Assert.Equal(3, clock.Until);
        Assert.Equal((Cue.Listening, clock.Until), clock.Feedback(false, false));
        Assert.Equal((Cue.Detected, clock.FollowUntil), clock.Feedback(false, true));
        Assert.Equal((Cue.Listening, clock.Until), clock.Feedback(true, false));
        Assert.Equal((Cue.Heard, clock.FollowUntil), clock.Feedback(true, true));
        Assert.False(clock.Advance(2.999));
        Assert.False(clock.TryFollow(2.999, hit: false));
        Assert.Equal(Cue.Listening, clock.Stage);
        Assert.True(clock.CanFollow(2.999, hit: true));
        Assert.False(clock.TryBegin(2.999));
        Assert.True(clock.Advance(3));
        Assert.False(clock.Pending);
        Assert.False(clock.Advance(3));
        Assert.Equal(4.5, clock.Until);
        Assert.Equal(9, clock.FollowUntil);
        Assert.Equal((Cue.Heard, clock.FollowUntil), clock.Feedback(true, true));
        Assert.Equal((Cue.Detected, clock.FollowUntil), clock.Feedback(false, true));
        Assert.Equal((Cue.Quiet, clock.Until), clock.Feedback(false, false));
        Assert.Equal((Cue.Miss, clock.Until), clock.Feedback(true, false));
        Assert.True(clock.Expired(clock.Until, false));
        Assert.False(clock.Expired(clock.Until, true));
        Assert.True(clock.Expired(clock.FollowUntil, true));
    }

    [Fact]
    public void NoFootstepMeansNoFollowUpEvenDuringTheExtraSixSeconds()
    {
        var pulse = new Listen(DefaultTimings);
        Assert.True(pulse.TryBegin(0));
        Assert.False(pulse.TryFollow(.499, hit: false));
        Assert.True(pulse.Advance(.5));
        Assert.False(pulse.TryFollow(.5, hit: false));
        Assert.Equal((Cue.Listening, 3d), pulse.Feedback(true, false));
        Assert.True(pulse.Advance(3));
        Assert.Equal((Cue.Miss, 4.5d), pulse.Feedback(true, false));
        Assert.False(pulse.TryFollow(3, hit: false));
        Assert.False(pulse.TryFollow(8.999, hit: false));
        Assert.False(pulse.Follow);
        Assert.Equal(1, pulse.Sequence);
    }

    [Theory]
    [InlineData(.5)]
    [InlineData(1.75)]
    [InlineData(2.999)]
    public void AnImmediateFollowUpReplacesTheScanAndUsesItsOwnWindup(double press)
    {
        var pulse = new Listen(DefaultTimings);
        Assert.True(pulse.TryBegin(0));
        Assert.True(pulse.Advance(.5));
        Assert.Equal((Cue.Heard, 9d), pulse.Feedback(true, true));
        Assert.Equal((Cue.Detected, 9d), pulse.Feedback(false, true));
        Assert.Equal((Cue.Listening, 3d), pulse.Feedback(false, false));
        Assert.False(pulse.TryBegin(press));
        Assert.True(pulse.TryFollow(press, hit: true));
        Assert.False(pulse.TryFollow(press, hit: true));
        Assert.Equal(2, pulse.Sequence);
        Assert.Equal(0, pulse.FollowUntil);

        double impact = pulse.Until;
        Assert.Equal(press + .4, impact, 5);
        Assert.Equal((Cue.FollowWindup, impact), pulse.Feedback(true, false));
        Assert.Equal((Cue.FollowWindup, impact), pulse.Feedback(false, false));
        Assert.False(pulse.Advance(impact - .001));
        Assert.Equal(0, pulse.RootUntil);
        Assert.True(pulse.Advance(impact));
        Assert.Equal(Cue.None, pulse.Stage);
        Assert.Equal(impact + 1.2, pulse.RootUntil, 5);
        Assert.Equal((Cue.Rooted, pulse.RootUntil), pulse.Feedback(false, true));
        Assert.Equal((Cue.Quiet, pulse.Until), pulse.Feedback(false, false));
        Assert.Equal((Cue.Miss, pulse.Until), pulse.Feedback(true, false));
        Assert.False(pulse.Advance(System.Math.Max(3, impact)));
        Assert.False(pulse.TryFollow(8.999, hit: true));
        Assert.Equal(2, pulse.Sequence);
    }

    [Fact]
    public void ReplacingTheListenerCancelsThePulseWithoutReusingItsSequence()
    {
        var clock = new Listen(DefaultTimings);
        Assert.True(clock.TryBegin(0));
        Assert.True(clock.Advance(.5));
        clock.Cancel();
        Assert.False(clock.Pending);
        Assert.False(clock.Advance(3));
        Assert.False(clock.TryFollow(4, hit: true));
        Assert.True(clock.TryBegin(30));
        Assert.Equal(2, clock.Sequence);
        Assert.True(clock.Advance(30.5));
        Assert.True(clock.Advance(33));
        Assert.True(clock.TryFollow(34, hit: true));
        clock.Cancel();
        Assert.True(clock.Follow);
        Assert.False(clock.Advance(34.5));
        Assert.Equal(0, clock.RootUntil);
    }

    [Fact]
    public void AStallAcrossTheEntireScanCannotReopenOrExtendIt()
    {
        var clock = new Listen(DefaultTimings);
        Assert.True(clock.TryBegin(0));
        Assert.False(clock.TryBegin(35));
        Assert.Equal(1, clock.Sequence);
        Assert.True(clock.Advance(35));
        Assert.Equal(Cue.None, clock.Stage);
        Assert.Equal(4.5, clock.Until);
        Assert.True(clock.Expired(35, false));
        Assert.False(clock.CanFollow(35, hit: true));
        Assert.False(clock.Advance(36));
        Assert.True(clock.TryBegin(37));
    }

    [Fact]
    public void CanRepeatThroughoutLongRounds()
    {
        var clock = new Listen(DefaultTimings);
        for (int cast = 0; cast < 20; cast++)
        {
            double now = cast * 30;
            Assert.True(clock.TryBegin(now));
            Assert.Equal(cast + 1, clock.Sequence);
            Assert.True(clock.Pending);
            Assert.True(clock.Advance(now + .5));
            Assert.Equal(Cue.Listening, clock.Stage);
            Assert.True(clock.Advance(now + 3));
            Assert.Equal(Cue.None, clock.Stage);
        }
    }

    [Fact]
    public void FollowKeepsTheOriginalCutoffAndOnlyConsumesOneAdditionalPress()
    {
        var pulse = new Listen(DefaultTimings);
        Assert.False(pulse.TryFollow(1, hit: true));
        Assert.True(pulse.TryBegin(2));
        Assert.False(pulse.TryFollow(2.25, hit: true));
        Assert.True(pulse.Advance(2.5));
        Assert.Equal(5, pulse.Until);
        Assert.True(pulse.CanFollow(4.999, hit: true));
        Assert.True(pulse.Advance(5));
        Assert.False(pulse.TryFollow(5, hit: false));
        Assert.True(pulse.CanFollow(5, hit: true));
        Assert.Equal(11, pulse.FollowUntil);
        Assert.False(pulse.TryFollow(pulse.FollowUntil, hit: true));
        Assert.True(pulse.TryFollow(10.9, hit: true));
        Assert.Equal(2, pulse.Sequence);
        Assert.Equal(Cue.FollowWindup, pulse.Stage);
        Assert.Equal(11.3, pulse.Until, 5);
        Assert.False(pulse.TryFollow(11, hit: true));
        Assert.False(pulse.Advance(11.29));
        Assert.True(pulse.Advance(11.31));
        Assert.Equal(12.51, pulse.RootUntil, 5);
        Assert.Equal(12.81, pulse.Until, 5);
        Assert.Equal((Cue.Rooted, pulse.Until), pulse.Feedback(true, true));
        Assert.Equal((Cue.Rooted, pulse.RootUntil), pulse.Feedback(false, true));
        Assert.False(pulse.Expired(pulse.RootUntil, true));
        Assert.True(pulse.Expired(pulse.Until, true));
        Assert.False(pulse.TryFollow(12, hit: true));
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
        clock.Extend(5f);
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
