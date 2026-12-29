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

    [Theory]
    [InlineData(.1f, 1f, .025f, .25f)]
    [InlineData(.1f, 1f, .075f, .55f)]
    [InlineData(.1f, 1f, .15f, 1f)]
    [InlineData(1f, .1f, .1f, .775f)]
    [InlineData(1f, .1f, .2f, .55f)]
    [InlineData(1f, .1f, .4f, .1f)]
    [InlineData(.45f, .55f, .3f, .55f)]
    [InlineData(.8f, .55f, .4f, .55f)]
    [InlineData(.2f, 1f, 0f, .2f)]
    [InlineData(.3f, .1f, 2f, .1f)]
    public void AFullRevealTakes150MsAndAFadeTakes400MsWithoutPassingTheTarget(
        float current, float target, float elapsed, float expected) =>
        Assert.Equal(expected, WispRules.Step(current, target, elapsed), 5);

    [Fact]
    public void AShortMovementAndAnAbruptStopReverseFromTheDisplayedOpacity()
    {
        float opacity = WispRules.Step(.1f, 1f, .05f);
        Assert.Equal(.4f, opacity, 5);
        Assert.Equal(opacity, WispRules.Step(opacity, .1f, 0));
        opacity = WispRules.Step(opacity, .1f, .04f);
        Assert.Equal(.31f, opacity, 5);
        opacity = WispRules.Step(opacity, 1f, .02f);
        Assert.Equal(.43f, opacity, 5);
        Assert.Equal(.1f, WispRules.Step(opacity, .1f, .2f), 5);
    }
}
