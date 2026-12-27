using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests;

public class SwapTests
{
    [Theory]
    [InlineData("  ", "队友")]
    [InlineData(" 小鼠\n二号  ", "小鼠 二号")]
    [InlineData("1234567890🐭123", "1234567890🐭…")]
    public void SwapAnnouncementsFitOneLine(string user, string label) =>
        Assert.Equal(label, SwapRules.DisplayName(user));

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

    [Fact]
    public void ProtectionBlocksBothSidesAgainstAnImmediateRelay()
    {
        var rules = new SwapRules();
        rules.Protect(10, 20, 5);
        Assert.False(rules.Available(10, 5));
        Assert.False(rules.Available(20, 5));
        Assert.True(rules.Available(30, 5));
        Assert.False(rules.Available(20, 7.999f));
        Assert.True(rules.Available(10, 8));
        Assert.True(rules.Available(20, 8));
        rules.Protect(30, 20, 8);
        Assert.True(rules.Available(10, 8));
        Assert.False(rules.Available(20, 8));
        rules.Reset();
        Assert.True(rules.Available(20, 8));
        Assert.True(rules.Available(30, 8));
    }
}
