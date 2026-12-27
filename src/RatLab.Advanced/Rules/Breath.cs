using System;

namespace RatLab.Advanced;

/// <summary>换角色时打断屏息，保留本人的冷却。</summary>
internal sealed class Breath
{
    public const double Windup = 0.6;
    public static double Duration => Tuning.Current.BreathSeconds;
    public static double Cooldown => Tuning.Current.BreathCd;

    internal readonly struct Chef
    {
        public readonly ulong Actor;
        public readonly bool Prone;
        public readonly bool Eligible;

        public Chef(ulong actor, bool prone, bool eligible)
        {
            Actor = actor;
            Prone = prone;
            Eligible = eligible;
        }
    }

    private readonly Action<ulong, double> _publish;
    private bool _prone;
    private double? _chargedAt;
    private double _readyAt;

    public Breath(Action<ulong, double> publish) => _publish = publish;

    public ulong Actor { get; private set; }
    public double HiddenUntil { get; private set; }
    public float Remaining(double now) => (float)Math.Max(0, _readyAt - now);

    public float Charge(double now) => _chargedAt.HasValue
        ? (float)Math.Max(0, Math.Min(1, 1 - (_chargedAt.Value - now) / Windup))
        : 0f;

    public bool Tick(double now, Chef chef)
    {
        bool replaced = Actor != chef.Actor;
        bool changed = replaced && Break(now);
        Actor = chef.Actor;
        // 放下物品、替身消失或冷却结束都不会自动起手。
        bool entered = chef.Prone && (replaced || !_prone);
        _prone = chef.Prone;
        if (!chef.Prone || !chef.Eligible || (HiddenUntil > 0 && now >= HiddenUntil))
            return Break(now) || changed;

        if (_chargedAt.HasValue && now >= _chargedAt.Value)
        {
            _chargedAt = null;
            HiddenUntil = now + Duration;
            _publish(Actor, HiddenUntil);
            return true;
        }
        if (!entered || now < _readyAt)
            return changed;
        _chargedAt = now + Windup;
        return true;
    }

    public bool Break(double now)
    {
        if (_chargedAt.HasValue)
        {
            _chargedAt = null;
            return true;
        }
        if (HiddenUntil == 0)
            return false;
        _readyAt = Math.Min(now, HiddenUntil) + Cooldown;
        HiddenUntil = 0;
        _publish(Actor, 0);
        return true;
    }
}
