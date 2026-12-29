using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests;

public class FaucetHoldTests
{
    [Fact]
    public void PartialSecondsSurviveMultipleClosures()
    {
        var meter = new FaucetHold();
        meter.Observe(0, true);
        meter.Observe(100, true);
        Assert.Equal(0, meter.Elapsed);
        meter.Observe(100, true, true);
        meter.Observe(100.4, true);
        meter.Observe(100.4, false);
        meter.Observe(110, true, true);
        meter.Observe(110.4, true);
        meter.Observe(110.4, false);
        meter.Observe(120, true, true);
        meter.Observe(127.199, true);
        Assert.False(meter.Done);
        Assert.Equal(7.999, meter.Elapsed, 6);
        meter.Observe(127.199, false);
        meter.Observe(150, true, true);
        meter.Observe(150.001, true);
        Assert.True(meter.Done);
        meter.Observe(200, false);
        Assert.Equal(8, meter.Elapsed);
    }

    [Fact]
    public void ClosingOneMillisecondEarlyPreservesExactlyThatRemainder()
    {
        var meter = new FaucetHold();
        meter.Observe(0, true, true);
        meter.Observe(7.999, true);
        meter.Observe(7.999, false);
        Assert.False(meter.Done);
        meter.Observe(10, true, true);
        meter.Observe(10.001, true);
        Assert.True(meter.Done);
    }

    [Fact]
    public void ARepeatedLockExcludesExactlyItsInterval()
    {
        var meter = new FaucetHold();
        meter.Observe(10, true, true);
        meter.Pause(13.5, 43.5, true);
        meter.Pause(20, 43.5, true);
        meter.Pause(40, 43.5, true);
        Assert.Equal(3.5, meter.Elapsed);
        meter.Observe(47.999, true);
        Assert.False(meter.Done);
        meter.Observe(48, true);
        Assert.True(meter.Done);
    }
}
