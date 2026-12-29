using System;

namespace RatLab.Advanced;

/// <summary>每名玩家每局独立使用。以技能可持续的秒数为单位，从上次状态变化按时间推算。</summary>
internal sealed class Reservoir
{
    public const float ScoutMinimum = 1.5f;
    public static Reservoir Scout() => new(Balance.ScanSeconds, ScoutMinimum, ScoutMinimum,
        Tuning.Current.ScoutRest, Tuning.Current.ScoutRecharge);
    public static Reservoir Spirit() => new(Balance.SpiritSeconds, 4f, 3f, Tuning.Current.SpiritRest, Tuning.Current.SpiritRecharge);

    private readonly float _capacity;
    private readonly float _minStart;
    private readonly float _minSpend;
    private readonly float _cooldown;
    private readonly float _secondsPerUnit;
    private float _stored;
    private float _startedAt;
    private double _rechargeAt;

    public bool Active { get; private set; }

    public Reservoir(float capacity, float minStart, float minSpend, float cooldown, float secondsPerUnit)
    {
        if (capacity <= 0f)
            throw new ArgumentOutOfRangeException(nameof(capacity));
        if (minStart <= 0f || minStart > capacity)
            throw new ArgumentOutOfRangeException(nameof(minStart));
        if (minSpend < 0f)
            throw new ArgumentOutOfRangeException(nameof(minSpend));
        if (cooldown < 0f)
            throw new ArgumentOutOfRangeException(nameof(cooldown));
        if (secondsPerUnit <= 0f)
            throw new ArgumentOutOfRangeException(nameof(secondsPerUnit));
        _stored = _capacity = capacity;
        _minStart = minStart;
        _minSpend = minSpend;
        _cooldown = cooldown;
        _secondsPerUnit = secondsPerUnit;
    }

    public float Left(float now)
    {
        if (Active)
            return Expired(now) ? 0f : _stored - Math.Max(0f, now - _startedAt);
        return (float)Math.Min(_capacity, _stored + Math.Max(0d, now - _rechargeAt) / _secondsPerUnit);
    }

    public float Cooldown(float now) => (float)Math.Max(0d, _rechargeAt - now);

    public float Wait(float now)
    {
        // 收招后只暂停回充。储备够下一次起手就能立即再开。
        if (Active || _stored >= _minStart)
            return 0f;
        float refill = (_minStart - _stored) * _secondsPerUnit;
        return (float)Math.Max(0d, _rechargeAt + refill - now);
    }

    public bool CanStart(float now) => !Active && Wait(now) == 0f;

    public bool Begin(float now)
    {
        if (!CanStart(now))
            return false;
        _stored = Left(now);
        _startedAt = now;
        Active = true;
        return true;
    }

    // 超时不自动切换状态，房主需要先结算本次释放，再处理耗尽的后果。
    public bool Expired(float now) => Active && now >= _startedAt + _stored;

    public bool End(float now)
    {
        if (!Active)
            return false;
        _stored = Math.Max(0f, Math.Min(Left(now), _stored - _minSpend));
        // 单精度相加跨过 64 秒等边界时，收招帧算出的等待可能超过配置值。
        _rechargeAt = (double)now + _cooldown;
        Active = false;
        return true;
    }
}
