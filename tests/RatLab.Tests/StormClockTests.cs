using System;
using System.Linq;
using RatLab.Rooms;
using Xunit;

namespace RatLab.Tests;

public sealed class StormClockTests
{
    private const int Hours = 6;
    private static readonly double[] Strikes = Enumerable.Range(0, (int)(Hours * 3600 / StormClock.Slot))
        .Select(slot => StormClock.Strike(slot)).ToArray();

    // 换一套打乱办法，不同版本的两台电脑就会各黑各的。写死前几次，改了要有意为之。
    [Fact]
    public void EveryPcComputesTheSameStrikes() =>
        Assert.Equal(new[] { 31.433, 71.494, 112.582, 183.359, 214.34, 269.201 }, Strikes.Take(6).Select(s => Math.Round(s, 3)));

    [Fact]
    public void EveryPcKeepsTheSameDarkness() =>
        Assert.Equal(new[] { 10, 11.606, 13.054, 13.012 }, Enumerable.Range(0, 4).Select(slot => Math.Round(StormClock.Dark(slot), 3)));

    [Fact]
    public void DarknessVariesAroundFourteenSeconds()
    {
        var dark = Enumerable.Range(0, Strikes.Length).Select(slot => StormClock.Dark(slot)).ToArray();
        Assert.All(dark, seconds => Assert.InRange(seconds, StormClock.ShortestDark, StormClock.LongestDark));
        Assert.Contains(dark, seconds => seconds < 11);
        Assert.Contains(dark, seconds => seconds > 17);
        Assert.InRange(dark.Average(), 13.5, 14.5);
    }

    [Fact]
    public void StrikesStayInsideTheirSlotAndNeverOverlap()
    {
        for (int i = 0; i < Strikes.Length; i++)
            Assert.InRange(Strikes[i] - i * StormClock.Slot, StormClock.Earliest, StormClock.Latest);
        var gaps = Strikes.Zip(Strikes.Skip(1), (a, b) => b - a).Select((gap, slot) => gap - StormClock.Dark(slot)).ToArray();
        Assert.All(gaps, gap => Assert.InRange(gap, 10, 62));
        // 真的不规律：六小时里短的、中间的和长的间隔都出现过。
        Assert.Contains(gaps, gap => gap < 22);
        Assert.Contains(gaps, gap => gap > 50);
        Assert.InRange(gaps.Average(), 34, 38);
    }

    [Fact]
    public void PhasesFollowEachStrikeInOrder()
    {
        for (int slot = 1; slot < Strikes.Length; slot++)
        {
            double strike = Strikes[slot];
            Assert.Equal(StormPhase.Lit, StormClock.At(strike - StormClock.Warning - .001).Phase);
            Assert.Equal(StormPhase.Warning, StormClock.At(strike - StormClock.Warning + .001).Phase);
            var (warning, pulse) = StormClock.At(strike - .5);
            Assert.Equal(StormPhase.Warning, warning);
            Assert.Equal(StormClock.Warning - .5, pulse, 6);
            var (dark, since) = StormClock.At(strike + 3);
            Assert.Equal(StormPhase.Dark, dark);
            Assert.Equal(3, since, 6);
            Assert.Equal(StormPhase.Dark, StormClock.At(strike + StormClock.Dark(slot) - .001).Phase);
            var (lit, rest) = StormClock.At(strike + StormClock.Dark(slot) + 2);
            Assert.Equal(StormPhase.Lit, lit);
            Assert.Equal(2, rest, 6);
        }
    }

    // 亮场和暗场都会跨过两段的交界，阶段和已经过了多久不能在交界处跳。
    [Fact]
    public void ThePhaseKeepsCountingAcrossASlotBoundary()
    {
        for (int slot = 1; slot < 200; slot++)
        {
            double edge = slot * StormClock.Slot;
            var (before, a) = StormClock.At(edge - .01);
            var (after, b) = StormClock.At(edge + .01);
            Assert.Equal(before, after);
            Assert.Equal(.02, b - a, 6);
        }
    }
}
