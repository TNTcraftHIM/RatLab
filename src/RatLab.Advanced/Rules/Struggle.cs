namespace RatLab.Advanced;

/// <summary>只认同一次抱持中有节奏的按键，按住不连发。中断后从头来。</summary>
internal sealed class Struggle
{
    public const int Required = 4;
    private ulong _holder;
    private double _last;
    private int _count;

    public int Count(ulong holder, double now) => _holder == holder && now - _last <= 1.2 ? _count : 0;

    public bool Press(ulong holder, double now)
    {
        int current = Count(holder, now);
        if (current > 0 && now - _last < .12)
            return false;
        _holder = holder;
        _last = now;
        _count = current + 1;
        return true;
    }
}
