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

    internal static TarotCard Draw(Func<int, int> pick, TarotOdds odds = null) =>
        (odds ?? TarotOdds.Default).CardAt(pick(100));

    // 首死时只保留本局天使的原概率，其余票全部落到愚者。
    internal static TarotCard LastDraw(Func<int, int> pick, TarotOdds odds) =>
        pick(100) < odds[TarotCard.Angel] ? TarotCard.Angel : TarotCard.Fool;

    internal static TarotCard CardAt(int ticket) => ticket switch
    {
        0 or 1 => TarotCard.Hierophant,
        2 or 3 => TarotCard.Death,
        >= 4 and <= 7 => TarotCard.Fool,
        8 or 9 => TarotCard.Angel,
        10 or 11 => TarotCard.World,
        >= 12 and <= 17 => TarotCard.Sun,
        >= 18 and <= 23 => TarotCard.Moon,
        >= 24 and <= 35 => TarotCard.WheelUp,
        >= 36 and <= 45 => TarotCard.WheelDown,
        >= 46 and <= 48 => TarotCard.Tower,
        >= 49 and <= 56 => TarotCard.HangedMan,
        >= 57 and <= 68 => TarotCard.Lovers,
        >= 69 and <= 71 => TarotCard.Devil,
        >= 72 and <= 87 => TarotCard.Magician,
        >= 88 and <= 99 => TarotCard.Star,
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
