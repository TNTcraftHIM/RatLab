using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests;

public class WardenStepsTests
{
    [Fact]
    public void EachFootFallsOnceEvenAcrossAPauseAndLoopBoundary()
    {
        WardenSteps steps = default;
        Assert.False(steps.Tick(3, .05f));
        Assert.False(steps.Tick(0, 1));
        Assert.False(steps.Tick(.01f, 1));
        Assert.False(steps.Tick(3, 0));
        Assert.True(steps.Tick(3, .03f));
        Assert.False(steps.Tick(3, .42f));
        Assert.True(steps.Tick(3, .02f));
        Assert.False(steps.Tick(3, .4f));
        Assert.True(steps.Tick(3, .05f));
    }

    [Theory]
    [InlineData(1.6f, 4)]
    [InlineData(2.8f, 7)]
    public void PatrolAndChaseFollowTheWalkingClipAtDifferentFrameRates(float speed, int expected)
    {
        foreach (int fps in new[] { 20, 30, 60, 120 })
        {
            WardenSteps steps = default;
            int heard = 0;
            for (int frame = 0; frame < fps * 3; frame++)
                if (steps.Tick(speed, 1f / fps))
                    heard++;
            Assert.Equal(expected, heard);
        }
    }

    [Fact]
    public void ADelayedFrameCannotQueueOldFootstepsOrCarryIntoANewRobot()
    {
        WardenSteps steps = default;
        Assert.True(steps.Tick(3, 1.8f));
        Assert.False(steps.Tick(3, .01f));
        steps = default;
        Assert.False(steps.Tick(3, .05f));
        Assert.True(steps.Tick(3, .03f));
    }
}
