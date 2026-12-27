using UnityEngine;

namespace RatLab.Advanced;

/// <summary>房主从发起厨师的同步眼位选目标。追猎不依赖房主本机相机，也不向旁观者发送目标。</summary>
internal static class Hunt
{
    private static readonly int Walls = LayerMask.GetMask("Default", "DontPush", "Cage");
    private static ChefController _chef;
    private static RatController _target;
    private static HuntRules _clock;

    public static void Reset()
    {
        _chef = null;
        _target = null;
        _clock = default;
    }

    private static bool Ready(ChefController chef) =>
        chef && chef.IsSpawned && !chef.IsHoldingItem;

    private static bool Free(RatController rat) =>
        rat && rat.IsSpawned && !rat.IsStunnedOrDead() && !rat.IsHeldByChef &&
        !rat.EnteredObject && !rat.IsInCage() && !rat.GetCurrentTeleport();

    private static bool Visible(Transform eye, RatController rat, out float dot)
    {
        Vector3 point = rat.CharacterController.transform.position;
        Vector3 delta = point - eye.position;
        dot = Vector3.Dot(eye.forward, delta.normalized);
        return HuntRules.InSight(delta.sqrMagnitude, dot) &&
            !Physics.Linecast(eye.position, point, Walls, QueryTriggerInteraction.Ignore) &&
            (!rat.HideInObjectHelper.IsInObject || rat.HideInObjectHelper.VisibleToCamera(eye.position));
    }

    public static bool Begin(ChefController chef)
    {
        if (!_clock.CanBegin || !Ready(chef) || !chef.IsServer)
            return false;
        RatController target = null;
        float best = 0;
        foreach (var rat in GameManager.instance.RatControllers)
        {
            if (!Free(rat) || !Visible(chef.CameraPositionTransform, rat, out float dot) || dot <= best)
                continue;
            target = rat;
            best = dot;
        }
        if (!target)
            return false;
        _target = target;
        _chef = chef;
        // 选中目标时已经确认视线。零秒瞄准直接结算，不在下一帧重新验视野。
        _clock.Begin(chef.NetworkManager.ServerTime.Time, Tuning.Current);
        if (_clock.Phase == 2)
            Listening.HuntLocked();
        return true;
    }

    public static bool Tick()
    {
        if (_clock.Phase == 0)
            return false;
        if (!_chef || !_chef.IsSpawned || !_target || !_target.IsSpawned)
        {
            Reset();
            return true;
        }
        bool eligible = Ready(_chef) && Free(_target);
        bool visible = _clock.Phase == 1 && eligible && Visible(_chef.CameraPositionTransform, _target, out _);
        bool changed = _clock.Tick(_chef.NetworkManager.ServerTime.Time, eligible, visible);
        if (changed && _clock.Phase == 2)
            Listening.HuntLocked();
        if (_clock.Phase == 0)
            Reset();
        return changed;
    }

    public static void Write(PlayerController player, ref Frame frame)
    {
        if (_clock.Phase == 0 || (player != _chef && player != _target))
            return;
        frame.HuntPhase = _clock.Phase;
        frame.HuntUntil = _clock.Until;
        if (_clock.Phase == 2 && player == _chef)
            frame.HuntTarget = _target.NetworkObjectId;
    }
}
