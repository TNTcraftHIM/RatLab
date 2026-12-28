using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests;

public class HuntRulesTests
{
    [Fact]
    public void HuntDefaultsAndLimitsAreIndependent()
    {
        Assert.Equal(20, Tuning.Defaults.HuntSeconds);
        Assert.Equal(25, Tuning.Defaults.HuntSpeed);
        Assert.Equal(15, Tuning.Defaults.HuntPressure);
        Assert.Equal(31, HuntRules.MaxRats);
        Assert.Equal(3, HuntRules.MaxTier);
    }

    [Theory]
    [InlineData(0, 25, 0, 4f, .8f)]
    [InlineData(1, 30, 15, 4.5f, .77f)]
    [InlineData(2, 35, 30, 5f, .74f)]
    [InlineData(3, 40, 45, 5.5f, .71f)]
    [InlineData(4, 40, 45, 5.5f, .71f)]
    [InlineData(31, 40, 45, 5.5f, .71f)]
    public void BonusesCapAtThreeWithoutChangingThePrisonerCount(int caged, int speed, int pressure, float seconds, float left)
    {
        Assert.Equal(speed, HuntRules.Speed(caged));
        Assert.Equal(pressure, HuntRules.Pressure(caged));
        Assert.Equal(seconds, HuntRules.TrackSeconds(caged));
        Assert.Equal(left, HuntRules.Spend(.8f, .2f, caged), 5);
    }

    [Fact]
    public void ExtraSpendNeverAppliesToRecoveryOrCreatesDebt()
    {
        Assert.Equal(.6f, HuntRules.Spend(.6f, 0, 31));
        Assert.Equal(.6f, HuntRules.Spend(.6f, -.2f, 31));
        Assert.Equal(0f, HuntRules.Spend(.01f, .2f, 31));
    }
}
