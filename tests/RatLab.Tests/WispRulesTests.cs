using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests;

[Collection("Host tuning")]
public class WispRulesTests
{
    // 原版每步推力 0.42 和阻力 0.8 推出的冲刺速度。
    private const float Sprint = 1.68f;

    private static float Seen(float speed, float? progress = null, float still = 0f) =>
        WispRules.Opacity(WispRules.Strength(speed, Sprint, progress), WispRules.Standing(still));

    [Theory]
    [InlineData(0f, .10f)]
    [InlineData(.6f, .16f)]
    [InlineData(1.2f, .44f)]
    [InlineData(1.68f, 1f)]
    [InlineData(5f, 1f)]
    public void TheFasterTheRatMovesTheClearerItLooks(float speed, float expected) =>
        Assert.Equal(expected, Seen(speed), 2);

    [Theory]
    [InlineData(0f, .27f)]
    [InlineData(.5f, .58f)]
    [InlineData(1f, 1f)]
    public void EveryLongPressShowsPartOfTheRatAtOnceAndAllOfItAtTheEnd(float progress, float expected)
    {
        Assert.Equal(expected, Seen(0f, progress), 2);
        // 动手时长期静止的减半不再生效，起手的样子始终一样。
        Assert.False(WispRules.Still(WispRules.Strength(0f, Sprint, progress)));
    }

    [Fact]
    public void AnActionNeverMakesAFastRatHarderToSee() => Assert.Equal(1f, Seen(Sprint, 0f));

    [Theory]
    [InlineData(1.49f, .10f)]
    [InlineData(1.5f, .05f)]
    [InlineData(60f, .05f)]
    public void StandingLongerHalvesTheRemainingOpacity(float seconds, float expected) =>
        Assert.Equal(expected, Seen(0f, still: seconds), 5);

    [Theory]
    [InlineData(0f, true)]
    [InlineData(.05f, true)]
    [InlineData(.3f, false)]
    [InlineData(.6f, false)]
    public void ControllerJitterCountsAsStanding(float speed, bool still) =>
        Assert.Equal(still, WispRules.Still(WispRules.Strength(speed, Sprint, null)));

    [Theory]
    [InlineData(1.66f)]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    public void ASprintReachesFullOpacityDespiteTheLastFractionOfSpeed(float speed) => Assert.Equal(1f, Seen(speed));

    [Theory]
    [InlineData(0, 0f)]
    [InlineData(60, .6f)]
    public void TheHostSetsOnlyTheStandingEnd(byte percent, float standing)
    {
        var previous = Tuning.Current;
        try
        {
            Tuning.Current.WispOpacity = percent;
            Assert.Equal(standing, Seen(0f), 5);
            Assert.Equal(standing / 2, Seen(0f, still: 2f), 5);
            Assert.Equal(1f, Seen(Sprint));
        }
        finally
        {
            Tuning.Current = previous;
        }
    }

    [Theory]
    [InlineData(.1f, 1f, .075f, .55f)]
    [InlineData(.1f, 1f, .15f, 1f)]
    [InlineData(1f, .1f, .2f, .55f)]
    [InlineData(1f, .1f, .4f, .1f)]
    [InlineData(.45f, .55f, .3f, .55f)]
    [InlineData(.2f, 1f, 0f, .2f)]
    [InlineData(.3f, .1f, 2f, .1f)]
    public void AFullRevealTakes150MsAndAFadeTakes400MsWithoutPassingTheTarget(
        float current, float target, float elapsed, float expected) =>
        Assert.Equal(expected, WispRules.Step(current, target, elapsed), 5);

    // 叼着东西时原版走路减半，正好和空手静步一样快。两种情况要分开判断。
    [Theory]
    [InlineData(1.2f, false, false)]
    [InlineData(1.68f, false, false)]
    [InlineData(.6f, false, true)]
    [InlineData(.6f, true, false)]
    [InlineData(.84f, true, false)]
    [InlineData(.3f, true, true)]
    public void OnlyTheQuietStepIsSilent(float speed, bool carrying, bool silent) =>
        Assert.Equal(silent, WispRules.Silent(speed, carrying ? .6f : 1.2f));
}
