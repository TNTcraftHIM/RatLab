using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests;

public class ListenTests
{
    [Fact]
    public void TheSameDeadlineDrivesTheWarningAndSampling()
    {
        var clock = new Listen();
        Assert.True(clock.TryBegin(0));
        Assert.Equal(1.8, clock.Until, 5);
        Assert.False(clock.TryResolve(clock.Until - .001));
        Assert.True(clock.Pending);
        Assert.True(clock.TryResolve(clock.Until));
        Assert.Equal(3.3, clock.Until, 5);
        Assert.False(clock.Pending);
        Assert.False(clock.TryResolve(3.3));
    }

    [Fact]
    public void LateResolutionCannotBeOverwrittenByAnotherCast()
    {
        var clock = new Listen();
        Assert.True(clock.TryBegin(0));
        Assert.False(clock.TryBegin(35));
        Assert.Equal(1, clock.Sequence);
        Assert.True(clock.TryResolve(35));
        Assert.Equal(36.5, clock.Until);
        Assert.False(clock.TryResolve(36));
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
            Assert.True(clock.TryResolve(now + 1.8));
        }
    }

    [Fact]
    public void FollowUsesTheFirstHitTimeAndOnlyConsumesOneAdditionalPress()
    {
        var pulse = new Listen();
        Assert.False(pulse.TryBegin(1, true));
        Assert.True(pulse.TryBegin(2));
        Assert.False(pulse.TryBegin(3, true));
        Assert.True(pulse.TryResolve(4));
        Assert.Equal(5.5, pulse.Until);
        Assert.Equal(10, pulse.FollowUntil);
        Assert.False(pulse.CanFollow(10));
        Assert.True(pulse.TryBegin(9.9, true));
        Assert.Equal(10.3, pulse.Until, 5);
        Assert.False(pulse.TryBegin(10, true));
        Assert.True(pulse.TryResolve(10.31));
        Assert.Equal(10.91, pulse.RootUntil, 5);
        Assert.Equal(11.81, pulse.Until, 5);
        Assert.False(pulse.TryBegin(11, true));
        Assert.True(pulse.TryBegin(31));
        Assert.False(pulse.Follow);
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
