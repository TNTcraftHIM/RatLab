using System;
using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests;

public class GambleRulesTests
{
    private const uint Turn = 0x80000031;
    private const double Start = 42.125;

    [Theory]
    [InlineData((byte)GambleSide.Chef)]
    [InlineData((byte)GambleSide.Rat)]
    public void BothOwnersMustBeReadyBeforeTheFullSixSecondsBegin(byte first)
    {
        var game = new GambleRules(Turn, 2, Start);
        var side = (GambleSide)first;
        var other = side == GambleSide.Chef ? GambleSide.Rat : GambleSide.Chef;
        byte seconds = Tuning.Defaults.GambleSeconds;
        Assert.Equal((byte)6, seconds);
        double deadline = Start + 5;
        Assert.True(game.Valid);
        Assert.Equal(GambleResult.Preparing, game.Phase);
        Assert.Equal(deadline, game.Until);
        Assert.False(game.Ready(side, Turn + 1, Start));
        Assert.False(game.Ready((GambleSide)0, Turn, Start));
        Assert.False(game.Open(Start, Tuning.Defaults.GambleSeconds));
        Assert.True(game.Ready(side, Turn, Start));
        Assert.False(game.Ready(side, Turn, Start));
        Assert.False(game.Open(Start, Tuning.Defaults.GambleSeconds));
        Assert.False(game.CanLift(Start));
        Assert.False(game.CanCatch(Start));
        double last = Math.BitDecrement(deadline);
        Assert.True(game.Ready(other, Turn, last));
        Assert.True(game.Open(last, seconds));
        Assert.Equal(last + 6, game.Until);
        Assert.Equal(GambleResult.Pending, game.Phase);
        Assert.False(game.Open(last + 1, seconds));
        Assert.False(game.Ready(other, Turn, last + 1));
        Assert.Equal(last + 6, game.Until);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void OnlyThePreparingRatLearnsTheSlotAndLiftingTheCorrectBowlIsNotACatch(byte answer)
    {
        var game = new GambleRules(Turn, answer, Start);
        Assert.Equal((byte)0, game.Secret(GambleSide.Chef));
        Assert.Equal((byte)0, game.Secret((GambleSide)3));
        Assert.Equal(answer, game.Secret(GambleSide.Rat));
        Assert.True(game.Ready(GambleSide.Rat, Turn, Start));
        Assert.True(game.Ready(GambleSide.Chef, Turn, Start));
        Assert.True(game.Open(Start, Tuning.Defaults.GambleSeconds));
        Assert.Equal((byte)0, game.Secret(GambleSide.Rat));
        Assert.False(game.Lift(answer, Math.BitDecrement(Start)));
        Assert.True(game.CanLift(Start));
        Assert.False(game.Lift(answer, game.Until));
        Assert.False(game.Lift(answer, Math.BitIncrement(game.Until)));
        Assert.False(game.Lift(0, Start));
        Assert.False(game.Lift(4, Start));
        double lifted = Math.BitDecrement(game.Until);
        Assert.True(game.Lift(answer, lifted));
        Assert.Equal(GambleResult.Lifting, game.Phase);
        Assert.False(game.Lift(answer, lifted));
        Assert.False(game.CanCatch(lifted));
        Assert.Equal(lifted + .15, game.Until);
        Assert.Equal(GambleResult.Lifting, game.FinishLift(Math.BitDecrement(game.Until)));
        double dropped = game.Until + .04;
        Assert.Equal(GambleResult.Chasing, game.FinishLift(dropped));
        Assert.Equal(dropped + 2, game.Until);
        Assert.Equal((byte)0, game.Secret(GambleSide.Chef));
        Assert.False(game.CanLift(dropped));
        Assert.False(game.CanCatch(Math.BitDecrement(dropped)));
        Assert.True(game.CanCatch(dropped));
        Assert.True(game.CanCatch(dropped + 1.4));
        Assert.True(game.CanCatch(Math.BitDecrement(game.Until)));
        Assert.False(game.CanCatch(game.Until));
        Assert.False(game.CanCatch(Math.BitIncrement(game.Until)));
        Assert.True(game.Expired(game.Until));
        Assert.Equal(GambleResult.Chasing, game.FinishLift(dropped + 1));
        Assert.Equal(dropped + 2, game.Until);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(8)]
    [InlineData(10)]
    public void AWrongBowlEndsTheTurnWithoutAChase(byte seconds)
    {
        for (byte answer = 1; answer <= 3; answer++)
            for (int slot = 1; slot <= 3; slot++)
            {
                if (slot == answer)
                    continue;
                var game = new GambleRules(Turn, answer, Start);
                Assert.True(game.Ready(GambleSide.Chef, Turn, Start));
                Assert.True(game.Ready(GambleSide.Rat, Turn, Start));
                Assert.True(game.Open(Start, seconds));
                Assert.Equal(Start + seconds, game.Until);
                Assert.True(game.Lift(slot, Start));
                Assert.Equal(slot, game.Choice);
                Assert.False(game.Lift(answer, Start + .01));
                Assert.Equal(GambleResult.Miss, game.FinishLift(game.Until));
                Assert.False(game.CanCatch(game.Until));
                Assert.False(game.CanLift(game.Until));
            }
    }

    [Fact]
    public void PreparingCannotResumeAfterItsDeadlineOrWithAnInvalidClock()
    {
        var game = new GambleRules(Turn, 1, Start);
        Assert.True(game.Ready(GambleSide.Chef, Turn, Start));
        foreach (double now in new[] { Start - .01, game.Until, double.NaN, double.PositiveInfinity, double.NegativeInfinity })
            Assert.False(game.Ready(GambleSide.Rat, Turn, now));
        Assert.False(game.Open(game.Until, Tuning.Defaults.GambleSeconds));
        GambleRules[] invalid =
        [
            new(0, 1, Start), new(Turn, 0, Start), new(Turn, 4, Start),
            new(Turn, 1, -.01), new(Turn, 1, double.NaN), new(Turn, 1, double.PositiveInfinity)
        ];
        foreach (var round in invalid)
        {
            Assert.False(round.Valid);
            Assert.False(round.Ready(GambleSide.Rat, Turn, Start));
            Assert.Equal((byte)0, round.Secret(GambleSide.Rat));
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
