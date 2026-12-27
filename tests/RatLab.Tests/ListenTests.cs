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
