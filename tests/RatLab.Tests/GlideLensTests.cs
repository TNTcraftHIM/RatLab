using System;
using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests;

public class GlideLensTests
{
    private static GlideLens Fly(float pace, float bank, float seconds, int fps = 60, GlideLens lens = default, bool gliding = true)
    {
        for (int i = 0; i < MathF.Round(seconds * fps); i++)
            lens.Step(gliding, pace, bank, 1f / fps);
        return lens;
    }

    [Theory]
    [InlineData(.5f, 0f, 0f)]
    [InlineData(1f, 0f, 0f)]
    [InlineData(1.5f, 5f, 3f)]
    [InlineData(2f, 10f, 6f)]
    [InlineData(3f, 10f, 6f)]
    public void TheViewWidensBetweenCruiseAndTwiceCruise(float pace, float third, float first)
    {
        var lens = Fly(pace, 0, 2);
        Assert.Equal(third, lens.Fov(firstPerson: false), 2);
        Assert.Equal(first, lens.Fov(firstPerson: true), 2);
        Assert.Equal(0f, lens.Roll);
    }

    [Theory]
    [InlineData(1f)]
    [InlineData(-1f)]
    public void TheCameraLeansIntoTheTurnUpToFiveDegrees(float side)
    {
        // Unity 里负 z 是右侧压低，正好朝右转弯的内侧。
        Assert.Equal(-5f * side, Fly(1, side * 65, 2).Roll, 2);
        Assert.Equal(-5f * side, Fly(1, side * 89, 2).Roll, 2);
        Assert.InRange(-side * Fly(1, side * 30, 2).Roll, 2f, 3f);
    }

    [Theory]
    [InlineData(30)]
    [InlineData(60)]
    [InlineData(144)]
    public void ItEasesInTheSameAtAnyFrameRateAndIsGoneInAFifthOfASecond(int fps)
    {
        // 0.15 秒走完约六成三。
        Assert.InRange(Fly(2, 65, .15f, fps).Fov(false), 5.8f, 6.8f);
        var full = Fly(2, 65, 2, fps);
        var half = Fly(0, 0, .1f, fps, full, gliding: false);
        Assert.InRange(half.Fov(false), 3.5f, 6.5f);
        Assert.InRange(-half.Roll, 1.7f, 3.3f);
        Assert.False(Fly(0, 0, .2f + 1f / fps, fps, full, gliding: false).Active);
    }
}
