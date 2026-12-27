using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests;

public class HuntTests
{
    private static Tuning Timed => Tuning.Defaults with { HuntTenths = 5, Track = 7 };

    [Fact]
    public void AimUsesAConsistentSmallConeAndHasAFiniteRange()
    {
        Assert.True(HuntRules.InSight(81f, 1f));
        Assert.False(HuntRules.InSight(81.01f, 1f));
        Assert.False(HuntRules.InSight(1f, -.99f));
        Assert.False(HuntRules.InSight(1f, .98f));
    }

    [Fact]
    public void ZeroFocusImmediatelyTracksTheVisibleTargetAndSurvivesCover()
    {
        var hunt = new HuntRules();
        var tuning = Tuning.Defaults with { HuntTenths = 0, Track = 7 };
        hunt.Begin(243.25, tuning);
        Assert.Equal(2, hunt.Phase);
        Assert.Equal(250.25, hunt.Until);
        Assert.False(hunt.CanBegin);
        Assert.False(hunt.Tick(243.25, true, false));
        Assert.False(hunt.Tick(250.249, true, false));
        Assert.True(hunt.Tick(250.25, true, false));
        Assert.Equal(0, hunt.Phase);
    }

    [Fact]
    public void ImmediateTrackKeepsItsOwnDurationAndEndsWhenTheRatHides()
    {
        var hunt = new HuntRules();
        var tuning = Tuning.Defaults with { HuntTenths = 0, Track = 3 };
        hunt.Begin(1.25, tuning);
        Assert.Equal(4.25, hunt.Until);
        hunt.Begin(1.5, Timed);
        Assert.Equal(2, hunt.Phase);
        Assert.Equal(4.25, hunt.Until);
        Assert.True(hunt.Tick(2, false, false));
        Assert.Equal(3, hunt.Phase);
    }

    [Fact]
    public void OneTenthStillRequiresSightAndRetryUsesTheConfiguredDuration()
    {
        var hunt = new HuntRules();
        var tuning = Tuning.Defaults with { HuntTenths = 1, Track = 4 };
        hunt.Begin(10, tuning);
        Assert.Equal(1, hunt.Phase);
        Assert.Equal(10.1, hunt.Until);
        Assert.False(hunt.Tick(10.099, true, true));
        Assert.True(hunt.Tick(10.1, true, false));
        Assert.True(hunt.CanBegin);
        hunt.Begin(10.1, tuning);
        Assert.False(hunt.Tick(10.199, true, true));
        Assert.True(hunt.Tick(10.2, true, true));
        Assert.Equal(2, hunt.Phase);
        Assert.Equal(14.2, hunt.Until);
    }

    [Fact]
    public void LockRequiresContinuousSightThenSurvivesCoverUntilTheDeadline()
    {
        var hunt = new HuntRules();
        hunt.Begin(0, Timed);
        Assert.False(hunt.Tick(.49, true, true));
        Assert.Equal(1, hunt.Phase);
        Assert.True(hunt.Tick(.5, true, true));
        Assert.Equal(2, hunt.Phase);
        Assert.Equal(7.5, hunt.Until);
        Assert.False(hunt.Tick(7.49, true, false));
        Assert.True(hunt.Tick(7.5, true, false));
        Assert.Equal(0, hunt.Phase);
        Assert.False(hunt.Tick(8, true, true));
    }

    [Fact]
    public void BrokenSightAtConfirmationCannotBecomeATrack()
    {
        var hunt = new HuntRules();
        hunt.Begin(10, Timed);
        Assert.True(hunt.Tick(10.5, true, false));
        Assert.Equal(3, hunt.Phase);
        Assert.True(hunt.CanBegin);
        Assert.False(hunt.Tick(11, true, true));
        Assert.True(hunt.Tick(11.5, true, true));
        Assert.Equal(0, hunt.Phase);
    }

    [Fact]
    public void LostFocusCanRetryImmediatelyWithoutRestartingAnActiveAimOrTrack()
    {
        var hunt = new HuntRules();
        hunt.Begin(10, Timed);
        Assert.False(hunt.CanBegin);
        hunt.Begin(10.1, Timed);
        Assert.Equal(10.5, hunt.Until);
        Assert.True(hunt.Tick(10.25, true, false));
        Assert.True(hunt.CanBegin);
        hunt.Begin(10.25, Timed);
        Assert.Equal(1, hunt.Phase);
        Assert.False(hunt.Tick(10.74, true, true));
        Assert.True(hunt.Tick(10.75, true, true));
        Assert.False(hunt.CanBegin);
        hunt.Begin(11, Timed);
        Assert.Equal(2, hunt.Phase);
        Assert.Equal(17.75, hunt.Until);
    }

    [Theory]
    [InlineData(7, 30f)]
    [InlineData(8, 26f)]
    [InlineData(12, 22f)]
    public void CheckingAimDoesNotSpendTheCooldownUntilConfirmation(int rats, float cooldown)
    {
        var primary = new Listen(rats);
        Assert.False(primary.CanBegin(10f, false));
        Assert.True(primary.CanBegin(10f, true));
        Assert.True(primary.CanBegin(10.25f, true));
        Assert.Equal(0f, primary.Remaining(10.5f));
        Assert.True(primary.TryBegin(10.75f, true, listen: false));
        Assert.Equal(cooldown, primary.Remaining(10.75f));
        Assert.False(primary.Pending);
        Assert.False(primary.CanBegin(10.74f + cooldown, true));
        Assert.True(primary.CanBegin(10.75f + cooldown, true));
    }

    [Theory]
    [InlineData(.4)]
    [InlineData(2)]
    public void HidingOrReachingTheCageBreaksBothStages(double time)
    {
        var hunt = new HuntRules();
        hunt.Begin(0, Timed);
        if (time > .5)
            hunt.Tick(.5, true, true);
        Assert.True(hunt.Tick(time, false, true));
        Assert.Equal(3, hunt.Phase);
        hunt = default;
        Assert.False(hunt.Tick(10, true, true));
        Assert.Equal(0, hunt.Phase);
    }
}
