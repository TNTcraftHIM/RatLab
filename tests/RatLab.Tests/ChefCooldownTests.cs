using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests;

[Collection("Host tuning")]
public class ChefCooldownTests
{
    [Theory]
    [InlineData(7, 30)]
    [InlineData(8, 29)]
    [InlineData(10, 26)]
    [InlineData(12, 23)]
    [InlineData(13, 22)]
    public void AddedAndReducedSecondsShiftTheSameDeadlineAndANewRoundStartsReady(int rats, int primary)
    {
        const double now = 86400.125;
        var clock = new ChefCooldown(rats);
        clock.Spend(now + 1);
        clock.Extend(5);
        Assert.True(clock.Reduce(now + 1, 2));
        Assert.Equal(primary + 3f, clock.Remaining(now + 1));
        Assert.True(new ChefCooldown(rats).Ready(now + 1, true));
    }

    [Theory]
    [InlineData(0, 30f)]
    [InlineData(1, 30f)]
    [InlineData(7, 30f)]
    [InlineData(8, 29f)]
    [InlineData(9, 27f)]
    [InlineData(10, 26f)]
    [InlineData(11, 25f)]
    [InlineData(12, 23f)]
    [InlineData(13, 22f)]
    [InlineData(15, 22f)]
    [InlineData(31, 22f)]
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
    [InlineData(7, 24f)]
    [InlineData(8, 24f)]
    [InlineData(9, 24f)]
    [InlineData(10, 24f)]
    [InlineData(11, 24f)]
    [InlineData(12, 23f)]
    [InlineData(13, 22f)]
    public void HuntDiscountUsesTheRoundedOpeningCooldownAndNeverExtendsIt(int rats, float expected)
    {
        var clock = new ChefCooldown(rats);
        float duration = clock.Duration;
        clock.Spend(10);
        Assert.Equal(expected < duration, clock.Reduce(10, HuntRules.CooldownReduction(duration, 2, 20)));
        Assert.Equal(expected, clock.Remaining(10));
        Assert.True(clock.Ready(10 + expected, true));
        Assert.Equal(duration, clock.Duration);
    }

    [Theory]
    [InlineData(5, 5, 5, 5, 4, 4, 4, 4)]
    [InlineData(30, 30, 29, 27, 26, 25, 23, 22)]
    [InlineData(45, 45, 43, 41, 39, 37, 35, 33)]
    [InlineData(60, 60, 57, 55, 52, 49, 47, 44)]
    [InlineData(120, 120, 115, 109, 104, 99, 93, 88)]
    public void BaseCooldownScalesLinearlyBetweenSevenAndThirteenRats(
        byte baseSeconds, int at7, int at8, int at9, int at10, int at11, int at12, int at13)
    {
        float[] expected = { at7, at8, at9, at10, at11, at12, at13 };
        var previous = Tuning.Current;
        try
        {
            Tuning.Current = previous with { ChefCd = baseSeconds };
            for (int rats = 0; rats <= 31; rats++)
            {
                int clamped = System.Math.Clamp(rats, ChefCooldown.SmallRats, ChefCooldown.LargeRats);
                Assert.Equal(expected[clamped - ChefCooldown.SmallRats], new ChefCooldown(rats).Duration);
                Assert.Equal(expected[clamped - ChefCooldown.SmallRats], ChefCooldown.Scale(baseSeconds, rats));
                // 改通用基准时，内鬼的报点仍按牧羊人自己的基准缩放。
                var report = new ChefCooldown(rats, RecruitedRoleTests.ReportCd.Initial);
                Assert.Equal(ChefCooldown.Scale(45, rats), report.Duration);
            }
        }
        finally
        {
            Tuning.Current = previous;
        }
    }

    [Theory]
    [InlineData(7, 30f)]
    [InlineData(8, 29f)]
    [InlineData(10, 26f)]
    [InlineData(12, 23f)]
    [InlineData(13, 22f)]
    public void SharedChefCooldownFollowsRatCountAndNeedsEmptyHands(int rats, float primary)
    {
        const double now = 86400.125;
        var clock = new ChefCooldown(rats);
        Assert.Equal(primary, clock.Duration);
        clock.Spend(now);
        Assert.Equal(primary, clock.Remaining(now));
        Assert.False(clock.Ready(now + primary - .001, true));
        Assert.False(clock.Ready(now + primary, false));
        Assert.True(clock.Ready(now + primary, true));
    }

    [Fact]
    public void CarryBoostRoundsHalfUpAndNeverDropsBelowThePreviousTiers()
    {
        byte[] expected = { 0, 0, 0, 5, 10, 15, 20, 25, 28, 30, 33, 35 };
        int previous = 0;
        for (int rats = 1; rats <= 31; rats++)
        {
            int old = rats >= 12 ? 35 : rats >= 8 ? 25 : rats >= 6 ? 15 : 0;
            byte boost = ChefCooldown.CarryPercent(rats);
            Assert.Equal(rats <= expected.Length ? expected[rats - 1] : (byte)35, boost);
            Assert.InRange((int)boost, old, 35);
            Assert.InRange(boost - previous, 0, 5);
            previous = boost;
        }
    }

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
    [InlineData(4, 45f)]
    [InlineData(7, 45f)]
    [InlineData(8, 43f)]
    [InlineData(10, 39f)]
    [InlineData(12, 35f)]
    [InlineData(13, 33f)]
    public void MoleReportHasItsOwnDeadlineAndEachReportStartsTheFullCooldown(int rats, float seconds)
    {
        const double now = 86400.125;
        var report = new ChefCooldown(rats, RecruitedRoleTests.ReportCd.Initial);
        var chef = new ChefCooldown(rats);
        Assert.True(report.Ready(now, true));
        report.Spend(now);
        Assert.True(chef.Ready(now, true));
        Assert.Equal(seconds, report.Remaining(now));
        chef.Spend(now);
        Assert.True(chef.Reduce(now, 10));
        Assert.Equal(seconds - 10f, report.Remaining(now + 10));
        Assert.False(report.Ready(now + seconds - .001, true));
        Assert.True(report.Ready(now + seconds, true));
        report.Spend(now + seconds);
        Assert.Equal(seconds, report.Remaining(now + seconds));
    }

    [Theory]
    [InlineData(4, 30f)]
    [InlineData(8, 29f)]
    [InlineData(10, 26f)]
    [InlineData(12, 23f)]
    [InlineData(13, 22f)]
    public void OnlyPositiveReductionsShortenTheCurrentChefCooldown(int rats, float seconds)
    {
        const double now = 86400.125;
        var clock = new ChefCooldown(rats);
        Assert.False(clock.Reduce(now, 10));
        clock.Spend(now);
        Assert.Equal(seconds, clock.Remaining(now));
        Assert.False(clock.Reduce(now + .25, 0));
        Assert.False(clock.Reduce(now + .25, -1));
        Assert.True(clock.Reduce(now + .25, 1));
        Assert.True(clock.Reduce(now + .25, 2.5f));
        Assert.Equal(seconds - 3.75f, clock.Remaining(now + .25));
        double nearEnd = now + seconds - 3.625;
        Assert.Equal(.125f, clock.Remaining(nearEnd));
        Assert.True(clock.Reduce(nearEnd, 5));
        Assert.True(clock.Ready(nearEnd, true));
        Assert.False(clock.Reduce(nearEnd, 1));
        clock.Spend(nearEnd);
        Assert.Equal(seconds, clock.Remaining(nearEnd));
        Assert.False(clock.Reduce(nearEnd + seconds, 2.5f));
    }

    [Theory]
    [InlineData(7, 6.25, 11.875f)]
    [InlineData(8, 6.25, 11.375f)]
    [InlineData(10, 6.25, 9.875f)]
    [InlineData(12, 6.25, 8.375f)]
    [InlineData(13, 6.25, 7.875f)]
    [InlineData(7, 25, 2.5f)]
    [InlineData(7, 30, 0f)]
    [InlineData(8, 29, 0f)]
    [InlineData(12, 23, 0f)]
    [InlineData(12, 30, 0f)]
    public void HalvingTheWaitPreservesFractionsAndLeavesTheNextCastAtFullCost(
        int rats, double elapsed, float remaining)
    {
        const double start = 86400.125;
        var clock = new ChefCooldown(rats);
        clock.Spend(start);
        double now = start + elapsed;
        Assert.Equal(remaining > 0, clock.Reduce(now, clock.Remaining(now) * .5f));
        Assert.Equal(remaining, clock.Remaining(now));
        if (remaining > 0)
            Assert.False(clock.Ready(now + remaining - .001, true));
        Assert.True(clock.Ready(now + remaining, true));
        clock.Spend(now + remaining);
        Assert.Equal(clock.Duration, clock.Remaining(now + remaining));
    }
}
