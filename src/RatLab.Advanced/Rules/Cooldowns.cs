using System;
using System.Collections.Generic;

namespace RatLab.Advanced;

// 每人每个职业一份冷却。格斗者爆发和挣脱各自计时，增益只跟随触发时的身体。
internal sealed partial class Cooldowns
{
    private readonly Dictionary<(ulong Id, Job Job), (ulong Actor, double At)> _last = new();
    private readonly Dictionary<(ulong Id, ulong Actor), double> _fighterEscape = new();

    public static float Duration(Job job) => job switch
    {
        Job.Trickster => Tuning.Current.TricksterCd,
        Job.Fighter => Tuning.Current.FighterCd,
        Job.Shaman => Tuning.Current.ThunderCd,
        Job.Magician => Tuning.Current.SwapCd,
        Job.Puppeteer => Tuning.Current.PuppetCd,
        Job.Tarot => Tuning.Current.TarotCooldown,
        _ => 0f
    };

    public float Wait(Job job, ulong id, double now) =>
        _last.TryGetValue((id, job), out var use)
            ? (float)Math.Max(0, use.At + Duration(job) - now) : 0f;

    public float EscapeWait(ulong id, double now) =>
        _fighterEscape.TryGetValue((id, 0), out var use)
            ? (float)Math.Max(0, use + Tuning.Current.FighterCd - now) : 0f;

    public double BoostUntil(Job job, ulong id, ulong actor)
    {
        if (!_last.TryGetValue((id, job), out var use) || use.Actor != actor)
            return 0;
        return job switch
        {
            Job.Fighter => use.At + Balance.StaminaSeconds,
            Job.Trickster => use.At + Balance.BoostSeconds,
            _ => 0
        };
    }

    public bool TryUse(Job job, ulong id, ulong actor, double now, Func<bool> activate)
    {
        if (Wait(job, id, now) > 0 || !activate())
            return false;
        _last[(id, job)] = (actor, now);
        return true;
    }

    public bool TryEscape(ulong id, double now, Func<bool> activate)
    {
        if (EscapeWait(id, now) > 0 || !activate())
            return false;
        _fighterEscape[(id, 0)] = now;
        return true;
    }
}
