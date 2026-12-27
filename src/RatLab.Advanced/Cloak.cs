namespace RatLab.Advanced;

/// <summary>房主把隐身绑定在发动的厨师身体上。各端根据同一阶段起点还原渐变和钟声。</summary>
internal static class Cloak
{
    private static ChefController _chef;
    private static ulong _actor;
    private static CloakRules _clock;

    // 断连和身体销毁可能不在同一帧。同一个组件重新生成后也不继承隐身。
    private static bool Bound => _chef && _chef.IsSpawned && _chef.NetworkObjectId == _actor &&
        _chef.NetworkManager && _chef.IsServer && _chef.NetworkManager.ConnectedClients.ContainsKey(_chef.OwnerClientId);
    public static bool Active => Bound &&
        CloakRules.Active(_clock.Phase, _chef.NetworkManager.ServerTime.Time - _clock.At);
    public static bool IsActive(ChefController chef) => Active && chef == _chef;

    public static void Reset()
    {
        _chef = null;
        _actor = 0;
        _clock = default;
    }

    public static bool Toggle(ChefController chef)
    {
        if (_clock.Phase != CloakPhase.None && (!Bound || chef != _chef))
            return false;
        if (!_clock.Toggle(chef.NetworkManager.ServerTime.Time))
            return false;
        _chef = chef;
        _actor = chef.NetworkObjectId;
        return true;
    }

    public static bool Tick()
    {
        if (_clock.Phase == CloakPhase.None)
            return false;
        if (!Bound)
        {
            Reset();
            return true;
        }
        if (!_clock.Tick(_chef.NetworkManager.ServerTime.Time))
            return false;
        if (_clock.Phase == CloakPhase.None)
            Reset();
        return true;
    }

    public static void Write(ref Frame frame)
    {
        if (!Active)
            return;
        frame.Cloak = _clock.Phase;
        frame.CloakActor = _actor;
        frame.CloakAt = _clock.At;
    }
}
