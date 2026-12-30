using System;

namespace RatLab.Advanced;

internal enum TarotCard : byte { None, Sun, Moon, WheelUp, WheelDown, Tower, Judgement, Fool, Lovers }

internal static class TarotRules
{
    private const int Count = (int)TarotCard.Lovers;

    internal static TarotCard Draw(Func<int, int> pick) => (TarotCard)(1 + pick(Count));

    // 先平分原值，再换算给两人看的整百分点。搭档取反，避免两边独立取整。
    internal static sbyte ShareDelta(float before, float shared) => (sbyte)Math.Round((shared - before) * 100f);

    // 愚者只借用另一张牌的画面。实际结算始终使用第一次抽到的牌。
    internal static TarotCard Reveal(TarotCard card, Func<int, int> pick)
    {
        if (card != TarotCard.Fool)
            return card;
        int face = 1 + pick(Count - 1);
        return (TarotCard)(face < (int)TarotCard.Fool ? face : face + 1);
    }

    internal static float Fullness(TarotCard card, float current, float partner = 0f) => card switch
    {
        TarotCard.Sun => 1f,
        TarotCard.Moon => 0f,
        TarotCard.WheelUp => Math.Min(1f, current + .25f),
        TarotCard.WheelDown => Math.Max(0f, current - .25f),
        TarotCard.Lovers => (current + partner) * .5f,
        _ => current
    };
}
