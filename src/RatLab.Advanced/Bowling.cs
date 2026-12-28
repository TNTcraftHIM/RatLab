using RatLab.API;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace RatLab.Advanced;

/// <summary>房主追踪原物的实际位移。鼠由身体拥有者移动，药瓶走原版脱手后的刚体。</summary>
internal sealed class Bowling
{
    private const float Warning = 0, Launch = 1, Stop = 2;
    private static readonly int Walls = LayerMask.GetMask("Default", "DontPush", "Cage");
    private static readonly RaycastHit[] Hits = new RaycastHit[32];
    private static readonly Collider[] Overlaps = new Collider[16];
    private static Bowling _shot;
    private static GameObject _warning;
    private static RatController _owner;
    private static Vector3 _speed;
    private static double _lastWarning = -1, _lastLaunch = -1;
    private static float _elapsed;

    private readonly ChefController _chef;
    private readonly RatController _rat;
    private readonly PickUpInteractable _item;
    private readonly Rigidbody _bottle;
    private readonly NetworkVariable<NetworkBehaviourReference> _holder;
    private readonly float _radius;
    private readonly Vector3 _aim;
    private readonly double _start;
    private Vector3 _origin, _previous, _velocity;
    private bool _released, _airborne;
    private Impact _impact;

    // 刚体可能在两次 Update 之间落地并弹起。只记录第一次物理接触，不覆盖原版碰撞音效。
    private sealed class Impact : MonoBehaviour
    {
        public bool Touched;
        public ContactPoint Contact;
        public CollisionDetectionMode PreviousMode;

        private void OnCollisionEnter(Collision collision)
        {
            if (Touched || collision.contactCount == 0 || collision.collider.GetComponentInParent<ChefController>())
                return;
            Contact = collision.GetContact(0);
            Touched = true;
        }
    }

    private Vector3 Position => _bottle ? _bottle.worldCenterOfMass : _rat.CharacterController.bounds.center;

    private static bool Target(RatController rat) => RatStatus.CanLocate(rat) && RatStatus.CurrentBody(rat);

    // 尸体和暂时离体的原身仍可投掷，但已掉线的拥有者无法执行飞行。
    private static bool Projectile(RatController rat) => rat.RatStateVar.Value == RatController.RatState.Dead
        ? rat.NetworkManager.ConnectedClients.ContainsKey(rat.OwnerClientId)
        : RatStatus.CurrentBody(rat, includeProjection: true);

    // 两只空手鼠换位时持有关系不变，换位前须显式结束飞行，避免把传送路径当成碰撞。
    internal static void InterruptSwap(RatController first, RatController second)
    {
        var shot = _shot;
        if (shot != null && shot._released && shot._rat && (shot._rat == first || shot._rat == second))
            shot.Finish(null);
    }

    public static bool Ready(ChefController chef)
    {
        if (!chef || !chef.IsSpawned)
            return false;
        var rat = chef.HeldRat;
        if (rat)
            return !chef.HeldObject && rat.IsSpawned && (!chef.IsServer || Projectile(rat)) &&
                rat.CharacterController && rat.CharacterController.enabled &&
                rat.HeldByVar.Value.TryGet(out ChefController holder) && holder == chef;
        var item = chef.HeldObject;
        return BowlingPoison.Ready(item) && item.HeldBy == chef && item.OwnerClientId == chef.OwnerClientId;
    }

    private Bowling(ChefController chef)
    {
        _chef = chef;
        _rat = chef.HeldRat;
        _item = chef.HeldObject;
        _bottle = _item ? _item.GetComponent<Rigidbody>() : null;
        _holder = _rat ? _rat.HeldByVar : _item.HeldByVar;
        _radius = _rat ? _rat.CharacterController.bounds.extents.x : BottleRadius(_item);
        _start = chef.NetworkManager.ServerTime.Time;
        var eye = chef.CameraPositionTransform;
        var ray = eye.forward * BowlingRules.Range;
        float distance = Blocked(eye.position, ray, 0, _item, out var wall) ? wall.distance : BowlingRules.Range;
        _aim = eye.position + eye.forward * distance;
    }

    private static float BottleRadius(PickUpInteractable item)
    {
        var box = item.GetComponentInChildren<BoxCollider>();
        if (!box)
            return Mathf.Clamp(item.HoldRadius, .025f, .08f);
        var scale = box.transform.lossyScale;
        return BowlingRules.BottleRadius(box.size.x, box.size.z, scale.x, scale.z);
    }

    public static bool Begin(ChefController chef)
    {
        if (_shot != null || !Ready(chef) || !chef.IsServer || !chef.CameraPositionTransform ||
            !chef.CharacterController || Round.ControlledPlayer(chef.OwnerClientId) != chef || RatStatus.Interacting(chef))
            return false;
        var shot = new Bowling(chef);
        if (!shot.Prepare())
            return false;
        _shot = shot;
        shot._holder.OnValueChanged += shot.Interrupted;
        shot.Send(Warning);
        return true;
    }

    // 预警期间可以移动。锁住起手时的准星点，在脱手前按实际手位重新计算，不追踪目标。
    private bool Prepare()
    {
        var delta = _aim - Position;
        float seconds = BowlingRules.TravelTime(delta.magnitude);
        _velocity = delta / seconds - Physics.gravity * (.5f * seconds);
        if (!Valid(_velocity))
            return false;
        // 转身时手可能已穿过薄墙。检查从身体到手的整段及手上的空间。
        var center = _chef.CharacterController.bounds.center;
        int count = Physics.OverlapSphereNonAlloc(Position, _radius * .95f, Overlaps, Walls, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
            if (Obstacle(Overlaps[i], _item))
                return false;
        return count < Overlaps.Length && !Blocked(center, Position - center, _radius, _item, out _);
    }

    private static bool Valid(Vector3 velocity) => velocity.sqrMagnitude is > .01f and < 225f;

    private void Send(float phase)
    {
        Session.Emit(new Cast
        {
            Kind = EffectKind.Bowling,
            Actor = _rat ? _rat.NetworkObjectId : _item.NetworkObjectId,
            Start = _start,
            X = _velocity.x,
            Y = _velocity.y,
            Z = _velocity.z,
            Yaw = phase
        }, phase == Warning ? null : _rat.OwnerClientId);
    }

    // 放下又拿回同一件物品也算中断。主动投出前先退订，飞行中重新被拿起也会失效。
    private void Interrupted(NetworkBehaviourReference previous, NetworkBehaviourReference current)
    {
        if (_shot == this)
            Finish(null);
    }

    public static bool Tick()
    {
        var shot = _shot;
        if (shot == null)
            return false;
        if (!shot._chef || !shot._chef.IsSpawned || !shot._chef.IsServer ||
            Round.ControlledPlayer(shot._chef.OwnerClientId) != shot._chef)
            return shot.Finish(null);
        float age = (float)(shot._chef.NetworkManager.ServerTime.Time - shot._start);
        if (age >= BowlingRules.Windup + BowlingRules.Flight)
            return shot.Finish(null);
        if (!shot._released)
            return age >= BowlingRules.Windup && shot.Release();
        return shot.Sample(age - BowlingRules.Windup);
    }

    private bool Release()
    {
        if (!Ready(_chef) || _chef.HeldRat != _rat || _chef.HeldObject != _item || !_chef.CharacterController || !Prepare() ||
            RatStatus.Interacting(_chef))
            return Finish(null);
        _holder.OnValueChanged -= Interrupted;
        _origin = _previous = Position;
        if (_rat)
        {
            var grip = _rat.GetComponentInChildren<RatPickupInteractable>();
            if (!grip || !grip.IsSpawned || grip.Rat != _rat)
                return Finish(null);
            grip.DropRatServerRpc(new(_rat), new(_chef));
            if (_shot != this || _rat.IsHeldByChef || _chef.HeldRat)
                return Finish(null);
            Send(Launch);
        }
        else
        {
            if (!BowlingPoison.Throw(_chef, _item, _velocity) || _shot != this)
                return Finish(null);
            _impact = _item.gameObject.AddComponent<Impact>();
            _impact.PreviousMode = _bottle.collisionDetectionMode;
            _bottle.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        }
        _released = true;
        _holder.OnValueChanged += Interrupted;
        return true;
    }

    private bool Sample(float age)
    {
        if (_rat ? !_rat.IsSpawned || !Projectile(_rat) || !_rat.CharacterController || !RatStatus.Free(_rat) ||
                Puppet.IsShell(_rat) || _rat.IsInCage() :
            !_bottle || !_item || !_item.IsSpawned || !_item.IsOwner || _item.HeldBy)
            return Finish(null);
        bool touched = _impact && _impact.Touched;
        var current = touched ? _impact.Contact.point : Position;
        var step = current - _previous;
        if (!touched && step.sqrMagnitude < .000001f)
            return false;

        // 只认实际同步的位移。允许少量网络延迟，换位和跨墙不能扫中沿途的人。
        float deviation = float.PositiveInfinity;
        for (float t = 0; t <= age + .05f; t += .02f)
            deviation = Mathf.Min(deviation, (current - _origin - (_velocity + Physics.gravity * (.5f * t)) * t).sqrMagnitude);
        if (!BowlingRules.OnArc(age, (current - _origin).magnitude, Mathf.Sqrt(deviation)))
            return Finish(null);

        bool blocked = Blocked(_previous, step, _radius, _item, out var wall);
        var hit = First(_previous, step, blocked ? wall.distance : float.PositiveInfinity);
        if (hit)
            return Finish(hit);
        if (blocked)
            return Finish(_bottle && wall.normal.y > .65f ? Splash(wall.point + Vector3.up * .02f) : null);
        if (touched)
        {
            var contact = _impact.Contact;
            var other = contact.otherCollider;
            var rat = other ? other.GetComponentInParent<RatController>() : null;
            if (rat)
                return Finish(Target(rat) ? rat : null);
            return Finish(contact.normal.y > .65f ? Splash(contact.point + Vector3.up * .02f) : null);
        }
        if (_rat && _airborne && _rat.IsGroundedVar.Value)
            return Finish(null);
        _airborne |= _rat && !_rat.IsGroundedVar.Value;
        _previous = current;
        return false;
    }

    private RatController First(Vector3 origin, Vector3 step, float wall)
    {
        var direction = step.normalized;
        float length = step.magnitude;
        float best = float.PositiveInfinity;
        RatController target = null;
        foreach (var rat in GameManager.instance.RatControllers)
        {
            if (rat == _rat || !Target(rat) || !rat.CharacterController)
                continue;
            var bounds = rat.CharacterController.bounds;
            var delta = bounds.center - origin;
            float radius = _radius + bounds.extents.x + (_bottle ? BowlingRules.BottleMargin : BowlingRules.RatMargin);
            float first = BowlingRules.Contact(Vector3.Dot(delta, direction), delta.sqrMagnitude, radius, length, wall);
            if (!(first < best))
                continue;
            var contact = origin + direction * first;
            if (Blocked(contact, bounds.center - contact, 0, _item, out _))
                continue;
            target = rat;
            best = first;
        }
        return target;
    }

    private RatController Splash(Vector3 origin)
    {
        float best = BowlingRules.Splash * BowlingRules.Splash;
        RatController target = null;
        foreach (var rat in GameManager.instance.RatControllers)
        {
            if (!Target(rat) || !rat.CharacterController)
                continue;
            var delta = rat.CharacterController.bounds.center - origin;
            if (delta.sqrMagnitude > best || Blocked(origin, delta, 0, _item, out _))
                continue;
            target = rat;
            best = delta.sqrMagnitude;
        }
        return target;
    }

    private bool Finish(RatController target)
    {
        if (_shot != this)
            return false;
        _shot = null;
        Detach();
        if (_released && _rat && _rat.IsSpawned)
            Send(Stop);
        if (!target)
            return false;
        if (_item)
            return BowlingPoison.Hit(_item, target);
        if (_rat && _rat.RatStateVar.Value != RatController.RatState.Dead)
            _rat.StunClientRpc(BowlingRules.Stun);
        target.StunClientRpc(BowlingRules.Stun);
        return true;
    }

    private void Detach()
    {
        _holder.OnValueChanged -= Interrupted;
        if (!_impact)
            return;
        if (_bottle)
            _bottle.collisionDetectionMode = _impact.PreviousMode;
        Object.Destroy(_impact);
    }

    private static bool Obstacle(Collider collider, PickUpInteractable item) =>
        !collider.GetComponentInParent<PlayerController>() && (!item || collider.GetComponentInParent<PickUpInteractable>() != item);

    private static bool Blocked(Vector3 from, Vector3 step, float radius, PickUpInteractable item, out RaycastHit wall)
    {
        int count = radius > 0 ?
            Physics.SphereCastNonAlloc(from, radius, step.normalized, Hits, step.magnitude, Walls, QueryTriggerInteraction.Ignore) :
            Physics.RaycastNonAlloc(from, step.normalized, Hits, step.magnitude, Walls, QueryTriggerInteraction.Ignore);
        wall = default;
        if (count == Hits.Length)
            return true;
        float best = float.PositiveInfinity;
        for (int i = 0; i < count; i++)
        {
            var hit = Hits[i];
            if (hit.distance >= best || !Obstacle(hit.collider, item))
                continue;
            best = hit.distance;
            wall = hit;
        }
        return best < float.PositiveInfinity;
    }

    public static void Apply(Cast cast)
    {
        var game = GameManager.instance;
        if (!game || !game.NetworkManager || cast.Kind != EffectKind.Bowling)
            return;
        if (cast.Yaw == Stop)
        {
            if (_owner && _owner.NetworkObjectId == cast.Actor && cast.Start == _lastLaunch)
                _owner = null;
            return;
        }
        double now = game.NetworkManager.ServerTime.Time;
        var speed = new Vector3(cast.X, cast.Y, cast.Z);
        if (!Valid(speed))
            return;
        if (cast.Yaw == Warning)
        {
            var chef = Stealth.CurrentChef(game);
            float left = (float)(cast.Start + BowlingRules.Windup - now);
            if (!chef || !BowlingRules.Newer(cast.Start, _lastWarning, now, BowlingRules.Windup))
                return;
            _lastWarning = cast.Start;
            if (chef.HeldRat && chef.HeldRat.NetworkObjectId == cast.Actor && chef.HeldRat.CharacterController)
                Warn(chef.HeldRat.CharacterController.bounds.center, speed, left, null);
            else if (chef.HeldObject && chef.HeldObject.NetworkObjectId == cast.Actor && BowlingPoison.Ready(chef.HeldObject))
                Warn(chef.HeldObject.GetComponent<Rigidbody>().worldCenterOfMass, speed, left, chef.HeldObject);
            return;
        }
        if (cast.Yaw != Launch || !BowlingRules.Newer(cast.Start, _lastLaunch, now, BowlingRules.Windup + BowlingRules.Flight))
            return;
        foreach (var rat in game.RatControllers)
            if (rat && rat.IsOwner && rat.IsSpawned && rat.NetworkObjectId == cast.Actor)
            {
                _lastLaunch = cast.Start;
                _owner = rat;
                _elapsed = 0;
                _speed = speed;
                return;
            }
    }

    // 放手通知可能先于 HeldByVar 同步到达。等真正脱手后才替代本步原生运动。
    public static bool Move(RatController rat)
    {
        if (!_owner || _owner != rat)
            return false;
        if (Session.Epoch == 0 || !rat.IsOwner || !rat.IsSpawned || !rat.CharacterController || !rat.CharacterController.enabled ||
            rat.NetworkManager.ServerTime.Time >= _lastLaunch + BowlingRules.Windup + BowlingRules.Flight ||
            rat.EnteredObject || rat.GetCurrentTeleport() || rat.IsInCage() || Puppet.IsShell(rat) ||
            (_elapsed > 0 && rat.IsHeldByChef))
        {
            _owner = null;
            return false;
        }
        if (rat.IsHeldByChef)
            return false;
        float dt = Time.fixedDeltaTime;
        var step = (_speed + Physics.gravity * BowlingRules.Midpoint(_elapsed, dt)) * dt;
        var body = rat.CharacterController;
        var flags = body.Move(step);
        rat.Velocity = Vector3.zero;
        rat.IsGroundedVar.Value = (flags & CollisionFlags.Below) != 0;
        rat.SyncedVelocity.Value = body.velocity;
        _elapsed += dt;
        if (flags != CollisionFlags.None || _elapsed >= BowlingRules.Flight)
            _owner = null;
        return true;
    }

    private static void Warn(Vector3 point, Vector3 velocity, float seconds, PickUpInteractable item)
    {
        if (_warning)
            Object.Destroy(_warning);
        _warning = new GameObject("RatLab · 保龄球");
        var line = _warning.AddComponent<LineRenderer>();
        line.sharedMaterial = Graphic.defaultGraphicMaterial;
        line.startColor = new Color32(255, 86, 25, 255);
        line.endColor = new Color32(255, 221, 71, 255);
        line.startWidth = .055f;
        line.endWidth = .025f;
        line.positionCount = 19;
        line.SetPosition(0, point);
        const float dt = .05f;
        for (int i = 1; i <= 18; i++)
        {
            var step = (velocity + Physics.gravity * BowlingRules.Midpoint((i - 1) * dt, dt)) * dt;
            if (Blocked(point, step, 0, item, out var wall))
            {
                line.SetPosition(i, wall.point);
                line.positionCount = i + 1;
                break;
            }
            point += step;
            line.SetPosition(i, point);
        }
        Object.Destroy(_warning, seconds);
    }

    public static void Reset()
    {
        _shot?.Detach();
        _shot = null;
        _owner = null;
        _lastWarning = _lastLaunch = -1;
        if (_warning)
            Object.Destroy(_warning);
        _warning = null;
        System.Array.Clear(Overlaps, 0, Overlaps.Length);
    }
}
