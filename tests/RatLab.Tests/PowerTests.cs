using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests;

public class PowerTests
{
    [Fact]
    public void ThunderEndsAtTheServerDeadlineAndRejectsOldRounds()
    {
        double until = 15 + PowerRules.StormSeconds;
        Assert.Equal(19d, until);
        Assert.True(PowerRules.InStorm(0.2, 0.2 + PowerRules.StormSeconds));
        Assert.True(PowerRules.InStorm(15, until));
        Assert.True(PowerRules.InStorm(18.999, until));
        Assert.False(PowerRules.InStorm(19, until));
        Assert.False(PowerRules.InStorm(0, until));
        Assert.False(PowerRules.InStorm(0, 0));
    }

    [Fact]
    public void OnlyKnownObjectiveIdsAreMuted()
    {
        foreach (string id in new[] { "beer_tap", "bell", "gasleak", "ring", "reservedsign" })
            Assert.True(PowerRules.TaskAlarm(id));
        Assert.False(PowerRules.TaskAlarm("listen"));
        Assert.False(PowerRules.TaskAlarm(""));
    }
}
