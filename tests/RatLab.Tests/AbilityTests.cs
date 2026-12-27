using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests;

public class AbilityTests
{
    [Fact]
    public void InterceptionAndEscapeShareOnePersonalTimerWithDifferentCosts()
    {
        var timer = new Cooldowns();
        Assert.False(timer.TryUse(Job.Fighter, 1, 20, 2, () => false, intercept: true));
        Assert.True(timer.TryUse(Job.Fighter, 1, 20, 2, () => true, intercept: true));
        Assert.Equal(30, timer.Total(Job.Fighter, 1));
        Assert.False(timer.TryUse(Job.Fighter, 1, 20, 31.99, () => true));
        Assert.True(timer.TryUse(Job.Fighter, 1, 20, 32, () => true));
        Assert.Equal(60, timer.Total(Job.Fighter, 1));
        Assert.False(timer.TryUse(Job.Fighter, 1, 20, 91.9, () => true, intercept: true));
        Assert.True(timer.TryUse(Job.Fighter, 1, 20, 92, () => true, intercept: true));
    }

    [Theory]
    [InlineData(2, 30)]
    [InlineData(3, 60)]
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
    }

    [Fact]
    public void SimultaneousTrickstersKeepTheirOwnBoostAndCooldown()
    {
        var timers = new Cooldowns();
        Assert.True(timers.TryUse(Job.Trickster, 4, 14, 5, () => true));
        Assert.True(timers.TryUse(Job.Trickster, 8, 18, 5.2, () => true));
        Assert.Equal(7, timers.BoostUntil(4, 14), 4);
        Assert.Equal(7.2, timers.BoostUntil(8, 18), 4);
        Assert.Equal(0, timers.BoostUntil(4, 24));
        Assert.Equal(25f, timers.Wait(Job.Trickster, 4, 10));
    }

    [Fact]
    public void RevivingKeepsTheCooldownButAnotherFighterIsReady()
    {
        var timers = new Cooldowns();
        Assert.True(timers.TryUse(Job.Fighter, 8, 18, 0, () => true));
        Assert.False(timers.TryUse(Job.Fighter, 8, 88, 20, () => true));
        Assert.True(timers.TryUse(Job.Fighter, 9, 19, 20, () => true));
        Assert.True(timers.TryUse(Job.Fighter, 8, 88, 60, () => true));
    }

    [Fact]
    public void StormCooldownAppliesToEveryShaman()
    {
        var timers = new Cooldowns();
        Assert.True(timers.TryUse(Job.Shaman, 8, 18, 0, () => true));
        Assert.Equal(80, timers.Wait(Job.Shaman, 9, 10));
        Assert.False(timers.TryUse(Job.Shaman, 9, 19, 89.99, () => true));
        Assert.True(timers.TryUse(Job.Shaman, 9, 19, 90, () => true));
    }

    [Fact]
    public void ShortScoutUsesPayMinimumCostAndRespectTheFullCooldown()
    {
        var meter = Reservoir.Scout();
        Assert.True(meter.Begin(0));
        Assert.True(meter.End(.1f));
        Assert.Equal(2.5f, meter.Left(.1f));
        Assert.False(meter.Begin(12f));
        Assert.True(meter.Begin(12.1f));
    }

    [Fact]
    public void TheThirdRapidReturnCannotFundAFourthProjection()
    {
        var meter = Reservoir.Spirit();
        for (int i = 0; i < 3; i++)
        {
            Assert.True(meter.Begin(i * 12.5f));
            Assert.True(meter.End(i * 12.5f + .5f));
        }
        Assert.Equal(1f, meter.Left(37.5f));
        Assert.False(meter.Begin(49.49f));
        Assert.True(meter.Begin(49.5f));
    }

    [Fact]
    public void CageBoundaryBelongsToTheChef()
    {
        Assert.False(Balance.CanEscape(1.8f));
        Assert.True(Balance.CanEscape(1.81f));
    }
}
