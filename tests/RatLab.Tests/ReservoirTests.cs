using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests;

[Collection("Host tuning")]
public class ReservoirTests
{
    // 侦察员的默认储备。登记表在 Rats/Scout.cs，单测不编译那里。
    internal static Reservoir Scout(float rest = 6) => new(capacity: 4f, minStart: 1.5f, minSpend: 1.5f,
        cooldown: rest, secondsPerUnit: 6f);

    private static Reservoir NewMeter() => new(capacity: 4f, minStart: 1f, minSpend: 0.5f,
        cooldown: 2f, secondsPerUnit: 3f);

    [Theory]
    [InlineData(0f, 2.5f, 0f)]
    [InlineData(1.5f, 2.5f, 0f)]
    [InlineData(2.5f, 1.5f, 0f)]
    [InlineData(2.625f, 1.375f, 6.75f)]
    [InlineData(3f, 1f, 9f)]
    [InlineData(4f, 0f, 15f)]
    [InlineData(6f, 0f, 15f)]
    public void ScoutReadinessDependsOnReserveAtRelease(float duration, float left, float wait)
    {
        var meter = Scout();
        Assert.True(meter.Begin(0));
        Assert.True(meter.End(duration));
        Assert.Equal(left, meter.Left(duration));
        Assert.Equal(6f, meter.Cooldown(duration));
        Assert.Equal(wait, meter.Wait(duration));
        Assert.Equal(wait == 0, meter.CanStart(duration));
        Assert.Equal(left, meter.Left(duration + 6));
        Assert.Equal(4f, meter.Left(duration + 30));
        if (wait > 0)
            Assert.False(meter.Begin(duration + wait - .001f));
        Assert.True(meter.Begin(duration + wait));
        Assert.Equal(System.Math.Max(left, 1.5f), meter.Left(duration + wait));
    }

    [Theory]
    [InlineData(60.75001f)]
    [InlineData(60.750004f)]
    public void ScoutRefillDelayStaysExactAcrossThe64SecondBoundary(float release)
    {
        var meter = Scout();
        Assert.True(meter.Begin(release - .5f));
        Assert.True(meter.End(release));
        Assert.Equal(2.5f, meter.Left(release));
        Assert.Equal(6f, meter.Cooldown(release));
        Assert.Equal(0f, meter.Wait(release));

        Assert.True(meter.Begin(release));
        Assert.True(meter.End(release));
        Assert.Equal(1f, meter.Left(release));
        Assert.Equal(9f, meter.Wait(release));
        Assert.Equal(6f - (64f - release), meter.Cooldown(64f));
        Assert.Equal(9f - (64f - release), meter.Wait(64f));
    }

    [Theory]
    [InlineData(2f, 1)]
    [InlineData(4f, 2)]
    [InlineData(15f, 10)]
    public void RapidScoutTogglesCannotMintExtraScans(float capacity, int expected)
    {
        var meter = new Reservoir(capacity, 1.5f, 1.5f, 12, 6);
        for (int i = 0; i < expected; i++)
        {
            Assert.True(meter.Begin(0));
            Assert.True(meter.End(0));
        }
        float wait = meter.Wait(0);
        Assert.True(wait > 12);
        for (int i = 0; i < 100; i++)
            Assert.False(meter.Begin(i * .01f));
        Assert.Equal(wait, meter.Wait(0));
        Assert.Equal(capacity - expected * 1.5f, meter.Left(12));
    }

    [Fact]
    public void RestartUsesWhateverWasActuallyRechargedAndKeepsSpiritIndependent()
    {
        var scout = Scout();
        var spirit = new Reservoir(16, 4, 3, 0, 3);
        Assert.True(scout.Begin(0) && spirit.Begin(0));
        Assert.True(scout.End(.5f) && spirit.End(.5f));
        Assert.True(scout.CanStart(.5f));
        Assert.True(spirit.CanStart(.5f));
        Assert.Equal(0f, spirit.Wait(.5f));
        Assert.Equal(0f, spirit.Cooldown(.5f));
        Assert.Equal(13, spirit.Left(.5f));
        Assert.Equal(14f, spirit.Left(3.5f));
        Assert.Equal(2.5f, scout.Left(3.5f));
        Assert.True(spirit.Begin(3.5f));
        Assert.True(scout.Begin(9.5f));
        Assert.Equal(3f, scout.Left(9.5f));
        Assert.True(scout.End(9.75f));
        Assert.True(scout.Begin(9.75f));
        Assert.Equal(1.5f, scout.Left(9.75f));
        Assert.Equal(7.75f, spirit.Left(9.75f));
        Assert.Equal(4f, Scout().Left(9.75f));
    }

    [Theory]
    [InlineData(12f, 4f, 0f)]
    [InlineData(12.25f, 3.75f, .75f)]
    [InlineData(13f, 3f, 3f)]
    [InlineData(16f, 0f, 12f)]
    public void SpiritNeedsFourSecondsToRestart(float duration, float left, float wait)
    {
        var spirit = new Reservoir(16, 4, 3, 0, 3);
        Assert.True(spirit.Begin(0));
        Assert.True(spirit.End(duration));
        Assert.Equal(left, spirit.Left(duration));
        Assert.Equal(0f, spirit.Cooldown(duration));
        Assert.Equal(wait, spirit.Wait(duration));
        Assert.Equal(wait == 0, spirit.CanStart(duration));
        if (wait > 0)
            Assert.False(spirit.Begin(duration + wait - .001f));
        Assert.True(spirit.Begin(duration + wait));
        Assert.Equal(4f, spirit.Left(duration + wait));
    }

    [Fact]
    public void FullProjectionImmediatelyStartsRecoveringOneSecondEveryThree()
    {
        var spirit = new Reservoir(16, 4, 3, 0, 3);
        Assert.Equal(16f, spirit.Left(0));
        Assert.True(spirit.Begin(0));
        Assert.False(spirit.Expired(15.99f));
        Assert.True(spirit.Expired(16));
        Assert.True(spirit.End(16));
        Assert.Equal(0f, spirit.Cooldown(16));
        Assert.Equal(12f, spirit.Wait(16));
        Assert.Equal(0f, spirit.Left(16));
        Assert.Equal(1f, spirit.Left(19));
        Assert.False(spirit.Begin(27.99f));
        Assert.True(spirit.CanStart(28));
        Assert.Equal(4f, spirit.Left(28));
        Assert.Equal(16f, spirit.Left(64));
        Assert.Equal(16f, spirit.Left(67));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(6, 0)]
    [InlineData(12, 10)]
    [InlineData(0, 60)]
    [InlineData(60, 0)]
    [InlineData(60, 60)]
    public void HostDelaysPauseOnlyRefillAndPreserveBothActivationCosts(byte scoutRest, byte spiritRest)
    {
        var previous = Tuning.Current;
        try
        {
            Tuning.Current = previous with { SpiritRest = spiritRest };
            Check(Scout(scoutRest), scoutRest, 4, 1.5f, 1.5f, 6);
            Check(new Reservoir(16, 4, 3, spiritRest, 3), spiritRest, 16, 4, 3, 3);
        }
        finally
        {
            Tuning.Current = previous;
        }

        static void Check(Reservoir meter, float delay, float capacity, float minimum, float cost, float secondsPerUnit)
        {
            const float now = 100;
            Assert.True(meter.Begin(now));
            Assert.True(meter.End(now));
            Assert.Equal(capacity - cost, meter.Left(now));
            Assert.Equal(delay, meter.Cooldown(now));
            Assert.Equal(0f, meter.Wait(now));
            Assert.True(meter.Begin(now));
            float empty = now + capacity - cost;
            Assert.True(meter.End(empty));
            Assert.False(meter.End(empty + .125f));
            Assert.Equal(delay, meter.Cooldown(empty));
            Assert.Equal(delay + minimum * secondsPerUnit, meter.Wait(empty));
            float refill = empty + delay;
            Assert.Equal(0f, meter.Left(refill));
            Assert.Equal(0f, meter.Cooldown(refill));
            Assert.Equal(1f, meter.Left(refill + secondsPerUnit));
            float ready = refill + minimum * secondsPerUnit;
            Assert.False(meter.Begin(ready - .001f));
            Assert.True(meter.Begin(ready));
            Assert.Equal(minimum, meter.Left(ready));
        }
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
        Assert.Equal(0f, meter.Wait(12));
        Assert.True(meter.CanStart(12));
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
