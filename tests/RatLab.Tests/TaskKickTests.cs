using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests;

public sealed class TaskKickTests
{
    [Theory]
    [InlineData(19, 9, 4, 2)]
    [InlineData(14, 7, 3, 1)]
    [InlineData(3, 1, 0, 0)]
    [InlineData(2, 1, 0, 0)]
    [InlineData(1, 0, 0, 0)]
    [InlineData(0, 0, 0, 0)]
    public void WholeUnitsRoundDownAtTheSameProgress(int current, int first, int second, int third)
    {
        Assert.Equal(first, TaskKickRules.Loss(current, 0));
        Assert.Equal(second, TaskKickRules.Loss(current, 1));
        Assert.Equal(third, TaskKickRules.Loss(current, 2));
    }

    [Fact]
    public void TheNextKickUsesTheRemainingProgress()
    {
        int remaining = 19 - TaskKickRules.Loss(19, 0);
        Assert.Equal(10, remaining);
        Assert.Equal(2, TaskKickRules.Loss(remaining, 1));
        Assert.Equal(4, TaskKickRules.Loss(19, 1));
    }

    [Theory]
    [InlineData(0, 1073741823)]
    [InlineData(29, 1)]
    [InlineData(30, 0)]
    [InlineData(31, 0)]
    [InlineData(32, 0)]
    [InlineData(int.MaxValue, 0)]
    public void LargeCountsCannotWrapBackToTheFirstKick(int kicks, int expected) =>
        Assert.Equal(expected, TaskKickRules.Loss(int.MaxValue, kicks));

    [Theory]
    [InlineData(.8f, .4f, .2f, .1f)]
    [InlineData(12f, 6f, 3f, 1.5f)]
    [InlineData(36f, 18f, 9f, 4.5f)]
    public void FillAndSecondsKeepFractionalProgress(float current, float first, float second, float third)
    {
        Assert.Equal(first, TaskKickRules.Loss(current, 0));
        Assert.Equal(second, TaskKickRules.Loss(current, 1));
        Assert.Equal(third, TaskKickRules.Loss(current, 2));
    }

    [Fact]
    public void OnlyAChangeThatSurvivesFloatStorageCounts()
    {
        Assert.Equal(1f - float.BitDecrement(1f), TaskKickRules.Loss(1f, 23));
        Assert.Equal(0f, TaskKickRules.Loss(1f, 24));
        Assert.Equal(float.Epsilon, TaskKickRules.Loss(2f * float.Epsilon, 0));
        Assert.Equal(0f, TaskKickRules.Loss(float.Epsilon, 0));
        Assert.Equal(0f, TaskKickRules.Loss(float.MaxValue, int.MaxValue));
    }

    [Fact]
    public void InvalidProgressOrCountsCannotIncreaseTheLoss()
    {
        Assert.Equal(0, TaskKickRules.Loss(-1, 0));
        Assert.Equal(0, TaskKickRules.Loss(19, -1));
        Assert.Equal(0f, TaskKickRules.Loss(12f, -1));
        foreach (float current in new[] { -1f, 0f, float.NaN, float.PositiveInfinity, float.NegativeInfinity })
            Assert.Equal(0f, TaskKickRules.Loss(current, 0));
    }
}
