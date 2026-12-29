using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests;

public class WispRulesTests
{
    [Theory]
    [InlineData(0f, .1f)]
    [InlineData(.15f, .19f)]
    [InlineData(.75f, .55f)]
    [InlineData(1.35f, .91f)]
    [InlineData(1.5f, 1f)]
    [InlineData(3f, 1f)]
    public void MovementLinearlyRevealsTheRatUpToWalkingSpeed(float speed, float expected) =>
        Assert.Equal(expected, WispRules.Opacity(speed), 5);

    [Theory]
    [InlineData(-.01f)]
    [InlineData(float.NegativeInfinity)]
    [InlineData(float.PositiveInfinity)]
    [InlineData(float.NaN)]
    public void InvalidSpeedLeavesTheRatFullyVisible(float speed) =>
        Assert.Equal(1f, WispRules.Opacity(speed));
}
