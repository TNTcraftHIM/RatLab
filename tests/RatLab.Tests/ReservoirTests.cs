using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests;

public class ReservoirTests
{
    private static Reservoir NewMeter() => new(capacity: 4f, minStart: 1f, minSpend: 0.5f,
        cooldown: 2f, secondsPerUnit: 3f);

    [Fact]
    public void FullProjectionRestsTenSecondsThenRecoversOneSecondEveryThree()
    {
        var spirit = Reservoir.Spirit();
        Assert.Equal(16f, spirit.Left(0));
        Assert.True(spirit.Begin(0));
        Assert.False(spirit.Expired(15.99f));
        Assert.True(spirit.Expired(16));
        Assert.True(spirit.End(16));
        Assert.Equal(10f, spirit.Cooldown(16));
        Assert.Equal(22f, spirit.Wait(16));
        Assert.Equal(0f, spirit.Left(26));
        Assert.Equal(1f, spirit.Left(29));
        Assert.False(spirit.Begin(37.99f));
        Assert.True(spirit.CanStart(38));
        Assert.Equal(4f, spirit.Left(38));
        Assert.Equal(16f, spirit.Left(74));
        Assert.Equal(16f, spirit.Left(77));
    }

    [Fact]
    public void HeldSkillDrainsByElapsedTimeAndCannotRestartBeforeRelease()
    {
        var meter = NewMeter();
        Assert.Equal(4f, meter.Left(10));
        Assert.False(meter.End(10));
        Assert.True(meter.Begin(10));
        Assert.True(meter.Active);
        Assert.False(meter.CanStart(11));
        Assert.False(meter.Begin(11));
        Assert.Equal(2.5f, meter.Left(11.5f));
        Assert.Equal(2.5f, meter.Left(11.5f));
        Assert.True(meter.End(11.5f));
        Assert.False(meter.Active);
        Assert.False(meter.End(12));
        Assert.Equal(1.5f, meter.Cooldown(12));
        Assert.Equal(1.5f, meter.Wait(12));
        Assert.False(meter.Begin(12));
        Assert.Equal(2.5f, meter.Left(13.5f));
        Assert.True(meter.CanStart(13.5f));
        Assert.Equal(3f, meter.Left(15));
        Assert.Equal(4f, meter.Left(1000));
    }

    [Fact]
    public void EachTapCostsAtLeastTheMinimumEvenWithNoHardCooldown()
    {
        var meter = new Reservoir(2f, 0.5f, 0.5f, 0f, 4f);
        for (int i = 0; i < 4; i++)
        {
            Assert.True(meter.Begin(5f));
            Assert.True(meter.End(5f));
            Assert.Equal(1.5f - i * 0.5f, meter.Left(5f));
        }
        Assert.False(meter.Begin(5f));
        Assert.Equal(2f, meter.Wait(5f));
        Assert.True(meter.Begin(7f));
    }

    [Fact]
    public void CooldownCompletesBeforeRecoveryAndThresholdIsInclusive()
    {
        var meter = NewMeter();
        Assert.True(meter.Begin(0));
        Assert.True(meter.End(3.5f));
        Assert.Equal(0.5f, meter.Left(4));
        Assert.Equal(1.5f, meter.Cooldown(4));
        Assert.Equal(3f, meter.Wait(4));
        Assert.Equal(0f, meter.Cooldown(5.5f));
        Assert.Equal(1.5f, meter.Wait(5.5f));
        Assert.False(meter.Begin(6.99f));
        Assert.Equal(1f, meter.Left(7));
        Assert.Equal(0f, meter.Wait(7));
        Assert.True(meter.Begin(7));
        Assert.Equal(0.25f, meter.Left(7.75f));
        Assert.False(meter.Expired(7.99f));
        Assert.True(meter.Expired(8));
    }

    [Fact]
    public void EmptyMeterStaysActiveUntilExplicitEndEvenIfTheFrameWasLate()
    {
        var meter = NewMeter();
        Assert.True(meter.Begin(10));
        Assert.False(meter.Expired(13.99f));
        Assert.True(meter.Expired(14f));
        Assert.Equal(0f, meter.Left(14f));
        Assert.True(meter.Expired(50f));
        Assert.False(meter.Begin(50f));
        Assert.True(meter.End(50f));
        Assert.False(meter.Expired(50f));
        Assert.Equal(2f, meter.Cooldown(50f));
        Assert.Equal(5f, meter.Wait(50f));
        Assert.Equal(0f, meter.Left(52f));
        Assert.False(meter.CanStart(54.99f));
        Assert.True(meter.CanStart(55f));
        Assert.Equal(4f, meter.Left(64f));
    }

    [Fact]
    public void MinimumSpendCannotDriveASmallRemainingChargeNegative()
    {
        var meter = new Reservoir(2f, 0.25f, 1f, 1f, 3f);
        meter.Begin(0);
        meter.End(1.75f);
        Assert.True(meter.Begin(2.75f));
        Assert.True(meter.End(2.8f));
        Assert.Equal(0f, meter.Left(2.8f));
    }

    [Fact]
    public void AnotherPlayerOrRoundStartsFullAndReady()
    {
        var used = NewMeter();
        used.Begin(0);
        used.End(4);
        var fresh = NewMeter();
        Assert.False(used.CanStart(4));
        Assert.True(fresh.CanStart(4));
        Assert.Equal(4f, fresh.Left(4));
        Assert.Equal(2f, used.Cooldown(4));
    }
}
