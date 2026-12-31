using System;
using System.Collections.Generic;

namespace RatLab.Advanced;

// 格斗家挣脱独立冷却，时长随本局数值传入。
internal sealed partial class Cooldowns
{
    private readonly Dictionary<ulong, double> _escapeReady = new();

    public float EscapeWait(ulong id, double now) =>
        _escapeReady.TryGetValue(id, out double readyAt)
            ? (float)Math.Max(0, readyAt - now) : 0f;

    public double EscapeReadyAt(ulong id) =>
        _escapeReady.TryGetValue(id, out double readyAt) ? readyAt : 0d;

    public bool TryEscape(ulong id, double now, float cooldown, Func<bool> activate)
    {
        if (EscapeWait(id, now) > 0 || !activate())
            return false;
        _escapeReady[id] = now + cooldown;
        return true;
    }
}
