using RatLab.API;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace RatLab.Advanced;

/// <summary>房主追踪原物的实际位移。鼠由身体拥有者移动，物品走原版脱手后的刚体。</summary>
internal sealed class Bowling
{
    private const float Launch = 1, Stop = 2;
    private static readonly int Walls = LayerMask.GetMask("Default", "DontPush", "Cage");
    private static readonly RaycastHit[] Hits = new RaycastHit[32];
    private static readonly Collider[] Overlaps = new Collider[16];
    private static Bowling _aim, _shot;
    private static RatController _owner;
    private static Vector3 _speed;
    private static double _lastLaunch = -1;
    private static float _elapsed;

    private readonly ChefController _chef;
    private readonly RatController _rat;
    private readonly PickUpInteractable _item;
    private readonly Rigidbody _body;
    private readonly NetworkVariable<NetworkBehaviourReference> _holder;
    private readonly float _radius;
    private readonly double _start;
    private LineRenderer _arc, _marker, _ring;
    private Vector3 _origin, _previous, _velocity;
    private bool _airborne;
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

    private Vector3 Position => _body ? _body.worldCenterOfMass : _rat.CharacterController.bounds.center;

    // 客机只用本机可见的控制权预估接触点。房主结算时仍核对在线名单。
    private static bool Target(RatController rat) => RatStatus.CanLocate(rat) &&
        (rat.IsServer ? RatStatus.CurrentBody(rat) : rat.ControllingClientIdVar.Value == rat.OwnerClientId);

    // 尸体和暂时离体的原身仍可投掷，但已掉线的拥有者无法执行飞行。
    private static bool Projectile(RatController rat) => rat.RatStateVar.Value == RatController.RatState.Dead
        ? rat.NetworkManager.ConnectedClients.ContainsKey(rat.OwnerClientId)
        : RatStatus.CurrentBody(rat, includeProjection: true);

    // 两只空手鼠换位时持有关系不变，换位前须显式结束飞行，避免把传送路径当成碰撞。
    internal static void InterruptSwap(RatController first, RatController second)
    {
        var shot = _shot;
        if (shot != null && shot._rat && (shot._rat == first || shot._rat == second))
            shot.Finish(null);
    }

    public static bool Ready(ChefController chef)
    {
        if (_shot != null || !chef || !chef.IsSpawned)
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
        _body = _item ? _item.GetComponent<Rigidbody>() : null;
        _holder = _rat ? _rat.HeldByVar : _item.HeldByVar;
        _radius = _rat ? _rat.CharacterController.bounds.extents.x : ItemRadius(_item);
        _start = chef.NetworkManager.ServerTime.Time;
    }

    private static float ItemRadius(PickUpInteractable item)
    {
        if (item is not RatPoison)
        {
            // 食物与枪没有统一的盒体轴向。使用实体碰撞体短边，避免把枪管长度当半径。
            var collider = item.GetComponentInChildren<Collider>();
            if (collider && !collider.isTrigger && collider.enabled)
            {
                var half = collider.bounds.extents;
                return BowlingRules.ItemRadius(half.x, half.y, half.z);
            }
            return Mathf.Clamp(item.HoldRadius, .025f, .12f);
        }
        var box = item.GetComponentInChildren<BoxCollider>();
        if (!box)
            return Mathf.Clamp(item.HoldRadius, .025f, .08f);
        var scale = box.transform.lossyScale;
        return BowlingRules.BottleRadius(box.size.x, box.size.z, scale.x, scale.z);
    }

    public static bool Aiming => _aim != null;

    // 只有按下才能进入瞄准。中途捡起新投掷物、上次飞行刚结束或菜单返回都不能补发。
    public static bool PollAim(ChefController chef, bool ready)
    {
        var input = InputController.instance;
        bool started = input.GetSprintStarted();
        if (!started && !Aiming)
            return false;
        if (!ready || !Ready(chef) || !chef.CameraPositionTransform || !chef.CharacterController || chef.GetCurrentInteractable() ||
            (Aiming && (_aim._chef != chef || _aim._rat != chef.HeldRat || _aim._item != chef.HeldObject)))
        {
            CancelAim();
            if (started)
                NativeHud.Denied();
            return false;
        }

        // 同帧松开和暂停或丢弃时，原版可能还没切屏或清空持有关系。
        bool released = input.GetSprintEnded();
        if ((!released && !input.GetSprint()) || input.GetPauseTriggered() || DropRequested(chef, input))
        {
            CancelAim();
            return false;
        }
        var aim = _aim ?? new Bowling(chef);
        if (!aim.Prepare())
        {
            CancelAim();
            NativeHud.Denied();
            return false;
        }
        if (released)
        {
            CancelAim();
            return true;
        }
        if (!Aiming)
        {
            _aim = aim;
            aim._holder.OnValueChanged += aim.Interrupted;
        }
        aim.Preview();
        return false;
    }

    private static bool DropRequested(ChefController chef, InputController input)
    {
        if (!input.GetInteractionStartTriggered(InteractionKey.Use))
            return false;
        Interactable held = chef.HeldRat ? chef.HeldRat.GetComponentInChildren<RatPickupInteractable>() : chef.HeldObject;
        return held && chef.PossibleInteractables.Contains(held);
    }

    public static void CancelAim()
    {
        _aim?.Detach();
        _aim = null;
    }

    public static bool Begin(ChefController chef)
    {
        if (Aiming || !Ready(chef) || !chef.IsServer || !chef.CameraPositionTransform ||
            !chef.CharacterController || Round.ControlledPlayer(chef.OwnerClientId) != chef || RatStatus.Interacting(chef))
            return false;
        var shot = new Bowling(chef);
        if (!shot.Prepare() || !shot.Release())
            return false;
        _shot = shot;
        shot._holder.OnValueChanged += shot.Interrupted;
        if (shot._rat)
            shot.Send(Launch);
        return true;
    }

    // 预览每帧跟随手位和准星。松开只请求施放，房主独立计算同一条弹道。
    private bool Prepare()
    {
        _origin = Position;
        var eye = _chef.CameraPositionTransform;
        var ray = eye.forward * BowlingRules.Range;
        float distance = Blocked(eye.position, ray, 0, _item, out var wall) ? wall.distance : BowlingRules.Range;
        var delta = eye.position + eye.forward * distance - _origin;
        float seconds = BowlingRules.TravelTime(delta.magnitude);
        _velocity = delta / seconds - Physics.gravity * (.5f * seconds);
        if (!Valid(_velocity))
            return false;
        // 转身时手可能已穿过薄墙。检查从身体到手的整段及手上的空间。
        var center = _chef.CharacterController.bounds.center;
        int count = Physics.OverlapSphereNonAlloc(_origin, _radius * .95f, Overlaps, Walls, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
            if (Obstacle(Overlaps[i], _item))
                return false;
        return count < Overlaps.Length && !Blocked(center, _origin - center, _radius, _item, out _);
    }

    private static bool Valid(Vector3 velocity) => velocity.sqrMagnitude is > .01f and < 225f;

    private void Send(float phase)
    {
        Session.Emit(new Cast
        {
            Kind = EffectKind.Bowling,
            Actor = _rat.NetworkObjectId,
            Start = _start,
            X = _velocity.x,
            Y = _velocity.y,
            Z = _velocity.z,
            Yaw = phase
        }, _rat.OwnerClientId);
    }

    // 放下又拿回同一件物品也算中断。脱手前预览已经退订，飞行中重新被拿起则停止飞行。
    private void Interrupted(NetworkBehaviourReference previous, NetworkBehaviourReference current)
    {
        if (_aim == this)
            CancelAim();
        else if (_shot == this)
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
        return age >= BowlingRules.Flight ? shot.Finish(null) : shot.Sample(age);
    }

    private bool Release()
    {
        _previous = _origin;
        if (_rat)
        {
            var grip = _rat.GetComponentInChildren<RatPickupInteractable>();
            if (!grip || !grip.IsSpawned || grip.Rat != _rat)
                return false;
            grip.DropRatServerRpc(new(_rat), new(_chef));
            return !_rat.IsHeldByChef && !_chef.HeldRat;
        }
        if (!BowlingPoison.Throw(_chef, _item, _velocity))
            return false;
        _impact = _item.gameObject.AddComponent<Impact>();
        _impact.PreviousMode = _body.collisionDetectionMode;
        _body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        return true;
    }

    private bool Sample(float age)
    {
        if (_rat ? !_rat.IsSpawned || !Projectile(_rat) || !_rat.CharacterController || !RatStatus.Free(_rat) ||
                Puppet.IsShell(_rat) || _rat.IsInCage() :
            !_body || !_item || !_item.IsSpawned || !_item.IsOwner || _item.HeldBy)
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

        var hit = First(_previous, step, out bool blocked, out var wall, out _, out _);
        if (hit)
            return Finish(hit);
        if (blocked)
            return Finish(BowlingRules.CanSplash(_item is RatPoison, wall.normal.y) ? Splash(SplashCenter(wall.point)) : null);
        if (touched)
        {
            var contact = _impact.Contact;
            var other = contact.otherCollider;
            var rat = other ? other.GetComponentInParent<RatController>() : null;
            if (rat)
                return Finish(Target(rat) ? rat : null);
            return Finish(BowlingRules.CanSplash(_item is RatPoison, contact.normal.y) ? Splash(SplashCenter(contact.point)) : null);
        }
        if (_rat && _airborne && _rat.IsGroundedVar.Value)
            return Finish(null);
        _airborne |= _rat && !_rat.IsGroundedVar.Value;
        _previous = current;
        return false;
    }

    private RatController First(Vector3 origin, Vector3 step, out bool blocked, out RaycastHit wall,
        out float best, out float contactRadius)
    {
        blocked = Blocked(origin, step, _radius, _item, out wall);
        float limit = blocked ? wall.distance : float.PositiveInfinity;
        var direction = step.normalized;
        float length = step.magnitude;
        best = float.PositiveInfinity;
        contactRadius = _radius;
        RatController target = null;
        foreach (var rat in GameManager.instance.RatControllers)
        {
            if (!rat || rat == _rat || !rat.CharacterController)
                continue;
            var bounds = rat.CharacterController.bounds;
            var delta = bounds.center - origin;
            float radius = BowlingRules.ContactRadius(_radius, bounds.extents.x, _body);
            float first = BowlingRules.Contact(Vector3.Dot(delta, direction), delta.sqrMagnitude, radius, length, limit);
            if (!(first < best) || !Target(rat))
                continue;
            var contact = origin + direction * first;
            if (Blocked(contact, bounds.center - contact, 0, _item, out _))
                continue;
            target = rat;
            best = first;
            contactRadius = radius;
        }
        return target;
    }

    private static Vector3 SplashCenter(Vector3 point) => point + Vector3.up * .02f;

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
        if (_rat && _rat.IsSpawned)
            Send(Stop);
        if (!target)
            return false;
        if (_item is RatPoison)
            return BowlingPoison.Hit(_item, target);
        // 命中才开始计时。房主只取一次本局设置，两只鼠分别走原版拥有端的眩晕。
        float stun = BowlingRules.StunSeconds(Plugin.ThrowStunTenths);
        if (_rat && _rat.RatStateVar.Value != RatController.RatState.Dead)
            _rat.StunClientRpc(stun);
        target.StunClientRpc(stun);
        return true;
    }

    private void Detach()
    {
        _holder.OnValueChanged -= Interrupted;
        if (_arc)
        {
            _arc.gameObject.SetActive(false);
            Object.Destroy(_arc.gameObject);
        }
        if (!_impact)
            return;
        if (_body)
            _body.collisionDetectionMode = _impact.PreviousMode;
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
        if (cast.Yaw != Launch || !BowlingRules.Newer(cast.Start, _lastLaunch, now, BowlingRules.Flight))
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
            rat.NetworkManager.ServerTime.Time >= _lastLaunch + BowlingRules.Flight ||
            rat.EnteredObject || rat.GetCurrentTeleport() || rat.IsInCage() || Puppet.IsShell(rat) ||
            (_elapsed > 0 && rat.IsHeldByChef))
        {
            _owner = null;
            return false;
        }
        if (rat.IsHeldByChef)
            return false;
        float dt = Time.fixedDeltaTime;
        var step = Step(_speed, _elapsed, dt);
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

    private static Vector3 Step(Vector3 velocity, float elapsed, float dt) =>
        (velocity + Physics.gravity * BowlingRules.Midpoint(elapsed, dt)) * dt;

    private void CreatePreview()
    {
        _arc = new GameObject("RatLab · 保龄球").AddComponent<LineRenderer>();
        _arc.sharedMaterial = Graphic.defaultGraphicMaterial;
        _arc.startColor = new Color32(255, 103, 25, 225);
        _arc.endColor = new Color32(255, 230, 78, 255);
        _arc.startWidth = .015f;
        _marker = Circle("落点", _arc.endColor);
        _ring = Circle("范围", new Color32(255, 218, 80, 210));
    }

    private LineRenderer Circle(string name, Color color)
    {
        var circle = new GameObject(name).AddComponent<LineRenderer>();
        circle.transform.SetParent(_arc.transform, false);
        circle.useWorldSpace = false;
        circle.sharedMaterial = _arc.sharedMaterial;
        circle.startColor = circle.endColor = color;
        circle.loop = true;
        circle.positionCount = 40;
        for (int i = 0; i < circle.positionCount; i++)
        {
            float angle = 2 * Mathf.PI * i / circle.positionCount;
            circle.SetPosition(i, new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)));
        }
        return circle;
    }

    // 用本帧的位置估算首次接触，实际命中仍只认房主收到的位移和刚体碰撞。
    private void Preview()
    {
        if (!_arc)
            CreatePreview();
        const int steps = 24;
        const float dt = BowlingRules.Flight / steps;
        var point = _origin;
        var cam = GameCamera.instance.Cam;
        var normal = -cam.transform.forward;
        var offset = Vector3.zero;
        float radius = _radius;
        _arc.positionCount = steps + 1;
        _arc.SetPosition(0, point);
        for (int i = 1; i <= steps; i++)
        {
            var step = Step(_velocity, (i - 1) * dt, dt);
            var hit = First(point, step, out bool blocked, out var wall, out float distance, out radius);
            if (hit)
                point += step.normalized * distance;
            else if (!blocked)
                point += step;
            else if (wall.collider)
            {
                point = wall.point;
                normal = wall.normal;
                // 撞墙只画球扫本身的半径。药瓶先落到合格表面才有溅射。
                if (BowlingRules.CanSplash(_item is RatPoison, normal.y))
                {
                    radius = BowlingRules.Splash;
                    offset = SplashCenter(point) - point;
                }
                else
                    offset = normal * .012f;
            }
            _arc.SetPosition(i, point);
            if (hit || blocked)
            {
                _arc.positionCount = i + 1;
                break;
            }
        }
        // 实点保持约屏高 1%，细圈始终按世界距离绘制。直击时沿用 First 选中目标的判定半径。
        var center = point + offset;
        float depth = Vector3.Dot(center - cam.transform.position, cam.transform.forward);
        float dot = Mathf.Max(.001f, depth * Mathf.Tan(cam.fieldOfView * Mathf.Deg2Rad * .5f) * .005f);
        _arc.endWidth = Mathf.Min(.018f, dot * 1.1f);
        _marker.startWidth = _marker.endWidth = 2.05f * dot;
        _marker.transform.localScale = Vector3.one * dot;
        _marker.transform.SetPositionAndRotation(center, Quaternion.FromToRotation(Vector3.up, -cam.transform.forward));
        _ring.startWidth = _ring.endWidth = Mathf.Min(radius * .08f, Mathf.Clamp(dot * .56f, .003f, .012f));
        _ring.transform.localScale = Vector3.one * radius;
        _ring.transform.SetPositionAndRotation(center, Quaternion.FromToRotation(Vector3.up, normal));
    }

    public static void Reset()
    {
        CancelAim();
        _shot?.Detach();
        _shot = null;
        _owner = null;
        _lastLaunch = -1;
        System.Array.Clear(Overlaps, 0, Overlaps.Length);
    }
}
