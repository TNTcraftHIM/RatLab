using System;

namespace RatLab.Advanced;

// 三项任务都按原版堵马桶的三档（2、3、4）各加几份，房主 #16026。加几份待试玩。
internal static class TaskAmounts
{
    internal const int MoreSacks = 1, MoreNapkins = 2, MoreCandles = 1;
    // 原版最难一档堵马桶要的团数。
    internal const int Hardest = TaskProgress.PerToilet;

    // 餐厅里没那么多袋子时，有几袋割几袋。
    internal static int Sacks(int clog, int found) => Math.Min(clog + MoreSacks, found);
    internal static int Napkins(int clog) => clog + MoreNapkins;
    internal static int Candles(int clog) => clog + MoreCandles;
}
