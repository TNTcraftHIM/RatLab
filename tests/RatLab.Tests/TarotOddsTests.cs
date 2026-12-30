using System;
using System.Linq;
using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests;

public class TarotOddsTests
{
    private static readonly TarotCard[] Cards = Enum.GetValues<TarotCard>().Skip(1).ToArray();
    private static readonly TarotCard[] Original = Enumerable.Range(0, 100).Select(TarotRules.CardAt).ToArray();

    private static int[] Automatic() => Enumerable.Repeat(TarotOdds.Auto, Cards.Length).ToArray();

    private static TarotOdds Create(int[] values)
    {
        var before = (int[])values.Clone();
        Assert.True(TarotOdds.TryCreate(values, out var odds));
        Assert.Equal(before, values);
        foreach (var card in Cards)
            if (values[(int)card - 1] != TarotOdds.Auto)
                Assert.Equal(values[(int)card - 1], odds[card]);
        var expected = Original.Distinct().SelectMany(card => Enumerable.Repeat(card, odds[card])).ToArray();
        Assert.Equal(100, expected.Length);
        Assert.Equal(expected, Enumerable.Range(0, 100).Select(odds.CardAt));
        return odds;
    }

    [Fact]
    public void AutomaticAndPinnedDefaultsPreserveEveryOriginalTicket()
    {
        Assert.Equal(-1, TarotOdds.Auto);
        Assert.Equal(Original, Enumerable.Range(0, 100).Select(TarotOdds.Default.CardAt));
        var values = Automatic();
        foreach (var card in Cards)
        {
            var odds = Create(values);
            Assert.Equal(Original, Enumerable.Range(0, 100).Select(odds.CardAt));
            values[(int)card - 1] = Original.Count(face => face == card);
        }
        Assert.Equal(Original, Enumerable.Range(0, 100).Select(Create(values).CardAt));
    }

    [Fact]
    public void DefaultPoolHasBalancedPositiveAndNegativeGroups()
    {
        static int Sum(params TarotCard[] group) => group.Sum(card => TarotOdds.Default[card]);
        Assert.Equal(24, Sum(TarotCard.Sun, TarotCard.WheelUp, TarotCard.World, TarotCard.Hierophant, TarotCard.Angel));
        Assert.Equal(24, Sum(TarotCard.Moon, TarotCard.WheelDown, TarotCard.Tower, TarotCard.Death, TarotCard.Devil));
        Assert.Equal(48, Sum(TarotCard.HangedMan, TarotCard.Lovers, TarotCard.Magician, TarotCard.Star));
        Assert.Equal(4, TarotOdds.Default[TarotCard.Fool]);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(5)]
    [InlineData(100)]
    public void LastDrawKeepsTheAngelChanceAndGivesEveryOtherTicketToTheFool(int chance)
    {
        var values = Automatic();
        values[(int)TarotCard.Angel - 1] = chance;
        var odds = Create(values);
        for (int ticket = 0; ticket < 100; ticket++)
        {
            int calls = 0;
            var result = TarotRules.LastDraw(count =>
            {
                Assert.Equal(100, count);
                calls++;
                return ticket;
            }, odds);
            Assert.Equal(1, calls);
            Assert.Equal(ticket < chance ? TarotCard.Angel : TarotCard.Fool, result);
        }
    }

    [Fact]
    public void AngelAtFiveAndDeathAtZeroRedistributeOnlyTheRemainingTickets()
    {
        var values = Automatic();
        values[(int)TarotCard.Angel - 1] = 5;
        var angel = Create(values);
        Assert.Equal(5, angel[TarotCard.Angel]);
        Assert.Equal(12, angel[TarotCard.WheelUp]);
        Assert.Equal(11, angel[TarotCard.Lovers]);
        Assert.Equal(15, angel[TarotCard.Magician]);
        Assert.Equal(11, angel[TarotCard.Star]);

        values[(int)TarotCard.Death - 1] = 0;
        var both = Create(values);
        foreach (var card in Cards.Except([TarotCard.Angel, TarotCard.Death, TarotCard.Magician]))
            Assert.Equal(TarotOdds.Default[card], both[card]);
        Assert.Equal(15, both[TarotCard.Magician]);
        Assert.Equal(2, angel[TarotCard.Death]);
        Assert.Equal(2, TarotOdds.Default[TarotCard.Angel]);
    }

    [Fact]
    public void RemaindersUseWeightThenCardNumberAndGiveNoMinimumToRareCards()
    {
        var values = Automatic();
        values[(int)TarotCard.Death - 1] = 0;
        var odds = Create(values);
        Assert.Equal(17, odds[TarotCard.Magician]);
        Assert.Equal(13, odds[TarotCard.WheelUp]);
        Assert.Equal(12, odds[TarotCard.Lovers]);
        Assert.Equal(12, odds[TarotCard.Star]);

        // 世界的牌号较小，教皇的原始票位较早。两者只剩一票可分。
        Array.Clear(values);
        values[(int)TarotCard.Sun - 1] = 99;
        values[(int)TarotCard.World - 1] = TarotOdds.Auto;
        values[(int)TarotCard.Hierophant - 1] = TarotOdds.Auto;
        odds = Create(values);
        Assert.Equal(1, odds[TarotCard.World]);
        Assert.Equal(0, odds[TarotCard.Hierophant]);
        Assert.Equal(TarotCard.World, odds.CardAt(0));
        Assert.Equal(TarotCard.Sun, odds.CardAt(1));
    }

    [Fact]
    public void AnyCardCanTakeAllTicketsWithOrWithoutAutomaticCards()
    {
        foreach (var card in Cards)
        {
            foreach (var values in new[] { Automatic(), new int[Cards.Length] })
            {
                values[(int)card - 1] = 100;
                var odds = Create(values);
                Array.Clear(values);
                Assert.Equal(100, odds[card]);
                Assert.All(Enumerable.Range(0, 100), ticket => Assert.Equal(card, odds.CardAt(ticket)));
                Assert.Throws<ArgumentOutOfRangeException>(() => odds.CardAt(-1));
                Assert.Throws<ArgumentOutOfRangeException>(() => odds.CardAt(100));
            }
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(5)]
    [InlineData(100)]
    public void EveryExclusionSetKeepsTheSurvivingTicketsInOrderAndNeverRedrawsTheFool(int angel)
    {
        var values = Automatic();
        values[(int)TarotCard.Angel - 1] = angel;
        if (angel == 5)
            values[(int)TarotCard.Death - 1] = 0;
        var odds = Create(values);
        var tickets = Enumerable.Range(0, 100).Select(odds.CardAt).ToArray();
        for (int subset = 0; subset < 1 << Cards.Length; subset++)
        {
            int excluded = subset << 1;
            var remaining = tickets.Where(card => card != TarotCard.Fool && (excluded & (1 << (int)card)) == 0).ToArray();
            if (remaining.Length == 0)
            {
                Assert.Equal(TarotCard.None, odds.Redraw(_ => throw new InvalidOperationException(), excluded));
                continue;
            }
            int calls = 0;
            int Pick(int count)
            {
                Assert.Equal(remaining.Length, count);
                return calls++;
            }
            foreach (var expected in remaining)
                Assert.Equal(expected, odds.Redraw(Pick, excluded));
            Assert.Equal(remaining.Length, calls);
        }
    }

    [Fact]
    public void AFailedExclusiveCardCannotIntroduceZeroWeightCardsOrTheFool()
    {
        foreach (var card in Cards)
        {
            var values = Automatic();
            values[(int)card - 1] = 100;
            var odds = Create(values);
            int excluded = card == TarotCard.Fool ? 0 : 1 << (int)card;
            Assert.Equal(TarotCard.None, odds.Redraw(_ => throw new InvalidOperationException(), excluded));
        }
    }

    [Fact]
    public void InvalidSettingsLeaveTheInputAloneAndReturnTheDefaultPool()
    {
        static void Reject(int[] values)
        {
            var before = (int[])values?.Clone();
            Assert.False(TarotOdds.TryCreate(values, out var odds));
            Assert.Same(TarotOdds.Default, odds);
            Assert.Equal(before, values);
        }

        Reject(null);
        Reject(Automatic()[1..]);
        Reject([.. Automatic(), TarotOdds.Auto]);
        foreach (int invalid in new[] { int.MinValue, -2, 101, int.MaxValue })
        {
            var values = Automatic();
            values[^1] = invalid;
            Reject(values);
        }
        var over = Automatic();
        over[0] = 60;
        over[^1] = 41;
        Reject(over);
        var under = new int[Cards.Length];
        Reject(under);
        under[0] = 99;
        Reject(under);
    }
}
