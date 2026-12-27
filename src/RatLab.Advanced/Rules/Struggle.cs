namespace RatLab.Advanced;

/// <summary>只认同一次抱持中有节奏的按键，按住不连发。中断后从头来。</summary>
internal sealed class Struggle
{
    public static int Required => Tuning.Current.EscapePresses;
    // 服务器秒数相加可能让恰好 0.12 或 1.2 秒的输入跨过浮点边界。
    private const double Tolerance = 1e-9;
    private ulong _holder;
    private double _last;
    private int _count;

    public int Count(ulong holder, double now) => _holder == holder && now <= _last + 1.2 + Tolerance ? _count : 0;

    public bool Press(ulong holder, double now)
    {
        int current = Count(holder, now);
        if (current > 0 && now + Tolerance < _last + .12)
            return false;
        _holder = holder;
        _last = now;
        _count = current + 1;
        return true;
    }
}
