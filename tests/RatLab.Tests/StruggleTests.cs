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
