namespace RatLab.Advanced;

/// <summary>同一次抱持中每两次有效按键拉扯一次。只有技能就绪的格斗家累计挣脱进度。</summary>
internal sealed class Struggle
{
#if RATLAB_PRACTICE
    public static int Required => Tuning.Current.FighterTugs;
#else
    public static int Required => (int)RoleRuntime.NumberOr(Job.Fighter, Fighter.EscapeNumber, Tuning.Current.FighterTugs);
#endif
    private ulong _holder;
    private int _count;
    private bool _eligible;

    public int Count(ulong holder) => _holder == holder ? _count : 0;
    public bool NeedsPull(ulong holder) => Count(holder) % 2 != 0;

    // 跨过冷却结束的半组照常施力，不提前攒挣脱次数。
    private int Next(ulong holder, bool canEscape)
    {
        int count = Count(holder);
        return canEscape && (count == 0 || _eligible) ? count + 1 : (count + 1) % 2;
    }

    public bool WillEscape(ulong holder, bool canEscape) => Next(holder, canEscape) >= Required;

    // 一组的第二键须等房主确认已经施力。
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
