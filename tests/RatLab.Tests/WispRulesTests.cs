using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests;

[Collection("Host tuning")]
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
        Assert.Equal(expected, WispRules.Opacity(speed, true, false, 1f), 5);

    [Theory]
    [InlineData(0f, true, true, 1f, 0f)]
    [InlineData(.01f, true, true, .001f, 0f)]
    [InlineData(.05f, true, true, .5f, 0f)]
    [InlineData(.06f, true, true, .5f, .136f)]
    [InlineData(.75f, true, true, .5f, .55f)]
    [InlineData(0f, false, true, .5f, .1f)]
    [InlineData(0f, true, false, .5f, .1f)]
    [InlineData(0f, true, true, 0f, .1f)]
    [InlineData(0f, true, true, -.01f, .1f)]
    [InlineData(0f, true, true, float.NaN, .1f)]
    public void TheDefaultFloorRequiresAStationaryGroundedSprintWithStaminaToHideCompletely(
        float speed, bool grounded, bool sprinting, float stamina, float expected) =>
        Assert.Equal(expected, WispRules.Opacity(speed, grounded, sprinting, stamina), 5);

    [Theory]
    [InlineData(0, 5)]
    [InlineData(60, 40)]
    [InlineData(25, 17)]
    public void HostVisibilityAndSpeedPreserveSprintAndRescueRules(byte opacity, byte speed)
    {
        var previous = Tuning.Current;
        try
        {
            Tuning.Current.WispOpacity = opacity;
            Tuning.Current.WispFullTenths = speed;
            float floor = opacity / 100f;
            float full = speed / 10f;
            float halfway = (1f + floor) / 2;
            Assert.Equal(floor, WispRules.Opacity(0f, true, false, 0f));
            Assert.Equal(halfway, WispRules.Opacity(full / 2, true, true, 1f), 5);
            Assert.Equal(1f, WispRules.Opacity(full, true, false, 0f));
            Assert.Equal(halfway, WispRules.Step(1f, floor, .2f), 5);
            Assert.Equal(halfway, WispRules.Step(floor, 1f, .075f), 5);

            float hidden = WispRules.Opacity(.05f, true, true, 1f);
            Assert.Equal(0f, hidden);
            float rescuing = WispRules.WithProgress(hidden, .64f);
            Assert.Equal(.8f, rescuing, 5);
            Assert.Equal(halfway, WispRules.WithProgress(halfway, .16f));
            Assert.Equal(0f, WispRules.Step(rescuing, hidden, 1f));
            Assert.Equal(floor, WispRules.Step(hidden, floor, 1f));
        }
        finally
        {
            Tuning.Current = previous;
        }
    }

    [Theory]
    [InlineData(-.01f)]
    [InlineData(float.NegativeInfinity)]
    [InlineData(float.PositiveInfinity)]
    [InlineData(float.NaN)]
    public void InvalidSpeedLeavesTheRatFullyVisible(float speed) =>
        Assert.Equal(1f, WispRules.Opacity(speed, true, true, 1f));

    [Theory]
    [InlineData(0f, 0f, 0f)]
    [InlineData(.1f, 0f, .1f)]
    [InlineData(.1f, .04f, .2f)]
    [InlineData(0f, .25f, .5f)]
    [InlineData(.55f, .25f, .55f)]
    [InlineData(.55f, .5f, .70710678f)]
    [InlineData(0f, .75f, .8660254f)]
    [InlineData(.9f, .75f, .9f)]
    [InlineData(1f, .25f, 1f)]
    [InlineData(0f, 1f, 1f)]
    public void RescueVisibilityUsesTheHigherOfCurrentOpacityAndSquareRootOfProgress(
        float opacity, float progress, float expected) =>
        Assert.Equal(expected, WispRules.WithProgress(opacity, progress), 5);

    [Theory]
    [InlineData(-.01f)]
    [InlineData(1.01f)]
    [InlineData(float.NegativeInfinity)]
    [InlineData(float.PositiveInfinity)]
    [InlineData(float.NaN)]
    public void InvalidRescueProgressFullyRevealsEvenAHiddenRat(float progress) =>
        Assert.Equal(1f, WispRules.WithProgress(0f, progress));

    [Fact]
    public void CancellingARescueRestoresTheSprintFadeAndReleasingSprintReturnsToTenPercent()
    {
        float hidden = WispRules.Opacity(0f, true, true, .5f);
        float rescuing = WispRules.WithProgress(hidden, .36f);
        Assert.Equal(.6f, WispRules.Step(rescuing, hidden, 0f));
        Assert.Equal(.375f, WispRules.Step(rescuing, hidden, .1f), 5);
        Assert.Equal(0f, WispRules.Step(rescuing, hidden, .4f));
        Assert.Equal(.1f, WispRules.Step(hidden, WispRules.Opacity(0f, true, false, .5f), .1f));
    }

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
