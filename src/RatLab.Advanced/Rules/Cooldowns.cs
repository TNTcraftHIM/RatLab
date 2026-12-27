using System;
using System.Collections.Generic;

namespace RatLab.Advanced;

/// <summary>每局重建。冷却跟玩家，短冲跟本次身体，呼雷全队共用。</summary>
internal sealed class Cooldowns
{
    private readonly Dictionary<ulong, (ulong Actor, double At)> _last = new();
    private double _stormReady;

    public static float Duration(Job job) => job switch
    {
        Job.Trickster => 30f,
        Job.Fighter => 60f,
        Job.Shaman => 40f,
        _ => 0f
    };

    public float Wait(Job job, ulong id, double now)
    {
        if (job == Job.Shaman)
            return (float)Math.Max(0, _stormReady - now);
        return _last.TryGetValue(id, out var use) ? (float)Math.Max(0, use.At + Duration(job) - now) : 0;
    }

    public double BoostUntil(ulong id, ulong actor) =>
        _last.TryGetValue(id, out var use) && use.Actor == actor ? use.At + Balance.BoostSeconds : 0;

    public bool TryUse(Job job, ulong id, ulong actor, double now, Func<bool> activate)
    {
        if (Wait(job, id, now) > 0 || !activate())
            return false;
        if (job == Job.Shaman)
            _stormReady = now + Duration(job);
        else
            _last[id] = (actor, now);
        return true;
    }
}
