using System;

namespace RatLab.Advanced;

/// <summary>全体厨师共用敲锅冷却，预警结束后才判定哪些老鼠在移动。</summary>
internal sealed class Listen
{
    public const float Windup = 1f;
    public const float Cooldown = 30f;
    public const float Radius = 6f;
    public const float MarkerSeconds = 2.5f;
    public const float SafeRadius = 3f;
    public int Sequence { get; private set; }
    public bool Pending { get; private set; }
    public float StartedAt { get; private set; }

    public float Remaining(float now) => Sequence == 0 ? 0f : Math.Max(0f, StartedAt + Cooldown - now);

    public bool TryBegin(float now, bool emptyHands, float distanceToCage, bool listen = true)
    {
        if (Pending || !emptyHands || distanceToCage <= SafeRadius || Remaining(now) != 0f)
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

    public static bool Audible(float sqrDistance, float sqrHorizontalSpeed, bool free) =>
        free && sqrDistance <= Radius * Radius && sqrHorizontalSpeed > 0.5f * 0.5f;
}
