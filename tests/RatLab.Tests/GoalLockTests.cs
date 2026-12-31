using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests;

public class GoalLockTests
{
    [Theory]
    [InlineData(0, 30)]
    [InlineData(1, 27)]
    [InlineData(6, 30)]
    [InlineData(7, 30)]
    [InlineData(8, 31)]
    [InlineData(12, 33)]
    [InlineData(15, 34)]
    [InlineData(31, 42)]
    public void OpeningRatCountScalesTheDefaultPauseOnce(int rats, int expected)
    {
        Assert.Equal(30, GoalLockRules.BaseSeconds);
        int seconds = GoalLockRules.ScaleSeconds(GoalLockRules.BaseSeconds, rats);
        Assert.Equal(expected, seconds);
        var clock = new GoalLockRules();
        clock.Settled(4, 3, seconds, 10.25);
        Assert.Equal(10.25 + expected, clock.Until);
        Assert.True(clock.Tick(10.25));
        Assert.False(clock.Tick(10.25 + expected - .001));
        Assert.True(clock.Tick(10.25 + expected));
        Assert.Equal(0, clock.Until);
    }

    [Fact]
    public void EveryConfiguredPauseRoundsHalfSecondsUpAndCapsOnlyTheResult()
    {
        for (int configured = 0; configured <= 60; configured++)
        {
            Assert.Equal(configured, GoalLockRules.ScaleSeconds(configured, 0));
            for (int rats = 1; rats <= 31; rats++)
            {
                // 用整数六十分之一秒对照浮点取整。先算整段时长，避免把负的半秒差值向下取整。
                int ticks = configured * (53 + rats);
                int expected = System.Math.Min(60, (ticks + 30) / 60);
                Assert.Equal(expected, GoalLockRules.ScaleSeconds(configured, rats));
            }
        }
        Assert.Equal(0, GoalLockRules.ScaleSeconds(-1, 31));
    }

    [Theory]
    [InlineData(15.000000000000002, 15)]
    [InlineData(30.000000000000004, 30)]
    [InlineData(29.0001, 30)]
    [InlineData(0.00000001, 1)]
    [InlineData(0, 0)]
    [InlineData(-0.01, 0)]
    public void PopUpAndRowsRoundTheSameDeadline(double remaining, int seconds) =>
        Assert.Equal(seconds, GoalLockRules.DisplaySeconds(remaining));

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
