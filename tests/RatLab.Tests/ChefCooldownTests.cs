using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests;

public class ChefCooldownTests
{
    [Theory]
    [InlineData(1, 30f)]
    [InlineData(7, 30f)]
    [InlineData(8, 26f)]
    [InlineData(11, 26f)]
    [InlineData(12, 22f)]
    [InlineData(15, 22f)]
    public void OpeningRatCountSetsTheFullRoundPrimaryCooldown(int rats, float seconds)
    {
        var clock = new ChefCooldown(rats);
        Assert.Equal(seconds, clock.Duration);
        Assert.True(clock.Ready(10, true));
        Assert.False(clock.Ready(10, false));
        Assert.Equal(0f, clock.Remaining(10));
        clock.Spend(10);
        Assert.Equal(seconds, clock.Remaining(10));
        Assert.False(clock.Ready(10 + seconds - .01, true));
        Assert.Equal(0f, clock.Remaining(10 + seconds));
        Assert.True(clock.Ready(10 + seconds, true));
        Assert.False(clock.Ready(10 + seconds, false));
    }

    [Theory]
    [InlineData(1, 0)]
    [InlineData(5, 0)]
    [InlineData(6, 15)]
    [InlineData(7, 15)]
    [InlineData(8, 25)]
    [InlineData(11, 25)]
    [InlineData(12, 35)]
    [InlineData(31, 35)]
    public void BothSidesOfEveryCarryTierAreStable(int rats, byte expected) =>
        Assert.Equal(expected, ChefCooldown.CarryPercent(rats));

    [Fact]
    public void LongSessionsPreserveTheCutoffAndANewMatchStartsReady()
    {
        const double now = 86400.123;
        var primary = new ChefCooldown(7);
        primary.Spend(now);
        Assert.False(primary.Ready(now + 29.999, true));
        Assert.True(primary.Ready(now + 30, true));
        Assert.True(new ChefCooldown(7).Ready(now + 1, true));
    }

    [Theory]
    [InlineData(4, 30f)]
    [InlineData(8, 26f)]
    [InlineData(12, 22f)]
    public void MealsOnlyShortenTheCurrentReport(int rats, float seconds)
    {
        const double now = 86400.125;
        var report = new ChefCooldown(rats);
        Assert.False(report.Reduce(now, 10));
        report.Spend(now);
        Assert.Equal(seconds, report.Remaining(now));
        Assert.False(report.Reduce(now + .25, 0));
        Assert.False(report.Reduce(now + .25, -1));
        Assert.True(report.Reduce(now + .25, 1));
        Assert.True(report.Reduce(now + .25, 2.5f));
        Assert.Equal(seconds - 3.75f, report.Remaining(now + .25));
        double lastBite = now + seconds - 3.625;
        Assert.Equal(.125f, report.Remaining(lastBite));
        Assert.True(report.Reduce(lastBite, 5));
        Assert.True(report.Ready(lastBite, true));
        Assert.False(report.Reduce(lastBite, 1));
        report.Spend(lastBite);
        Assert.Equal(seconds, report.Remaining(lastBite));
        Assert.False(report.Reduce(lastBite + seconds, 2.5f));
    }
}
