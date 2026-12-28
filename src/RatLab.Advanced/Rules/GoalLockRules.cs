namespace RatLab.Advanced;

internal sealed class GoalLockRules
{
    private double _reported;
    public double Until { get; private set; }

    // 同一次原版判定可以扣两星，整批结算完才开始一次暂停。
    public void Settled(int before, int after, int seconds, double now)
    {
        if (after <= 0 || seconds <= 0)
            Until = 0;
        else if (after < before && now >= Until)
            Until = now + seconds;
    }

    public bool Tick(double now)
    {
        if (now >= Until)
            Until = 0;
        if (Until == _reported)
            return false;
        _reported = Until;
        return true;
    }

    public void Reset() => Until = _reported = 0;
}
