namespace RatLab.Advanced;

internal sealed class GoalLockRules
{
    internal const int BaseSeconds = 30;
    internal const int MaxSeconds = 60;

    // 以一厨七鼠为基准。七鼠增到十五鼠时，默认 30 秒只多一个旧冷却档差（4 秒）。
    // 每只鼠调整设定值的 4 / (8 × 30) = 1/60。这个比例与可设的最大秒数无关。
    internal static int ScaleSeconds(int configuredSeconds, int rats)
    {
        if (configuredSeconds <= 0)
            return 0;
        if (rats <= 0)
            return configuredSeconds;
        const int baselineRats = 7;
        const double steps = 60;
        double seconds = configuredSeconds * (steps + rats - baselineRats) / steps;
        double rounded = System.Math.Round(seconds, System.MidpointRounding.AwayFromZero);
        return (int)System.Math.Min(MaxSeconds, rounded);
    }

    // 两个服务器时刻相减可能把 15 秒还原为 15.000000000000002，整秒提示不能多跳一秒。
    public static int DisplaySeconds(double remaining) =>
        remaining > 0 ? System.Math.Max(1, (int)System.Math.Ceiling(remaining - 1e-7)) : 0;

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
