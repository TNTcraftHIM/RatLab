using System;
using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests;

public sealed class RushPullTests
{
    [Theory]
    [InlineData(25)]
    [InlineData(50)]
    [InlineData(60)]
    [InlineData(120)]
    public void AFullPullTravelsThirtyEightCentimetresAfterDragAndLeavesTenDegreesOfTurn(int hz)
    {
        float dt = 1f / hz;
        var left = new RushPull();
        var right = new RushPull();
        left.Press(-1);
        right.Press(1);
        Assert.True(left.Active && right.Active);
        Assert.Equal((0f, 0f, 1f), right.Step(0));
        float distance = 0, turn = 0, slowest = 1;
        int frames = 0;
        while (right.Active && frames < hz)
        {
            var step = right.Step(dt);
            var opposite = left.Step(dt);
            Assert.Equal(-step.Side, opposite.Side, 6);
            Assert.Equal(-step.Turn, opposite.Turn, 5);
            Assert.Equal(step.Walk, opposite.Walk);
            Assert.InRange(step.Side, 0f, 3.7f * dt);
            Assert.InRange(step.Turn, 0f, 78f * dt);
            Assert.InRange(step.Walk, .14999f, 1f);
            slowest = Math.Min(slowest, step.Walk);
            turn += step.Turn;
            distance += step.Side;
            frames++;
        }
        Assert.False(left.Active || right.Active);
        Assert.InRange(frames * dt, .54f, .64f);
        Assert.Equal(.15f, slowest, 4);
        Assert.Equal(.475f, distance, 5);
        Assert.Equal(.38f, .8f * distance, 5);
        Assert.Equal(10f, turn, 4);
        Assert.Equal((0f, 0f, 1f), right.Step(dt));
    }

    [Fact]
    public void SuccessivePullsStayBoundedAndCanReverseDirection()
    {
        Assert.Equal(.20d, RushPull.Interval);
        Assert.Equal(4f, RushRules.Pull);
        var motion = new RushPull();
        for (int press = 0; press < 4; press++)
        {
            motion.Press(1);
            for (int i = 0; i < 10; i++)
            {
                var step = motion.Step(.02f);
                Assert.InRange(step.Side, 0f, 3.7f * .02f);
                Assert.InRange(step.Walk, .14999f, 1f);
            }
        }
        motion.Press(-1);
        for (int i = 0; i < 4; i++)
            motion.Step(.02f);
        var reverse = motion.Step(.02f);
        Assert.True(reverse.Side < 0 && reverse.Turn < 0);
        for (int i = 0; i < 30; i++)
            motion.Step(.02f);
        Assert.False(motion.Active);
        Assert.Equal((0f, 0f, 1f), motion.Step(.02f));
    }
}
