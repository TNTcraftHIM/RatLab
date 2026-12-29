using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests;

[Collection("Host tuning")]
public class AbilityTests
{
    [Fact]
    public void FighterBurstAndEscapeShareOneCooldownAndEachGrantFourSeconds()
    {
        var timer = new Cooldowns();
        int escapes = 0;
        bool Escape() => ++escapes > 0;
        Assert.True(timer.TryUse(Job.Fighter, 1, 20, 2, () => true));
        Assert.Equal(45f, timer.Wait(Job.Fighter, 1, 2));
        Assert.Equal(6d, timer.BoostUntil(Job.Fighter, 1, 20));
        Assert.Equal(0f, timer.Wait(Job.Trickster, 1, 2));
        Assert.False(timer.TryUse(Job.Fighter, 1, 20, 46.99, Escape));
        Assert.Equal(0, escapes);
        Assert.True(timer.TryUse(Job.Fighter, 1, 20, 47, Escape));
        Assert.Equal(1, escapes);
        Assert.Equal(51d, timer.BoostUntil(Job.Fighter, 1, 20));
        Assert.False(timer.TryUse(Job.Fighter, 1, 20, 91.99, () => true));
        Assert.True(timer.TryUse(Job.Fighter, 1, 20, 92, () => true));
    }

    [Theory]
    [InlineData(2, 30)]
    [InlineData(3, 45)]
    [InlineData(7, 90)]
    public void EveryInstantSkillIsReusableAsSoonAsItsCooldownEnds(int number, int seconds)
    {
        var job = (Job)number;
        var timers = new Cooldowns();
        for (int i = 0; i < 20; i++)
        {
            double now = i * seconds;
            Assert.True(timers.TryUse(job, 1, 11, now, () => true));
            Assert.Equal((float)seconds, timers.Wait(job, 1, now));
            Assert.False(timers.TryUse(job, 1, 11, now + seconds - .01, () => true));
        }
    }

    [Fact]
    public void RejectedEscapeDoesNotStartCooldown()
    {
        var timers = new Cooldowns();
        Assert.False(timers.TryUse(Job.Fighter, 4, 14, 10, () => false));
        Assert.Equal(0f, timers.Wait(Job.Fighter, 4, 10));
        Assert.Equal(0d, timers.BoostUntil(Job.Fighter, 4, 14));
    }

    [Fact]
    public void SimultaneousTrickstersKeepTheirOwnBoostAndCooldown()
    {
        var timers = new Cooldowns();
        Assert.True(timers.TryUse(Job.Trickster, 4, 14, 5, () => true));
        Assert.True(timers.TryUse(Job.Trickster, 8, 18, 5.2, () => true));
        Assert.Equal(8, timers.BoostUntil(Job.Trickster, 4, 14), 4);
        Assert.Equal(8.2, timers.BoostUntil(Job.Trickster, 8, 18), 4);
        Assert.Equal(0, timers.BoostUntil(Job.Trickster, 4, 24));
        Assert.Equal(25f, timers.Wait(Job.Trickster, 4, 10));
    }

    [Fact]
    public void RevivingKeepsTheCooldownButAnotherFighterIsReady()
    {
        var timers = new Cooldowns();
        Assert.True(timers.TryUse(Job.Fighter, 8, 18, 0, () => true));
        Assert.False(timers.TryUse(Job.Fighter, 8, 88, 20, () => true));
        Assert.True(timers.TryUse(Job.Fighter, 9, 19, 20, () => true));
        Assert.Equal(0d, timers.BoostUntil(Job.Fighter, 8, 88));
        Assert.True(timers.TryUse(Job.Fighter, 8, 88, 45, () => true));
    }

    [Fact]
    public void StormCooldownIsPersonalEvenInAnUnfilteredFixture()
    {
        var timers = new Cooldowns();
        Assert.True(timers.TryUse(Job.Shaman, 8, 18, 0, () => true));
        Assert.Equal(80, timers.Wait(Job.Shaman, 8, 10));
        Assert.Equal(0, timers.Wait(Job.Shaman, 9, 10));
        Assert.True(timers.TryUse(Job.Shaman, 9, 19, 0, () => true));
        Assert.False(timers.TryUse(Job.Shaman, 9, 19, 89.99, () => true));
        Assert.True(timers.TryUse(Job.Shaman, 9, 19, 90, () => true));
    }

    [Fact]
    public void ShortScoutUsesPayMinimumCostAndPauseRefillAfterTheLastUse()
    {
        var meter = Reservoir.Scout();
        Assert.True(meter.Begin(0));
        Assert.True(meter.End(.1f));
        Assert.Equal(2.5f, meter.Left(.1f));
        Assert.Equal(0f, meter.Wait(.1f));
        Assert.Equal(6f, meter.Cooldown(.1f));
        Assert.True(meter.Begin(4));
        Assert.False(meter.Begin(4));
        Assert.Equal(2.5f, meter.Left(4));
        Assert.True(meter.End(4.25f));
        Assert.False(meter.End(4.25f));
        Assert.Equal(1f, meter.Left(4.25f));
        Assert.Equal(6f, meter.Cooldown(4.25f));
        Assert.Equal(9f, meter.Wait(4.25f));
        Assert.False(meter.Begin(4.25f));
        Assert.Equal(1f, meter.Left(10.25f));
        Assert.Equal(1.25f, meter.Left(11.75f));
        Assert.False(meter.Begin(13.249f));
        Assert.True(meter.Begin(13.25f));
        Assert.Equal(1.5f, meter.Left(13.25f));
    }

    [Fact]
    public void FiveQuickReturnsLeaveOneSecondAndTheMissingThreeRechargeInNineSeconds()
    {
        var meter = Reservoir.Spirit();
        for (int i = 0; i < 5; i++)
        {
            float start = i * .5f;
            Assert.True(meter.Begin(start));
            Assert.True(meter.End(start + .5f));
            Assert.Equal(16f - 3f * (i + 1), meter.Left(start + .5f));
        }
        Assert.Equal(0f, meter.Cooldown(2.5f));
        Assert.Equal(9f, meter.Wait(2.5f));
        Assert.False(meter.Begin(2.5f));
        Assert.Equal(2f, meter.Left(5.5f));
        Assert.Equal(6f, meter.Wait(5.5f));
        Assert.False(meter.Begin(11.49f));
        Assert.True(meter.Begin(11.5f));
        Assert.Equal(4f, meter.Left(11.5f));
    }
}
