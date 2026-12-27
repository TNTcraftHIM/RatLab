using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests;

public class DashTests
{
    [Theory]
    [InlineData(.399f, 0f)]
    [InlineData(.4f, .15f)]
    [InlineData(.7f, .15f)]
    [InlineData(.72f, 0f)]
    [InlineData(1f, 0f)]
    public void TheChefCanMoveOnlyBetweenWarningAndRelease(float age, float expected) =>
        Assert.Equal(expected, DashRules.Step(age, .02f, DashRules.Distance), 4);

    [Theory]
    [InlineData(20)]
    [InlineData(50)]
    [InlineData(60)]
    [InlineData(200)]
    public void SimulationRateCannotIncreaseTravelOrRestoreMissedDistance(int hz)
    {
        float distance = 0, late = 0;
        for (int i = 0; i <= hz; i++)
        {
            float age = (float)i / hz;
            distance += DashRules.Step(age, 1f / hz, DashRules.Distance - distance);
            if (age >= .6f)
                late += DashRules.Step(age, 1f / hz, DashRules.Distance - late);
        }
        Assert.InRange(distance, 2.3f, 2.40001f);
        Assert.InRange(late, .6f, 1.2f);
        Assert.Equal(.01f, DashRules.Step(.5f, .02f, .01f));
    }
}
