using RatLab.API;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.Advanced;

/// <summary>房主裁定间隔和方向。厨师本人在原版物理步内叠加侧向力和水平转向。</summary>
internal static class Tug
{
    private static double _next, _last = -1;
    private static int _balance;
    private static RatController _passenger;
    private static ChefController _holder;
    private static RushPull _motion;

    internal static bool Try(RatController rat)
    {
        if (!rat.IsServer || Session.Epoch == 0 || !RatStatus.CurrentBody(rat) || rat.IsStunnedOrDead() ||
            !rat.HeldByVar.Value.TryGet(out ChefController chef) || !chef || !chef.IsSpawned ||
            chef.IsBotVar.Value || chef.HeldRat != rat ||
            (!GameManager.instance.InTestModeVar.Value && Round.ControlledPlayer(chef.OwnerClientId) != chef))
            return false;

        double now = rat.NetworkManager.ServerTime.Time;
        if (now + 1e-9 < _next)
            return false;
        _next = now + RushPull.Interval;
        // 连拉时仍有随机性，向同一边累计两次后，下一次必须反向，避免把厨师转上一圈。
        int side = _balance switch
        {
            2 => -1,
            -2 => 1,
            _ => Random.Range(0, 2) == 0 ? -1 : 1
        };
        _balance += side;
        Session.Emit(new Cast
        {
            Kind = EffectKind.Rush,
            Actor = rat.NetworkObjectId,
            Start = now,
            X = side,
            Yaw = RushRules.Pull
        }, chef.OwnerClientId);
        return true;
    }

    internal static void Apply(Cast cast)
    {
        if (cast.X is not (-1 or 1) || cast.Y != 0 || cast.Z != 0 || Session.Epoch == 0)
            return;
        var chef = Stealth.CurrentChef(GameManager.instance);
        if (!chef || !chef.IsOwner || ChefStun.Active(chef) || !chef.HeldRat || chef.HeldRat.NetworkObjectId != cast.Actor ||
            !BowlingRules.Newer(cast.Start, _last, chef.NetworkManager.ServerTime.Time, .4f))
            return;
        if (_holder != chef || _passenger != chef.HeldRat)
        {
            Unbind();
            _holder = chef;
            _passenger = chef.HeldRat;
            _passenger.HeldByVar.OnValueChanged += Released;
        }
        _last = cast.Start;
        _motion.Press(cast.X);
    }

    private static void Released(NetworkBehaviourReference _, NetworkBehaviourReference __) => Unbind();

    internal static void Unbind()
    {
        if (_passenger)
            _passenger.HeldByVar.OnValueChanged -= Released;
        _passenger = null;
        _holder = null;
        _motion = default;
    }

    public static Vector3 Before(ChefController chef)
    {
        if (!_motion.Active || chef != _holder)
            return default;
        if (Session.Epoch == 0 || !_passenger || !_passenger.IsSpawned || chef.HeldRat != _passenger || _passenger.IsStunnedOrDead() ||
            !chef.CharacterController || !chef.CharacterController.enabled || chef.IsBotVar.Value ||
            (!chef.IsControlled && !GameManager.instance.InTestModeVar.Value))
        {
            Unbind();
            return default;
        }

        var body = chef.CharacterController.transform;
        var step = _motion.Step(Time.fixedDeltaTime);
        body.eulerAngles += Vector3.up * step.Turn;
        // 仅在本步压低前后惯性，原版仍能加速、反打方向。侧移与转向共用厨师的水平朝向。
        var forward = body.forward;
        forward.y = 0;
        var delta = body.right * step.Side + forward * (Vector3.Dot(chef.Velocity, forward) * (step.Walk - 1f));
        delta.y = 0;
        if (!_motion.Active)
            Unbind();
        return delta;
    }

    public static void Reset()
    {
        _next = 0;
        _last = -1;
        _balance = 0;
        Unbind();
    }
}
