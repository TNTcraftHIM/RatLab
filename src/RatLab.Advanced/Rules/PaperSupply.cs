using System;

namespace RatLab.Advanced;

// 首次补齐两侧所需数量。之后只替代真正退场的纸，一局最多再替代一整份。
internal sealed class PaperSupply
{
    internal const int Target = TaskProgress.PerToilet * 2;
    private int _replacements;
    internal bool Started { get; private set; }

    internal bool Begin(int missing, Func<int, bool> spawn)
    {
        if (missing is < 0 or > Target)
            return false;
        return Started || (Started = missing == 0 || spawn(missing));
    }

    internal bool Replace(int missing, Func<int, bool> spawn)
    {
        if (!Started || missing <= 0 || missing > Target - _replacements || !spawn(missing))
            return false;
        _replacements += missing;
        return true;
    }

    internal void Reset()
    {
        _replacements = 0;
        Started = false;
    }
}
