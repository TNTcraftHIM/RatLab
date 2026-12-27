namespace RatLab.Advanced;

/// <summary>敲锅预警与结算共用服务器时间，同一声只取一次样。</summary>
internal sealed class Listen
{
    public static float Windup => Tuning.Current.WarningTenths / 10f;
    public static float MarkerSeconds => Tuning.Current.EchoTenths / 10f;
    public int Sequence { get; private set; }
    public bool Pending { get; private set; }
    public double Until { get; private set; }

    public bool TryBegin(double now)
    {
        if (Pending)
            return false;
        Until = now + Windup;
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
