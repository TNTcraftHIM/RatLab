using UnityEngine;

namespace RatLab.Advanced;

/// <summary>房主决定两种替身的落点，所有参与者用同一服务器起始时间在本地表现。</summary>
[DefaultExecutionOrder(100)]
internal sealed class FieldEffects : MonoBehaviour
{
    private const float Radius = .075f;
    private const float PoseInterval = .125f;
    internal const float BodyHeight = .11f;
    private static readonly Vector3 Center = Vector3.up * BodyHeight;
    private static GameObject _root;
    private static FieldEffects _chef;
    private static double _lastPlaced = -1;
    private static ulong? _recallable;
    internal static readonly int Walls = LayerMask.GetMask("Default", "DontPush", "Cage");
    private Cast _cast;
    private ChefController _cook;
    private Patrol _patrol;
    private StandIn _pose;
    private Vector3 _point;
    private float _yaw, _blend, _decoySeconds;
    private double _nextSend;
    private bool _alerted;
    private DecoyGroup _decoys;

    internal static Transform ChefDouble => _chef ? _chef.transform : null;
    // 在场的机器厨师是谁派出的。没有机器时为空。
    internal static ulong? WardenOwner => _chef ? _chef._cast.Actor : null;
    internal static Transform DecoyFor(ulong actor) => _chef && _chef._cast.Actor == actor ? _chef.transform : null;
    internal static Transform WardenHand(ulong actor) => DecoyFor(actor) ? _chef._pose?.HoldPoint : null;
    internal static float ScarecrowLeft(ulong actor, double now) =>
        DecoyFor(actor) ? Mathf.Max(0, (float)(_chef._cast.Start + Warden.DurationSeconds - now)) : 0;

    // 房主确认真人接手或技能中断时提前收回。与自然到期一样不改技能冷却。
    internal static void DismissWarden(ulong actor)
    {
        if (!DecoyFor(actor) || !_chef._cook || !_chef._cook.IsServer)
            return;
        if (Recall.Pending(actor))
        {
            Recall.Interrupt(actor);
            return;
        }
        Session.Emit(new Cast { Kind = EffectKind.WardenEnd, Actor = actor, Start = _chef._cast.Start });
    }

    internal static void Clear()
    {
        ClearWarden();
        AimFx.Clear();
        DuelMark.Clear();
        DuelWarningFlash.Clear();
        _lastPlaced = -1;
        _recallable = null;
        Recall.Reset();
        Tug.Reset();
        ChefMovement.ClearReports();
        Hunt.ClearView();
        TrapView.Clear();
        if (_root)
        {
            _root.SetActive(false);
            Destroy(_root);
        }
        _root = null;
    }

    private static Cast Begin(PlayerController player, EffectKind kind, Vector3 point, Vector3 forward) => new()
    {
        Kind = kind,
        Actor = player.NetworkObjectId,
        Start = player.NetworkManager.ServerTime.Time,
        X = point.x,
        Y = point.y,
        Z = point.z,
        Yaw = Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg
    };

    internal static bool Floor(Vector3 origin, out RaycastHit hit) =>
        Physics.Raycast(origin + Vector3.up * .07f, Vector3.down, out hit, .32f, Walls,
            QueryTriggerInteraction.Ignore) && hit.normal.y > .65f;

    // 两端都能落脚仍可能横跨一段断面。按鼠身半径沿途探地，延迟到达时也不能越过空隙。
    internal static bool Path(Vector3 start, Vector3 end, out Vector3 ground, float startLift = 0, float endLift = 0)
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

    internal static bool TryDecoy(RatController rat, float heading, out bool blocked)
    {
        blocked = false;
        if (!rat.IsGroundedOrClimbing)
            return false;
        if (!Floor(rat.CharacterController.transform.position, out var floor))
        {
            blocked = true;
            return false;
        }
        // 只锁定按键瞬间的水平朝向。原版模型旋转有平滑延迟，不能拿它当镜面。
        var direction = Quaternion.Euler(0, heading, 0) * Vector3.forward;
        var origin = rat.AllVisuals.position;
        origin.y = floor.point.y;
        var cast = Begin(rat, EffectKind.Rat, origin, direction);
        if (rat.EnteredObject is RatEnterable bowl && bowl)
        {
            if (!bowl.GetComponentInChildren<MeshFilter>())
                return false;
            cast.Kind = EffectKind.Bowl;
            cast.Actor = bowl.NetworkObjectId;
            cast.Yaw = heading;
        }
        if (!DecoyGroup.CanStart(rat, cast))
        {
            blocked = true;
            return false;
        }
        Session.Emit(cast);
        return true;
    }

    // 只挂真碗的可见网格。不能克隆带拾取、钻入、碰撞和网络组件的原物。
    internal static bool CopyBowls(Transform[] anchors, RatEnterable bowl)
    {
        var root = bowl.transform;
        var inverse = Quaternion.Inverse(root.rotation);
        bool copied = false;
        foreach (var renderer in bowl.GetComponentsInChildren<MeshRenderer>())
        {
            if (!renderer.enabled || !renderer.TryGetComponent<MeshFilter>(out var filter) || !filter.sharedMesh)
                continue;
            var part = renderer.transform;
            var position = inverse * (part.position - root.position);
            var rotation = inverse * part.rotation;
            var scale = part.lossyScale;
            var materials = renderer.sharedMaterials;
            foreach (var anchor in anchors)
            {
                var copy = new GameObject(part.name);
                copy.transform.SetParent(anchor, false);
                copy.transform.SetLocalPositionAndRotation(position, rotation);
                copy.transform.localScale = scale;
                copy.AddComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
                copy.AddComponent<MeshRenderer>().sharedMaterials = materials;
            }
            copied = true;
        }
        return copied;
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
        _chef.gameObject.SetActive(false);
        Destroy(_chef.gameObject);
        ClearWarden();
        Warden.Ended(actor);
    }

    private static void ClearWarden()
    {
        Sentry.Reset();
        BreathAudio.ClearWarden();
        _chef = null;
    }

    internal static void Scarecrow(ChefController chef) =>
        Session.Emit(Begin(chef, EffectKind.Scarecrow, chef.CharacterController.transform.position,
            chef.CharacterController.transform.forward));

    // 在 Play 中用 Find 捕获 cast 会让提前返回的巡逻姿态也分配闭包。
    private static PlayerController FindActor(GameManager game, in Cast cast)
    {
        if (cast.Kind == EffectKind.Bowl)
        {
            foreach (var rat in game.RatControllers)
                if (rat && rat.IsSpawned && rat.EnteredObject is RatEnterable bowl && bowl && bowl.IsSpawned &&
                    bowl.NetworkObjectId == cast.Actor && bowl.EnteredBy == rat)
                    return rat;
            return null;
        }
        foreach (var player in game.AllPlayerControllers)
            if (player && player.IsSpawned && player.NetworkObjectId == cast.Actor)
                return player;
        return null;
    }

    public static void Play(Cast cast)
    {
        if (cast.Kind == EffectKind.DuelWarning)
        {
            DuelWarning.Receive(cast.Actor, cast.Start);
            return;
        }
        if (cast.Kind == EffectKind.SnarePrompt)
        {
            CaughtTrap.Prompt(cast);
            return;
        }
        if (cast.Kind == EffectKind.ChefChoice)
        {
            ChefChoice.Receive(cast);
            return;
        }
        if (cast.Kind == EffectKind.ShepherdJump)
        {
            ShepherdJump.Apply(cast);
            return;
        }
        if (cast.Kind == EffectKind.MoleMark)
        {
            NativeHud.MoleMark(cast);
            return;
        }
        if (cast.Kind == EffectKind.PoisonAlarm)
        {
            PoisonAlarm.Show(cast);
            return;
        }
        if (cast.Kind is EffectKind.ExileFailed or EffectKind.ExileReturned)
        {
            NativeHud.ExileReturned(cast);
            return;
        }
        if (cast.Kind == EffectKind.ExileFine)
        {
            NativeHud.Announce(Exiler.Text.Format("exile.fined", Mathf.Max(1, Mathf.RoundToInt(cast.Yaw))));
            return;
        }
        if (cast.Kind is EffectKind.ExileRing or EffectKind.GambleRing)
        {
            AimFx.Play(cast);
            return;
        }
        if (cast.Kind == EffectKind.NoCageSite)
        {
            CageHint.NoSite(cast);
            return;
        }
        if (cast.Kind == EffectKind.Away)
        {
            AwaySign.Receive(cast);
            return;
        }
        if (cast.Kind == EffectKind.WardenEnd)
        {
            if (DecoyFor(cast.Actor) && _chef._cast.Start == cast.Start && !Recall.Pending(cast.Actor))
            {
                _recallable = null;
                RemoveDecoy(cast.Actor);
            }
            return;
        }
        if (cast.Kind == EffectKind.WardenHold)
        {
            // Actor 是被扣住的鼠。必须先收到同一台机器厨师的停步姿态。
            if (_chef && _chef._alerted && _chef._cast.Start == cast.Start && _chef._cook &&
                _chef._cook.IsSpawned && _chef._cook.NetworkObjectId == _chef._cast.Actor &&
                !Recall.Pending(_chef._cast.Actor) &&
                ScarecrowLeft(_chef._cast.Actor, _chef._cook.NetworkManager.ServerTime.Time) > 0)
                Sentry.Hold(_chef._cook, cast);
            return;
        }
        if (cast.Kind is EffectKind.Patrol or EffectKind.Alert)
        {
            if (!_chef || _chef._alerted || _chef._cast.Actor != cast.Actor || _chef._cast.Start != cast.Start ||
                !_chef._cook || !_chef._cook.IsSpawned || _chef._cook.NetworkObjectId != cast.Actor || Recall.Pending(cast.Actor) ||
                ScarecrowLeft(cast.Actor, _chef._cook.NetworkManager.ServerTime.Time) <= 0)
                return;
            if (cast.Kind == EffectKind.Patrol)
            {
                _chef._point = new Vector3(cast.X, cast.Y, cast.Z);
                _chef._yaw = cast.Yaw;
                // 发送时刻要对齐房主帧，留少量余量避免每个采样间隔的末帧切回待机。
                _chef._blend = PoseInterval + .025f;
                return;
            }
            // 房主报警时的站位就是交接点。不能让前一包的巡逻插值继续推走手中的鼠。
            _chef._alerted = true;
            _chef._blend = 0;
            _chef._point = new Vector3(cast.X, cast.Y, cast.Z);
            _chef._yaw = cast.Yaw;
            _chef.transform.SetPositionAndRotation(_chef._point, Quaternion.Euler(0, cast.Yaw, 0));
            _chef._pose?.Grab();
            StandIn.Alert(_chef.transform, _chef._cook);
            if (_chef._cook.IsControlled)
                NativeHud.Sentry(_chef.transform.position);
            return;
        }
        if (cast.Kind == EffectKind.Tug)
        {
            Tug.Apply(cast);
            return;
        }
        if (cast.Kind == EffectKind.FighterStun)
        {
            if (FindActor(GameManager.instance, cast) is ChefController chef)
                ChefStun.Apply(chef, cast.Start, Fighter.StunSeconds, "chef.stunned");
            return;
        }
        if (cast.Kind == EffectKind.Trap)
        {
            TrapView.Apply(cast);
            return;
        }
        if (cast.Kind is EffectKind.RecallStart or EffectKind.RecallLand or EffectKind.RecallBlocked)
        {
            // 临近到期按下折返时，客机的模型可能已消失。保留本次放置的凭据，读条只接收一次。
            if (cast.Kind == EffectKind.RecallStart)
            {
                if (_recallable != cast.Actor || cast.Start < _lastPlaced + Recall.Windup ||
                    cast.Start >= _lastPlaced + Warden.DurationSeconds + Recall.Windup)
                    return;
                _recallable = null;
                if (_chef)
                {
                    _chef._yaw = cast.Yaw;
                    _chef.transform.SetPositionAndRotation(new Vector3(cast.X, cast.Y, cast.Z),
                        Quaternion.Euler(0, cast.Yaw, 0));
                }
            }
            Recall.Apply(cast);
            return;
        }
        if (cast.Kind == EffectKind.Echo)
        {
            NativeHud.Echo(cast);
            return;
        }
        if (cast.Kind == EffectKind.NoSwap)
        {
            NativeHud.Say(Words.Events["swap.miss"]);
            return;
        }
        var game = GameManager.instance;
        var actor = FindActor(game, cast);
        if (cast.Kind == EffectKind.ThunderDrop)
        {
            if (actor is ChefController struck && actor.IsControlled)
            {
                ChefStun.Apply(struck, cast.Start, Shaman.StunSeconds, "chef.struck");
                // 停住的那会儿正中写着还要多久，动得了以后再提醒去捡。
                string drop = Words.Events["thunder.chef"];
                NativeHud.Announce(drop, urgent: true, duration: ChefStun.Left(struck) + HudCueRules.ReadSeconds(drop, 1.5f));
            }
            else
                NativeHud.Notify(Words.Events["thunder.team"]);
            return;
        }
        if (cast.Kind == EffectKind.Swapping)
        {
            string other = SwapRules.DisplayName(actor ? actor.UserNameVar.Value.ToString() : null) ?? Words.Events["swap.name"];
            NativeHud.Say(Words.Events.Format("swap.self", other, RoleRuntime.Number(Job.Magician, Magician.Cost)), 2f);
            return;
        }
        if (cast.Kind == EffectKind.Swapped)
        {
            string other = SwapRules.DisplayName(actor ? actor.UserNameVar.Value.ToString() : null) ?? Words.Events["swap.name"];
            var me = game.GetControlledPlayerController();
            bool spirit = me is GhostController;
            bool held = cast.Yaw != 0f || (me is RatController mouse && mouse.IsHeldByChef);
            string text = Words.Events.Format(HudCueRules.SwappedKey(spirit, held), other);
            NativeHud.Announce(text, urgent: held, duration: HudCueRules.ReadSeconds(text, 2f));
            return;
        }
        if (!actor)
            return;
        double now = game.NetworkManager.ServerTime.Time;
        if (cast.Kind == EffectKind.Scarecrow)
        {
            if (actor is not ChefController || cast.Start <= _lastPlaced || cast.Start > now + .5)
                return;
            _lastPlaced = cast.Start;
            _recallable = cast.Actor;
            if (now >= cast.Start + Warden.DurationSeconds)
                return;
        }
        else if (cast.Kind is not (EffectKind.Rat or EffectKind.Bowl) || actor is not RatController ||
            !MirrorMotion.Active(cast.Start, now, Trickster.DecoySeconds))
            return;
        if (!_root)
            _root = new GameObject("RatLab · 场景技能");
        var effect = new GameObject("RatLab " + cast.Kind).AddComponent<FieldEffects>();
        var anchor = effect.transform;
        anchor.SetParent(_root.transform, false);
        anchor.SetPositionAndRotation(new Vector3(cast.X, cast.Y, cast.Z), Quaternion.Euler(0, cast.Yaw, 0));
        effect._cast = cast;
        if (cast.Kind is EffectKind.Rat or EffectKind.Bowl)
        {
            effect._decoySeconds = Trickster.DecoySeconds;
            anchor.position -= anchor.forward * DecoyFormation.RadiusFor(cast.Kind == EffectKind.Bowl);
            effect._decoys = new DecoyGroup((RatController)actor, cast);
            if (!effect._decoys.Follow(anchor))
                Destroy(effect.gameObject);
        }
        else
        {
            effect._cook = (ChefController)actor;
            if (_chef)
                RemoveDecoy(_chef._cast.Actor);
            _chef = effect;
            effect._pose = StandIn.Scarecrow(anchor, effect._cook);
            effect._point = anchor.position;
            effect._yaw = cast.Yaw;
            if (effect._cook.IsServer)
            {
                effect._patrol = new Patrol(effect._cook, anchor);
                effect._nextSend = cast.Start + PoseInterval;
            }
            Sentry.Watch(effect._cook, anchor, cast.Start);
        }
    }

    private void OnDestroy()
    {
        _decoys?.Release();
        _pose?.Release();
        if (ReferenceEquals(_chef, this))
            ClearWarden();
    }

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
        if (_cast.Kind is EffectKind.Rat or EffectKind.Bowl)
        {
            if (!MirrorMotion.Active(_cast.Start, now, _decoySeconds) || !_decoys.Follow())
                Destroy(gameObject);
            return;
        }
        bool returning = Recall.Pending(_cast.Actor);
        if (!_cook || !_cook.IsSpawned || _cook.NetworkObjectId != _cast.Actor ||
            (!returning && now >= _cast.Start + Warden.DurationSeconds))
        {
            RemoveDecoy(_cast.Actor);
            return;
        }
        float speed = 0;
        if (returning && !_alerted)
        {
            float phase = 1 - Mathf.Clamp01(Recall.Left(_cast.Actor, now) / Recall.Windup);
            transform.rotation = Quaternion.Euler(0, _yaw, 10 * Mathf.Sin(phase * Mathf.PI * 6));
        }
        else if (!returning && !_alerted && Time.deltaTime > 0)
            speed = Move(now, Time.deltaTime);
        _pose?.Walk(speed);
        if (_alerted)
            Sentry.Follow();
        BreathAudio.UpdateWarden(_cook, transform, speed);
    }

    // 房主最多每秒发八次姿态。下一包迟到时，客机停在最近收到的位置。
    private float Move(double now, float dt)
    {
        var before = transform.position;
        if (_patrol != null)
        {
            _patrol.Tick(Sentry.Target, dt);
            if (now >= _nextSend)
            {
                _nextSend = now + PoseInterval;
                var point = transform.position;
                float yaw = transform.eulerAngles.y;
                if ((point - _point).sqrMagnitude > .0001f || Mathf.Abs(Mathf.DeltaAngle(yaw, _yaw)) > 1f)
                {
                    _point = point;
                    _yaw = yaw;
                    Session.Emit(_cast with { Kind = EffectKind.Patrol, X = point.x, Y = point.y, Z = point.z, Yaw = yaw });
                }
            }
        }
        else if (_blend > 0)
        {
            float step = Mathf.Clamp01(dt / _blend);
            _blend -= dt;
            transform.SetPositionAndRotation(Vector3.Lerp(before, _point, step),
                Quaternion.Slerp(transform.rotation, Quaternion.Euler(0, _yaw, 0), step));
        }
        var delta = transform.position - before;
        delta.y = 0;
        return delta.magnitude / dt;
    }
}
