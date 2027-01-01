using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests;

public sealed class TaskAmountsTests
{
    [Theory]
    [InlineData(2, 3, 4, 3)]
    [InlineData(3, 4, 5, 4)]
    [InlineData(4, 5, 6, 5)]
    public void StockDifficultySetsIndependentTargets(int clog, int sacks, int napkins, int candles)
    {
        // The restaurant has four named sacks. A fifth would only change the hard target.
        for (int found = 0; found <= 6; found++)
            Assert.Equal(System.Math.Min(found, sacks), TaskAmounts.Sacks(clog, found));
        Assert.Equal(napkins, TaskAmounts.Napkins(clog));
        Assert.Equal(candles, TaskAmounts.Candles(clog));
        Assert.True(TaskProgress.ValidMatch(TaskProgress.PackMatch(0, 0, 0, napkins, 0)));
        Assert.True(TaskProgress.ValidMatch(TaskProgress.PackMatch(0, 0, 0, 0, 0, 2 * candles)));
    }
}
