using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests;

public class ChaseTests
{
    [Fact]
    public void AFailedReleaseCostsNothingAndOneSuccessfulEscapeStartsItsOwnCooldown()
    {
        var cooldown = new Cooldowns();
        Assert.False(cooldown.TryEscape(7, 100, 45f, () => false));
        Assert.Equal(0f, cooldown.EscapeWait(7, 100));
        Assert.True(cooldown.TryEscape(7, 101, 45f, () => true));
        Assert.Equal(45f, cooldown.EscapeWait(7, 101));
        Assert.False(cooldown.TryEscape(7, 145.999, 45f, () => throw new System.InvalidOperationException()));
        Assert.True(cooldown.TryEscape(7, 146, 45f, () => true));
    }
}
