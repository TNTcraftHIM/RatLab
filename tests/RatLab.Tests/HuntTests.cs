using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests;

public class HuntTests
{
    [Fact]
    public void AimUsesAConsistentSmallConeAndHasAFiniteRange()
    {
        Assert.True(HuntRules.InSight(81f, 1f));
        Assert.False(HuntRules.InSight(81.01f, 1f));
        Assert.False(HuntRules.InSight(1f, -.99f));
        Assert.False(HuntRules.InSight(1f, .98f));
    }

    [Fact]
    public void LockRequiresContinuousSightThenSurvivesCoverUntilTheDeadline()
    {
        var hunt = new HuntRules();
        hunt.Begin(0);
        Assert.False(hunt.Tick(.69, true, true));
        Assert.Equal(1, hunt.Phase);
        Assert.True(hunt.Tick(.7, true, true));
        Assert.Equal(2, hunt.Phase);
        Assert.Equal(5.7, hunt.Until);
        Assert.False(hunt.Tick(5.69, true, false));
        Assert.True(hunt.Tick(5.7, true, false));
        Assert.Equal(0, hunt.Phase);
        Assert.False(hunt.Tick(6, true, true));
    }

    [Fact]
    public void BrokenSightAtConfirmationCannotBecomeATrack()
    {
        var hunt = new HuntRules();
        hunt.Begin(10);
        Assert.True(hunt.Tick(10.7, true, false));
        Assert.Equal(3, hunt.Phase);
        Assert.False(hunt.Tick(11, true, true));
        Assert.True(hunt.Tick(11.7, true, true));
        Assert.Equal(0, hunt.Phase);
    }

    [Theory]
    [InlineData(.4)]
    [InlineData(2)]
    public void HidingOrReachingTheCageBreaksBothStages(double time)
    {
        var hunt = new HuntRules();
        hunt.Begin(0);
        if (time > .7)
            hunt.Tick(.7, true, true);
        Assert.True(hunt.Tick(time, false, true));
        Assert.Equal(3, hunt.Phase);
        hunt = default;
        Assert.False(hunt.Tick(10, true, true));
        Assert.Equal(0, hunt.Phase);
    }
}
