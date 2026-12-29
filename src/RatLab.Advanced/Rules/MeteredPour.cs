using System;

namespace RatLab.Advanced;

// 用单头出酒的毫秒数计量。先按旧开关结清经过的时间，再接收这次开关或饮酒。
internal sealed class MeteredPour
{
    internal const int MinMarks = 85, MaxMarks = 100, SipMarks = 15, Rate = 5, HoldSeconds = 2;
    internal const int Mark = 1000 / Rate, Low = MinMarks * Mark, High = MaxMarks * Mark;
    internal const int Spill = (MaxMarks + SipMarks) * Mark, OverflowCode = Spill / Mark + 1, Complete = OverflowCode + 1;
    private const int HoldMs = HoldSeconds * 1000;
    private readonly ulong[] _openers = new ulong[3];
    private long _time;
    private int _hold;
    private bool _revealed;

    internal bool Locked { get; private set; }
    internal int Taps { get; private set; }
    internal int Amount { get; private set; }
    internal bool Overflow => Amount > Spill;
    internal ulong? Winner { get; private set; }
    internal bool Done => Winner.HasValue;

    // 不把 84.9 和 100.1 舍入到可以交单的区间。
    internal int Status => Done ? Complete : Amount > High ? (Amount + Mark - 1) / Mark : Amount / Mark;

    internal bool Reveal(long nowMs, int actualOpenMask)
    {
        if (_revealed || nowMs < 0 || actualOpenMask != 0)
            return false;
        _time = nowMs;
        _revealed = true;
        return true;
    }

    internal bool Advance(long nowMs)
    {
        if (!_revealed || Done || nowMs < _time)
            return false;
        int dt = (int)Math.Min(Spill + HoldMs + 1, nowMs - _time);
        _time = nowMs;
        if (Locked || dt == 0 || Overflow)
            return true;
        if (Taps != 0)
        {
            int count = (Taps & 1) + ((Taps >> 1) & 1) + ((Taps >> 2) & 1);
            Amount = Math.Min(Spill + 1, Amount + count * dt);
        }
        else
        {
            int held = Math.Min(dt, _hold);
            _hold -= held;
            Amount = Math.Max(0, Amount - (dt - held));
        }
        return true;
    }

    internal bool SetLock(long nowMs, bool locked)
    {
        if (!Advance(nowMs))
            return false;
        Locked = locked;
        return true;
    }

    // rat 是已核验的鼠身编号，厨师只能关阀。每个把手单独记开阀者。
    internal bool ConfirmTap(long nowMs, int tap, bool open, ulong? rat)
    {
        if (!Advance(nowMs) || Locked || tap is < 0 or > 2)
            return false;
        int bit = 1 << tap;
        if (((Taps & bit) != 0) == open || (open && (!rat.HasValue || Overflow)))
            return false;
        if (open)
        {
            _openers[tap] = rat.Value;
            Taps |= bit;
            _hold = 0;
            return true;
        }
        Taps &= ~bit;
        if (Taps != 0)
            return true;
        if (Amount > High)
            Amount = 0;
        else if (Amount < Low)
            _hold = HoldMs;
        else
            Winner = rat ?? _openers[tap];
        return true;
    }

    // 原生醉意可以超过 1。只认尚未满醉时这一次确实增加的部分，喝酒永不直接交单。
    internal bool ConfirmSip(long nowMs, int sourceTap, double before, double after)
    {
        if (!Advance(nowMs) || Locked || sourceTap is < 0 or > 2 || (Taps & (1 << sourceTap)) == 0 ||
            Amount <= High || Overflow || !(before >= 0 && before < 1 && after > before && after < double.PositiveInfinity))
            return false;
        double gain = Math.Min(.2, Math.Min(after, 1) - before);
        int removed = (int)Math.Round(gain * (SipMarks * Mark / .2));
        if (removed == 0)
            return false;
        Amount -= removed;
        return true;
    }
}
