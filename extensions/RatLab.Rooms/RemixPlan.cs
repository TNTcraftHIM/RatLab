using System;

namespace RatLab.Rooms;

// 6 套布局 × 2 个铃位 × 2 种主题。仅房主决定具体组合，双方从同一编号解码。
internal sealed class RemixPlan
{
    internal const byte Mode = 3;
    internal const int Layouts = 6;
    private const int Cycle = Layouts * 4;
    internal int Seed { get; }
    internal int Layout => Seed % Layouts;
    internal int Spot => Seed / Layouts % 2;
    internal LevelTheme Theme => Seed % Cycle < Cycle / 2 ? LevelTheme.Regular : LevelTheme.Holidays;

    internal RemixPlan(int seed)
    {
        if (seed is < 0 or >= RoomPlan.CandidateLimit)
            throw new ArgumentOutOfRangeException(nameof(seed));
        Seed = seed;
    }

    internal static int Select(int candidate, LevelTheme theme, int choice = 0)
    {
        // 鼠道厨房暂只支持手选，普通随机池仍保留 A 至 E。
        int layout = choice == 0 ? candidate % (Layouts - 1) : choice - 1;
        return candidate / Cycle * Cycle + (theme == LevelTheme.Holidays ? Cycle / 2 : 0) +
            candidate / Layouts % 2 * Layouts + layout;
    }
}
