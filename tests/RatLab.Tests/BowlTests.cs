using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests;

public class BowlTests
{
    [Theory]
    [InlineData(0f, 0f)]
    [InlineData(0f, -.5f)]
    [InlineData(float.NaN, 1f)]
    [InlineData(2f, float.PositiveInfinity)]
    [InlineData(float.MaxValue, 0f)]
    public void InvalidOrStationaryMotionCannotLaunchABowl(float x, float z)
    {
        Assert.False(BowlRules.TrySlide(x, z, out float vx, out float vz));
        Assert.Equal(0f, vx);
        Assert.Equal(0f, vz);
    }

    [Theory]
    [InlineData(.501f, 0f, 3f, 0f)]
    [InlineData(0f, -1f, 0f, -3f)]
    [InlineData(-.6f, .8f, -1.8f, 2.4f)]
    [InlineData(-60f, 80f, -1.8f, 2.4f)]
    public void LaunchUsesTheRunDirectionAtAFixedSpeed(float x, float z, float expectedX, float expectedZ)
    {
        Assert.True(BowlRules.TrySlide(x, z, out float vx, out float vz));
        Assert.Equal(expectedX, vx, 5);
        Assert.Equal(expectedZ, vz, 5);
    }
}
