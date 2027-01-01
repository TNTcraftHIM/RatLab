using System;

namespace RatLab.Advanced;

// 三项任务沿用原版堵马桶的难度档（2、3、4），只有餐巾和蜡烛额外加量。
internal static class TaskAmounts
{
    internal const int MoreNapkins = 2, MoreCandles = 1;
    // 原版最难一档堵马桶要的团数。
    internal const int Hardest = TaskProgress.PerToilet;

    // 餐厅里没那么多袋子时，有几袋割几袋。
    internal static int Sacks(int clog, int found) => Math.Min(clog, found);
    internal static int Napkins(int clog) => clog + MoreNapkins;
    internal static int Candles(int clog) => clog + MoreCandles;
}
