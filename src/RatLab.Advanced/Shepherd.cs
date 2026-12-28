using RatLab.API;

namespace RatLab.Advanced;

/// <summary>一次策反跟随玩家，报点与免饿只作用于其当前的活鼠身体。</summary>
internal static class Shepherd
{
    internal const int MealReduction = 3;
    private static ulong? _owner;
    private static ulong _chef;
    private static ChefCooldown _report;

    public static void Start(int rats)
    {
        Reset();
        _report = new ChefCooldown(rats);
    }

    public static void Reset()
    {
        _owner = null;
        _chef = 0;
        _report = null;
    }

    public static bool Recruited => _owner.HasValue;
    public static bool IsMole(ulong owner) => _owner == owner;

    // 满腹也能吃。只缩短本人的这次报点冷却，不改变标记的持续时间。
    internal static bool FinishMeal(RatController rat) =>
        !rat.IsStunnedOrDead() && _report.Reduce(rat.NetworkManager.ServerTime.Time, MealReduction);

    public static bool Begin(ChefController chef)
    {
        if (_owner.HasValue || _report == null || !Plugin.Active || !chef || chef.HeldObject ||
            Round.ControlledPlayer(Plugin.Seat(chef)) != chef)
            return false;

        var rat = chef.HeldRat;
        if (!rat || !rat.IsSpawned || Plugin.Seat(rat) == ulong.MaxValue || rat.IsStunnedOrDead() ||
            Round.ControlledPlayer(Plugin.Seat(rat)) != rat || !rat.HeldByVar.Value.TryGet(out ChefController holder) ||
            holder != chef || !HasTeammate(rat))
            return false;

        // API 复核双向抱持，原版解绑成功且局次未变才替换职业。放走不送笼、不记抓获分。
        if (!Capture.TryEscape(rat, 0f, 0f))
            return false;
        _owner = Plugin.Seat(rat);
        _chef = Plugin.Seat(chef);
        Jobs.BecomeMole(Plugin.Seat(rat));
        rat.HungerAmountVar.Value = 1f;
        return true;
    }

    private static bool HasTeammate(RatController target)
    {
        foreach (var other in GameManager.instance.RatControllers)
            if (other && other.IsSpawned && Plugin.Seat(other) != Plugin.Seat(target) &&
                !other.IsStunnedOrDead() && !Puppet.IsShell(other) && !other.IsInCage() &&
                Round.ControlledPlayer(Plugin.Seat(other)) == other)
                return true;
        return false;
    }

    public static bool Tick()
    {
        // 原版只在房主端扣减饱食度。复活换身体仍按玩家查找，不处理尸体或新加入的观战者。
        if (_owner is ulong owner && Round.ControlledPlayer(owner) is RatController rat &&
            rat.RatStateVar.Value != RatController.RatState.Dead && rat.HungerAmountVar.Value < 1f)
            rat.HungerAmountVar.Value = 1f;
        return false;
    }

    public static void Write(PlayerController player, ref Frame frame)
    {
        if (_owner is not ulong owner)
            return;
        frame.MoleOwnerPlusOne = owner + 1;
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
            _owner = frame.MoleOwnerPlusOne == 0 ? null : frame.MoleOwnerPlusOne - 1;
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
            Round.ControlledPlayer(_chef) is not ChefController)
            return false;

        double now = rat.NetworkManager.ServerTime.Time;
        if (_report.Remaining(now) > 0 || !MoleVision.TryCreate(rat, view, out var sight))
            return false;

        _report.Spend(now);
        double until = now + Listen.MarkerSeconds;
        foreach (var other in GameManager.instance.RatControllers)
        {
            if (!other || !other.IsSpawned || IsMole(Plugin.Seat(other)) ||
                !rat.NetworkManager.ConnectedClients.ContainsKey(other.OwnerClientId) || !sight.Seen(other))
                continue;
            var point = other.CharacterController.transform.position;
            Session.Emit(new Cast
            {
                Kind = EffectKind.Echo,
                Actor = other.NetworkObjectId,
                Start = until,
                X = point.x,
                Y = point.y,
                Z = point.z
            }, _chef);
        }
        return true;
    }
}
