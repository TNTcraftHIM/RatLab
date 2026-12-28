using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests;

public class StruggleTests
{
    [Fact]
    public void TwentyDefaultTugsSpendTheReserveOnePaymentAtATime()
    {
        var bar = new Struggle();
        Assert.Equal(20, Struggle.Required);
        Assert.Equal(100, Struggle.Required * Tuning.Defaults.PullCost);
        for (int tug = 1; tug <= 20; tug++)
        {
            Assert.Equal(tug == 20, bar.RecordTug(8));
            Assert.Equal(tug, bar.Count(8));
        }
    }

    [Theory]
    [InlineData(20, 5, 0, 100)]
    [InlineData(20, 5, 19, 5)]
    [InlineData(20, 6, 2, 108)]
    [InlineData(3, 7, 3, 0)]
    [InlineData(3, 7, 4, 0)]
    [InlineData(30, 20, 0, 600)]
    public void CostCountsOnlyUnpaidTugs(byte required, byte cost, int pulls, int expected)
    {
        var settings = Tuning.Defaults with { StrongTugs = required, PullCost = cost };
        Assert.Equal(expected, Struggle.PowerNeeded(settings, pulls));
    }

    [Fact]
    public void AChangedHolderCannotInheritOrRecoverThePreviousGrip()
    {
        var bar = new Struggle();
        for (int i = 0; i < 19; i++)
            Assert.False(bar.RecordTug(8));
        Assert.Equal(19, bar.Count(8));
        Assert.Equal(0, bar.Count(9));
        Assert.False(bar.RecordTug(9));
        Assert.Equal(1, bar.Count(9));
        Assert.Equal(0, bar.Count(8));
        Assert.False(bar.RecordTug(8));
        Assert.Equal(1, bar.Count(8));
    }
}
