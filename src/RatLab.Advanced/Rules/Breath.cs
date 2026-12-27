using System;
using System.Collections.Generic;

namespace RatLab.Advanced;

/// <summary>一个厨师队共用一次蓄力、一次屏息和一个冷却。只有进入趴姿的边沿能起手。</summary>
internal sealed class Breath
{
    public const double Windup = 0.6;
    public const double Duration = 5;
    public const double Cooldown = 20;
    public const float SafeRadius = 3f;

    internal readonly struct Chef
    {
        public readonly ulong Actor;
        public readonly bool Prone;
        public readonly bool Eligible;

        public Chef(ulong actor, bool prone, bool emptyHands, float cageDistance)
        {
            Actor = actor;
            Prone = prone;
            Eligible = emptyHands && cageDistance > SafeRadius;
        }
    }

    private HashSet<ulong> _previous = new();
    private HashSet<ulong> _current = new();
    private double _chargedAt;
    private double _readyAt;
    private ulong? _actor;

    public double HiddenUntil { get; private set; }
    public ulong? HiddenActor => HiddenUntil > 0 ? _actor : null;
    public float Remaining(double now) => (float)Math.Max(0, _readyAt - now);

    public float Charge(ulong actor, double now) =>
        _actor == actor && !HiddenActor.HasValue
            ? (float)Math.Max(0, Math.Min(1, 1 - (_chargedAt - now) / Windup))
            : 0f;

    public bool Tick(double now, IReadOnlyList<Chef> chefs)
    {
        bool valid = false;
        ulong? candidate = null;
        _current.Clear();
        for (int i = 0; i < chefs.Count; i++)
        {
            var chef = chefs[i];
            // 同一姿势维持到冷却结束、放下物品或走出安全区时，都不会自动消耗。
            if (chef.Prone)
                _current.Add(chef.Actor);
            if (!chef.Eligible)
                continue;
            if (chef.Actor == _actor)
                valid = chef.Prone;
            if (chef.Prone && !_previous.Contains(chef.Actor) && !candidate.HasValue)
                candidate = chef.Actor;
        }
        (_previous, _current) = (_current, _previous);

        if (_actor.HasValue)
        {
            if (!valid || (HiddenActor.HasValue && now >= HiddenUntil))
                return Break(now);
            if (HiddenActor.HasValue || now < _chargedAt)
                return false;
            HiddenUntil = now + Duration;
            return true;
        }
        if (!candidate.HasValue || now < _readyAt)
            return false;
        _actor = candidate;
        _chargedAt = now + Windup;
        return true;
    }

    public bool Break(double now)
    {
        if (!_actor.HasValue)
            return false;
        if (HiddenActor.HasValue)
            _readyAt = Math.Min(now, HiddenUntil) + Cooldown;
        _actor = null;
        HiddenUntil = 0;
        return true;
    }
}
