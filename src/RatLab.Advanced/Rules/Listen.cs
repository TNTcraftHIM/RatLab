using System;

namespace RatLab.Advanced;

/// <summary>开局按鼠数锁定厨师主技冷却。敲锅在预警结束时判定移动。</summary>
internal sealed class Listen
{
    public static float Windup => Tuning.Current.WarningTenths / 10f;
    public static float MarkerSeconds => Tuning.Current.EchoTenths / 10f;
    public float Cooldown { get; }
    public int Sequence { get; private set; }
    public bool Pending { get; private set; }
    public float StartedAt { get; private set; }

    public Listen(int rats = 1) => Cooldown = rats >= 12 ? Tuning.Current.ChefLargeCd :
        rats >= 8 ? Tuning.Current.ChefMidCd : Tuning.Current.ChefCd;

    public float Remaining(float now) => Sequence == 0 ? 0f : Math.Max(0f, Cooldown - (now - StartedAt));

    public bool CanBegin(float now, bool emptyHands) => !Pending && emptyHands && Remaining(now) == 0;

    public bool TryBegin(float now, bool emptyHands, bool listen = true)
    {
        if (!CanBegin(now, emptyHands))
            return false;
        StartedAt = now;
        Sequence++;
        Pending = listen;
        return true;
    }

    public bool TryResolve(float now)
    {
        if (!Pending || now < StartedAt + Windup)
            return false;
        Pending = false;
        return true;
    }

    public static bool Audible(float velocityX, float velocityZ) =>
        velocityX * velocityX + velocityZ * velocityZ > 0.5f * 0.5f;
}
