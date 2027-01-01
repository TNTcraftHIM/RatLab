using System;
using RatLab.API;

namespace RatLab.Advanced;

/// <summary>
/// 一名玩家的一个职业的冷却和持续时间，只在房主那边。
/// 换走再换回时冷却照走，所以和每次新建的 <see cref="RoleLogic"/> 分开放。
/// </summary>
internal sealed partial class RoleClock
{
    private readonly Func<double> _now;
    private readonly Role _role;
    private readonly float _duration;
    private readonly Reservoir _reserve;
    private double _until, _readyAt;
    private float _span;
    private bool _using, _stopping;
    // OnUse 期间作者写下的值。放成以后没写过的才填默认。
    private float? _newLeft, _newWait;
    private float _stoppedWith;

    internal RoleClock(RoleSheet sheet, Func<double> now)
    {
        _role = sheet.Role;
        _now = now;
        Cooldown = _span = sheet.Cooldown;
        if (_role.Duration != null)
            _duration = sheet.Of(_role.Duration);
        if (_role.Reserve is { } reserve)
            _reserve = new Reservoir(sheet.Of(reserve.Seconds), reserve.MinStart, reserve.MinSpend,
                sheet.Of(reserve.Rest), sheet.Of(reserve.Refill));
    }

    // 幽灵和活鼠用同一份房规和服务器时间，各算各的冷却。
    internal RoleClock ForGhost(RoleSheet sheet) => new(sheet, _now);

    internal float Cooldown { get; }
    // 本次冷却的总长度，给技能条算进度。冷却中追加时间会一起拉长，下次放成时还原。
    internal float Span => _span;
    internal bool Active { get; private set; }
    internal double Until => !Active ? 0 : _reserve != null ? _now() + _reserve.Left((float)_now()) : _until;
    internal bool Expired => Active && (_reserve?.Expired((float)_now()) ?? _now() >= _until);

    // 给技能条看的储备。没有储备的职业是 0。
    internal float Energy => _reserve?.Left((float)_now()) ?? 0f;
    // 收招后还要多久才开始回充，生效期间是 0。
    internal float Rest => Active ? 0f : _reserve?.Cooldown((float)_now()) ?? 0f;

    internal float Left
    {
        get => _using ? _newLeft ?? 0f : _stopping ? _stoppedWith : !Active ? 0f :
            _reserve?.Left((float)_now()) ?? (float)Math.Max(0, _until - _now());
        set
        {
            value = Checked(value, nameof(Left));
            if (_using)
                _newLeft = value;
            // OnStop 出来以后一律归零。
            else if (!_stopping)
            {
                _until = _now() + value;
                Active |= value > 0f;
            }
        }
    }

    internal float Wait
    {
        get => _using && _newWait is float wait ? wait :
            _reserve?.Wait((float)_now()) ?? (float)Math.Max(0, _readyAt - _now());
        set
        {
            value = Checked(value, nameof(Wait));
            if (_using)
                _newWait = value;
            else
            {
                float previous = Wait;
                if (!float.IsInfinity(value))
                {
                    if (previous > 0f && value > previous)
                        _span += value - previous;
                    else if (previous == 0f && value > 0f)
                        _span = Math.Max(Cooldown, value);
                }
                _readyAt = _now() + value;
            }
        }
    }

    // at 是本人按下的时刻。迟到的请求不能等冷却结束后才生效。
    internal bool Ready(double at) => !Active &&
        (_reserve?.CanStart((float)_now()) ?? (_role.OwnCooldown || at >= _readyAt));

    internal bool Use(Func<bool> cast)
    {
        _using = true;
        _newLeft = _newWait = null;
        bool used;
        try
        {
            used = cast();
        }
        finally
        {
            _using = false;
        }
        if (!used)
            return false;
        double now = _now();
        if (_reserve != null)
        {
            Active = _reserve.Begin((float)now);
            return true;
        }
        float left = _newLeft ?? _duration;
        _until = now + left;
        Active = left > 0f;
        if (_newWait is float wait)
        {
            _readyAt = now + wait;
            _span = float.IsInfinity(wait) ? Cooldown : Math.Max(Cooldown, wait);
        }
        else if (!_role.OwnCooldown)
        {
            _readyAt = now + Cooldown;
            _span = Cooldown;
        }
        return true;
    }

    // stopped 里还能读到剩下多少，出来以后归零。
    internal void Stop(Action stopped)
    {
        if (!Active)
            return;
        _stoppedWith = Left;
        Active = false;
        _reserve?.End((float)_now());
        _stopping = true;
        try
        {
            stopped();
        }
        finally
        {
            _stopping = false;
        }
    }

    // 作者写进来的数只在这里查。非数会让状态帧作废，技能条就消失了。
    private float Checked(float value, string name)
    {
        if (_role.Passive || _reserve != null)
            throw new InvalidOperationException($"{_role.Id} is {(_role.Passive ? "passive" : "using Reserve")} and cannot set {name}.");
        if (float.IsNaN(value))
            throw new ArgumentException($"{_role.Id} set {name} to NaN.");
        return Math.Max(0f, value);
    }
}
