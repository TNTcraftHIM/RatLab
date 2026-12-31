using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests;

public class TrailTests
{
    // 和 Hunter 登记的默认值一致：报点间隔 3 秒，单次标记 1.5 秒。
    private const double Interval = 3d, Marker = 1.5d;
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
    [InlineData(2.6f, .12f, .4f, .16f)]
    [InlineData(2.601f, 0, 0, float.PositiveInfinity)]
    [InlineData(2, 0, .401f, float.PositiveInfinity)]
    [InlineData(1.4f, -.12f, .401f, 2.96f)]
    [InlineData(1.401f, 0, .401f, float.PositiveInfinity)]
    [InlineData(.5f, 0, float.PositiveInfinity, 1.25f)]
    [InlineData(.5f, .121f, 0, float.PositiveInfinity)]
    [InlineData(.5f, -.121f, 0, float.PositiveInfinity)]
    public void AnalysisOffersReachablePrintsOnTheSameFloor(float distance, float rise, float aim, float score)
    {
        float actual = TrailRules.AnalysisScore(distance * distance, rise, aim * aim);
        if (float.IsPositiveInfinity(score))
            Assert.Equal(score, actual);
        else
            Assert.Equal(score, actual, 5);
    }

    [Fact]
    public void AimedPrintsRankByAimBeforeNearbyPrintsRankByDistance()
    {
        float centered = TrailRules.AnalysisScore(2.5f * 2.5f, 0, .1f * .1f);
        float edge = TrailRules.AnalysisScore(1, 0, .4f * .4f);
        float nearest = TrailRules.AnalysisScore(.2f * .2f, 0, 1);
        float farther = TrailRules.AnalysisScore(.8f * .8f, 0, 1);
        Assert.True(centered < edge && edge < nearest && nearest < farther);
    }

    [Fact]
    public void OneAnalysisGivesExactlyThreeFixedWindows()
    {
        const double start = 111.375;
        int next = 0;
        Assert.False(TrailRules.TryReport(start, start - .01, 130, Interval, Marker, ref next, out _));
        foreach (double offset in new[] { 0d, 3d, 6d })
        {
            double due = start + offset;
            Assert.True(TrailRules.TryReport(start, due, 130, Interval, Marker, ref next, out double until));
            Assert.Equal(due + 1.5, until);
            Assert.False(TrailRules.TryReport(start, due, 130, Interval, Marker, ref next, out _));
            Assert.False(TrailRules.TryReport(start, due + 2.99, 130, Interval, Marker, ref next, out _));
        }
        Assert.False(TrailRules.TryReport(start, start + 9, 130, Interval, Marker, ref next, out _));
        Assert.Equal(3, next);
    }

    [Fact]
    public void OverlappingMarkersTakeOnlyTheLatestDueSampleAfterAStall()
    {
        int next = 0;
        Assert.True(TrailRules.TryReport(10, 11.25, 20, interval: 1, marker: 3, ref next, out double until));
        Assert.Equal(14, until);
        Assert.Equal(2, next);
        Assert.False(TrailRules.TryReport(10, 11.25, 20, interval: 1, marker: 3, ref next, out _));
        Assert.True(TrailRules.TryReport(10, 12, 20, interval: 1, marker: 3, ref next, out until));
        Assert.Equal(15, until);
        Assert.Equal(3, next);
        Assert.False(TrailRules.TryReport(10, 13, 20, interval: 1, marker: 3, ref next, out _));

        next = 0;
        Assert.False(TrailRules.TryReport(0, .5, 11, interval: 5, marker: .5, ref next, out _));
        Assert.False(TrailRules.TryReport(0, 4.999, 11, interval: 5, marker: .5, ref next, out _));
        Assert.True(TrailRules.TryReport(0, 5, 11, interval: 5, marker: .5, ref next, out until));
        Assert.Equal(5.5, until);
        Assert.True(TrailRules.TryReport(0, 10, 10.25, interval: 5, marker: .5, ref next, out until));
        Assert.Equal(10.25, until);
    }

    [Fact]
    public void SkippedFramesCannotReplayAnExpiredLocationOrExtendTheHunt()
    {
        int next = 0;
        Assert.False(TrailRules.TryReport(1, 2.5, 21, Interval, Marker, ref next, out _));
        Assert.True(TrailRules.TryReport(1, 7.75, 21, Interval, Marker, ref next, out double end));
        Assert.Equal(8.5, end);
        Assert.False(TrailRules.TryReport(1, 7.8, 21, Interval, Marker, ref next, out _));
        Assert.Equal(3, next);

        next = 0;
        Assert.True(TrailRules.TryReport(19, 19, 20, Interval, Marker, ref next, out double clipped));
        Assert.Equal(20, clipped);
        Assert.False(TrailRules.TryReport(19, 22, 20, Interval, Marker, ref next, out _));
        next = 0;
        Assert.False(TrailRules.TryReport(20, 20, 20, Interval, Marker, ref next, out _));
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
