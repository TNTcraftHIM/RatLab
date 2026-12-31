using System.Collections.Generic;
using HarmonyLib;
using RatLab.API;

namespace RatLab.Advanced;

/// <summary>内鬼席位随成功策反转交。活换沿用报点冷却，真实死亡才清空。</summary>
[HarmonyPatch]
internal static class Shepherd
{
    internal static int MealReduction => Tuning.Current.MoleFood; // 报点提前 1 秒所需的饱食度百分点。
    private static ulong? _owner;
    private static ulong _chef;
    private static ChefCooldown _report;
    private static RatController _body;
    private static ulong _bodyId;
    private static bool _observedDeath, _reportedDown;
    private static readonly HashSet<ulong> Meals = new();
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
        _reportedDown = false;
        _owner = null;
        _chef = 0;
        _report = null;
        Meals.Clear();
        _reportChanged = false;
    }

    public static bool Recruited => _owner.HasValue;
    internal static RatController Recruit => _body;
    public static bool IsMole(ulong owner) => _owner == owner;
    internal static bool CanJump(ChefController chef) => ShepherdJump.Ready(chef);
    public static bool CanRecruit => _owner is not ulong owner || (GameManager.instance &&
        (GameManager.instance.IsHost ? Down(owner, Round.ControlledPlayer(owner)) : _reportedDown));

    // 本机只看手里的鼠。是否还有能行动的对手，由房主在策反时复核。
    internal static bool CanRecruitHeld(ChefController chef) =>
        chef && !chef.HeldObject && chef.HeldRat is RatController rat && rat && rat.IsSpawned &&
        !rat.IsStunnedOrDead() && !IsMole(Plugin.Seat(rat));

    // 活鼠可直接换人。只有幽灵、身体暂缺或掉线时，不能把失去控制误判成死亡。
    private static bool CanChangeOwner()
    {
        if (_owner is not ulong owner)
            return true;
        // In a real match a disconnected former Mole has no ControlledPlayer entry.
        // Practice uses virtual seat ids, so only the real network path gets this exception.
        var game = GameManager.instance;
        if (game && game.IsHost && !game.InTestModeVar.Value && game.NetworkManager &&
            !game.NetworkManager.ConnectedClients.ContainsKey(owner))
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
        // 较早的订阅者可能已换人。旧身体的回调不能清掉新内鬼的报点冷却。
        if (!_body || !_body.IsSpawned || _body.NetworkObjectId != _bodyId || _body.RatStateVar.Value != current ||
            _owner is not ulong owner || owner != Plugin.Seat(_body) || _body == Projection.Body)
            return;
        if (current != RatController.RatState.Dead)
        {
            _observedDeath = false;
            return;
        }
        if (_observedDeath || (Round.ControlledPlayer(owner) is RatController live && live != _body))
            return;
        _observedDeath = true;
        ShepherdJump.Close();
        _reportChanged |= _report.Reduce(_body.NetworkManager.ServerTime.Time, float.MaxValue);
    }

    private static bool Down(ulong owner, PlayerController current)
    {
        if (!current || (Projection.Body && Plugin.Seat(Projection.Body) == owner))
            return false;
        if (current is RatController rat)
            return rat == _body && rat.NetworkObjectId == _bodyId && rat.RatStateVar.Value == RatController.RatState.Dead;
        return current is GhostController && _observedDeath;
    }

    // 即食和读条都在原版放手前记分。满腹也按食物本身的分量计算，同一件食物只算一次。
    [HarmonyPrefix, HarmonyPatch(typeof(RatEatable), nameof(RatEatable.IncrementFoodEatenServerRpc))]
    private static void Eat(RatEatable __instance, ulong clientId)
    {
        if (!Plugin.Active || _report == null || _owner is not ulong owner ||
            !__instance.IsServer || !__instance.IsSpawned || __instance.FoodAmount is not (> 0f and < float.PositiveInfinity) ||
            !__instance.PickupInteractable || __instance.PickupInteractable.HeldBy is not RatController rat ||
            rat.OwnerClientId != clientId || rat.HeldObject != __instance.PickupInteractable || rat.IsStunnedOrDead() ||
            Plugin.Seat(rat) != owner || Round.ControlledPlayer(owner) != rat || !Meals.Add(__instance.NetworkObjectId))
            return;
        _reportChanged |= _report.Reduce(rat.NetworkManager.ServerTime.Time, __instance.FoodAmount * 100f / MealReduction);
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
        Jobs.BecomeMole(id, _owner);
        ShepherdJump.Close();
        _owner = id;
        _chef = Plugin.Seat(chef);
        _reportedDown = false;
        Watch(rat);
        return true;
    }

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
        if (player is ChefController chef && frame.Style == ChefStyle.Shepherd && Plugin.Seat(player) == _chef)
        {
            if (CanRecruit)
                frame.Cue = Cue.MoleDown;
            else
                frame.BoostUntil = ShepherdJump.Until(chef);
        }
        if (Plugin.Seat(player) != owner || player is not RatController)
            return;
        frame.Job = Job.Mole;
        frame.Cooldown = _report.Duration;
        frame.Wait = _report.Remaining(player.NetworkManager.ServerTime.Time);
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

    public static void SendReport()
    {
        if (GameManager.instance.GetControlledPlayerController() is not RatController rat ||
            !rat.IsOwner || !LocalView.TryGetState(rat, out var frame) || frame.Job != Job.Mole ||
            !rat.CanControlCharacter() || !InputController.instance.GetTauntTriggered() || !RatStatus.CanLocate(rat))
            return;
        if (MoleVision.TryRead(rat, out var view))
            Session.RequestReport(view);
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

        _report.Spend(now);
        double until = now + ShepherdJump.MarkerSeconds;
        // 吃完食物可能在上一轮报点结束前再次发动。本轮即使报空也要撤销旧机会。
        ShepherdJump.Close();
        foreach (var other in GameManager.instance.RatControllers)
        {
            if (!other || !other.IsSpawned || IsMole(Plugin.Seat(other)) ||
                !rat.NetworkManager.ConnectedClients.ContainsKey(other.OwnerClientId) || !sight.Seen(other))
                continue;
            var point = other.CharacterController.transform.position;
            if (!(point.sqrMagnitude < float.PositiveInfinity))
                continue;
            ShepherdJump.Mark(other.NetworkObjectId, point);
            var mark = new Cast
            {
                Kind = EffectKind.Echo,
                Actor = other.NetworkObjectId,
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
        if (!ShepherdJump.Open(chef, rat, now))
            Session.Emit(new Cast
            {
                Kind = EffectKind.MoleMark,
                Actor = rat.NetworkObjectId,
                Start = until,
                Yaw = 1
            }, Plugin.Seat(rat));
        return true;
    }
}
