using System;
using RatLab.QoL;
using Xunit;

namespace RatLab.Tests;

public class RescueTests
{
    [Fact]
    public void RescueOnlyAppliesWhenTheThresholdIsMetAndSomeoneIsFree()
    {
        for (int alive = 0; alive <= 31; alive++)
        {
            for (int trapped = 0; trapped <= alive; trapped++)
            {
                bool eligible = trapped >= Math.Max(2, (alive + 1) / 2) && alive > trapped;
                Assert.Equal(eligible ? 3.75f : 5f, Rescue.Duration(5f, alive, trapped));
            }
        }
    }

    [Theory]
    [InlineData(0.5f, 0.5f)]
    [InlineData(1f, 1f)]
    [InlineData(1.2f, 1f)]
    [InlineData(4f, 3f)]
    public void FasterOpeningNeverLengthensAnExistingTimer(float duration, float expected)
    {
        Assert.Equal(expected, Rescue.Duration(duration, 3, 2));
    }
}
