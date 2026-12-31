using System;
using System.Collections.Generic;

namespace RatLab.Advanced;

// 每人每个职业一份冷却。格斗家挣脱另记一份独立冷却，时长随本局数值传入。
internal sealed partial class Cooldowns
{
    private readonly Dictionary<(ulong Id, Job Job), (ulong Actor, double At)> _last = new();
    private readonly Dictionary<ulong, double> _escapeReady = new();

    public static float Duration(Job job) => job switch
    {
        Job.Shaman => Tuning.Current.ThunderCd,
        Job.Tarot => Tuning.Current.TarotCooldown,
        _ => 0f
    };

    public float Wait(Job job, ulong id, double now) =>
        _last.TryGetValue((id, job), out var use)
            ? (float)Math.Max(0, use.At + Duration(job) - now) : 0f;

    public float EscapeWait(ulong id, double now) =>
        _escapeReady.TryGetValue(id, out double readyAt)
            ? (float)Math.Max(0, readyAt - now) : 0f;

    public double EscapeReadyAt(ulong id) =>
        _escapeReady.TryGetValue(id, out double readyAt) ? readyAt : 0d;

    public bool TryUse(Job job, ulong id, ulong actor, double now, Func<bool> activate)
    {
        if (Wait(job, id, now) > 0 || !activate())
            return false;
        _last[(id, job)] = (actor, now);
        return true;
    }

    public bool TryEscape(ulong id, double now, float cooldown, Func<bool> activate)
    {
        if (EscapeWait(id, now) > 0 || !activate())
            return false;
        _escapeReady[id] = now + cooldown;
        return true;
    }
}
