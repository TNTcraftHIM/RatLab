using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests;

public sealed class MeteredPourTests
{
    private static MeteredPour Running()
    {
        var cup = new MeteredPour();
        Assert.True(cup.Reveal(0, 0));
        Assert.True(cup.ConfirmTap(0, 1, true, 7));
        return cup;
    }

    [Fact]
    public void RequiresACleanRevealAndOneRealTransitionPerHandle()
    {
        var cup = new MeteredPour();
        Assert.False(cup.ConfirmTap(0, 1, true, 7));
        Assert.False(cup.Reveal(-1, 0));
        Assert.False(cup.Reveal(0, 2));
        Assert.False(cup.Advance(100_000));
        Assert.True(cup.Reveal(100_000, 0));
        Assert.False(cup.Reveal(100_000, 0));
        Assert.False(cup.ConfirmTap(100_000, 0, true, null));
        Assert.False(cup.ConfirmTap(100_000, -1, true, 7));
        Assert.False(cup.ConfirmTap(100_000, 3, true, 7));
        Assert.True(cup.ConfirmTap(100_000, 0, true, 7));
        Assert.False(cup.ConfirmTap(101_000, 0, true, 8));
        Assert.False(cup.ConfirmTap(100_999, 0, false, 8));
        Assert.Equal(5, cup.Status);
        Assert.Equal(1, cup.Taps);
        Assert.True(cup.ConfirmTap(117_000, 0, false, null));
        Assert.Equal(7UL, cup.Winner);
    }

    [Theory]
    [InlineData(16_999, 84, false, 84)]
    [InlineData(17_000, 85, true, 117)]
    [InlineData(20_000, 100, true, 117)]
    [InlineData(20_001, 101, false, 0)]
    [InlineData(23_000, 115, false, 0)]
    [InlineData(23_001, 116, false, 0)]
    public void OnlyTheFinalCloseWithinTheExactWindowScores(int milliseconds, int shown, bool done, int final)
    {
        var cup = Running();
        Assert.True(cup.Advance(milliseconds));
        Assert.Equal(shown, cup.Status);
        Assert.False(cup.Done);
        Assert.Equal(shown == 116, cup.Overflow);
        Assert.True(cup.ConfirmTap(milliseconds, 1, false, 9));
        Assert.Equal(final, cup.Status);
        Assert.Equal(done, cup.Done);
        Assert.Equal(done ? 9UL : (ulong?)null, cup.Winner);
        Assert.False(cup.ConfirmTap(milliseconds, 1, false, 7));
        Assert.Equal(0, cup.Taps);
        if (done)
        {
            Assert.False(cup.ConfirmTap(milliseconds + 1, 0, true, 8));
            Assert.False(cup.Advance(long.MaxValue));
            Assert.Equal(117, cup.Status);
            Assert.Equal(9UL, cup.Winner);
        }
    }

    [Fact]
    public void ThreeTapsIntegrateBeforeEachChangeAndChefCreditsTheRemainingOpener()
    {
        var cup = Running();
        Assert.True(cup.ConfirmTap(1000, 0, true, 8));
        Assert.True(cup.ConfirmTap(2000, 2, true, 9));
        Assert.Equal(7, cup.Taps);
        Assert.Equal(15, cup.Status);
        Assert.True(cup.ConfirmTap(7000, 0, false, 8));
        Assert.True(cup.ConfirmTap(7000, 2, false, null));
        Assert.Equal(90, cup.Status);
        Assert.False(cup.Done);
        Assert.True(cup.ConfirmTap(9000, 1, false, null));
        Assert.Equal(100 * 200, cup.Amount);
        Assert.Equal(7UL, cup.Winner);
    }

    [Fact]
    public void LockFreezesFlowAndTheRemainingTwoSecondGracePeriod()
    {
        var cup = Running();
        Assert.True(cup.SetLock(6000, true));
        Assert.False(cup.ConfirmTap(7000, 1, false, null));
        Assert.False(cup.ConfirmTap(8000, 2, true, 7));
        Assert.True(cup.SetLock(16_000, false));
        Assert.Equal(30, cup.Status);
        Assert.True(cup.ConfirmTap(20_000, 1, false, null));
        Assert.Equal(50, cup.Status);
        Assert.True(cup.SetLock(21_500, true));
        Assert.True(cup.SetLock(40_000, false));
        Assert.True(cup.Advance(40_500));
        Assert.Equal(50 * 200, cup.Amount);
        Assert.True(cup.ConfirmTap(41_500, 1, true, 7));
        Assert.Equal(45, cup.Status);
        Assert.True(cup.ConfirmTap(49_500, 1, false, 7));
        Assert.Equal(7UL, cup.Winner);
    }

    [Theory]
    [InlineData(20_001, 0, .2, 17_001)]
    [InlineData(23_000, 0, .2, 20_000)]
    [InlineData(21_500, .9, 1.1, 20_000)]
    [InlineData(21_500, .95, 1.15, 20_750)]
    public void OneDrinkUsesActualGainAndStillRequiresClosing(int ms, double before, double after, int remaining)
    {
        var cup = Running();
        Assert.True(cup.ConfirmSip(ms, 1, before, after));
        Assert.Equal(remaining, cup.Amount);
        Assert.False(cup.Done);
        Assert.True(cup.ConfirmTap(ms, 1, false, 7));
        Assert.Equal(remaining <= 20_000, cup.Done);
    }

    [Fact]
    public void OnlyAnOpenStreamAndIncreasingIntoxicationCanRescueAnOverfullCup()
    {
        var cup = Running();
        Assert.False(cup.ConfirmSip(20_000, 1, 0, .2));
        Assert.False(cup.ConfirmSip(21_000, -1, 0, .2));
        Assert.False(cup.ConfirmSip(21_000, 0, 0, .2));
        Assert.False(cup.ConfirmSip(21_000, 1, 1, 1.2));
        Assert.False(cup.ConfirmSip(21_000, 1, .9, .9));
        Assert.False(cup.ConfirmSip(21_000, 1, .9, .8));
        Assert.False(cup.ConfirmSip(21_000, 1, .9, double.NaN));
        Assert.False(cup.ConfirmSip(21_000, 1, 0, double.PositiveInfinity));
        Assert.True(cup.SetLock(21_000, true));
        Assert.False(cup.ConfirmSip(22_000, 1, .1, .3));
        Assert.True(cup.SetLock(30_000, false));
        Assert.Equal(105, cup.Status);
        Assert.True(cup.ConfirmSip(30_000, 1, .1, .3));
        Assert.False(cup.ConfirmSip(30_000, 1, .3, .5));
        Assert.Equal(90, cup.Status);
    }

    [Fact]
    public void SpillNeedsAllHandlesClosedAndANewAttempt()
    {
        var cup = Running();
        Assert.True(cup.ConfirmTap(0, 0, true, 8));
        Assert.True(cup.Advance(1_000_000_000_000));
        Assert.True(cup.Overflow);
        Assert.False(cup.ConfirmSip(1_000_000_000_000, 1, 0, .2));
        Assert.False(cup.ConfirmTap(1_000_000_000_000, 2, true, 9));
        Assert.True(cup.ConfirmTap(1_000_000_000_000, 0, false, null));
        Assert.True(cup.Overflow);
        Assert.True(cup.ConfirmTap(1_000_000_000_000, 1, false, 9));
        Assert.Equal(0, cup.Status);
        Assert.Null(cup.Winner);
        Assert.True(cup.ConfirmTap(1_000_000_000_001, 2, true, 8));
        Assert.True(cup.ConfirmTap(1_000_000_017_001, 2, false, null));
        Assert.Equal(8UL, cup.Winner);
    }
}
