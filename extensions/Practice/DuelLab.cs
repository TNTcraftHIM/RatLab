using HarmonyLib;
using RatLab.Advanced;
using RatLab.API;
using UnityEngine;

namespace RatLab.Practice;

// 本机试射借用餐厅原枪和一只陪练鼠。结束时双方各回到餐厅原位。
[HarmonyPatch]
internal static class DuelLab
{
#if RATLAB_TEST_ROOM
    internal static float Seconds => Gunslinger.Seconds;
    internal static float StunSeconds => (float)Gunslinger.StunSeconds;
    internal static int Ammo { get; private set; }
#else
    internal const float Seconds = 10f;
    internal static readonly float StunSeconds = Gunslinger.Stun.Initial / (float)Gunslinger.Stun.Scale;
    internal static int Ammo => Gun ? Gun.BulletCountVar.Value : 0;
#endif
    private static readonly System.Random Paths = new();

    internal static RatController Target { get; private set; }
    internal static GunInteractable Gun => DuelGun.Current;
    internal static Vector3 Origin { get; private set; }
    internal static Vector3 RatOrigin { get; private set; }
    internal static float Remaining { get; private set; }
    internal static bool Won { get; private set; }
    internal static bool Exhausted { get; private set; }
    internal static bool Finished { get; private set; }
    internal static bool HitPause => Won && !Finished;
    internal static bool Stunned => _stun > 0;
    // 失败回场后原枪已恢复实弹，空手才能走正式的召回。其余时候冲刺键不归枪手，练习房里没有对手可以决斗。
    internal static bool CanRecall => Finished && !Won && !Stunned && Gun && GunslingerView.CanRecall(Exercises.Chef);
    internal static int Route { get; private set; }
    internal static bool FromRight { get; private set; }
    internal static bool Running => Target && Target.IsSpawned && Remaining > 0 && !Won && !Finished &&
        Room.Trial == ChefTrial.Duel && Round.Active;

    private static float _stun, _distance;
#if RATLAB_TEST_ROOM
    private static double _returnAt;
#endif
    private static Quaternion _ratLook, _chefLook;

    internal static string Goal => Won ? Room.Lessons.Format("duel.hit", Seconds - Remaining) :
        Stunned ? Room.Lessons.Format(Exhausted ? "duel.empty-stun" : "duel.stun", _stun) :
        Finished ? Room.Lessons[Exhausted ? "duel.empty" : "duel.missed"] :
        Room.Lessons.Format("duel.timer", Remaining, Ammo);
    internal static string Hint => HitPause ? "" : Won ? Room.Lessons.Format("duel.again", DuelGun.RewardSize) :
        Room.Lessons[!Finished ? "duel.aim" : Stunned ? "duel.reset" :
            RatLab.Advanced.DuelGun.Held(Exercises.Chef) == Gun ? "duel.reclaimed" : "duel.ground"];
    internal static string Controls
    {
        get
        {
            if (HitPause)
                return "";
            if (Won)
                return Room.Lessons["duel.reward"];
            if (!Finished)
                return Room.Lessons.Prompt("duel.controls", HudArt.Binding("Interact_LMB"));
            var chef = Exercises.Chef;
            if (!CanRecall)
                return "";
            double left = Jobs.State(chef).GunRecallUntil - chef.NetworkManager.ServerTime.Time;
            return left > 0 ? Room.Lessons.Format("duel.recall-wait", Mathf.CeilToInt((float)left)) :
                Room.Lessons.Prompt("duel.recall", HudArt.Binding("Sprint"));
        }
    }

    internal static bool CanTarget(RatController rat, bool tube) =>
        rat && rat.CharacterController && rat.CharacterController.enabled && RatStatus.CanLocate(rat, tube) &&
        !Puppet.IsActor(rat) && rat != Projection.Body;

    internal static void Start(RatController opponent = null)
    {
        DuelStage.Build();
        var chef = Exercises.Chef;
        Origin = chef.CharacterController.transform.position;
        _chefLook = chef.CameraPositionTransform.rotation;
        Target = opponent ? opponent : Exercises.Mice[1];
        RatOrigin = Target.CharacterController.transform.position;
        _ratLook = Target.FirstPersonCameraPosition.rotation;
        if (!chef.IsControlled)
            Exercises.SwitchSide();
        Remaining = Seconds;
#if RATLAB_TEST_ROOM
        Ammo = Gunslinger.Rounds;
#endif
        FromRight = Paths.Next(2) == 1;
        Route = Paths.Next(DuelStage.Routes);
        PlaceChef();
        PlaceTarget();
        Physics.SyncTransforms();
        if (!opponent)
            DuelGun.Equip();
    }

    // 移动和射击使用原版输入，重练由 Room 统一分派。
    internal static void Input(InputController input) { }

    private static void PlaceChef()
    {
        var chef = Exercises.Chef;
        chef.MovementStateVar.Value = ChefMovementState.Default;
        var body = chef.CharacterController;
        float lift = body.height * .5f - body.center.y + .04f;
        var heading = DuelStage.RatStart - DuelStage.ChefStart;
        float pitch = Mathf.Atan2(1.35f, heading.magnitude) * Mathf.Rad2Deg;
        Exercises.PlaceChef(DuelStage.ChefStart + Vector3.up * lift, heading, pitch);
        SnapHands(chef);
    }

    // 厨师传送只搬碰撞体。眩晕期间原版不再更新双手目标，先按回场后的实际视口放好手和枪。
    private static void SnapHands(ChefController chef)
    {
        Vector3 Hand(float x, Transform arm, Rigidbody body)
        {
            var point = GameCamera.instance.GetHandPos(x, chef.HandY, chef.HandDistance, chef.CameraPositionTransform.position);
            point.y = Mathf.Max(chef.CharacterController.bounds.min.y + chef.HandMinAboveGroundHeight, point.y);
            body.position = arm.position = point;
            if (!body.isKinematic)
                body.linearVelocity = Vector3.zero;
            return point;
        }
        AccessTools.FieldRefAccess<ChefController, Vector3>(chef, "leftArmTarget") =
            Hand(chef.HandX, chef.LeftArmTransform, chef.LeftArmRigidbody);
        AccessTools.FieldRefAccess<ChefController, Vector3>(chef, "rightArmTarget") =
            Hand(1f - chef.HandX, chef.RightArmTransform, chef.RightArmRigidbody);
        if (chef.HeldObject)
            chef.HeldObject.HardSetPosition();
    }

    private static void PlaceTarget()
    {
        _distance = 0f;
        var body = Target.CharacterController;
        float lift = body.transform.position.y - body.bounds.min.y + .02f;
        var start = DuelStage.Track(Route, 0f, FromRight);
        var heading = DuelStage.Track(Route, .1f, FromRight) - start;
        Target.TeleportTo(start + Vector3.up * lift, Quaternion.LookRotation(heading));
    }

#if RATLAB_TEST_ROOM
    // 同步调用正式房主的视线校验、弹宽和遮挡判定，只有实际发射才扣一发临时弹。
    internal static void Fire()
    {
        var chef = Exercises.Chef;
        if (!Running || Ammo == 0 || !DuelAim.TryView(chef, out var request))
            return;
        request.Target = Gun.NetworkObjectId;
        request.Shot = (byte)Ammo;
        request.Until = Gunslinger.Now + Remaining;
        if (!RatLab.Advanced.DuelGun.Fire(chef, Target, request, out bool hit))
            return;
        Ammo--;
        if (hit)
            Hit();
    }
#endif

    // 原版交互正在遍历手持物。先记下胜负，回场和装弹交给 Tick。
    internal static void Hit()
    {
        if (!Running)
            return;
        Won = true;
#if RATLAB_TEST_ROOM
        // 测试房沿用正式命中停留时长。开菜单暂停时不消耗这段时间。
        _returnAt = Time.timeAsDouble + DuelState.HitSeconds;
        Target.SyncedVelocity.Value = Vector3.zero;
#endif
    }

    [HarmonyPostfix, HarmonyPatch(typeof(ChefController), nameof(ChefController.CanControlCharacter))]
    private static void Stun(ChefController __instance, ref bool __result)
    {
        if (Stunned && __instance == Exercises.Chef && Room.Trial == ChefTrial.Duel && Round.Active)
            __result = false;
    }

    internal static void Tick()
    {
        if (Room.Trial != ChefTrial.Duel || !Round.Active)
            return;
        if (Finished)
        {
            _stun = Mathf.Max(0f, _stun - Time.deltaTime);
            return;
        }
#if RATLAB_TEST_ROOM
        if (Won && Time.timeAsDouble < _returnAt)
            return;
#endif
        // 原枪先扣弹再查命中。等一次完整交互结束后再看弹数，末发打中仍算赢。
        Exhausted = !Won && Gun && Ammo <= 0;
        if (!Won && !Exhausted)
            Remaining = Mathf.Max(0, Remaining - Time.deltaTime);
        if (Won || Exhausted || Remaining <= 0)
        {
            Finished = true;
#if RATLAB_TEST_ROOM
            Ammo = 0;
#endif
            ReturnToRestaurant();
            if (!Won)
                _stun = StunSeconds;
            DuelGun.Resolve(Won);
            Room.Trace($"Gunslinger won={Won} time={Seconds - Remaining:F2} empty={Exhausted} " +
                $"stun={_stun:F2} ammo={Gun.BulletCountVar.Value} held={Exercises.Chef.HeldObject != null}");
            return;
        }

        DuelGun.KeepEquipped();
        if (!DuelStage.Contains(Exercises.Chef.CharacterController.transform.position))
            PlaceChef();
        MoveTarget(DuelState.RatSpeed * Time.deltaTime);
    }

    private static void MoveTarget(float step)
    {
        var controller = Target.CharacterController;
        if (!DuelStage.Contains(controller.transform.position))
            PlaceTarget();
        float length = DuelStage.Length(Route);
        float next = Mathf.Min(_distance + step, length);
        var point = DuelStage.Track(Route, next, FromRight);
        var delta = Vector3.ProjectOnPlane(point - controller.transform.position, Vector3.up);
        if (delta.sqrMagnitude > .000001f)
            Target.FirstPersonCameraPosition.rotation = Quaternion.LookRotation(delta);
        controller.Move(Vector3.ClampMagnitude(delta, step));
        Target.SyncedVelocity.Value = controller.velocity;

        // 按实际进度走，碰到障碍就不提前换线。弧线的弦长会略短于路程。
        float gap = Vector3.ProjectOnPlane(point - controller.transform.position, Vector3.up).magnitude;
        _distance = Mathf.Max(_distance, next - gap);
        if (next < length || gap > .01f)
            return;

        // 各条线在两侧掩体后相接。每次换一条路，可穿到对侧，也可折返同侧。
        if (DuelStage.Crosses(Route))
            FromRight = !FromRight;
        Route = (Route + Paths.Next(1, DuelStage.Routes)) % DuelStage.Routes;
        _distance = 0f;
    }

    private static void ReturnToRestaurant()
    {
        if (Target && Target.IsSpawned && Round.Active)
        {
            Target.SyncedVelocity.Value = Vector3.zero;
            Target.TeleportTo(RatOrigin, _ratLook);
            if (Exercises.Chef && Exercises.Chef.IsSpawned)
            {
                Exercises.Chef.MovementStateVar.Value = ChefMovementState.Default;
                Exercises.PlaceChef(Origin, _chefLook * Vector3.forward, Mathf.DeltaAngle(0, _chefLook.eulerAngles.x));
                SnapHands(Exercises.Chef);
            }
        }
        DuelStage.Clear();
        Physics.SyncTransforms();
    }

    internal static void End()
    {
        if (!Finished)
            ReturnToRestaurant();
        DuelGun.Restore();
        Target = null;
        Won = Finished = Exhausted = false;
#if RATLAB_TEST_ROOM
        Ammo = 0;
#endif
        Remaining = _stun = 0f;
    }
}
