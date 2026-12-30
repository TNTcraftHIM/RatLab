using System;
using System.Linq;
using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests;

public class TarotRulesTests
{
    private static readonly TarotCard[] Cards =
    [
        TarotCard.Sun, TarotCard.Moon, TarotCard.WheelUp, TarotCard.WheelDown,
        TarotCard.Tower, TarotCard.HangedMan, TarotCard.Fool, TarotCard.Lovers,
        TarotCard.Death, TarotCard.Devil, TarotCard.World, TarotCard.Magician, TarotCard.Star, TarotCard.Hierophant,
        TarotCard.Angel
    ];

    [Fact]
    public void ADrawUsesExactlyOneOfTheHundredTickets()
    {
        var common = Cards.Except([TarotCard.Hierophant, TarotCard.World, TarotCard.Death, TarotCard.Fool,
            TarotCard.Angel, TarotCard.Sun, TarotCard.Moon]);
        TarotCard[] tickets =
        [
            TarotCard.Hierophant, TarotCard.Hierophant, TarotCard.Death, TarotCard.Death,
            .. Enumerable.Repeat(TarotCard.Fool, 4), TarotCard.Angel, TarotCard.Angel,
            TarotCard.World, TarotCard.World,
            .. Enumerable.Repeat(TarotCard.Sun, 8), .. Enumerable.Repeat(TarotCard.Moon, 8),
            .. common.SelectMany(card => Enumerable.Repeat(card, 9))
        ];
        Assert.Equal(100, tickets.Length);
        for (int ticket = 0; ticket < tickets.Length; ticket++)
        {
            int calls = 0;
            var drawn = TarotRules.Draw(count =>
            {
                calls++;
                Assert.Equal(100, count);
                return ticket;
            });
            Assert.Equal(1, calls);
            Assert.Equal(tickets[ticket], TarotRules.CardAt(ticket));
            Assert.Equal(tickets[ticket], drawn);
        }
        Assert.Throws<ArgumentOutOfRangeException>(() => TarotRules.CardAt(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => TarotRules.CardAt(100));
    }

    [Fact]
    public void EveryCardHasAnOutcomeAndOnlyTheFoolCanShowADifferentFace()
    {
        Assert.Equal(0, (int)TarotCard.None);
        Assert.Equal(Cards, Enum.GetValues<TarotCard>().Skip(1));
        for (int i = 0; i < Cards.Length; i++)
        {
            Assert.Equal(i + 1, (int)Cards[i]);
            if (Cards[i] != TarotCard.Fool)
                Assert.Equal(Cards[i], TarotRules.Reveal(Cards[i], _ => throw new InvalidOperationException()));
        }
        var faces = Cards.Where(card => card != TarotCard.Fool).ToArray();
        for (int i = 0; i < faces.Length; i++)
        {
            Assert.Equal(faces[i], TarotRules.Reveal(TarotCard.Fool, count =>
            {
                Assert.Equal(faces.Length, count);
                return i;
            }));
        }
    }

    [Fact]
    public void FoodChangesClampAtEmptyAndFullAndLoversPreservesTheTotal()
    {
        foreach (float start in new[] { 0f, .125f, .5f, .875f, 1f })
        {
            Assert.Equal(1f, TarotRules.Fullness(TarotCard.Sun, start, 0));
            Assert.Equal(0f, TarotRules.Fullness(TarotCard.Moon, start, 1));
            Assert.Equal(Math.Min(start + .25f, 1f), TarotRules.Fullness(TarotCard.WheelUp, start, 0));
            Assert.Equal(Math.Max(start - .25f, 0f), TarotRules.Fullness(TarotCard.WheelDown, start, 1));
            foreach (float other in new[] { 0f, .25f, 1f })
            {
                float first = TarotRules.Fullness(TarotCard.Lovers, start, other);
                float second = TarotRules.Fullness(TarotCard.Lovers, other, start);
                Assert.Equal(first, second);
                Assert.Equal(start + other, first + second);
            }
            foreach (var card in Cards.Where(card => card >= TarotCard.Tower && card != TarotCard.Lovers))
                Assert.Equal(start, TarotRules.Fullness(card, start, 1));
        }
    }

    [Theory]
    [InlineData(0f, 1f, 50)]
    [InlineData(1f, 0f, -50)]
    [InlineData(.5f, .5f, 0)]
    [InlineData(.25f, .5f, 12)]
    [InlineData(.5f, .25f, -12)]
    [InlineData(.25f, 1f, 38)]
    [InlineData(1f, .25f, -38)]
    public void LoversRoundsTheTargetsSignedPercentagePointsToEvenAfterSharing(
        float before, float partner, sbyte expected)
    {
        // 这两组中点都能用二进制精确表示。12.5 向下取偶，37.5 向上取偶。
        float shared = TarotRules.Fullness(TarotCard.Lovers, before, partner);
        Assert.Equal((before + partner) / 2, shared);
        Assert.Equal(expected, TarotRules.ShareDelta(before, shared));
    }

    [Fact]
    public void AValidResultAlwaysUsesAPossiblePairOfRealAndShownCards()
    {
        // 搭档默认编号 0。目标用另一具身体，这里只穷举实牌和牌面。
        var result = new TarotResult { Until = 10, Target = 1 };
        for (int real = 0; real <= byte.MaxValue; real++)
        {
            for (int shown = 0; shown <= byte.MaxValue; shown++)
            {
                result.Card = (TarotCard)real;
                result.Reveal = (TarotCard)shown;
                bool possible = real > 0 && real <= Cards.Length && shown > 0 && shown <= Cards.Length &&
                    (real == 7 ? shown != 7 : real == shown);
                Assert.Equal(possible, result.Valid);
            }
        }
    }
}
