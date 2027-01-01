using System;

namespace RatLab.Advanced;

// 开局按附近纸团补齐。揭晓后只看本次还需交付多少、全场还有多少，不累计历史损失。
internal sealed class PaperSupply
{
    // 一项任务最多同时缺这么多团：最难一档烧餐巾，再加原版单厕那一份。双厕要的比它少。
    internal const int Target = TaskAmounts.Hardest + TaskAmounts.MoreNapkins + TaskAmounts.Hardest;
    // 抽纸架额外出纸的在场上限。原版纸团和任务缺额补给不占名额。
    internal const int DispenserLimit = 4;
    internal static bool CanDispense(int live) => live is >= 0 and < DispenserLimit;

    internal bool Started { get; private set; }

    internal bool Begin(int missing, Func<int, bool> spawn)
    {
        if (missing is < 0 or > Target)
            return false;
        return Started || (Started = missing == 0 || spawn(missing));
    }

    internal bool Replace(int remaining, int live, Func<int, bool> spawn)
    {
        if (!Started || remaining is < 0 or > Target || live < 0)
            return false;
        return live >= remaining || spawn(remaining - live);
    }

    internal void Reset() => Started = false;
}
