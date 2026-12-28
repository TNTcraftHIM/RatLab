using UnityEngine;

namespace RatLab.Advanced;

/// <summary>房主决定两种替身的落点，所有参与者用同一服务器起始时间在本地表现。</summary>
[DefaultExecutionOrder(100)]
internal sealed class FieldEffects : MonoBehaviour
{
    private const float Radius = .075f;
    private static readonly Vector3 Center = Vector3.up * .11f;
    private static GameObject _root;
    private static FieldEffects _chef;
    private static readonly int Walls = LayerMask.GetMask("Default", "DontPush", "Cage");
    private Cast _cast;
    private ChefController _cook;
    private bool _alerted;
    private RatController _rat;
    private MirrorMotion _mirror;
    private Vector3 _mirrorNormal;
    private StandIn _pose;
    private Vector3 _ground;
    private float _sourceFloorY;

    internal static Transform ChefDouble => _chef ? _chef.transform : null;
    internal static Transform DecoyFor(ulong actor) => _chef && _chef._cast.Actor == actor ? _chef.transform : null;
    internal static float ScarecrowLeft(ulong actor, double now) =>
        DecoyFor(actor) ? Mathf.Max(0, (float)(_chef._cast.Start + Balance.ScarecrowSeconds - now)) : 0;

    internal static void Clear()
    {
        Sentry.Reset();
        Recall.Reset();
        Bowling.Reset();
        StrongRush.Reset();
        Tug.Reset();
        ChefMovement.ClearReports();
        Hunt.ClearView();
        TrapView.Clear();
        Stealth.ClearView();
        _chef = null;
        if (_root)
        {
            _root.SetActive(false);
            Destroy(_root);
        }
        _root = null;
    }

    private static void Send(PlayerController player, EffectKind kind, Vector3 point, Vector3 forward)
    {
        Session.Emit(new Cast
        {
            Kind = kind,
            Actor = player.NetworkObjectId,
            Start = player.NetworkManager.ServerTime.Time,
            X = point.x,
            Y = point.y,
            Z = point.z,
            Yaw = Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg
        });
    }

    private static bool Floor(Vector3 origin, out RaycastHit hit) =>
        Physics.Raycast(origin + Vector3.up * .07f, Vector3.down, out hit, .32f, Walls,
            QueryTriggerInteraction.Ignore) && hit.normal.y > .65f;

    // 两端都能落脚仍可能横跨一段断面。按鼠身半径沿途探地，延迟到达时也不能越过空隙。
    private static bool Path(Vector3 start, Vector3 end, out Vector3 ground, float startLift = 0, float endLift = 0)
    {
        ground = start;
        var delta = end - start;
        delta.y = 0;
        int steps = Mathf.Max(1, Mathf.CeilToInt(delta.magnitude / Radius));
        for (int i = 1; i <= steps; i++)
        {
            var sample = start + delta * ((float)i / steps);
            sample.y = ground.y;
            if (!Floor(sample, out var hit) || Mathf.Abs(hit.point.y - ground.y) > Radius)
                return false;
            ground = hit.point;
        }
        // 起跳仍检查下方断面，撞墙检测则沿身体实际经过的高度进行。
        var from = start + Center + Vector3.up * startLift;
        var to = ground + Center + Vector3.up * endLift;
        var move = to - from;
        float distance = move.magnitude;
        return !Physics.CheckSphere(to, Radius, Walls, QueryTriggerInteraction.Ignore) &&
            (distance <= 0 || !Physics.SphereCast(from, Radius, move / distance, out _, distance, Walls,
                QueryTriggerInteraction.Ignore));
    }

    internal static bool TryDecoy(RatController rat, float? yaw = null)
    {
        if (!Floor(rat.CharacterController.transform.position, out var floor) || !rat.IsGroundedOrClimbing)
            return false;
        // 只锁定按键瞬间的水平朝向。原版模型旋转有平滑延迟，不能拿它当镜面。
        var direction = Quaternion.Euler(0, yaw ?? rat.FirstPersonCameraPosition.eulerAngles.y, 0) * Vector3.forward;
        var origin = rat.AllVisuals.position;
        origin.y = floor.point.y;
        var offset = Vector3.Cross(Vector3.up, direction) * MirrorMotion.Spacing;
        if (Vector3.Dot(offset, rat.SyncedVelocity.Value) > 0)
            offset = -offset;
        if (!Path(origin, origin + offset, out _))
        {
            offset = -offset;
            if (!Path(origin, origin + offset, out _))
                return false;
        }
        Send(rat, EffectKind.Rat, origin + offset * .5f, direction);
        return true;
    }

    public static bool SafeReturn(ChefController chef, Vector3 target)
    {
        // 用厨师当前碰撞胶囊复核假人所在空间。门、笼子或其他障碍挡住时不传送。
        var capsule = chef.CharacterController;
        var scale = capsule.transform.lossyScale;
        var center = target + capsule.transform.TransformVector(capsule.center);
        float radius = capsule.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z));
        float half = Mathf.Max(radius, capsule.height * Mathf.Abs(scale.y) * .5f);
        var step = Vector3.up * (half - radius);
        return Physics.Raycast(center, Vector3.down, out var floor, half + .2f, Walls, QueryTriggerInteraction.Ignore) &&
            floor.normal.y > .65f && !Physics.CheckCapsule(center - step, center + step,
                radius * .95f, Walls, QueryTriggerInteraction.Ignore);
    }

    public static void RemoveDecoy(ulong actor)
    {
        if (!DecoyFor(actor))
            return;
        Sentry.Reset();
        _chef.gameObject.SetActive(false);
        Destroy(_chef.gameObject);
        _chef = null;
    }

    internal static void Scarecrow(ChefController chef) =>
        Send(chef, EffectKind.Scarecrow, chef.CharacterController.transform.position, chef.CharacterController.transform.forward);

    public static void Play(Cast cast)
    {
        if (cast.Kind == EffectKind.ChefChoice)
        {
            ChefChoice.Receive(cast);
            return;
        }
        if (cast.Kind == EffectKind.ShepherdSwap)
        {
            ShepherdSwap.Apply(cast);
            return;
        }
        if (cast.Kind == EffectKind.MoleMark)
        {
            NativeHud.MoleMark(cast);
            return;
        }
        if (cast.Kind == EffectKind.Alert)
        {
            if (!_chef || _chef._alerted || _chef._cast.Actor != cast.Actor || _chef._cast.Start != cast.Start ||
                !_chef._cook || _chef._cook.IsHoldingItem || Recall.Pending(cast.Actor) ||
                ScarecrowLeft(cast.Actor, _chef._cook.NetworkManager.ServerTime.Time) <= 0)
                return;
            _chef._alerted = true;
            StandIn.Alert(_chef.transform, _chef._cook);
            if (_chef._cook.IsControlled)
                NativeHud.Sentry(_chef.transform.position);
            return;
        }
        if (cast.Kind == EffectKind.Rush)
        {
            if (cast.Yaw == RushRules.Pull)
                Tug.Apply(cast);
            else
                StrongRush.Apply(cast);
            return;
        }
        if (cast.Kind == EffectKind.Trap)
        {
            TrapView.Apply(cast);
            return;
        }
        if (cast.Kind == EffectKind.Bowling)
        {
            Bowling.Apply(cast);
            return;
        }
        if (cast.Kind is EffectKind.RecallStart or EffectKind.RecallLand or EffectKind.RecallBlocked)
        {
            Recall.Apply(cast);
            return;
        }
        if (cast.Kind == EffectKind.Echo)
        {
            NativeHud.Echo(cast);
            return;
        }
        if (cast.Kind == EffectKind.Breath)
        {
            Stealth.Apply(cast.Actor, cast.Start);
            return;
        }
        if (cast.Kind == EffectKind.NoSwap)
        {
            NativeHud.Say(Words.Events["swap.miss"]);
            return;
        }
        var game = GameManager.instance;
        var actor = game.AllPlayerControllers.Find(p => p && p.IsSpawned && p.NetworkObjectId == cast.Actor);
        if (cast.Kind == EffectKind.ThunderDrop)
        {
            NativeHud.Say(Words.Events[actor && actor.IsControlled ? "thunder.chef" : "thunder.team"]);
            return;
        }
        if (cast.Kind is EffectKind.Swapped or EffectKind.Swapping)
        {
            string other = SwapRules.DisplayName(actor ? actor.UserNameVar.Value.ToString() : null) ?? Words.Events["swap.name"];
            bool spirit = game.GetControlledPlayerController() is GhostController;
            NativeHud.Say(cast.Kind == EffectKind.Swapping
                ? Words.Events.Format("swap.self", other, Tuning.Current.SwapCost)
                : Words.Events.Format(spirit ? "swap.body" : "swap.other", other), 2f);
            return;
        }
        if (!actor)
            return;
        if (cast.Kind == EffectKind.Rat && (actor is not RatController ||
            !MirrorMotion.Active(cast.Start, game.NetworkManager.ServerTime.Time)))
            return;
        if (!_root)
            _root = new GameObject("RatLab · 场景技能");
        var effect = new GameObject("RatLab " + cast.Kind).AddComponent<FieldEffects>();
        var anchor = effect.transform;
        anchor.SetParent(_root.transform, false);
        anchor.SetPositionAndRotation(new Vector3(cast.X, cast.Y, cast.Z), Quaternion.Euler(0, cast.Yaw, 0));
        effect._cast = cast;
        if (cast.Kind == EffectKind.Rat)
        {
            effect._rat = (RatController)actor;
            effect._mirror = new MirrorMotion(cast.X, cast.Z, cast.Yaw);
            effect._mirrorNormal = anchor.right;
            effect._ground = anchor.position;
            effect._sourceFloorY = cast.Y;
            if (!effect.Run())
            {
                Destroy(effect.gameObject);
                return;
            }
            effect._pose = StandIn.Mirror(anchor, effect._rat);
        }
        else
        {
            effect._cook = (ChefController)actor;
            if (_chef)
                RemoveDecoy(_chef._cast.Actor);
            _chef = effect;
            StandIn.Scarecrow(anchor, effect._cook);
            Sentry.Watch(effect._cook, anchor, cast.Start);
        }
    }

    private void OnDestroy() => _pose?.Release();

    private void LateUpdate()
    {
        var game = GameManager.instance;
        if (!game || !game.NetworkManager || game.NetworkManager.ShutdownInProgress ||
            game.CurrentGameState.Value != GameState.InGame)
        {
            Clear();
            return;
        }
        double now = game.NetworkManager.ServerTime.Time;
        bool returning = _cast.Kind == EffectKind.Scarecrow && Recall.Pending(_cast.Actor);
        if (returning)
        {
            // 同步预告只发生在假人身上，不给远处玩家额外报点。
            float phase = 1 - Mathf.Clamp01(Recall.Left(_cast.Actor, now) / Recall.Windup);
            transform.rotation = Quaternion.Euler(0, _cast.Yaw, 10 * Mathf.Sin(phase * Mathf.PI * 6));
        }
        bool keep = _cast.Kind switch
        {
            EffectKind.Rat => MirrorMotion.Active(_cast.Start, now) && Run(),
            _ => (returning || (float)(now - _cast.Start) < Balance.ScarecrowSeconds) && _cook && _cook.IsSpawned &&
                !_cook.IsHoldingItem
        };
        if (!keep && this == _chef)
            RemoveDecoy(_cast.Actor);
        else if (!keep)
            Destroy(gameObject);
        else
            _pose?.Follow();
    }

    private bool Run()
    {
        if (!_rat || !_rat.IsSpawned || _rat.IsHeldByChef || RatStatus.CageBlocks(_rat, Job.Trickster) ||
            !_rat.AllVisuals.gameObject.activeInHierarchy)
            return false;
        var body = _rat.AllVisuals;
        var position = body.position;
        var goal = _mirror.Reflect(position.x, position.z, body.eulerAngles.y);
        // AllVisuals 原点在身体中部。保持真鼠的离地高度，包括跳跃时的垂直位移。
        if (_rat.IsGroundedOrClimbing && Floor(position, out var floor))
            _sourceFloorY = floor.point.y;
        float height = position.y - _sourceFloorY;
        float previousLift = Mathf.Max(0, transform.position.y - _ground.y - Center.y);
        if (!Path(_ground, new Vector3(goal.X, 0, goal.Z), out _ground, previousLift, Mathf.Max(0, height - Center.y)))
            return false;
        // 原版会沿地面法线倾斜身体。保持抬头、侧倾和转身，局部横轴的镜像由 StandIn 负责。
        var rotation = Quaternion.LookRotation(Vector3.Reflect(body.forward, _mirrorNormal),
            Vector3.Reflect(body.up, _mirrorNormal));
        transform.SetPositionAndRotation(_ground + Vector3.up * height, rotation);
        return true;
    }
}
