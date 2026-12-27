namespace RatLab.Advanced;

/// <summary>仅房主采集同步姿态。屏息绑定厨师的网络对象，退出或换对象立即失效。</summary>
internal static class Stealth
{
    private static Breath _clock;
    private static ulong _owner;
    private static ulong _hiddenActor;
    private static double _hiddenUntil;

    public static void Reset()
    {
        _clock = null;
        ClearView();
    }

    internal static ChefController CurrentChef(GameManager game) =>
        game.ChefControllers.Find(chef => chef && chef.IsSpawned && chef.CharacterController);

    public static bool Tick()
    {
        var game = GameManager.instance;
        if (!game || !game.IsHost)
            return false;

        double now = game.NetworkManager.ServerTime.Time;
        var chef = CurrentChef(game);
        if (!chef)
            return _clock?.Tick(now, default) ?? false;
        bool changed = false;
        if (_clock == null || _owner != chef.OwnerClientId)
        {
            changed = _clock?.Break(now) ?? false;
            _owner = chef.OwnerClientId;
            _clock = new Breath(Publish);
        }
        bool prone = chef.MovementStateVar.Value == ChefMovementState.Prone;
        bool eligible = !Cloak.IsActive(chef) && !chef.IsHoldingItem && !FieldEffects.DecoyFor(chef.NetworkObjectId);
        return _clock.Tick(now, new Breath.Chef(chef.NetworkObjectId, prone, eligible)) || changed;
    }

    public static void Break(ChefController chef)
    {
        if (_owner == chef.OwnerClientId)
            _clock?.Break(chef.NetworkManager.ServerTime.Time);
    }

    public static void Write(ref Frame state)
    {
        if (state.Job != Job.Chef || _clock == null || _clock.Actor != state.Actor)
            return;
        double now = GameManager.instance.NetworkManager.ServerTime.Time;
        state.HiddenActor = _clock.HiddenUntil > 0 ? state.Actor : 0;
        state.HiddenUntil = _clock.HiddenUntil;
        state.BreathWait = _clock.Remaining(now);
        state.BreathCharge = _clock.Charge(now);
    }

    // 只在进入和退出屏息时告知各端。音效按服务器截止时间自动恢复。
    private static void Publish(ulong actor, double until) =>
        Session.Emit(new Cast { Kind = EffectKind.Breath, Actor = actor, Start = until });

    public static void Apply(ulong actor, double until)
    {
        if (until == 0 && actor != _hiddenActor)
            return;
        _hiddenActor = actor;
        _hiddenUntil = until;
    }

    public static void ClearView() => _hiddenUntil = 0;

    public static bool AnyHidden => _hiddenUntil > 0;

    public static bool Hidden(ulong actor, double now) => actor == _hiddenActor && now < _hiddenUntil;
}
