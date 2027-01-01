using System;

namespace RatLab.Rooms;

internal enum StormPhase { Lit, Warning, Dark }

/// <summary>血月哪一刻打雷变暗。只由服务器时间算出，各端自己算，结果一样，不用发消息。</summary>
internal static class StormClock
{
    // 每 50 秒打一次雷，在这一段的第 12～34 秒之间，时刻由段号打乱。每次暗 10～18 秒，两次变暗之间亮 10～62 秒。都待试玩。
    internal const double Slot = 50, Earliest = 12, Latest = 34;
    internal const double Warning = 1.5, ShortestDark = 10, LongestDark = 18;

    /// <summary>这一刻在哪个阶段，这个阶段已经过了几秒。</summary>
    internal static (StormPhase Phase, double Elapsed) At(double time)
    {
        long slot = (long)Math.Floor(time / Slot);
        double sinceStrike = time - Strike(slot);
        if (sinceStrike is >= -Warning and < 0)
            return (StormPhase.Warning, sinceStrike + Warning);
        // 这一段的雷还没到，就接着算上一段：上一次可能还没暗完。
        if (sinceStrike < 0)
            sinceStrike = time - Strike(--slot);
        double dark = Dark(slot);
        return sinceStrike < dark ? (StormPhase.Dark, sinceStrike) : (StormPhase.Lit, sinceStrike - dark);
    }

    internal static double Strike(long slot) => slot * Slot + Earliest + (Latest - Earliest) * Unit(slot);

    /// <summary>这一段的雷打完以后暗多久。取反后的段号和打雷时刻用的不是同一个数，两样各变各的。</summary>
    internal static double Dark(long slot) => ShortestDark + (LongestDark - ShortestDark) * Unit(~slot);

    /// <summary>第几段对应的 0 到 1 之间的小数。没画完的餐厅换边也用它。</summary>
    // 相邻的段号要散开，用 SplitMix64 打乱。取高 53 位正好是 0 到 1 之间的小数。
    internal static double Unit(long slot)
    {
        ulong mix = unchecked((ulong)slot * 0x9E3779B97F4A7C15UL + 0x9E3779B97F4A7C15UL);
        mix = unchecked((mix ^ (mix >> 30)) * 0xBF58476D1CE4E5B9UL);
        mix = unchecked((mix ^ (mix >> 27)) * 0x94D049BB133111EBUL);
        mix ^= mix >> 31;
        return (mix >> 11) * (1.0 / (1UL << 53));
    }
}
