using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests;

public sealed class TaskAmountsTests
{
    [Theory]
    [InlineData(2, 2, 4, 3)]
    [InlineData(3, 3, 5, 4)]
    [InlineData(4, 4, 6, 5)]
    public void StockDifficultySetsIndependentTargets(int clog, int sacks, int napkins, int candles)
    {
        // Fewer usable sacks lower the target. Extra sacks never raise it above the difficulty.
        for (int found = 0; found <= 6; found++)
            Assert.Equal(System.Math.Min(found, sacks), TaskAmounts.Sacks(clog, found));
        Assert.Equal(napkins, TaskAmounts.Napkins(clog));
        Assert.Equal(candles, TaskAmounts.Candles(clog));
        Assert.True(TaskProgress.ValidMatch(TaskProgress.PackMatch(0, 0, 0, napkins, 0)));
        Assert.True(TaskProgress.ValidMatch(TaskProgress.PackMatch(0, 0, 0, 0, 0, 2 * candles)));
    }
}
