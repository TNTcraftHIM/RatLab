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
        TarotCard.Tower, TarotCard.Judgement, TarotCard.Fool, TarotCard.Lovers
    ];

    [Fact]
    public void EveryCardHasAnOutcomeAndOnlyTheFoolCanShowADifferentFace()
    {
        Assert.Equal(0, (int)TarotCard.None);
        var draws = new TarotCard[Cards.Length];
        for (int i = 0; i < Cards.Length; i++)
        {
            Assert.Equal(i + 1, (int)Cards[i]);
            draws[i] = TarotRules.Draw(count =>
            {
                Assert.Equal(8, count);
                return i;
            });
            if (Cards[i] != TarotCard.Fool)
                Assert.Equal(Cards[i], TarotRules.Reveal(Cards[i], _ => throw new InvalidOperationException()));
        }
        Assert.Equal(Cards, draws.OrderBy(card => card));
        var faces = new TarotCard[Cards.Length - 1];
        for (int i = 0; i < faces.Length; i++)
        {
            faces[i] = TarotRules.Reveal(TarotCard.Fool, count =>
            {
                Assert.Equal(7, count);
                return i;
            });
        }
        Assert.Equal(Cards.Where(card => card != TarotCard.Fool), faces.OrderBy(card => card));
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
            foreach (var card in new[] { TarotCard.Tower, TarotCard.Judgement, TarotCard.Fool })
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
        var result = new TarotResult { Until = 10 };
        for (int real = 0; real <= byte.MaxValue; real++)
        {
            for (int shown = 0; shown <= byte.MaxValue; shown++)
            {
                result.Card = (TarotCard)real;
                result.Reveal = (TarotCard)shown;
                bool possible = real is >= 1 and <= 8 && shown is >= 1 and <= 8 &&
                    (real == 7 ? shown != 7 : real == shown);
                Assert.Equal(possible, result.Valid);
            }
        }
    }
}
