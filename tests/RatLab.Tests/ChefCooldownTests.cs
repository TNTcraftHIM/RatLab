using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests;

[Collection("Host tuning")]
public class ChefCooldownTests
{
    [Theory]
    [InlineData(7, 90, 30)]
    [InlineData(8, 30, 29)]
    [InlineData(10, 30, 26)]
    [InlineData(12, 180, 23)]
    [InlineData(13, 180, 22)]
    public void GunRecallAndDuelHaveIndependentDeadlinesAndBothResetOnANewRound(int rats, byte recall, int primary)
    {
        const double now = 86400.125;
        var previous = Tuning.Current;
        try
        {
            Tuning.Current.GunRecallCd = recall;
            var clock = new ChefCooldown(rats);
            Assert.Equal(0d, clock.GunRecallUntil);
            clock.SpendGunRecall(now);
            Assert.True(clock.Ready(now, true));
            Assert.Equal(now + recall, clock.GunRecallUntil);
            clock.Spend(now + 1);
            clock.Extend(5);
            Assert.True(clock.Reduce(now + 1, 2));
            Assert.Equal(primary + 3f, clock.Remaining(now + 1));
            Assert.Equal(now + recall, clock.GunRecallUntil);

            clock.Spend(now + recall - 1);
            clock.SpendGunRecall(now + recall);
            Assert.Equal(now + 2 * recall, clock.GunRecallUntil);
            Assert.Equal(primary - 1f, clock.Remaining(now + recall));
            var fresh = new ChefCooldown(rats);
            Assert.True(fresh.Ready(now + recall, true));
            Assert.Equal(0d, fresh.GunRecallUntil);
        }
        finally
        {
            Tuning.Current = previous;
        }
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
        float duration = clock.DurationFor(ChefStyle.Hunter);
        clock.Spend(10, ChefStyle.Hunter);
        Assert.Equal(expected < duration, clock.Reduce(10, HuntRules.CooldownReduction(duration, 2, 20)));
        Assert.Equal(expected, clock.Remaining(10));
        Assert.True(clock.Ready(10 + expected, true));
        Assert.Equal(duration, clock.DurationFor(ChefStyle.Hunter));
    }

    [Theory]
    [InlineData(5, 43, 82, 120, 82, 43, 5)]
    [InlineData(120, 82, 43, 5, 43, 82, 120)]
    [InlineData(22, 23, 25, 26, 27, 29, 30)]
    [InlineData(30, 30, 30, 30, 31, 31, 32)]
    public void CustomSettingsKeepBothSlopesAndStopAtTheEndpoints(
        byte at7, int at8, int at9, byte at10, int at11, int at12, byte at13)
    {
        float[] expected = { at7, at8, at9, at10, at11, at12, at13 };
        var previous = Tuning.Current;
        try
        {
            Tuning.Current = previous with { ChefCd = at7, ChefMidCd = at10, ChefLargeCd = at13 };
            for (int rats = 1; rats <= 31; rats++)
                Assert.Equal(expected[System.Math.Clamp(rats, 7, 13) - 7], new ChefCooldown(rats).Duration);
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
    public void GuessingTimeCountsTowardTheGamblersPersonalCooldown(int rats, float primary)
    {
        const double now = 86400.125;
        var previous = Tuning.Current;
        try
        {
            var defaults = new ChefCooldown(rats);
            defaults.Spend(now, ChefStyle.Gambler);
            Assert.Equal(30f, defaults.Remaining(now));
            Assert.Equal(24f, defaults.Remaining(now + Tuning.Current.GambleSeconds));

            Tuning.Current.GambleCooldown = 47;
            Tuning.Current.GambleSeconds = 5;
            var clock = new ChefCooldown(rats);
            Assert.Equal(primary, clock.DurationFor(ChefStyle.Gunslinger));
            Assert.Equal(primary, clock.DurationFor(ChefStyle.Exile));
            Assert.Equal(47f, clock.DurationFor(ChefStyle.Gambler));
            clock.Spend(now, ChefStyle.Gambler);
            Assert.Equal(42f, clock.Remaining(now + Tuning.Current.GambleSeconds));
            Assert.False(clock.Ready(now + 46.999, true));
            Assert.False(clock.Ready(now + 47, false));
            Assert.True(clock.Ready(now + 47, true));
            clock.Spend(now + 47, ChefStyle.Exile);
            Assert.Equal(primary, clock.Remaining(now + 47));
        }
        finally
        {
            Tuning.Current = previous;
        }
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
    [InlineData(4, 30f)]
    [InlineData(8, 29f)]
    [InlineData(10, 26f)]
    [InlineData(12, 23f)]
    [InlineData(13, 22f)]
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
        clock.Spend(start, ChefStyle.Gunslinger);
        double now = start + elapsed;
        Assert.Equal(remaining > 0, clock.Halve(now));
        Assert.Equal(remaining, clock.Remaining(now));
        if (remaining > 0)
            Assert.False(clock.Ready(now + remaining - .001, true));
        Assert.True(clock.Ready(now + remaining, true));
        clock.Spend(now + remaining, ChefStyle.Gunslinger);
        Assert.Equal(clock.Duration, clock.Remaining(now + remaining));
    }
}
