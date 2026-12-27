using System;
using System.Collections.Generic;

namespace RatLab.Advanced;

/// <summary>同一局只有一张小票。保留最后的时间戳，防止重复消息复活已撕掉的纸。</summary>
internal sealed class TicketRules
{
    public const double Seconds = 10;
    public const float HalfWidth = .8f;
    public const float HalfDepth = .09f;
    private readonly HashSet<ulong> _initial = new();
    public double Start { get; private set; } = -1;
    public ulong Actor { get; private set; }
    public bool Open { get; private set; }

    public bool Place(ulong actor, double start, double now)
    {
        if (!(start >= 0 && start > Start && now < start + Seconds && start < double.PositiveInfinity))
            return false;
        Actor = actor;
        Start = start;
        Open = true;
        _initial.Clear();
        return true;
    }

    public bool End(ulong actor, double start)
    {
        if (!Open || Actor != actor || Start != start)
            return false;
        Open = false;
        _initial.Clear();
        return true;
    }

    public bool Expired(double now) => now >= Start + Seconds;

    public void Seed(HashSet<ulong> touching) => _initial.UnionWith(touching);

    public bool NewContact(HashSet<ulong> touching, double now)
    {
        if (!Open || now < Start || Expired(now))
            return false;
        // 已经压住纸的物体离开后，下一次压到纸也算新接触。
        _initial.IntersectWith(touching);
        return touching.Count > _initial.Count;
    }

    // 只测当前足底，不连线补算换位途中或跳跃轨迹。
    public static bool Foot(float x, float y, float z, float radius)
    {
        float dx = Math.Max(0, Math.Abs(x) - HalfWidth);
        float dz = Math.Max(0, Math.Abs(z) - HalfDepth);
        return y >= -.055f && y <= .055f && dx * dx + dz * dz <= radius * radius;
    }
}
