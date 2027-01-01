using System.Collections.Generic;
using RatLab.API;
using UnityEngine;

namespace RatLab.Advanced;

/// <summary>格斗家：爆发时冲刺不耗体力；被抱时的挣扎与挣脱沿用 <see cref="Jobs.Pull"/>，爆发与挣脱各自冷却。</summary>
internal sealed class Fighter : RoleLogic
{
    internal static readonly TextTable Text = new(typeof(Fighter), "fighter");
    // 默认值和范围见 docs/design.md 的可调数值表。
    internal static readonly RoleNumber CooldownNumber = new("cooldown", initial: 45, min: 5, max: 120);
    internal static readonly RoleNumber Stamina = new("stamina", initial: 4, min: 1, max: 15);
    internal static readonly RoleNumber Escape = new("escape", initial: 8, min: 2, max: 30, step: 2);
    internal static readonly RoleNumber Stun = new("stun", initial: 10, min: 5, max: 20, step: 5, scale: 10);
    // 1 = 刚挣脱成功（附带截止时刻与左下确认），2 = 轮换回到格斗家时同步剩余挣脱冷却。
    internal const byte EscapedSignal = 1, SyncEscape = 2;

    private static readonly Dictionary<ulong, Fighter> ActiveLogic = new();
    private ulong? _seat;
    private int _escapedFrame = -1;

    [BuiltInRole]
    internal static RoleInfo Info => new("fighter", Text)
    {
        Duty = RoleDuty.Vanguard,
        Cooldown = CooldownNumber,
        Duration = Stamina,
        Numbers = new[] { Escape, Stun },
        AllowWhile = Situation.Busy,
        BlockWhile = Situation.Tunnel | Situation.Covered,
        Logic = () => new Fighter(),
        View = () => new FighterView(),
        Received = FighterView.Receive
    };

    // 本局锁定的数值开局就发给了全员，每台电脑都读那一份。
    internal static float CooldownSeconds => RoleRuntime.Number(Job.Fighter, CooldownNumber);
    internal static float StaminaSeconds => RoleRuntime.Number(Job.Fighter, Stamina);
    internal static int EscapePresses => (int)RoleRuntime.Number(Job.Fighter, Escape);
    internal static float StunSeconds => RoleRuntime.Number(Job.Fighter, Stun);

    // 首份状态和数值可能同时抵达。检帧时优先读随包送来的那一份，再读已装好的本局数值。
    internal static int EscapeLimit(IReadOnlyList<RoleValues> incoming)
    {
        var role = RoleRuntime.Of(Job.Fighter);
        if (role == null)
            return 0;
        if (incoming != null)
        {
            for (int i = 0; i < incoming.Count; i++)
                if (incoming[i].Role == role.Key)
                    return (int)new RoleSheet(role, incoming[i].Values).Of(Escape);
            return 0;
        }
        return RoleRuntime.LiveSheet(role) is { } sheet ? (int)sheet.Of(Escape) : 0;
    }

    protected override void OnStart()
    {
        if (Player is not { } player)
            return;
        ulong seat = Plugin.Seat(player);
        _seat = seat;
        ActiveLogic[seat] = this;
        double readyAt = Jobs.EscapeReadyAt(seat);
        if (readyAt > player.NetworkManager.ServerTime.Time)
            SignalSelf(SyncEscape, readyAt);
    }

    protected override void OnEnd()
    {
        if (_seat is ulong seat && ActiveLogic.TryGetValue(seat, out var current) && ReferenceEquals(current, this))
            ActiveLogic.Remove(seat);
        _seat = null;
    }

    internal static void Escaped(ulong seat, double readyAt)
    {
        if (!ActiveLogic.TryGetValue(seat, out var fighter) || fighter.Player is not { } player)
            return;
        // 房主在原版 Update 里同步挣脱，LateUpdate 还会读到同一次 F。客机的两次按键可能同帧抵达。
        if (player.IsOwner)
            fighter._escapedFrame = Time.frameCount;
        fighter.SignalSelf(EscapedSignal, readyAt);
    }

    protected override bool OnUse(in RoleUse use) =>
        _escapedFrame != Time.frameCount && Rat is { } rat && RatStatus.Free(rat);
}

internal sealed class FighterView : RoleView
{
    private static FighterView _mine;
    // 用 RoleInfo.Received 收挣脱截止时刻，百变鼠换回格斗家时早于状态帧到达也不会丢。
    private static (uint Epoch, ulong Owner, double Until) _escape;

    private static double Now => GameManager.instance && GameManager.instance.NetworkManager
        ? GameManager.instance.NetworkManager.ServerTime.Time : 0d;

    internal static int EscapeSeconds => _mine != null ? _mine.EscapeLeft : 0;

    private int EscapeLeft => Rat && _escape.Epoch == Session.Epoch && _escape.Owner == Plugin.Seat(Rat) &&
        _escape.Until > 0d ? System.Math.Max(0, (int)System.Math.Ceiling(_escape.Until - Now)) : 0;

    internal static void Receive(RoleSignal signal)
    {
        if (signal.Code is not (Fighter.EscapedSignal or Fighter.SyncEscape))
            return;
        _escape = (Session.Epoch, signal.OwnerId, signal.Read<double>());
        if (signal.Code == Fighter.EscapedSignal)
            signal.Say("fighter.escaped");
    }

    protected override void OnStart() => _mine = this;

    protected override void OnEnd()
    {
        if (_mine == this)
            _mine = null;
    }

    protected override string Status() => Active || Wait > 0f ? null : Fighter.Text["fighter.action"];
    protected override string Hint() => HudCueRules.FighterHintKey(Active, EscapeLeft > 0);
}
