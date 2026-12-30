using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests;

public class SnareTests
{
    [Fact]
    public void StunnedMovementAndStandingStillCannotHealAnInjury()
    {
        var snare = new SnareRules();
        for (int i = 0; i < 10; i++)
            snare.Sample(10 + .1 * i, false, i * .3f, 0);
        snare.Sample(11, false, 3, 0);
        snare.Sample(20, true, 8, 0);
        for (int i = 1; i < 600; i++)
            snare.Sample(20 + .1 * i, true, 8, 0);
        Assert.Equal(12, snare.Remaining);
    }

    [Fact]
    public void AConfirmedStunNeedsNoExtraGracePeriodAfterWaking()
    {
        var snare = new SnareRules();
        snare.Sample(0, false, 1, 0);
        snare.Sample(.1, true, 1.5f, 0);
        Assert.Equal(12, snare.Remaining);
        snare.Sample(.2, true, 2, 0);
        Assert.Equal(11.5f, snare.Remaining);
    }

    [Theory]
    [InlineData(10)]
    [InlineData(30)]
    [InlineData(120)]
    public void WalkingOutAndBackCountsTheWholePathAndStopsAtZero(int samples)
    {
        var snare = new SnareRules();
        for (int i = 0; i <= samples; i++)
            snare.Sample(10 + 2d * i / samples, true, 0, 6f * i / samples);
        Assert.Equal(6, snare.Remaining, 4);
        for (int i = 1; i < samples; i++)
            snare.Sample(12 + 2d * i / samples, true, 0, 6 - 6f * i / samples);
        Assert.True(snare.Remaining > 0);
        snare.Sample(14, true, 0, 0);
        Assert.Equal(0, snare.Remaining);
        snare.Sample(14.1, true, 0, -.25f);
        Assert.Equal(0, snare.Remaining);
    }

    [Fact]
    public void BeingCarriedAndReturningFromATubeDoNotCountAsWalking()
    {
        var snare = new SnareRules();
        snare.Sample(1, true, 0, 0);
        snare.Sample(1.1, true, .3f, .4f);
        snare.Sample(1.2, false, .5f, .5f);
        snare.Sample(1.3, false, 1, 1);
        snare.Sample(1.4, true, 1.25f, 1);
        Assert.Equal(11.5f, snare.Remaining, 4);
        snare.Sample(1.5, true, 40, 50);
        snare.Sample(1.6, true, 40.5f, 50);
        Assert.Equal(11, snare.Remaining, 4);
        Assert.Equal(12, new SnareRules().Remaining);
    }

    [Fact]
    public void SwappingPreservesTheWalkAndCountsTheFirstStepFromTheLanding()
    {
        var snare = new SnareRules();
        snare.Sample(0, true, 0, 0);
        snare.Sample(.1, true, .5f, 0);
        snare.Swapped(.5f, .25f, local: true);
        snare.Sample(.2, true, .5f, 0); // Already walked back to the original position.
        Assert.Equal(11.25f, snare.Remaining);

        snare.Swapped(.25f, 0, local: false);
        snare.Sample(.3, true, .5f, .125f); // Old side still moving before the network update.
        snare.Sample(.4, true, .25f, .125f); // The first new sample includes an actual step.
        Assert.Equal(11f, snare.Remaining);
        snare.Sample(.5, true, .25f, 0);
        Assert.Equal(10.875f, snare.Remaining);
    }

    [Fact]
    public void StaleSameFrameAndInvalidSamplesNeverContributeDistance()
    {
        var snare = new SnareRules();
        snare.Sample(1, true, 1, 0);
        snare.Sample(2, true, 1.5f, 0);
        snare.Sample(2, true, 2, 0);
        snare.Sample(2.01, true, 2.5f, 0);
        snare.Sample(2.1, true, float.NaN, 1);
        snare.Sample(2.2, true, 2.75f, 0);
        snare.Sample(2.3, true, 3, float.PositiveInfinity);
        snare.Sample(2.4, true, 3, 0);
        Assert.Equal(12, snare.Remaining);
    }
}
