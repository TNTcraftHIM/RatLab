namespace RatLab.Advanced;

/// <summary>敲锅预警与结算共用服务器时间，同一声只取一次样。</summary>
internal sealed class Listen
{
    public const float FollowWindow = 6f;
    public const float FollowWindup = .4f;
    public const float RootSeconds = .6f;
    public const float ExtraCooldown = 5f;
    public static float Windup => Tuning.Current.WarningTenths / 10f;
    public static float MarkerSeconds => Tuning.Current.EchoTenths / 10f;
    public int Sequence { get; private set; }
    public bool Pending { get; private set; }
    public double Until { get; private set; }
    public bool Follow { get; private set; }
    // 结算后 Until 是地面标记消失时刻，追加窗口与定身各自从本次结算起算。
    public double FollowUntil => Until - MarkerSeconds + FollowWindow;
    public double RootUntil => Until - MarkerSeconds + RootSeconds;

    public bool CanFollow(double now) => Sequence > 0 && !Follow && !Pending && now < FollowUntil;

    public bool TryBegin(double now, bool follow = false)
    {
        if (Pending || (follow && !CanFollow(now)))
            return false;
        Follow = follow;
        Until = now + (follow ? FollowWindup : Windup);
        Sequence++;
        Pending = true;
        return true;
    }

    public bool TryResolve(double now)
    {
        if (!Pending || now < Until)
            return false;
        Pending = false;
        Until = now + MarkerSeconds;
        return true;
    }

    public static bool Audible(float velocityX, float velocityZ) =>
        velocityX * velocityX + velocityZ * velocityZ > 0.5f * 0.5f;
}
