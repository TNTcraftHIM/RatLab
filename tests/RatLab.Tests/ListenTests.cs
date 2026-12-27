using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests;

public class ListenTests
{
    [Fact]
    public void DefaultPotWarningResolvesOnceBeforeTheShorterMarkerWindow()
    {
        var clock = new Listen();
        Assert.True(clock.TryBegin(0, true));
        Assert.False(clock.TryResolve(1.799f));
        Assert.True(clock.Pending);
        Assert.True(clock.TryResolve(1.8f));
        Assert.Equal(1.5f, Listen.MarkerSeconds);
        Assert.False(clock.TryResolve(3.3f));
        Assert.Equal(26.7f, clock.Remaining(3.3f), 4);
    }

    [Fact]
    public void AScarecrowStartsThePrimaryCooldownWithoutGivingALocation()
    {
        var clock = new Listen();
        Assert.True(clock.TryBegin(1, true, listen: false));
        Assert.False(clock.Pending);
        Assert.False(clock.TryResolve(3));
        Assert.False(clock.TryBegin(30.9f, true));
        Assert.True(clock.TryBegin(31, true));
        Assert.True(clock.Pending);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void BusyHandsRejectWithoutSpending(bool listen)
    {
        var clock = new Listen();
        Assert.False(clock.TryBegin(7f, false, listen));
        Assert.Equal(0, clock.Sequence);
        Assert.Equal(0f, clock.Remaining(7f));
        Assert.False(clock.Pending);
        Assert.False(clock.TryResolve(99f));
        Assert.True(clock.TryBegin(99f, true, listen));
    }

    [Theory]
    [InlineData(1, 30f)]
    [InlineData(7, 30f)]
    [InlineData(8, 26f)]
    [InlineData(11, 26f)]
    [InlineData(12, 22f)]
    [InlineData(15, 22f)]
    public void OpeningRatCountSetsTheFullRoundPrimaryCooldown(int rats, float seconds)
    {
        var clock = new Listen(rats);
        Assert.Equal(seconds, clock.Cooldown);
        Assert.True(clock.TryBegin(10f, true));
        Assert.False(clock.TryBegin(10f, true));
        Assert.Equal(10f, clock.StartedAt);
        Assert.Equal(1, clock.Sequence);
        Assert.True(clock.Pending);
        Assert.False(clock.TryResolve(11.79f));
        Assert.True(clock.TryResolve(11.8f));
        Assert.False(clock.Pending);
        Assert.False(clock.TryResolve(11.8f));

        // 空扫也要等本次冷却结束。
        Assert.False(Listen.Audible(0f, 0f));
        Assert.Equal(seconds - 1.8f, clock.Remaining(11.8f), 4);
        Assert.False(clock.TryBegin(10f + seconds - .01f, true));
        Assert.Equal(0f, clock.Remaining(10f + seconds));
        Assert.True(clock.TryBegin(10f + seconds, true, listen: false));
        Assert.Equal(seconds, clock.Remaining(10f + seconds));
        Assert.Equal(2, clock.Sequence);
    }

    [Fact]
    public void LateResolutionCannotBeOverwrittenByAnotherCast()
    {
        var listen = new Listen();
        Assert.True(listen.TryBegin(0f, true));
        Assert.False(listen.TryBegin(35f, true));
        Assert.Equal(0f, listen.StartedAt);
        Assert.True(listen.TryResolve(35f));
        Assert.False(listen.TryResolve(36f));
        Assert.True(listen.TryBegin(36f, true));
    }

    [Fact]
    public void CanRepeatThroughoutLongRounds()
    {
        var listen = new Listen();
        for (int cast = 0; cast < 20; cast++)
        {
            float now = cast * 30f;
            Assert.True(listen.TryBegin(now, true));
            Assert.Equal(cast + 1, listen.Sequence);
            Assert.Equal(30f, listen.Remaining(now));
            Assert.True(listen.Pending);
            Assert.True(listen.TryResolve(now + 1.8f));
        }
        Assert.Equal(0f, listen.Remaining(600f));
        Assert.True(listen.TryBegin(600f, true));
    }

    [Theory]
    [InlineData(0f, 0f, false)]
    [InlineData(0.499f, 0f, false)]
    [InlineData(0f, -0.5f, false)]
    [InlineData(-0.501f, 0f, true)]
    [InlineData(0f, 1f, true)]
    [InlineData(-0.4f, 0.4f, true)]
    [InlineData(4f, -8f, true)]
    public void OnlyHorizontalMotionAboveHalfAUnitIsAudible(float x, float z, bool expected)
    {
        Assert.Equal(expected, Listen.Audible(x, z));
    }
}
