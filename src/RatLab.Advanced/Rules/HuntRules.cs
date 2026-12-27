namespace RatLab.Advanced;

/// <summary>零秒瞄准直接锁定，否则瞄准期必须连续可见。锁定后仍可用藏身或钻管解除。</summary>
internal struct HuntRules
{
    private byte _trackSeconds;
    public static double Focus => Tuning.Current.HuntTenths / 10d;
    public static double Duration => Tuning.Current.Track;
    public int Phase { get; private set; }
    public double Until { get; private set; }
    // 脱离提示不阻止下一次瞄准。锁定成功后的冷却由主技计时器管理。
    public bool CanBegin => Phase is 0 or 3;

    public static bool InSight(float distanceSquared, float dot) =>
        distanceSquared <= 9f * 9f && dot >= .99f;

    public void Begin(double now, in Tuning tuning)
    {
        if (!CanBegin)
            return;
        _trackSeconds = tuning.Track;
        Phase = tuning.HuntTenths == 0 ? 2 : 1;
        Until = now + (Phase == 1 ? tuning.HuntTenths / 10d : _trackSeconds);
    }

    public bool Tick(double now, bool eligible, bool visible)
    {
        if (Phase == 0)
            return false;
        if (Phase != 3 && (!eligible || (Phase == 1 && !visible)))
        {
            Phase = 3;
            Until = now + 1;
            return true;
        }
        if (now < Until)
            return false;
        Phase = Phase == 1 ? 2 : 0;
        Until = Phase == 2 ? now + _trackSeconds : 0;
        return true;
    }
}
