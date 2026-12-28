namespace RatLab.Advanced;

/// <summary>只累计同一次抱持中实际扣过力量的拉扯。间隔由 Tug 校验，停顿不清零。</summary>
internal sealed class Struggle
{
    public static int PowerNeeded(in Tuning settings, int pulls = 0) =>
        System.Math.Max(0, settings.StrongTugs - pulls) * settings.PullCost;

    public static int Required => Tuning.Current.StrongTugs;
    private ulong _holder;
    private int _count;

    public int Count(ulong holder) => _holder == holder ? _count : 0;

    public bool RecordTug(ulong holder)
    {
        _count = Count(holder) + 1;
        _holder = holder;
        return _count >= Required;
    }
}
