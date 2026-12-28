using System.Collections.Generic;
using RatLab.API;
using UnityEngine;
using static RatLab.Advanced.RushRules;

namespace RatLab.Advanced;

/// <summary>房主只判定大力士经过的路段。下一段位移交给受撞角色的拥有端，不再判定命中。</summary>
internal static class StrongRush
{
    private static readonly int Walls = LayerMask.GetMask("Default", "DontPush", "Cage");
    private static readonly RaycastHit[] Hits = new RaycastHit[16];
    private static RatController _tracked;
    private static Cast _sent;
    private static Vector3 _origin, _previous;

    private static readonly Dictionary<ulong, double> LastMove = new();
    private static PlayerController _owner;
    private static Cast _move;
    private static float _elapsed;

    private static bool Free(RatController rat) => rat && rat.CharacterController && rat.CharacterController.enabled &&
        RatStatus.CanLocate(rat) && !rat.GetCurrentDeathZone();

    public static bool Begin(RatController rat, float? yaw = null)
    {
        if (_tracked || !Free(rat) || !rat.IsServer || Session.Epoch == 0 || rat.HeldObject ||
            !RatStatus.CurrentBody(rat) || !rat.FirstPersonCameraPosition)
            return false;
        float angle = yaw ?? rat.FirstPersonCameraPosition.eulerAngles.y;
        if (angle is not (>= 0 and < 360))
            return false;
        _origin = _previous = rat.CharacterController.bounds.center;
        Send(rat, Charge, Quaternion.Euler(0, angle, 0) * Vector3.forward);
        return true;
    }

    private static void Send(PlayerController player, float phase, Vector3 direction)
    {
        _tracked = player as RatController;
        _sent = new Cast
        {
            Kind = EffectKind.Rush,
            Actor = player.NetworkObjectId,
            Start = player.NetworkManager.ServerTime.Time,
            X = direction.x,
            // XZ 始终是水平单位方向。仅推厨师时，Y 随本次命中传房主开局锁定的水平米数。
            Y = phase is Push or StunPush ? Plugin.ShoveTenths / 10f : 0f,
            Z = direction.z,
            Yaw = phase
        };
        if (phase == StunPush && player is ChefController chef)
            ChefStun.Apply(chef, _sent.Start);
        Session.Emit(_sent, player.OwnerClientId);
    }

    private static void Finish()
    {
        var rat = _tracked;
        _tracked = null;
        if (rat && rat.IsSpawned)
        {
            _sent.Yaw = Stop;
            Session.Emit(_sent, rat.OwnerClientId);
        }
    }

    internal static void InterruptSwap(RatController first, RatController second)
    {
        if (_tracked && (_tracked == first || _tracked == second))
            Finish();
    }

    public static void Tick()
    {
        var rat = _tracked;
        if (!rat)
            return;
        if (!Free(rat) || !RatStatus.CurrentBody(rat) || rat.NetworkObjectId != _sent.Actor ||
            rat.NetworkManager.ServerTime.Time >= _sent.Start + Lifetime(_sent.Yaw))
        {
            Finish();
            return;
        }
        if (_sent.Yaw != Charge)
            return;
        float age = (float)(rat.NetworkManager.ServerTime.Time - _sent.Start);
        var current = rat.CharacterController.bounds.center;
        var forward = new Vector3(_sent.X, 0, _sent.Z);
        var offset = current - _origin;
        if (rat.HeldObject || !OnPath(age, Vector3.Dot(offset, forward), Vector3.Dot(offset, Vector3.Cross(Vector3.up, forward)),
            offset.y, rat.IsOwner ? _elapsed : 0))
        {
            Finish();
            return;
        }

        var step = current - _previous;
        if (Vector3.Dot(step, forward) <= 0 && _previous != _origin)
            return;
        var flat = new Vector3(step.x, 0, step.z);
        float length = flat.magnitude;
        var direction = length > .0001f ? flat.normalized : forward;
        var side = Vector3.Cross(Vector3.up, direction);
        var size = rat.CharacterController.bounds.extents;
        float wall = Obstacle(_previous, step, size.x * .85f);
        float best = float.PositiveInfinity;
        PlayerController target = null;
        foreach (var player in GameManager.instance.AllPlayerControllers)
        {
            if (!player || player == rat || !player.IsSpawned || !player.CharacterController || !player.CharacterController.enabled)
                continue;
            var bounds = player.CharacterController.bounds;
            var delta = bounds.center - _previous;
            float first = Contact(Vector3.Dot(delta, direction), Vector3.Dot(delta, side), delta.y,
                size.x + bounds.extents.x, size.y + bounds.extents.y, length, wall);
            if (!(first < best) || !Eligible(player))
                continue;
            var contact = _previous + direction * first;
            var nearest = bounds.center;
            nearest.y = Mathf.Clamp(contact.y, bounds.min.y, bounds.max.y);
            if (Obstacle(contact, nearest - contact, 0) < float.PositiveInfinity)
                continue;
            target = player;
            best = first;
        }
        _previous = current;
        if (target || wall < float.PositiveInfinity)
            Finish();
        if (target)
        {
            // 房主在命中时检查强化。飞行队友、拉扯和普通击退都不带眩晕。
            float phase = target is not ChefController ? Toss : Strongman.Fed(rat) ? StunPush : Push;
            Send(target, phase, forward);
        }
    }

    private static bool Eligible(PlayerController player) => player switch
    {
        RatController rat => Free(rat) && RatStatus.CurrentBody(rat) && !Shepherd.IsMole(Plugin.Seat(rat)),
        ChefController chef => GameManager.instance.InTestModeVar.Value || Round.ControlledPlayer(Plugin.Seat(chef)) == chef,
        _ => false
    };

    // 沿本步路径扫球，再检查接触点与目标之间的薄墙。玩家自身的碰撞体不能遮住后面的墙。
    private static float Obstacle(Vector3 start, Vector3 step, float radius)
    {
        if (step.sqrMagnitude < .000001f)
            return float.PositiveInfinity;
        int count = radius > 0 ?
            Physics.SphereCastNonAlloc(start, radius, step.normalized, Hits, step.magnitude, Walls, QueryTriggerInteraction.Ignore) :
            Physics.RaycastNonAlloc(start, step.normalized, Hits, step.magnitude, Walls, QueryTriggerInteraction.Ignore);
        if (count == Hits.Length)
            return 0;
        float best = float.PositiveInfinity;
        for (int i = 0; i < count; i++)
            if (Hits[i].distance < best && !Hits[i].collider.GetComponentInParent<PlayerController>())
                best = Hits[i].distance;
        return best;
    }

    public static void Apply(Cast cast)
    {
        var game = GameManager.instance;
        if (!game || !game.NetworkManager || Session.Epoch == 0 || cast.Kind != EffectKind.Rush)
            return;
        if (cast.Yaw == Stop)
        {
            if (_owner && _move.Actor == cast.Actor && _move.Start == cast.Start)
                _owner = null;
            return;
        }
        if (!Valid(cast.Yaw, cast.X, cast.Y, cast.Z))
            return;
        // 挣脱与击退可能同帧到达，分开判断。迟到的强化命中也可以只剩眩晕。
        double previous = LastMove.TryGetValue(cast.Actor, out double stamp) ? stamp : -1;
        double now = game.NetworkManager.ServerTime.Time;
        bool move = cast.Yaw != EscapeStun && BowlingRules.Newer(cast.Start, previous, now, Lifetime(cast.Yaw, cast.Y));
        bool stun = cast.Yaw is StunPush or EscapeStun && BowlingRules.Newer(cast.Start, -1, now, StunSeconds);
        if (!move && !stun)
            return;
        foreach (var player in game.AllPlayerControllers)
        {
            if (!player || !player.IsSpawned || !player.IsOwner || player.NetworkObjectId != cast.Actor ||
                (stun || cast.Yaw == Push ? player is not ChefController : player is not RatController))
                continue;
            if (stun && player is ChefController chef && !chef.IsServer)
                ChefStun.Apply(chef, cast.Start);
            if (!move)
                return;
            LastMove[cast.Actor] = cast.Start;
            _owner = player;
            _move = cast;
            _elapsed = 0;
            return;
        }
    }

    private static bool Moving(PlayerController player)
    {
        if (!_owner || _owner != player)
            return false;
        if (Session.Epoch != 0 && player.IsSpawned && player.IsOwner && player.NetworkObjectId == _move.Actor &&
            (player.IsControlled || GameManager.instance.InTestModeVar.Value) &&
            player.NetworkManager.ServerTime.Time < _move.Start + Lifetime(_move.Yaw, _move.Y) &&
            player.CharacterController && player.CharacterController.enabled)
            return true;
        _owner = null;
        return false;
    }

    public static bool Move(RatController rat)
    {
        if (!Moving(rat))
            return false;
        bool charge = _move.Yaw == Charge;
        if (!Free(rat) || (charge && rat.HeldObject))
        {
            _owner = null;
            return false;
        }
        float dt = Time.fixedDeltaTime;
        var (forward, up, done) = Step(_move.Yaw, _elapsed, dt);
        if (charge)
            up = rat.Velocity.y - rat.Movement.Gravity * dt;
        var body = rat.CharacterController;
        var flags = body.Move(new Vector3(_move.X * forward, up, _move.Z * forward));
        rat.Velocity = charge && (flags & (CollisionFlags.Above | CollisionFlags.Below)) == 0 ? Vector3.up * up : Vector3.zero;
        rat.IsGroundedVar.Value = (flags & CollisionFlags.Below) != 0;
        rat.SyncedVelocity.Value = body.velocity;
        _elapsed += dt;
        if (done || (charge ? (flags & (CollisionFlags.Sides | CollisionFlags.Above)) != 0 : flags != CollisionFlags.None))
            _owner = null;
        // 本机一帧可能有多个物理步，逐步裁决可在第一次碰撞时立刻停下。
        if (_tracked == rat)
        {
            Tick();
            if (!_owner && _tracked == rat)
                _tracked = null;
        }
        return true;
    }

    // 原版已更新双臂、移动和抓持，只追加有碰撞的水平位移。
    public static void Move(ChefController chef)
    {
        if (!Moving(chef))
            return;
        float dt = Time.fixedDeltaTime;
        var (forward, _, done) = Step(_move.Yaw, _elapsed, dt, _move.Y);
        var body = chef.CharacterController;
        var direction = new Vector3(_move.X, 0, _move.Z).normalized;
        // 原版已走完这一步。只抵消实际后退的分量，横移、视角、抓持与原有速度都保留。
        float reverse = Mathf.Max(0, -Vector3.Dot(body.velocity, direction)) * dt;
        forward += Mathf.Min(forward, reverse);
        var bounds = body.bounds;
        float wall = Obstacle(bounds.center, direction * forward, bounds.extents.x);
        if (wall <= forward)
        {
            forward = Mathf.Max(0f, wall - .005f);
            done = true;
        }
        // 低频物理步仍让原版胶囊逐段处理矮墙和门框。碰到侧面就丢弃剩余距离。
        int steps = Mathf.CeilToInt(forward / .15f);
        for (int i = 0; i < steps; i++)
        {
            if ((body.Move(direction * (forward / steps)) & CollisionFlags.Sides) == 0)
                continue;
            done = true;
            break;
        }
        _elapsed += dt;
        if (done)
            _owner = null;
    }

    public static void Reset()
    {
        ChefStun.Reset();
        _tracked = null;
        _owner = null;
        LastMove.Clear();
    }
}
