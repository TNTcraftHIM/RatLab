using System;
using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests;

public class GambleRulesTests
{
    [Theory]
    [InlineData(0ul)]
    [InlineData((1ul << 48) + 7)]
    public void OnlyTheOwnerMayPickOneOfThreeBowlsForTheCurrentTurnBeforeTheDeadline(ulong owner)
    {
        const uint turn = 0x80000031;
        const double until = 42.125;
        var game = new GambleRules(owner, turn, 2, until);
        Assert.Equal(turn, game.Turn);
        Assert.Equal(until, game.Until);
        double last = Math.BitDecrement(until);
        Assert.False(game.Expired(last));
        Assert.True(game.Expired(until));
        Assert.False(game.CanChoose(owner ^ 1, turn, 2, last));
        Assert.False(game.CanChoose(owner, turn - 1, 2, last));
        Assert.False(game.CanChoose(owner, turn + 1, 2, last));
        for (int i = 0; i <= byte.MaxValue; i++)
        {
            byte pick = (byte)i;
            Assert.Equal(i is >= 1 and <= 3, game.CanChoose(owner, turn, pick, last));
            Assert.False(game.CanChoose(owner, turn, pick, until));
            Assert.Equal(GambleResult.Timeout, game.Resolve(pick, until));
            Assert.Equal(i switch
            {
                2 => GambleResult.Hit,
                1 or 3 => GambleResult.Miss,
                _ => GambleResult.Cancelled
            }, game.Resolve(pick, last));
        }
        foreach (double now in new[] { -.01, double.NaN, double.PositiveInfinity, double.NegativeInfinity })
        {
            Assert.False(game.CanChoose(owner, turn, 2, now));
            Assert.Equal(GambleResult.Cancelled, game.Resolve(2, now));
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void OnlyTheRatLearnsTheAnswerUntilTheGuessOrTimeout(byte answer)
    {
        var game = new GambleRules(0, 23, answer, 12.5);
        Assert.True(game.CanChoose(0, 23, answer, 0));
        Assert.Equal(0, game.Secret(GambleSide.Chef, GambleResult.Pending));
        Assert.Equal(answer, game.Secret(GambleSide.Rat, GambleResult.Pending));
        foreach (var side in new[] { GambleSide.Chef, GambleSide.Rat })
        {
            Assert.Equal(0, game.Secret(side, GambleResult.Cancelled));
            Assert.Equal(0, game.Secret(side, (GambleResult)5));
            foreach (var result in new[] { GambleResult.Hit, GambleResult.Miss, GambleResult.Timeout })
                Assert.Equal(answer, game.Secret(side, result));
        }
        Assert.Equal(0, game.Secret((GambleSide)3, GambleResult.Hit));
    }

    [Fact]
    public void InvalidRoundsCannotAcceptAPickOrRevealAnAnswer()
    {
        GambleRules[] rounds =
        [
            default, new(7, 0, 1, 10), new(7, 2, 0, 10), new(7, 2, 4, 10),
            new(7, 2, 1, 0), new(7, 2, 1, double.NaN), new(7, 2, 1, double.PositiveInfinity)
        ];
        foreach (var game in rounds)
        {
            Assert.False(game.CanChoose(7, game.Turn, 1, 0));
            Assert.Equal(GambleResult.Cancelled, game.Resolve(1, 0));
            Assert.Equal(0, game.Secret(GambleSide.Rat, GambleResult.Pending));
            Assert.Equal(0, game.Secret(GambleSide.Chef, GambleResult.Hit));
        }
    }

    [Fact]
    public void HorizontalRangeIncludesTheCircleButNotTheCornersOfItsBoundingBox()
    {
        Assert.True(GambleRules.InRange(0, -6, 6));
        Assert.True(GambleRules.InRange(-3, 4, 5));
        Assert.False(GambleRules.InRange(6, 6, 6));
        Assert.False(GambleRules.InRange(MathF.BitIncrement(6), 0, 6));
        Assert.False(GambleRules.InRange(0, 0, 0));
        Assert.False(GambleRules.InRange(float.NaN, 0, 6));
        Assert.False(GambleRules.InRange(0, float.NegativeInfinity, 6));
    }
}
