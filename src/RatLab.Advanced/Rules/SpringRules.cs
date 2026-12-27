using System;

namespace RatLab.Advanced;

// 跳板鼠不重复发放。每端只记本机玩家是否已经借过这一次跳板。
internal struct SpringRules
{
    public const float Duration = 3f;
    public const float ExtraJump = .4f;
    public ulong Actor { get; private set; }
    public double Start { get; private set; }
    public bool Open { get; private set; }
    private bool _seen, _used;

    public bool Begin(ulong actor, double start, double now)
    {
        if ((_seen && start <= Start) || !(now - start is >= -.3 and < Duration))
            return false;
        Actor = actor;
        Start = start;
        _seen = Open = true;
        _used = false;
        return true;
    }

    public bool End(ulong actor, double start)
    {
        if (!Open || Actor != actor || Start != start)
            return false;
        Open = false;
        return true;
    }

    public float Left(double now) => Open && now - Start is >= 0 and < Duration
        ? (float)(Start + Duration - now) : 0;

    public static bool Anchored(float distanceSquared) => distanceSquared <= .18f * .18f;

    public static bool Near(float x, float y, float z) =>
        Math.Abs(y) <= .12f && x * x + z * z <= .55f * .55f;

    public bool Available(ulong actor, double now) => !_used && actor != Actor && Left(now) > 0;

    public bool TryJump(ulong actor, double now, bool pressed, bool inReach)
    {
        if (!pressed || !inReach || !Available(actor, now))
            return false;
        _used = true;
        return true;
    }
}
