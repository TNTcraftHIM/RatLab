using System;
using Xunit;
using static RatLab.Advanced.RushRules;

namespace RatLab.Tests;

public sealed class RushTests
{
    [Theory]
    [InlineData(25)]
    [InlineData(50)]
    [InlineData(60)]
    [InlineData(120)]
    public void OnlyTheTeammateGainsHeightAndAllThreeDistancesAreBounded(int hz)
    {
        foreach (float phase in new[] { Charge, Push, Toss })
        {
            float x = 0, y = 0, peak = 0, dt = 1f / hz;
            bool done = false;
            for (float elapsed = 0; !done && elapsed < 1; elapsed += dt)
            {
                var step = Step(phase, elapsed, dt);
                Assert.InRange(step.Forward, 0f, (2f / .28f + .001f) * dt);
                x += step.Forward;
                y += step.Up;
                peak = Math.Max(peak, y);
                done = step.Done;
            }
            Assert.True(done);
            Assert.Equal(phase == Push ? 1f : 2f, x, 4);
            Assert.Equal(0f, y, 4);
            Assert.Equal(phase == Toss ? 1.05f : 0f, peak, 2);
        }
    }

    [Fact]
    public void ChargeTravelsTwoMetresInPointTwoEightSeconds()
    {
        var first = Step(Charge, 0, .14f);
        var second = Step(Charge, .14f, .14f);
        Assert.False(first.Done);
        Assert.Equal(1f, first.Forward, 5);
        Assert.True(second.Done);
        Assert.Equal(1f, second.Forward, 5);
        Assert.Equal(.58f, Lifetime(Charge), 5);
        Assert.True(OnPath(.28f, 2f, 0, 0));
        Assert.False(OnPath(.20f, 2f, 0, 0));
    }

    [Fact]
    public void SweepCanReachAChefsLegsAndChoosesTheFirstBodyEdge()
    {
        float chef = Contact(.65f, 0, .80f, .4f, 1f, 1, float.PositiveInfinity);
        float rat = Contact(.55f, .19f, 0, .2f, .2f, 1, float.PositiveInfinity);
        Assert.InRange(chef, .27f, .30f);
        Assert.True(chef < rat);
        Assert.Equal(float.PositiveInfinity, Contact(.65f, 0, .80f, .4f, 1f, 1, chef));
        Assert.Equal(float.PositiveInfinity, Contact(.55f, .19f, 0, .2f, .2f, 1, .10f));
    }

    [Theory]
    [InlineData(-.01f, 0, 0)]
    [InlineData(.2f, .3f, 0)]
    [InlineData(.2f, 0, .5f)]
    [InlineData(.8f, 0, 0)]
    public void BehindBesideAboveAndBeyondTheActualStepMiss(float along, float side, float height) =>
        Assert.Equal(float.PositiveInfinity, Contact(along, side, height, .2f, .2f, .4f, float.PositiveInfinity));

    [Fact]
    public void BatchedLocalPhysicsStepsCanFinishBeforeTheNextNetworkTick()
    {
        Assert.False(OnPath(0, 2, 0, 0));
        Assert.True(OnPath(0, 2, 0, 0, .28f));
        Assert.False(OnPath(Lifetime(Charge), 2, 0, 0, .28f));
    }

    [Fact]
    public void NoHitAlongSwapsTeleportsOrDelayedMovement()
    {
        Assert.True(OnPath(.04f, .25f, .01f, .01f));
        Assert.True(OnPath(.3f, 1f, 0, 0));
        Assert.False(OnPath(.01f, 1f, 0, 0));
        Assert.True(OnPath(.3f, 1.8f, 0, 0));
        Assert.False(OnPath(.3f, 2.1f, 0, 0));
        Assert.False(OnPath(.3f, .4f, .7f, 0));
        Assert.False(OnPath(.3f, .4f, 0, 2f));
        Assert.False(OnPath(Lifetime(Charge), 1f, 0, 0));
    }

    [Fact]
    public void OnlyKnownMotionPhasesWithHorizontalUnitDirectionsMoveAnyone()
    {
        Assert.True(Valid(Charge, .6f, 0, -.8f));
        Assert.True(Valid(Push, 0, 0, -1));
        Assert.True(Valid(Toss, 1, 0, 0));
        Assert.False(Valid(Stop, 1, 0, 0));
        Assert.False(Valid(4, 1, 0, 0));
        Assert.False(Valid(Charge, 0, 0, 0));
        Assert.False(Valid(Toss, 1, 1, 0));
        Assert.False(Valid(Push, float.NaN, 0, 1));
        Assert.False(Valid(Push, 2, 0, 0));
    }
}
