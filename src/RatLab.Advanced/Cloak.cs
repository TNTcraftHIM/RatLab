namespace RatLab.Advanced;

/// <summary>房主把隐身绑定在发动的厨师身体上。各端根据同一阶段起点还原渐变和提示铃。</summary>
internal static class Cloak
{
    private static ChefController _chef;
    private static ulong _actor;
    private static CloakRules _clock;

    // 断连和身体销毁可能不在同一帧。同一个组件重新生成后也不继承隐身。
    private static bool Bound => _chef && _chef.IsSpawned && _chef.NetworkObjectId == _actor &&
        _chef.NetworkManager && _chef.IsServer && _chef.NetworkManager.ConnectedClients.ContainsKey(_chef.OwnerClientId);
    public static bool Active => Bound &&
        CloakRules.Active(_clock.Phase, _chef.NetworkManager.ServerTime.Time - _clock.At, Phantom.EnterSeconds, Phantom.ExitSeconds);
    public static bool IsActive(ChefController chef) => Active && chef == _chef;
    internal static double At => _clock.At;
    internal static bool Revealed(ChefController chef) => Bound && chef == _chef && _clock.Phase == CloakPhase.Leaving && !Active;

    public static void Reset()
    {
        _chef = null;
        _actor = 0;
        _clock = default;
    }

    internal static bool Enter(ChefController chef)
    {
        if (_chef is not null && !Bound)
            Reset();
        if (_chef is not null && chef != _chef)
            return false;
        if (!_clock.Enter(chef.NetworkManager.ServerTime.Time, Phantom.EnterSeconds, Phantom.ExitSeconds))
            return false;
        _chef = chef;
        _actor = chef.NetworkObjectId;
        return true;
    }

    internal static bool Leave(ChefController chef)
    {
        if (!Bound || chef != _chef)
            return false;
        return _clock.Leave(chef.NetworkManager.ServerTime.Time, Phantom.EnterSeconds, Phantom.ExitSeconds);
    }

    // 身体销毁时职业规则不会收到 OnTick，这里及时清掉孤立的隐身状态。
    internal static bool Prune()
    {
        if (_chef is null || Bound)
            return false;
        Reset();
        return true;
    }

    public static bool Tick()
    {
        if (_chef is null)
            return false;
        if (!Bound)
        {
            Reset();
            return true;
        }
        double now = _chef.NetworkManager.ServerTime.Time;
        double exit = Phantom.ExitSeconds;
        bool changed = _clock.Tick(now, Phantom.EnterSeconds, exit);
        if (_clock.Phase == CloakPhase.None && !_clock.Bursting(now, exit))
        {
            Reset();
            return true;
        }
        return changed;
    }

    public static void Write(ref Frame frame)
    {
        if (!Bound)
            return;
        double now = _chef.NetworkManager.ServerTime.Time;
        double exit = Phantom.ExitSeconds;
        frame.Cloak = CloakRules.AtTime(_clock.Phase, now - _clock.At, Phantom.EnterSeconds, exit);
        if (frame.Cloak == CloakPhase.None)
        {
            if (frame.Style != ChefStyle.Cloak || frame.Actor != _actor)
                return;
            // 短冲只影响厨师本人的移动，显形结束时各端已经可以交互。
            if (!_clock.Bursting(now, exit))
                return;
        }
        frame.CloakActor = _actor;
        frame.CloakAt = _clock.At;
    }
}
