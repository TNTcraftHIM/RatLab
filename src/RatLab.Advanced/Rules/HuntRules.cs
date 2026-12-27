namespace RatLab.Advanced;

/// <summary>瞄准期必须连续可见。锁定后仍可用藏身或钻管解除。</summary>
internal struct HuntRules
{
    public const double Focus = .7;
    public const double Duration = 5;
    public int Phase { get; private set; }
    public double Until { get; private set; }

    public static bool InSight(float distanceSquared, float dot) =>
        distanceSquared <= 9f * 9f && dot >= .99f;

    public void Begin(double now)
    {
        Phase = 1;
        Until = now + Focus;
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
        Until = Phase == 2 ? now + Duration : 0;
        return true;
    }
}
