using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests;

[Collection("Host tuning")]
public class HuntRulesTests
{
    [Fact]
    public void HuntDefaultsAndLimitsAreIndependent()
    {
        Assert.Equal(20, Tuning.Defaults.HuntSeconds);
        Assert.Equal(25, Tuning.Defaults.HuntSpeed);
        Assert.Equal(15, Tuning.Defaults.HuntPressure);
        Assert.Equal(15, HuntRules.InjuryPressure);
        Assert.Equal(31, HuntRules.MaxRats);
        Assert.Equal(3, HuntRules.MaxTier);
    }

    [Theory]
    [InlineData(0, 25, 0, 4f, .8f)]
    [InlineData(1, 40, 15, 7f, .77f)]
    [InlineData(2, 40, 30, 7.5f, .74f)]
    [InlineData(3, 40, 45, 8f, .71f)]
    [InlineData(4, 40, 45, 8f, .71f)]
    [InlineData(31, 40, 45, 8f, .71f)]
    public void BonusesCapAtThreeWithoutChangingThePrisonerCount(int caged, int speed, int pressure, float seconds, float left)
    {
        Assert.Equal(speed, HuntRules.Speed(caged));
        Assert.Equal(pressure, HuntRules.Pressure(caged));
        Assert.Equal(seconds, HuntRules.TrackSeconds(caged));
        Assert.True(seconds <= TrailRules.History);
        Assert.Equal(caged >= 3, HuntRules.Silent(caged));
        Assert.Equal(left, HuntRules.Spend(.8f, .2f, caged), 5);
        Assert.Equal(left - .03f, HuntRules.Spend(.8f, .2f, caged, injured: true), 5);
    }

    [Theory]
    [InlineData(0, 30, 30)]
    [InlineData(1, 30, 30)]
    [InlineData(2, 30, 24)]
    [InlineData(3, 26, 24)]
    [InlineData(31, 22, 22)]
    [InlineData(2, 24, 24)]
    [InlineData(2, 40, 30)]
    public void CooldownReductionNeverExtendsAnAlreadyShortCooldown(int tier, float duration, float expected)
    {
        Assert.Equal(expected, duration - HuntRules.CooldownReduction(duration, tier));
    }

    [Fact]
    public void ShortHuntsAndCustomPressureLeaveInjuryIndependent()
    {
        var previous = Tuning.Current;
        try
        {
            Tuning.Current = previous with { HuntSeconds = 10, HuntSpeed = 5, HuntPressure = 0 };
            Assert.Equal(7.5f, HuntRules.CooldownReduction(30, 2));
            Assert.Equal(20, HuntRules.Speed(1));
            Assert.Equal(20, HuntRules.Speed(31));
            Assert.Equal(.8f, HuntRules.Spend(.8f, .2f, 3));
            Assert.Equal(.77f, HuntRules.Spend(.8f, .2f, 3, injured: true), 5);
        }
        finally
        {
            Tuning.Current = previous;
        }
    }

    [Fact]
    public void ExtraSpendNeverAppliesToRecoveryOrCreatesDebt()
    {
        Assert.Equal(.6f, HuntRules.Spend(.6f, 0, 31));
        Assert.Equal(.6f, HuntRules.Spend(.6f, -.2f, 31));
        Assert.Equal(0f, HuntRules.Spend(.01f, .2f, 31));
        Assert.Equal(.6f, HuntRules.Spend(.6f, 0, 3, injured: true));
        Assert.Equal(.6f, HuntRules.Spend(.6f, -.2f, 3, injured: true));
        Assert.Equal(0f, HuntRules.Spend(.01f, .2f, 0, injured: true));
    }
}
