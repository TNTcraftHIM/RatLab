using System;
using RatLab.Advanced;
using RatLab.API;
using Xunit;

namespace RatLab.Tests;

[Collection("Roles")]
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

    [Fact]
    public void GamblerRoleOptionsTextAndSituationGateMatchItsPersonalRules()
    {
        var words = new TextTable(typeof(GambleRulesTests), "gambler");
        var cooldown = new RoleNumber("cooldown", initial: 30, min: 15, max: 120);
        var range = new RoleNumber("range", initial: 6, min: 2, max: 12);
        var time = new RoleNumber("time", initial: 6, min: 2, max: 10);
        var info = new RoleInfo("gambler", words)
        {
            Side = RoleSide.Chef,
            Cooldown = cooldown,
            Numbers = new[] { range, time },
            BlockWhile = Situation.Busy,
            Logic = () => new RoleRegistrationTests.Logic()
        };
        using var table = new RoleTable(info, chefCooldown: 22);
        Assert.Equal(Situation.Carrying | Situation.Busy | Situation.Away, RoleGate.Blocks(table.Sheet.Role));
        Assert.Equal(30f, table.Sheet.Cooldown);
        Assert.Equal(6f, table.Sheet.Of(range));
        Assert.Equal(6f, table.Sheet.Of(time));

        var custom = new RoleSheet(table.Sheet.Role, new[] { 47, 9, 5 });
        Assert.Equal(47f, custom.Cooldown);
        Assert.Equal(9f, custom.Of(range));
        Assert.Equal(5f, custom.Of(time));

        string Bind(string input) => input == "Sprint" ? "[Shift]" : "[E]";
        var rows = System.Linq.Enumerable.ToDictionary(words.Rows, row => row[0]);
        for (int column = 1; column <= 2; column++)
        {
            Assert.NotEmpty(rows["gambler"][column]);
            Assert.NotEmpty(rows["gambler.card"][column]);
            Assert.NotEmpty(rows["gambler.note"][column]);
            Assert.NotEmpty(rows["gambler.action"][column]);
            string use = custom.Fill(rows["gambler.use"][column], Bind);
            string tip = custom.Fill(rows["gambler.tip"][column], Bind);
            string ready = custom.Fill(rows["gambler.ready"][column], Bind);
            Assert.Contains("[Shift]", use);
            Assert.Contains("9", use);
            Assert.Contains("5", tip);
            Assert.Contains("2", tip);
            Assert.Equal(3, tip.Split("[E]").Length);
            Assert.Contains("9", ready);
            Assert.Contains("5", ready);
            Assert.DoesNotContain("{", use + tip + ready + rows["gambler.note"][column] + rows["gambler.card"][column]);
        }
    }

    [Fact]
    public void GamblerCooldownRunsThroughSetupAndDoesNotRestartAfterTheLift()
    {
        double now = 10;
        var words = new TextTable(typeof(GambleRulesTests), "gambler");
        var info = new RoleInfo("gambler", words)
        {
            Side = RoleSide.Chef,
            Cooldown = new RoleNumber("cooldown", initial: 30, min: 15, max: 120),
            Numbers = new[]
            {
                new RoleNumber("range", initial: 6, min: 2, max: 12),
                new RoleNumber("time", initial: 6, min: 2, max: 10)
            },
            Logic = () => new RoleRegistrationTests.Logic()
        };
        using var table = new RoleTable(info, chefCooldown: (int)new ChefCooldown(12).Duration) { Now = now };
        var round = new GambleRules(1, 2, now);
        Assert.Equal(30f, table.Clock.Cooldown);
        Assert.True(table.Clock.Use(() => true));

        table.Now = now + 2;
        Assert.True(round.Ready(GambleSide.Chef, round.Turn, now));
        Assert.True(round.Ready(GambleSide.Rat, round.Turn, table.Now));
        Assert.True(round.Open(table.Now, 6));
        Assert.Equal(table.Now + 6, round.Until);
        Assert.Equal(28f, table.Clock.Wait);

        Assert.True(round.Lift(round.Answer, round.Until - 1));
        double dropped = round.Until;
        Assert.Equal(GambleResult.Chasing, round.FinishLift(dropped));
        Assert.Equal(dropped + GambleRules.ChaseSeconds, round.Until);
        double nextUse = now + 30;
        table.Now = round.Until;
        Assert.Equal((float)(nextUse - round.Until), table.Clock.Wait, 4);
        Assert.False(table.Clock.Ready(nextUse - .001));
        table.Now = nextUse;
        Assert.True(table.Clock.Ready(nextUse));
    }
}
