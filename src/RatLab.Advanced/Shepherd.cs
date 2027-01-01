using System.Collections.Generic;
using HarmonyLib;
using RatLab.API;
using UnityEngine;

namespace RatLab.Advanced;

/// <summary>内鬼席位随成功策反转交。活换沿用报点冷却，真实死亡才清空。</summary>
[HarmonyPatch]
internal static class Shepherd
{
    // 例如吃掉一份补 20% 饱食度的食物，剩余报点冷却缩短 15%。
    private const float MealShare = .75f;
    // 房主选定的传送成本与起跳门槛相同，进食回充比例单独结算。见手册「牧羊人和内鬼」。
    internal const float JumpCost = .75f;
    private static ShepherdRole _shepherd;
    private static MoleRole _mole;
    private static ulong? _owner;
    private static ulong _chef;
    private static ChefCooldown _report;
    private static RatController _body;
    private static ulong _bodyId;
    private static bool _observedDeath, _reportedDown;
    private static readonly HashSet<ulong> Meals = new();
    private static readonly List<(ulong Actor, Vector3 Point)> Spotted = new();
    private static bool _reportChanged;

    public static void Start(int rats)
    {
        Reset();
        _report = new ChefCooldown(rats);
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
        Meals.Clear();
        Spotted.Clear();
        _reportChanged = false;
    }

    internal static void Attach(ShepherdRole role) => _shepherd = role;
    internal static void Detach(ShepherdRole role) { if (_shepherd == role) _shepherd = null; }
    internal static void Attach(MoleRole role) => _mole = role;
    internal static void Detach(MoleRole role) { if (_mole == role) _mole = null; }
    internal static float ReportWait(double now) => _report?.Remaining(now) ?? 0f;
    internal static void CloseJump() => _shepherd?.CloseJump();

    public static bool Recruited => _owner.HasValue;
    internal static RatController Recruit => _body;
    public static bool IsMole(ulong owner) => _owner == owner;
    internal static bool CanJump(ChefController chef) => ShepherdJump.Ready(chef);

    // 客机按同步的饱食度预判。房主只认当前席位仍控制的原身体。
    private static bool JumpPayer(RatController rat) => rat && rat.IsSpawned &&
        rat.RatStateVar.Value != RatController.RatState.Dead && _owner is ulong owner && Plugin.Seat(rat) == owner &&
        (!rat.IsServer || Plugin.Active && rat == _body && rat.NetworkObjectId == _bodyId &&
            rat != Projection.Body && Round.ControlledPlayer(owner) == rat);

    internal static bool CanFundJump(RatController rat) =>
        JumpPayer(rat) && SwapRules.CanPay(rat.HungerAmountVar.Value, JumpCost);

    // 仅由房主在确认本次落地后扣款。从授权到落地还会自然消耗，实扣不超过剩余饱食。
    internal static bool PayJump(RatController rat)
    {
        if (!JumpPayer(rat) || !rat.IsServer)
            return false;
        rat.HungerAmountVar.Value = Mathf.Max(0f, rat.HungerAmountVar.Value - JumpCost);
        return true;
    }

    public static bool CanRecruit => _owner is not ulong owner || (GameManager.instance &&
        (GameManager.instance.IsHost ? Down(owner, Round.ControlledPlayer(owner)) : _reportedDown));

    // 本机只看手里的鼠。是否还有能行动的对手，由房主在策反时复核。
    internal static bool CanRecruitHeld(ChefController chef) =>
        chef && !chef.HeldObject && chef.HeldRat is RatController rat && rat && rat.IsSpawned &&
        !rat.IsStunnedOrDead() && !IsMole(Plugin.Seat(rat));

    // 联机对局中掉线的旧内鬼不再出现在 ConnectedClients。练习房使用虚拟席位，不走断线放行。
    private static bool Disconnected(ulong owner) =>
        GameManager.instance is { IsHost: true } game && !game.InTestModeVar.Value &&
        game.NetworkManager && !game.NetworkManager.ConnectedClients.ContainsKey(owner);

    // 活鼠或已掉线的旧内鬼都可直接换人且不重置报点冷却；仅在仍在线却暂时没有身体或身为幽灵且未确认死亡时拒绝。
    private static bool CanChangeOwner()
    {
        if (_owner is not ulong owner)
            return true;
        if (Disconnected(owner))
            return true;
        var current = Round.ControlledPlayer(owner);
        return (current is RatController rat && rat && rat != Projection.Body &&
            rat.RatStateVar.Value != RatController.RatState.Dead) || Down(owner, current);
    }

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
        // 较早的订阅者可能已换人或掉线。旧身体的回调不能清掉新内鬼或断线换人后的报点冷却。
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
        double now = _body.NetworkManager.ServerTime.Time;
        if (_report.Reduce(now, float.MaxValue))
        {
            _reportChanged = true;
            _mole?.SyncWait(now);
        }
    }

    private static bool Down(ulong owner, PlayerController current)
    {
        if (!current || (Projection.Body && Plugin.Seat(Projection.Body) == owner))
            return false;
        if (current is RatController rat)
            return rat == _body && rat.NetworkObjectId == _bodyId && rat.RatStateVar.Value == RatController.RatState.Dead;
        return current is GhostController && _observedDeath;
    }

    // 即食和读条都在原版放手前记分。满腹也按食物本身的分量算，同一件食物只算一次。
    [HarmonyPrefix, HarmonyPatch(typeof(RatEatable), nameof(RatEatable.IncrementFoodEatenServerRpc))]
    private static void Eat(RatEatable __instance, ulong clientId)
    {
        if (!Plugin.Active || _report == null || _owner is not ulong owner ||
            !__instance.IsServer || !__instance.IsSpawned || __instance.FoodAmount is not (> 0f and < float.PositiveInfinity) ||
            !__instance.PickupInteractable || __instance.PickupInteractable.HeldBy is not RatController rat ||
            rat.OwnerClientId != clientId || rat.HeldObject != __instance.PickupInteractable || rat.IsStunnedOrDead() ||
            Plugin.Seat(rat) != owner || Round.ControlledPlayer(owner) != rat || !Meals.Add(__instance.NetworkObjectId))
            return;
        double now = rat.NetworkManager.ServerTime.Time;
        if (_report.ReduceByFraction(now, __instance.FoodAmount * MealShare))
        {
            _reportChanged = true;
            _mole?.SyncWait(now);
        }
    }

    public static bool Begin(ChefController chef)
    {
        if (_report == null || !Plugin.Active || !chef ||
            Round.ControlledPlayer(Plugin.Seat(chef)) != chef)
            return false;

        var rat = chef.HeldRat;
        if (!rat)
            return ShepherdJump.Try(chef);
        if (!CanRecruitHeld(chef) || !CanChangeOwner() || Plugin.Seat(rat) == ulong.MaxValue ||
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

    // 换人后原内鬼回到鼠队。它本人能在笼外自由行动时也算一个对手。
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
        bool down = Down(owner, current);
        bool changed = ShepherdJump.Tick() || _reportChanged;
        _reportChanged = false;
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
        if (_report == null || !Plugin.Active || !rat || !IsMole(Plugin.Seat(rat)) ||
            Round.ControlledPlayer(Plugin.Seat(rat)) != rat || !RatStatus.CanLocate(rat) ||
            Round.ControlledPlayer(_chef) is not ChefController chef)
            return false;

        double now = rat.NetworkManager.ServerTime.Time;
        if (_report.Remaining(now) > 0 || !MoleVision.TryCreate(rat, view, out var sight))
            return false;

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
        // 报空不进冷却，也不撤销尚未过期的传送机会，只给本人回显空报提示。
        if (Spotted.Count == 0)
        {
            Session.Emit(new Cast
            {
                Kind = EffectKind.MoleMark,
                Actor = rat.NetworkObjectId,
                Start = until,
                Yaw = 1
            }, Plugin.Seat(rat));
            return false;
        }
        _report.Spend(now);
        _mole?.SyncWait(now);
        // 吃完食物可能在上一轮报点结束前再次发动。有新报点才取代旧机会。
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
            _shepherd?.OpenJump(ShepherdJump.Until(chef), ShepherdJump.Seconds);
        return true;
    }
}
