using System;

namespace RatLab.Advanced;

internal enum TarotCard : byte
{
    None, Sun, Moon, WheelUp, WheelDown, Tower, HangedMan, Fool, Lovers,
    Death, Devil, World, Magician, Star, Hierophant, Angel
}

internal static class TarotRules
{
    internal const TarotCard Last = TarotCard.Angel;

    private static readonly TarotCard[] Common =
    {
        TarotCard.WheelUp, TarotCard.WheelDown, TarotCard.Tower, TarotCard.HangedMan,
        TarotCard.Lovers, TarotCard.Devil, TarotCard.Magician, TarotCard.Star
    };

    internal static TarotCard Draw(Func<int, int> pick, TarotOdds odds = null) =>
        (odds ?? TarotOdds.Default).CardAt(pick(100));

    // 前十二票给五种特殊牌，太阳和月亮各八票，余下八种牌各九票。
    internal static TarotCard CardAt(int ticket) => ticket switch
    {
        0 or 1 => TarotCard.Hierophant,
        2 or 3 => TarotCard.Death,
        >= 4 and <= 7 => TarotCard.Fool,
        8 or 9 => TarotCard.Angel,
        10 or 11 => TarotCard.World,
        >= 12 and <= 19 => TarotCard.Sun,
        >= 20 and <= 27 => TarotCard.Moon,
        >= 28 and < 100 => Common[(ticket - 28) / 9],
        _ => throw new ArgumentOutOfRangeException(nameof(ticket))
    };

    // 先平分原值，再换算给两人看的整百分点。搭档取反，避免两边独立取整。
    internal static sbyte ShareDelta(float before, float shared) => (sbyte)Math.Round((shared - before) * 100f);

    // 愚者只借用另一张牌的画面。假面独立等概率抽取，不参与牌效结算。
    internal static TarotCard Reveal(TarotCard card, Func<int, int> pick)
    {
        if (card != TarotCard.Fool)
            return card;
        int face = 1 + pick((int)Last - 1);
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
