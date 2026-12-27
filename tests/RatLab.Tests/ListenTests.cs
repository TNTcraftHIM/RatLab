using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests;

public class ListenTests
{
    [Fact]
    public void AScarecrowConsumesTheSharedSlotWithoutGivingALocation()
    {
        var clock = new Listen();
        Assert.True(clock.TryBegin(1, true, 4, listen: false));
        Assert.False(clock.Pending);
        Assert.False(clock.TryResolve(3));
        Assert.False(clock.TryBegin(30.9f, true, 4));
        Assert.True(clock.TryBegin(31, true, 4));
        Assert.True(clock.Pending);
    }

    [Theory]
    [InlineData(false, 6f)]
    [InlineData(true, 2.99f)]
    [InlineData(true, 3f)]
    public void BusyHandsOrCageProtectionRejectWithoutSpending(bool emptyHands, float distance)
    {
        var listen = new Listen();
        Assert.False(listen.TryBegin(7f, emptyHands, distance));
        Assert.Equal(0, listen.Sequence);
        Assert.Equal(0f, listen.Remaining(7f));
        Assert.False(listen.Pending);
        Assert.False(listen.TryResolve(99f));
    }

    [Fact]
    public void TwoChefsShareOneWarningAndCooldownStartsOnCast()
    {
        var team = new Listen();
        Assert.True(team.TryBegin(10f, true, 3.01f));
        Assert.False(team.TryBegin(10f, true, 8f));
        Assert.Equal(10f, team.StartedAt);
        Assert.Equal(1, team.Sequence);
        Assert.True(team.Pending);
        Assert.False(team.TryResolve(10.99f));
        Assert.True(team.TryResolve(11f));
        Assert.False(team.Pending);
        Assert.False(team.TryResolve(11f));

        // 空扫也要等本次冷却结束。
        Assert.False(Listen.Audible(4f, 0f, true));
        Assert.Equal(29f, team.Remaining(11f));
        Assert.False(team.TryBegin(39.99f, true, 8f));
        Assert.Equal(0f, team.Remaining(40f));
        Assert.True(team.TryBegin(40f, true, 8f));
        Assert.Equal(2, team.Sequence);
    }

    [Fact]
    public void LateResolutionCannotBeOverwrittenByAnotherCast()
    {
        var listen = new Listen();
        Assert.True(listen.TryBegin(0f, true, 4f));
        Assert.False(listen.TryBegin(35f, true, 4f));
        Assert.Equal(0f, listen.StartedAt);
        Assert.True(listen.TryResolve(35f));
        Assert.False(listen.TryResolve(36f));
        Assert.True(listen.TryBegin(36f, true, 4f));
    }

    [Fact]
    public void CanRepeatThroughoutLongRounds()
    {
        var listen = new Listen();
        for (int cast = 0; cast < 20; cast++)
        {
            float now = cast * 30f;
            Assert.True(listen.TryBegin(now, true, 4f));
            Assert.Equal(cast + 1, listen.Sequence);
            Assert.Equal(30f, listen.Remaining(now));
            Assert.True(listen.Pending);
            Assert.True(listen.TryResolve(now + 1f));
        }
        Assert.Equal(0f, listen.Remaining(600f));
        Assert.True(listen.TryBegin(600f, true, 4f));
    }

    [Theory]
    [InlineData(36f, 0.251f, true, true)]
    [InlineData(36.01f, 1f, true, false)]
    [InlineData(1f, 0.25f, true, false)]
    [InlineData(0f, 0.249f, true, false)]
    [InlineData(0f, 1f, false, false)]
    public void ScanUsesSquaredRangeAndHorizontalSpeed(float distanceSquared, float speedSquared, bool free, bool expected)
    {
        Assert.Equal(expected, Listen.Audible(distanceSquared, speedSquared, free));
    }
}
