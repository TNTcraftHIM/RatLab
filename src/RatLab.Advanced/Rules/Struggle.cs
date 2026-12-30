namespace RatLab.Advanced;

/// <summary>每两键尝试一次拉扯。只有就绪的格斗家能在拉扯间隔内继续累计挣脱进度。</summary>
internal sealed class Struggle
{
    public static int Required => Tuning.Current.FighterTugs;
    private ulong _holder;
    private int _count;
    private bool _eligible;

    public int Count(ulong holder) => _holder == holder ? _count : 0;
    public bool NeedsPull(ulong holder) => Count(holder) % 2 != 0;

    // 跨过冷却结束的半组照常施力，不提前攒挣脱次数。
    public bool CountsForEscape(ulong holder, bool canEscape) =>
        canEscape && (Count(holder) == 0 || _eligible);

    private int Next(ulong holder, bool canEscape)
    {
        int next = Count(holder) + 1;
        return CountsForEscape(holder, canEscape) ? next : next % 2;
    }

    public bool WillEscape(ulong holder, bool canEscape) => Next(holder, canEscape) >= Required;

    // 只记录房主接受的这一次按键。达标后本次抱持不再保留满条。
    public bool RecordPress(ulong holder, bool canEscape)
    {
        _count = Next(holder, canEscape);
        _holder = holder;
        _eligible = canEscape;
        if (_count < Required)
            return false;
        _count = 0;
        return true;
    }
}
