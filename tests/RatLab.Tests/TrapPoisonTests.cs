using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests;

public class TrapPoisonTests
{
    [Fact]
    public void CountsDownFromTheCatchAndExpiresOnTime()
    {
        var clock = new PoisonClock();
        Assert.False(clock.Active);
        Assert.Equal(0, clock.Left(10));
        Assert.False(clock.Expired(10));

        Assert.True(clock.Start(10, 45));
        Assert.True(clock.Active);
        Assert.Equal(45, clock.Total);
        Assert.Equal(45, clock.Left(10));
        Assert.Equal(15, clock.Left(40));
        Assert.False(clock.Expired(54.9));
        Assert.True(clock.Expired(55));
        Assert.Equal(0, clock.Left(60));
    }

    [Fact]
    public void ASecondCoatedTrapDoesNotRestartTheClock()
    {
        var clock = new PoisonClock();
        clock.Start(10, 45);
        Assert.False(clock.Start(30, 45));
        Assert.Equal(25, clock.Left(30));
    }

    [Fact]
    public void StopsWhileTheRatIsAwayAndResumesWithTheSameTimeLeft()
    {
        var clock = new PoisonClock();
        clock.Start(0, 45);
        Assert.False(clock.Hold(5, away: false));
        Assert.True(clock.Hold(10, away: true));
        Assert.True(clock.Paused);
        Assert.False(clock.Hold(20, away: true));
        Assert.Equal(35, clock.Left(100));
        Assert.False(clock.Expired(100));

        Assert.True(clock.Hold(100, away: false));
        Assert.False(clock.Paused);
        Assert.Equal(35, clock.Left(100));
        Assert.False(clock.Expired(134.9));
        Assert.True(clock.Expired(135));
    }

    [Fact]
    public void AnIdleClockIgnoresPauses()
    {
        var clock = new PoisonClock();
        Assert.False(clock.Hold(5, away: true));
        Assert.False(clock.Paused);
    }

    [Fact]
    public void HostRangeIsTwentyToNinetyInFivesAroundFortyFive()
    {
        Assert.Equal(45, PoisonClock.DefaultSeconds);
        Assert.True(PoisonClock.Range.Contains(PoisonClock.DefaultSeconds));
        Assert.True(PoisonClock.Range.Contains(20));
        Assert.True(PoisonClock.Range.Contains(90));
        Assert.False(PoisonClock.Range.Contains(15));
        Assert.False(PoisonClock.Range.Contains(47));
        Assert.Equal(45, PoisonClock.Range.Normalize(47));
    }
}
