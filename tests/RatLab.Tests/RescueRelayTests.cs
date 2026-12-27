using RatLab.Practice;
using Xunit;

namespace RatLab.Tests;

public class RescueRelayTests
{
    [Fact]
    public void RelayLeavesOnlyTheRescuerOutsideAndKeepsTheOriginalSwapDrill()
    {
        for (int i = 0; i < 4; i++)
        {
            Assert.Equal(i < 3, TrainingRules.InCage(Course.RescueRelay, i));
            Assert.Equal(i == 0, TrainingRules.InCage(Course.Swap, i));
        }
        Assert.False(TrainingRules.ChefCourse(Course.RescueRelay));
    }

    [Fact]
    public void TheDoorOpeningDoesNotCountUntilTheRescuerLeaves()
    {
        var relay = new RescueRelay();
        relay.Tick(2, true, true, false);
        Assert.True(relay.Traded);
        Assert.False(relay.Won);
        relay.Tick(3, true, true, true);
        Assert.False(relay.Won);
        relay.Tick(1, true, false, true);
        Assert.True(relay.Won);
        relay.Tick(20, false, true, false);
        Assert.Equal(6, relay.Elapsed);
        Assert.True(relay.Won);
    }

    [Fact]
    public void MissingTheDeadlineAndLateDoorEventsCannotWin()
    {
        var relay = new RescueRelay();
        relay.Tick(0, true, true, false);
        Assert.False(relay.Traded);
        relay.Tick(1, false, false, true);
        relay.Tick(1, true, false, true);
        Assert.False(relay.Won);
        relay.Tick(RescueRelay.Seconds, false, false, false);
        Assert.True(relay.Finished);
        relay.Tick(.5f, true, true, false);
        relay.Tick(1, true, false, true);
        Assert.False(relay.Won);
        Assert.False(relay.Traded);
        Assert.Equal(RescueRelay.Seconds, relay.Elapsed);
    }

    [Fact]
    public void ThePlayerMustBeFreeAndAnEscapeOnTheBuzzerIsTooLate()
    {
        var relay = new RescueRelay();
        relay.Tick(2, true, true, false);
        relay.Tick(6, false, false, true);
        Assert.False(relay.Won);
        relay.Tick(2, true, false, true);
        Assert.True(relay.Finished);
        Assert.False(relay.Won);
    }
}
