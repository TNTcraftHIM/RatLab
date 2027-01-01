using System;
using System.Collections.Generic;
using RatLab.API;
using UnityEngine;

namespace RatLab.Advanced;

/// <summary>
/// 本机这一局的职业画面。自己的职业在首份状态和数值都到齐后才建 <see cref="RoleView"/>，
/// 别人的通知也在这里交给 <see cref="RoleInfo.Received"/>。作者的代码出错只停掉这台电脑上这个职业的画面。
/// </summary>
internal sealed class RoleStage : IRoleSeat
{
    private readonly IRoleWire _wire;
    private readonly Func<double> _now;
    private readonly Func<PlayerController> _me;
    private readonly Func<ulong, PlayerController> _body;
    private readonly Action<string> _say;
    private readonly Action<string> _refuse;
    private readonly Func<string, string> _binding;
    private readonly Action _tick;
    private readonly Dictionary<ulong, RoleSheet> _sheets = new();
    private readonly HashSet<Role> _failed = new();
    private RoleView _view;
    private double _until, _readyAt;

    // me 是自己此刻的身体，body 按联机编号找别人的。say 在左下角写一行字，refuse 附带否定反馈，binding 按动作名给出当前按键。
    internal RoleStage(IRoleWire wire, Func<double> now, Func<PlayerController> me, Func<ulong, PlayerController> body,
        Action<string> say, Func<string, string> binding, Action<string> refuse = null)
    {
        _wire = wire;
        _now = now;
        _me = me;
        _body = body;
        _say = say;
        _refuse = refuse;
        _binding = binding;
        _tick = UpdateView;
    }

    // 自己此刻的职业。数值还没到、没有职业或不认识时是 null，技能条和教学都等它。
    internal RoleSheet Sheet { get; private set; }
    private Role _role;

    // 按下去会选中谁、不能放的原因、按键说明、右侧短字和技能条的样子，每帧刷新一次。
    internal Unity.Netcode.NetworkObject Target { get; private set; }
    internal string BlockedBy { get; private set; }
    internal string Hint { get; private set; }
    internal string Status { get; private set; }
    internal float? Fill { get; private set; }
    // 没有画面时是 null，跟着有没有生效走。
    internal bool? Glow { get; private set; }
    internal float Boost => _view?.Boost ?? 0f;
    // 正按着技能键瞄准，松开才放。
    internal bool Aiming { get; private set; }

    internal void Numbers(IReadOnlyList<RoleValues> roles, Func<ulong, Role> find)
    {
        // 认不出的职业是本机没装的插件，它的通知也跟着不处理。
        foreach (var item in roles)
            if (find(item.Role) is { } role)
                _sheets[item.Role] = new RoleSheet(role, item.Values);
        Open();
    }

    // 每份状态帧都来一次。role 是 null 表示没有登记过的职业。
    internal void Observe(Role role, double until, float wait)
    {
        _until = until;
        _readyAt = _now() + wait;
        if (role == _role)
            return;
        Close();
        _role = role;
        Open();
    }

    // 死后等复活。职业还是原来那个，只是没在生效。
    internal void Idle() => _until = 0;

    internal RoleSheet Of(Role role) => _sheets.TryGetValue(role.Key, out var sheet) ? sheet : null;

    private void Open()
    {
        if (_role == null || Sheet != null || !_sheets.TryGetValue(_role.Key, out var sheet))
            return;
        Sheet = sheet;
        if (_role.View == null || _failed.Contains(_role))
            return;
        Guard(_role, () =>
        {
            _view = _role.View();
            _view.Connect(this);
            _view.RunStart();
        });
    }

    private void Close()
    {
        StopAim();
        var (view, role) = (_view, _role);
        // 先摘下来再调，OnEnd 出错时不会再收一遍。
        _view = null;
        Sheet = null;
        Target = null;
        BlockedBy = Hint = Status = null;
        Fill = null;
        Glow = null;
        if (view == null)
            return;
        Guard(role, view.RunEnd);
        view.Disconnect();
    }

    internal void Tick()
    {
        if (_view != null)
            Guard(_role, _tick);
    }

    // 委托只建一次。百变鼠换招时仍从当前画面读状态。
    private void UpdateView()
    {
        _view.RunTick();
        Target = _view.AskTarget();
        BlockedBy = _view.AskBlocked();
        Hint = _view.AskHint();
        Status = _view.AskStatus();
        Fill = _view.AskFill();
        Glow = _view.AskGlow();
    }

    // 这一帧该不该放出去。pressed 是刚按下，holding 是还按着，ready 是情形和冷却都允许放。
    // 要瞄准的等松开，其余一按就放。瞄准途中放不了了，或画面说不行、出了错，这一下作废，要重新按。
    internal bool Fires(bool pressed, bool holding, bool ready)
    {
        bool began = Aiming;
        if (!ready || (!began && !pressed))
        {
            StopAim();
            return false;
        }
        bool aiming = false;
        if (_view is { } view)
        {
            Guard(_role, () => aiming = view.AskAim(true));
            // 回调出错会收掉画面，也可能在回调中同步换场。旧画面不能替新画面决定这次按键。
            if (!ReferenceEquals(_view, view))
                return false;
        }
        if (!aiming)
        {
            StopAim();
            return !began;
        }
        Aiming = true;
        // 一帧之内点了一下，按下和松开一起到，照样放。
        return !holding;
    }

    // 松开、作废和收尾都走这里，预览只收一次。
    internal void StopAim()
    {
        if (!Aiming)
            return;
        Aiming = false;
        if (_view != null)
            Guard(_role, () => _view.AskAim(false));
    }

    // 所有职业同一种请求。目标是刚问过画面的那一个，房主不重新选。作者可以在这一刻换目标或不发。
    internal void Press(Role role, Vector3 eye, Vector3 aim)
    {
        var (target, send) = (Target, true);
        if (_view != null)
            // 作者的代码出错时当作没拦，照原来的目标发。
            Guard(_role, () =>
            {
                var chosen = target;
                send = _view.AskPress(ref chosen);
                target = chosen;
            });
        if (send)
            _wire.Press(new RolePress(role.Key, _now(), eye, aim, target && target.IsSpawned ? target.NetworkObjectId + 1 : 0));
    }

    internal void Signal(ulong key, ulong owner, byte code, byte[] data, ulong self)
    {
        if (!_sheets.TryGetValue(key, out var sheet) || _failed.Contains(sheet.Role))
            return;
        var signal = new RoleSignal(new Reader(this, sheet), code, owner, _body(owner), data);
        if (sheet.Role.Received != null)
            Guard(sheet.Role, () => sheet.Role.Received(signal));
        if (owner == self && _view != null && _role == sheet.Role)
            Guard(_role, () => _view.RunReceive(signal));
    }

    // 键在发送那边查过，两端又是同一版。
    internal void Say(ulong key, string words)
    {
        if (_sheets.TryGetValue(key, out var sheet))
            Say(sheet, words);
    }

    internal void Refuse(ulong key, string words)
    {
        if (_sheets.TryGetValue(key, out var sheet))
            (_refuse ?? _say)(sheet.Fill(sheet.Role.Words[words], _binding));
    }

    private void Say(RoleSheet sheet, string words) => _say(sheet.Fill(sheet.Role.Words[words], _binding));

    internal void End()
    {
        Close();
        _role = null;
        _sheets.Clear();
        _failed.Clear();
    }

    private void Guard(Role role, Action code)
    {
        try
        {
            code();
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            Debug.LogException(new InvalidOperationException(
                $"[{role.Guid}] Role {role.Id} failed to draw. Its view is off on this computer until the round ends.", error));
            _failed.Add(role);
            if (_role != role || _view == null)
                return;
            // 技能条照常显示，只收掉作者的画面。
            var sheet = Sheet;
            Close();
            Sheet = sheet;
        }
    }

    public PlayerController Player
    {
        get
        {
            var body = _me();
            return body ? body : null;
        }
    }

    public bool Active => Left > 0f;
    public float Left => (float)Math.Max(0, _until - _now());
    public float Wait => (float)Math.Max(0, _readyAt - _now());
    public float Number(RoleNumber number) => Sheet.Of(number);
    void IRoleWords.Say(string key) => Say(Sheet, key);
    public void Send(byte code, byte[] data) => _wire.Send(_role.Key, code, data);
    public PlayerController Nearest(float degrees, float metres, Func<PlayerController, bool> fits) =>
        RoleAim.Nearest(Player, degrees, metres, fits);

    // 通知可能来自别人的职业，数值和词表要用那个职业的。
    private sealed class Reader : IRoleWords
    {
        private readonly RoleStage _stage;
        private readonly RoleSheet _sheet;

        internal Reader(RoleStage stage, RoleSheet sheet)
        {
            _stage = stage;
            _sheet = sheet;
        }

        public float Number(RoleNumber number) => _sheet.Of(number);
        public void Say(string key) => _stage.Say(_sheet, key);
    }
}
