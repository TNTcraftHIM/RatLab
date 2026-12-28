using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests;

public class GoalLockTests
{
    [Theory]
    [InlineData(4, 4, 15)]
    [InlineData(3, 4, 15)]
    [InlineData(4, 3, 0)]
    [InlineData(1, 0, 15)]
    [InlineData(1, -1, 15)]
    public void OnlyNonFinalStarsCanStartAPause(int before, int after, int seconds)
    {
        var clock = new GoalLockRules();
        clock.Settled(before, after, seconds, 10);
        Assert.Equal(0, clock.Until);
        Assert.False(clock.Tick(10));
    }

    [Theory]
    [InlineData(3)]
    [InlineData(2)]
    public void OnePausePerBatchAndOneBroadcastPerChange(int remaining)
    {
        var clock = new GoalLockRules();
        clock.Settled(4, remaining, 15, 10.25);
        Assert.Equal(25.25, clock.Until);
        Assert.True(clock.Tick(10.25));
        clock.Settled(4, remaining, 15, 11);
        Assert.False(clock.Tick(25.249));
        Assert.Equal(25.25, clock.Until);
        Assert.True(clock.Tick(25.25));
        Assert.Equal(0, clock.Until);
        Assert.False(clock.Tick(26));
    }

    [Fact]
    public void NextCompletionMayPrecedePollingTheExpiredPause()
    {
        var clock = new GoalLockRules();
        clock.Settled(4, 3, 5, 10);
        Assert.True(clock.Tick(10));
        clock.Settled(3, 2, 5, 15);
        Assert.True(clock.Tick(15));
        Assert.Equal(20, clock.Until);
        clock.Settled(2, 0, 5, 20);
        Assert.Equal(0, clock.Until);
    }

    [Fact]
    public void RematchCanReuseADeadlineWithoutKeepingThePreviousPause()
    {
        var clock = new GoalLockRules();
        clock.Settled(2, 1, 15, 30);
        Assert.True(clock.Tick(30));
        clock.Reset();
        Assert.Equal(0, clock.Until);
        clock.Settled(4, 3, 15, 30);
        Assert.True(clock.Tick(30));
    }
}
