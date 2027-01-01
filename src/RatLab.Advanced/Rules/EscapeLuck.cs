using System;

namespace RatLab.Advanced;

internal static class EscapeLuck
{
    // 房主指定每次普通拉扯有 0.1% 的机会松手，笼内每次判定有 0.05% 的机会脱身。
    private const int HandTickets = 1000;
    private const int CageTickets = 2000;

    internal static bool Hand(Func<int, int, int> range) => range(0, HandTickets) == 1;
    internal static bool Cage(Func<int, int, int> range) => range(0, CageTickets) == 1;
}
