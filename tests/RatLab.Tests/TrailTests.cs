using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests;

public class TrailTests
{
    [Fact]
    public void OnlyTheCurrentWindowCanShowMarksOrGiveSpeed()
    {
        Assert.True(TrailRules.Age(0, 4, out float fresh));
        Assert.Equal(0, fresh);
        Assert.True(TrailRules.Age(3.99, 4, out _));
        Assert.False(TrailRules.Age(4, 4, out _));
        Assert.True(TrailRules.Age(4, 4.5f, out _));
        Assert.True(TrailRules.Age(5.49, 5.5f, out _));
        Assert.False(TrailRules.Age(5.5, 5.5f, out _));
        Assert.True(TrailRules.Age(7.99, 8, out _));
        Assert.False(TrailRules.Age(8, 12, out _));
        Assert.False(TrailRules.Age(-.1, 4, out _));
        Assert.False(TrailRules.Age(0, 0, out _));
    }

    [Fact]
    public void SkippedUpdatesTeleportsAndChangesOfLevelBreakAStride()
    {
        Assert.True(TrailRules.Continuous(.07, .2f * .2f, .01f, 4));
        Assert.False(TrailRules.Continuous(0, .01f, 0, 4));
        Assert.False(TrailRules.Continuous(.21, .01f, 0, 4));
        Assert.False(TrailRules.Continuous(.07, .6f * .6f, 0, 36));
        Assert.False(TrailRules.Continuous(.07, .2f * .2f, 0, 0));
        Assert.False(TrailRules.Continuous(.07, .04f, .13f, 4));
        Assert.False(TrailRules.Continuous(.07, .04f, -.13f, 4));
    }

    [Theory]
    [InlineData(1.5f, .25f, 0, 1, 1, true)]
    [InlineData(2.6f, -.65f, .12f, 1, 2, true)]
    [InlineData(-.1f, 0, 0, 1, 1, false)]
    [InlineData(2.7f, 0, 0, 1, 1, false)]
    [InlineData(1, .66f, 0, 1, 1, false)]
    [InlineData(1, 0, -.13f, 1, 1, false)]
    [InlineData(1, 0, 0, -1, 1, false)]
    [InlineData(1, 0, 0, 0, 1, false)]
    [InlineData(1, 0, 0, .5f, 1, false)]
    [InlineData(1, 0, 0, .1f, .01f, false)]
    [InlineData(1, 0, 0, 0, 0, false)]
    public void OnlyMovingAlongANearbyPrintCounts(float ahead, float side, float height, float forward,
        float speedSquared, bool expected) =>
        Assert.Equal(expected, TrailRules.Following(ahead, side, height, forward, speedSquared));

    [Theory]
    [InlineData(1, 1, 3, 9, true)]
    [InlineData(.65f, .65f, .65f, 1, true)]
    [InlineData(.64f, 1, 1, 1, false)]
    [InlineData(1, .64f, 1, 1, false)]
    [InlineData(1, 1, .64f, 1, false)]
    [InlineData(1, 0, 1, 1, false)]
    [InlineData(1, -1, 1, 1, false)]
    [InlineData(1, 1, -1, 1, false)]
    [InlineData(1, 1, 0, 0, false)]
    [InlineData(1, 1, .1f, .01f, false)]
    public void ReportNeedsFacingInputAndActualTravel(float facing, float input, float forwardSpeed,
        float speedSquared, bool expected) =>
        Assert.Equal(expected, TrailRules.TowardReport(facing, input, forwardSpeed, speedSquared));
}
