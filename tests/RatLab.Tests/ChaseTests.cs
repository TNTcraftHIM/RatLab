using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests;

public class ChaseTests
{
    [Fact]
    public void AFailedReleaseCostsNothingAndOneSuccessfulEscapeSharesTheFighterBurst()
    {
        var cooldown = new Cooldowns();
        Assert.False(cooldown.TryUse(Job.Fighter, 7, 70, 100, () => false));
        Assert.Equal(0, cooldown.Wait(Job.Fighter, 7, 100));
        Assert.Equal(0, cooldown.BoostUntil(Job.Fighter, 7, 70));
        Assert.True(cooldown.TryUse(Job.Fighter, 7, 70, 101, () => true));
        Assert.Equal(105, cooldown.BoostUntil(Job.Fighter, 7, 70));
        Assert.False(cooldown.TryUse(Job.Fighter, 7, 70, 145.999, () => throw new System.InvalidOperationException()));
        Assert.True(cooldown.TryUse(Job.Fighter, 7, 70, 146, () => true));
    }
}
