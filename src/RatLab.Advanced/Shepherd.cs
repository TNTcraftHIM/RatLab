using System.Collections.Generic;
using RatLab.API;
using UnityEngine;

namespace RatLab.Advanced;

/// <summary>内鬼死亡或断线后才能换人。报点冷却跟着席位，复活或换人都接着倒数。</summary>
internal static class Shepherd
{
    // 每次报点消耗半条饱食度，空报也一样。见手册「牧羊人和内鬼」。
    internal const float ReportCost = .5f;
    private static ShepherdRole _shepherd;
    private static MoleRole _mole;
    private static ulong? _owner;
    private static ulong _chef;
    private static ChefCooldown _report;
    private static RatController _body;
    private static ulong _bodyId;
    private static bool _observedDeath, _reportedDown;
    private static readonly List<(ulong Actor, Vector3 Point)> Spotted = new();

    public static void Start(int rats)
    {
        Reset();
        // 开局首帧还没下发，读房主锁定的数值。禁用且未指派的流派没有本局数值表。
        if (RoleRuntime.SheetOf(RoleRuntime.Of(ChefStyle.Shepherd)) is { } sheet)
            _report = new ChefCooldown(rats, (int)sheet.Of(ShepherdRole.ReportCd));
    }

    public static void Reset()
    {
        ShepherdJump.Reset();
        Watch(null);
        _shepherd = null;
        _mole = null;
        _reportedDown = false;
        _owner = null;
        _chef = 0;
        _report = null;
        Spotted.Clear();
    }

    internal static void Attach(ShepherdRole role) => _shepherd = role;
    internal static void Detach(ShepherdRole role) { if (_shepherd == role) _shepherd = null; }
    internal static void Attach(MoleRole role) => _mole = role;
    internal static void Detach(MoleRole role) { if (_mole == role) _mole = null; }
    internal static float ReportWait(double now) => _report?.Remaining(now) ?? 0f;
    internal static float ReportDuration => _report.Duration;
    internal static void CloseJump() => _shepherd?.CloseJump();

    public static bool Recruited => _owner.HasValue;
    internal static RatController Recruit => _body;
    public static bool IsMole(ulong owner) => _owner == owner;
    internal static bool CanJump(ChefController chef) => ShepherdJump.Ready(chef);

    internal static bool CanFundReport(RatController rat) =>
        SwapRules.CanPay(rat.HungerAmountVar.Value, ReportCost);

    // 客机沿用牧羊人的个人帧。房主收到请求时以当前控制权和连接名单为准。
    public static bool CanRecruit => GameManager.instance is { IsHost: true }
        ? CanChangeOwner() : !Recruited || _reportedDown;

    // 是否还有能行动的对手，由房主在策反时复核。
    internal static bool CanRecruitHeld(ChefController chef) =>
        chef && !chef.HeldObject && chef.HeldRat is RatController rat && rat && rat.IsSpawned &&
        !rat.IsStunnedOrDead() && !IsMole(Plugin.Seat(rat)) && CanRecruit;

    // 联机查询真实连接。练习房临时关闭原版测试标志时，虚拟席位也仍在线。
    private static bool Disconnected(ulong owner) =>
        GameManager.instance is { IsHost: true } game && !game.InTestModeVar.Value &&
        game.NetworkManager && !Plugin.Online(owner);

    // 在线但暂时没有身体，或只看到了幽灵，都不能当成死亡。
    private static bool CanChangeOwner() => _owner is not ulong owner ||
        Disconnected(owner) || Down(owner, Round.ControlledPlayer(owner));

    // 只跟随当前确认过的身体。原主人变成幽灵后，尸体即使被借走也保留死亡证据。
    private static void Watch(RatController rat)
    {
        if (_body is not null)
            _body.RatStateVar.OnValueChanged -= StateChanged;
        _body = rat;
        _bodyId = rat ? rat.NetworkObjectId : 0;
        _observedDeath = false;
        if (rat)
            rat.RatStateVar.OnValueChanged += StateChanged;
    }

    private static void StateChanged(RatController.RatState previous, RatController.RatState current)
    {
        // 较早的订阅者可能已换人或掉线。旧身体的回调不能算作现任内鬼死亡。
        if (!_body || !_body.IsSpawned || _body.NetworkObjectId != _bodyId || _body.RatStateVar.Value != current ||
            _owner is not ulong owner || owner != Plugin.Seat(_body) || _body == Projection.Body || Disconnected(owner))
            return;
        if (current != RatController.RatState.Dead)
        {
            _observedDeath = false;
            return;
        }
        if (Round.ControlledPlayer(owner) is RatController live && live != _body)
            return;
        RecordDeath(owner);
    }

    // 换人可能先于死亡回调和首死检查。按死亡时的内鬼身份结算一次，再恢复原职业。
    private static void RecordDeath(ulong owner)
    {
        if (_observedDeath)
            return;
        _observedDeath = true;
        RoleRuntime.ConsumeLife(owner);
        ShepherdJump.Close();
    }

    private static bool Down(ulong owner, PlayerController current)
    {
        if (Projection.Body && Plugin.Seat(Projection.Body) == owner)
            return false;
        // 尸体移除到幽灵生成之间可能没有受控身体。只沿用已确认的死亡，不凭空缺放行。
        if (!current || current is GhostController)
            return _observedDeath;
        return current is RatController rat && rat == _body && rat.NetworkObjectId == _bodyId &&
            rat.RatStateVar.Value == RatController.RatState.Dead;
    }

    public static bool Begin(ChefController chef)
    {
        if (_report == null || !Plugin.Active || !chef ||
            Round.ControlledPlayer(Plugin.Seat(chef)) != chef)
            return false;

        var rat = chef.HeldRat;
        if (!rat)
            return ShepherdJump.Try(chef);
        if (!CanRecruitHeld(chef) || Plugin.Seat(rat) == ulong.MaxValue ||
            Round.ControlledPlayer(Plugin.Seat(rat)) != rat || !rat.HeldByVar.Value.TryGet(out ChefController holder) ||
            holder != chef || !HasTeammate(rat))
            return false;

        // 策反只换身份。保留原版双向抱持和放手计时，厨师可走到空处再按交互键放下。
        var pickup = rat.GetComponentInChildren<RatPickupInteractable>();
        if (!pickup || !pickup.IsSpawned || pickup.Rat != rat)
            return false;
        ulong id = Plugin.Seat(rat);
        ulong? former = _owner;
        if (former is ulong outgoing && Down(outgoing, Round.ControlledPlayer(outgoing)))
            RecordDeath(outgoing);
        else
            ShepherdJump.Close();
        Jobs.BecomeMole(id, former);
        _owner = id;
        _chef = Plugin.Seat(chef);
        _reportedDown = false;
        Watch(rat);
        if (former is ulong previous)
            RoleRuntime.SyncRat(previous);
        RoleRuntime.SyncRat(id);
        return true;
    }

    // 抱着能策反的鼠却没成，多半是场上没有另一只自由鼠。
    internal static bool Alone(ChefController chef) => CanRecruitHeld(chef) && !HasTeammate(chef.HeldRat);

    // 策反后还要有一只能在笼外自由行动的对手。
    private static bool HasTeammate(RatController target)
    {
        foreach (var other in GameManager.instance.RatControllers)
            if (RatStatus.CanLocate(other) && other != Projection.Body &&
                Plugin.Seat(other) != Plugin.Seat(target) &&
                Round.ControlledPlayer(Plugin.Seat(other)) == other)
                return true;
        return false;
    }

    public static bool Tick()
    {
        if (_owner is not ulong owner)
            return false;
        var current = Round.ControlledPlayer(owner);
        if (current is RatController rat && rat != Projection.Body && rat.RatStateVar.Value != RatController.RatState.Dead &&
            (rat != _body || rat.NetworkObjectId != _bodyId))
            Watch(rat);
        bool down = Disconnected(owner) || Down(owner, current);
        bool changed = ShepherdJump.Tick();
        if (_reportedDown == down)
            return changed;
        _reportedDown = down;
        return true;
    }

    public static void Write(PlayerController player, ref Frame frame)
    {
        if (_owner is not ulong owner)
            return;
        frame.MoleOwnerPlusOne = owner + 1;
        if (player is ChefController && frame.Style == ChefStyle.Shepherd && Plugin.Seat(player) == _chef && CanRecruit)
            frame.Cue = Cue.MoleDown;
    }

    public static void Receive(in Frame frame)
    {
        if (frame.Phase != Phase.Match)
        {
            MoleResult.Finish(_owner);
            Reset();
            return;
        }
        MoleResult.Observe(GameManager.instance);
        if (!GameManager.instance.IsHost)
        {
            _owner = frame.MoleOwnerPlusOne == 0 ? null : frame.MoleOwnerPlusOne - 1;
            _reportedDown = frame.Cue == Cue.MoleDown;
            ShepherdJump.Observe(frame);
        }
    }

    public static bool Report(RatController rat, MoleView view)
    {
        if (_report == null || !Plugin.Active || !rat || !rat.IsServer || !IsMole(Plugin.Seat(rat)) ||
            Round.ControlledPlayer(Plugin.Seat(rat)) != rat || !RatStatus.CanLocate(rat) ||
            Round.ControlledPlayer(_chef) is not ChefController chef)
            return false;

        double now = rat.NetworkManager.ServerTime.Time;
        if (_report.Remaining(now) > 0 || !MoleVision.TryCreate(rat, view, out var sight))
            return false;
        if (!CanFundReport(rat))
        {
            _mole?.ReportHungry();
            return false;
        }

        double until = now + ShepherdJump.MarkerSeconds;
        Spotted.Clear();
        foreach (var other in GameManager.instance.RatControllers)
        {
            if (!other || !other.IsSpawned || IsMole(Plugin.Seat(other)) ||
                !rat.NetworkManager.ConnectedClients.ContainsKey(other.OwnerClientId) || !sight.Seen(other))
                continue;
            var point = other.CharacterController.transform.position;
            if (!(point.sqrMagnitude < float.PositiveInfinity))
                continue;
            Spotted.Add((other.NetworkObjectId, point));
        }
        // 没看到鼠就报内鬼此刻的位置。两端收到的标记和传送机会都与普通报点相同。
        if (Spotted.Count == 0)
        {
            var point = rat.CharacterController.transform.position;
            if (!(point.sqrMagnitude < float.PositiveInfinity))
                return false;
            Spotted.Add((rat.NetworkObjectId, point));
        }
        // 先开始冷却，再改原版饱食度。同步回调不能重复结算同一次报点。
        _report.Spend(now);
        rat.HungerAmountVar.Value -= ReportCost;
        _mole?.SyncWait(now);
        // 报点冷却若比传送时限短，新报点会替换旧机会。
        ShepherdJump.CloseWindow();
        foreach (var (actor, point) in Spotted)
        {
            ShepherdJump.Mark(actor, point);
            var mark = new Cast
            {
                Kind = EffectKind.Echo,
                Actor = actor,
                Start = until,
                X = point.x,
                Y = point.y,
                Z = point.z
            };
            Session.Emit(mark, _chef);
            // 复用同一次视野判断与坐标。内鬼收到自己的结果，不进入厨师的循迹加速。
            mark.Kind = EffectKind.MoleMark;
            Session.Emit(mark, Plugin.Seat(rat));
        }
        Spotted.Clear();
        if (ShepherdJump.Open(chef, rat, now))
        {
            // 红眼沿用这次传送的原截止时间，提前落地不缩短，标记延长也不跟着延长。
            double deadline = ShepherdJump.Until(chef);
            _shepherd?.OpenJump(deadline, ShepherdJump.Seconds);
            _mole?.ReportEyes(deadline);
        }
        return true;
    }
}
