using System;

namespace RatLab.Advanced;

internal sealed class TarotOdds
{
    internal const int Auto = -1;
    private const int Count = (int)TarotRules.Last;
    private static readonly TarotCard[] Order = new TarotCard[Count];
    internal static readonly TarotOdds Default;
    private readonly int[] _values;

    // 初抽票的顺序与牌号不同。权重和顺序都从原票池读取，愚者假面仍由 TarotRules.Reveal 决定。
    static TarotOdds()
    {
        var weights = new int[Count];
        int next = 0;
        for (int ticket = 0; ticket < 100; ticket++)
        {
            var card = TarotRules.CardAt(ticket);
            if (weights[(int)card - 1]++ == 0)
                Order[next++] = card;
        }
        Default = new TarotOdds(weights);
    }

    private TarotOdds(int[] values) => _values = values;

    internal int this[TarotCard card] => _values[(int)card - 1];

    internal static bool TryCreate(int[] values, out TarotOdds odds)
    {
        odds = Default;
        if (values == null || values.Length != Count)
            return false;

        int remaining = 100, weight = 0;
        bool changed = false;
        for (int i = 0; i < Count; i++)
        {
            int value = values[i];
            if (value == Auto)
                weight += Default._values[i];
            else
            {
                if (value < 0 || value > remaining)
                    return false;
                remaining -= value;
                changed |= value != Default._values[i];
            }
        }
        if (!changed)
            return true;
        if (weight == 0 && remaining != 0)
            return false;

        var allocated = (int[])values.Clone();
        var remainders = new int[Count];
        int left = remaining;
        for (int i = 0; i < Count; i++)
        {
            if (values[i] != Auto)
                continue;
            allocated[i] = Math.DivRem(remaining * Default._values[i], weight, out remainders[i]);
            left -= allocated[i];
        }

        // 余票只分给有正余数的自动牌。同余时保留先出现的小牌号，每张至多补一票。
        while (left-- > 0)
        {
            int best = 0;
            for (int i = 1; i < Count; i++)
                if (remainders[i] > remainders[best])
                    best = i;
            allocated[best]++;
            remainders[best] = 0;
        }
        odds = new TarotOdds(allocated);
        return true;
    }

    internal TarotCard CardAt(int ticket) => Select(ticket, 0);

    // 只有初抽能抽到愚者。重抽保留其余牌原有的票数，不再按百分比取整。
    internal TarotCard Redraw(Func<int, int> pick, int excluded)
    {
        excluded |= 1 << (int)TarotCard.Fool;
        int remaining = 0;
        foreach (var card in Order)
            if ((excluded & (1 << (int)card)) == 0)
                remaining += this[card];
        return remaining == 0 ? TarotCard.None : Select(pick(remaining), excluded);
    }

    private TarotCard Select(int ticket, int excluded)
    {
        if (ticket >= 0)
            foreach (var card in Order)
                if ((excluded & (1 << (int)card)) == 0 && (ticket -= this[card]) < 0)
                    return card;
        throw new ArgumentOutOfRangeException(nameof(ticket));
    }
}
