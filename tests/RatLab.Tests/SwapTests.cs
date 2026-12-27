using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests;

public class SwapTests
{
    [Fact]
    public void AFullMeterPaysOnlyFifteenPointsAndTheBoundaryIsInclusive()
    {
        Assert.False(SwapRules.CanPay(.149f));
        Assert.True(SwapRules.CanPay(.15f));
        Assert.Equal(.85f, 1f - SwapRules.Cost);
    }

    [Theory]
    [InlineData(false, false, true)]
    [InlineData(false, true, true)]
    [InlineData(true, false, true)]
    [InlineData(true, true, false)]
    public void ATradeCanCrossTheCageInEitherDirection(bool casterInside, bool targetInside, bool expected)
    {
        Assert.Equal(expected, SwapRules.CanTrade(casterInside, targetInside, 4f));
        Assert.False(SwapRules.CanTrade(casterInside, targetInside, 0f));
    }
}
