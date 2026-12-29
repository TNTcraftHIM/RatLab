using System.Collections;
using System.Linq;
using HarmonyLib;
using RatLab.Advanced;
using RatLab.API;
using UnityEngine;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    private enum DuelAim { Cover, Floor, Target }

    // 只在本机专项自检中强制转动准星、模拟左键。两个人物都不摆位，沿用原版交互和枪线结算。
    [HarmonyPatch]
    private static class DuelTrigger
    {
        internal static Collider Hitbox;
        internal static DuelAim Aim;
        internal static bool Fired;
        internal static int Before, Pressed = -1;
        private static Vector3 _impact;

        [HarmonyPrepare]
        private static bool Prepare() => Room.HasArg("-ratlab-verify") && Room.EntryTrial == ChefTrial.Duel;

        [HarmonyPostfix, HarmonyPatch(typeof(InputController), nameof(InputController.GetInteractionStartTriggered))]
        private static void Press(InteractionKey key, ref bool __result)
        {
            if (!Hitbox || key != InteractionKey.LeftMouseButton || Room.Trial != ChefTrial.Duel ||
                !DuelLab.Gun || !Exercises.Chef.PossibleInteractables.Contains(DuelLab.Gun))
                return;
            Physics.SyncTransforms();
            var camera = GameCamera.instance;
            var body = Exercises.Chef.CharacterController;
            var floor = body.bounds.center - Vector3.up * body.bounds.extents.y + body.transform.forward;
            camera.transform.LookAt(Aim == DuelAim.Floor ? floor : Hitbox.bounds.center);
            var hits = Physics.RaycastAll(camera.GetRay(), 100f, DuelLab.Gun.ShootMask).OrderBy(h => h.distance).ToArray();
            var rat = hits.FirstOrDefault(h => h.collider.CompareTag("GunHitbox") &&
                h.collider.GetComponentInParent<RatController>() == DuelLab.Target);
            var stop = hits.FirstOrDefault(h => !h.collider.GetComponentInParent<RatController>());
            if (!stop.collider || !DuelStage.Contains(stop.point))
                return;
            if (Aim == DuelAim.Floor)
            {
                if (rat.collider || stop.normal.y < .9f)
                    return;
            }
            else if (!rat.collider || (Aim == DuelAim.Cover) != (stop.distance < rat.distance) ||
                (Aim == DuelAim.Cover && !DuelStage.IsCover(stop.collider)))
                return;
            _impact = stop.point;
            Before = DuelLab.Gun.BulletCountVar.Value;
            Pressed = Time.frameCount;
            Room.Trace($"Duel simulated click aim={Aim} route={DuelLab.Route} ammo={Before} " +
                $"hitbox={rat.distance:F3} stop={stop.collider.name} at {stop.distance:F3}");
            Hitbox = null;
            __result = true;
        }

        [HarmonyPostfix, HarmonyPatch(typeof(InputController), nameof(InputController.GetInteractionEndTriggered))]
        private static void Release(InteractionKey key, ref bool __result)
        {
            if (key != InteractionKey.LeftMouseButton || Pressed != Time.frameCount)
                return;
            // 原版在同一次 PerformInteractions 中先结算开枪、再问松键。在回场还原实弹前量枪线。
            var gun = DuelLab.Gun;
            Fired = gun && gun.BulletCountVar.Value == Before - 1 && gun.GunTrailRenderer &&
                Vector3.Distance(gun.GunTrailRenderer.GetPosition(1), _impact) < .02f;
            __result = true;
        }
    }

    private static IEnumerator CheckDuel()
    {
        var game = GameManager.instance;
        var chef = Exercises.Chef;
        var target = DuelLab.Target;
        var gun = DuelLab.Gun;
        var stage = DuelStage.Root;
        var move = DrillInput.Move;
        bool died = false;
        void TrackDeath(RatController.RatState _, RatController.RatState state) => died |= state == RatController.RatState.Dead;
        T[] All<T>() where T : Object => Object.FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.InstanceID);
        ScoreData[] Scores() => Enumerable.Range(0, game.ScoreDatas.Count).Select(i => game.ScoreDatas[i]).ToArray();
        var scores = Scores();
        var stock = All<GunInteractable>();
        var pickup = gun.GetComponent<PickUpInteractable>();
        var body = gun.GetComponent<Rigidbody>();
        var home = DuelGun.Home;
        ulong gunId = gun.NetworkObjectId;
        int original = DuelGun.OriginalAmmo, expected = original;
        var ammo = All<BulletInteractable>();
        bool Held() => chef.HeldObject == pickup && pickup.HeldBy == chef && pickup.OwnerClientId == chef.OwnerClientId;
        bool Restored() => !DuelLab.Gun && gun && !pickup.HeldBy && pickup.HoldableByChef &&
            gun.BulletCountVar.Value == expected && Vector3.Distance(body.position, home.position) < .03f &&
            Quaternion.Angle(body.rotation, home.rotation) < 2f;
        bool Intact() => ammo.SequenceEqual(All<BulletInteractable>()) && ammo.All(item => item && item.IsSpawned) &&
            gun && gun.IsSpawned && gun.NetworkObjectId == gunId && stock.SequenceEqual(All<GunInteractable>()) &&
            All<RemoveDecalAfterTime>().Length == 0 && scores.SequenceEqual(Scores()) && TrialGhosts() == 0 && !died;
        float FromStart() => LayoutDrills.Flat(chef.CharacterController.transform.position - DuelStage.ChefStart).magnitude;
        var chefOrigin = DuelLab.Origin;
        var ratOrigin = DuelLab.RatOrigin;
        bool NoSkills() => !Room.ShowSkills && Jobs.State(chef).Style == ChefStyle.None && Jobs.State(target).Job == Job.None;
        float FromHome() => LayoutDrills.Flat(chef.CharacterController.transform.position - chefOrigin).magnitude;
        bool Dropped() => !chef.HeldObject && !pickup.HeldBy && gun.BulletCountVar.Value == expected &&
            LayoutDrills.Flat(body.position - chefOrigin).magnitude < 1f &&
            Mathf.Abs(body.position.y - chef.CharacterController.bounds.min.y) < .45f;
        bool Returned() => DuelLab.Finished && !DuelStage.Root && !stage && DuelLab.Gun == gun &&
            FromHome() < .1f && chef.IsControlled && target && !target.IsStunnedOrDead() &&
            Vector3.Distance(chef.LeftArmRigidbody.position, chefOrigin) < 3f &&
            Vector3.Distance(chef.RightArmRigidbody.position, chefOrigin) < 3f &&
            LayoutDrills.Flat(target.CharacterController.transform.position - ratOrigin).magnitude < .15f && Intact();
        bool Ready() => Room.Trial == ChefTrial.Duel && DuelStage.Root && DuelLab.Target == target && target &&
            target.IsSpawned && !target.IsControlled && !target.IsStunnedOrDead() && !DuelLab.Finished &&
            !DuelLab.Won && !DuelLab.Stunned && !DuelLab.Exhausted && FromHome() > 10f &&
            chef.CanControlCharacter() && FromStart() < .08f && chef.CharacterController.isGrounded &&
            DuelLab.Gun == gun && Held() && gun.BulletCountVar.Value == 3 && DuelGun.OriginalAmmo == expected &&
            Vector3.Distance(DuelGun.Home.position, home.position) < .03f &&
            chef.PossibleInteractables.Contains(DuelLab.Gun) && DuelLab.Gun.InteractionKey == InteractionKey.LeftMouseButton;
        try
        {
            DrillInput.Move = Vector2.zero;
            bool ready = Round.Active && Room.Silent && game.InTestModeVar.Value && Ready() && Intact() &&
                stock.Length == 1 && ammo.Length >= 3 && target == Exercises.Mice[1];
            Room.Trace($"Duel restaurant gun={gunId} at {home.position:F3} loaded={original} loose={ammo.Length}");
            Check("duel borrows the only restaurant gun and uses a practice rat", ready);
            if (!ready)
                yield break;
            Check("duel disables both chef and rat role skills", NoSkills());
            foreach (var rat in Exercises.Mice)
                rat.RatStateVar.OnValueChanged += TrackDeath;
            TrialSnapshot("duel-start");
            CheckDuelRoutes(target, gun);
            Room.Trace("Duel live shots use forced camera aim and simulated input. No actor placement.");
            yield return DuelShot(target, DuelAim.Cover, 3);
            Check("duel cover keeps the round alive without a reward", !target.IsStunnedOrDead() && !DuelLab.Won &&
                !DuelLab.Finished && gun && gun.BulletCountVar.Value == 2);
            // 原枪先扣弹再发命中请求。末发能否赢必须由一次完整的左键交互证明。
            if (!DuelLab.Finished)
            {
                yield return DuelWalk();
                yield return DuelShot(target, DuelAim.Floor, 2);
                yield return DuelShot(target, DuelAim.Target, 1);
            }
            yield return Delay(.25f);
            Check("duel third hit wins before empty-gun loss and returns both alive without scoring",
                DuelLab.Won && !DuelLab.Exhausted && !DuelLab.Stunned && chef.CanControlCharacter() && Returned());
            Check("duel third hit adds one shot to the same held gun without spawning a bullet",
                Held() && gun.BulletCountVar.Value == expected + 1 && Intact());
            TrialSnapshot("duel-hit");

            foreach (bool empty in new[] { true, false })
            {
                string reason = empty ? "empty" : "timeout";
                if (empty)
                    Room.Retry();
                else
                {
                    Room.Select(Course.Sprint);
                    Check("duel exit after pickup restores the gun to its original spot", Restored() && Intact());
                    // 仅在专项自检里给餐厅原枪预装两发，区分保留原弹、清空和误留三发练习弹。
                    gun.BulletCountVar.Value = expected = original + 2;
                    Room.StartTrial(ChefTrial.Duel);
                }
                float began = Time.time;
                chefOrigin = DuelLab.Origin;
                ratOrigin = DuelLab.RatOrigin;
                yield return Delay(.3f);
                bool retry = !stage && Ready() && DuelLab.Remaining is > 9 and <= 10 && NoSkills() && Intact();
                Check($"duel retry before {reason} clears earlier rewards and starts with three shots", retry);
                if (!retry)
                    yield break;
                stage = DuelStage.Root;
                yield return DuelWalk();
                if (empty)
                {
                    yield return DuelShot(target, DuelAim.Floor, 3);
                    yield return DuelShot(target, DuelAim.Floor, 2);
                    Check("duel second miss leaves one shot", DuelLab.Running &&
                        gun && gun.BulletCountVar.Value == 1 && !DuelLab.Exhausted && !DuelLab.Stunned);
                    yield return DuelShot(target, DuelAim.Floor, 1);
                }
                else
                    yield return DuelTimeout(target, began);
                float stunned = Time.time;
                Room.Trace($"Duel {reason} returned after {stunned - began:F3}s remaining={DuelLab.Remaining:F3} " +
                    $"distance from home={FromHome():F3}");
                bool onTime = empty ? DuelLab.Remaining > 0 && stunned - began < 9.9f :
                    DuelLab.Remaining == 0 && stunned - began is >= 9.9f and < 11f;
                Check($"duel {reason} drops the original gun at the chef's feet with {expected} regular rounds",
                    onTime && DuelLab.Exhausted == empty && DuelLab.Stunned && !DuelLab.Won &&
                    !chef.CanControlCharacter() && FromHome() < .1f && Dropped());
                // 强制送入一次原版拾取请求，不能仅靠未按下拾取键证明眩晕有效。
                pickup.StartInteract(chef);
                DrillInput.Move = Vector2.up;
                yield return Delay(.35f);
                DrillInput.Move = Vector2.zero;
                Check($"duel {reason} stun blocks pickup and movement", DuelLab.Stunned && Dropped() && Returned());
                TrialSnapshot("duel-" + reason);
                while (DuelLab.Stunned && Time.time - stunned < 4f)
                    yield return null;
                float duration = Time.time - stunned;
                yield return Delay(.25f);
                Check($"duel {reason} control returns after three seconds without auto-pickup ({duration:F3}s)",
                    duration is >= 2.9f and < 3.35f && chef.CanControlCharacter() && !DuelLab.Stunned && Dropped() && Returned());
                if (empty)
                {
                    if (pickup.CanBeInteractedBy(chef))
                        pickup.StartInteract(chef);
                    yield return Delay(.15f);
                    Check("duel chef can reclaim the very same gun after the stun", Held() && Intact());
                }
            }
            Room.Retry();
            chefOrigin = DuelLab.Origin;
            ratOrigin = DuelLab.RatOrigin;
            yield return Delay(.3f);
            stage = DuelStage.Root;
            Check("duel retry retrieves the dropped gun after timeout", Ready() && DuelLab.Remaining is > 9 and <= 10 &&
                NoSkills() && Intact());
            yield return DuelShot(target, DuelAim.Target, 3);
            Check("duel first hit clears unused range shots and adds one ordinary round",
                DuelLab.Won && Held() && gun.BulletCountVar.Value == expected + 1 && Returned());
            GameCamera.instance.transform.LookAt(chef.CharacterController.bounds.center + Vector3.forward);
            gun.StartInteract(chef);
            Check("duel bonus can be fired back in the restaurant", Held() && gun.BulletCountVar.Value == expected);
            Room.Retry();
            chefOrigin = DuelLab.Origin;
            yield return Delay(.3f);
            stage = DuelStage.Root;
            Check("duel retry does not take a second round after spending the bonus", Ready() && Intact());
        }
        finally
        {
            DuelTrigger.Hitbox = null;
            foreach (var rat in Exercises.Mice)
                if (rat)
                    rat.RatStateVar.OnValueChanged -= TrackDeath;
            DrillInput.Move = move;
            Room.Select(Course.Sprint);
            Check("leaving mid-duel restores position, rotation and preloaded rounds", Restored());
            if (gun && gun.IsSpawned)
                gun.BulletCountVar.Value = original;
        }
        yield return Delay(.35f);
        Check("duel exit restores the four rats, original stock, score and normal practice control",
            Room.Trial == ChefTrial.None && Room.Current == Course.Sprint && !DuelStage.Root && !stage &&
            !DuelLab.Gun && !pickup.HeldBy && !chef.HeldObject && !chef.IsControlled && Intact() &&
            game.RatControllers.Count == 4 && Exercises.Mice.All(r => r && r.IsSpawned && !r.IsStunnedOrDead()) &&
            Exercises.Mice[0].CanControlCharacter());
    }

    // 静态检查也覆盖本次随机未抽中的路线。扣弹、命中和回场另用真实移动靶验证。
    private static void CheckDuelRoutes(RatController target, GunInteractable gun)
    {
        var eye = GameCamera.instance.Cam.transform.position;
        var box = DuelHitbox(target);
        Check("duel has three routes and an active native hitbox", DuelStage.Routes == 3 && box);
        if (!box)
            return;
        float height = box.bounds.center.y - TrialFeet(target).y;
        Collider Obstacle(Vector3 feet)
        {
            var line = feet + Vector3.up * height - eye;
            return Physics.RaycastAll(eye, line, line.magnitude, gun.ShootMask).OrderBy(h => h.distance)
                .FirstOrDefault(h => !h.collider.GetComponentInParent<RatController>()).collider;
        }

        // 取原来桌底横穿路线的中段，用真鼠的命中高度验枪线。
        foreach (float x in new[] { -.4f, 0f, .4f })
            Check($"duel center crossing is clear at rat height x={x}",
                !Obstacle(DuelStage.ChefStart + new Vector3(x, 0, 5f)));
        for (int route = 0; route < DuelStage.Routes; route++)
        {
            foreach (bool right in new[] { false, true })
            {
                int open = 0, covered = 0;
                for (int i = 0; i < 32; i++)
                {
                    var stop = Obstacle(DuelStage.Track(route, DuelStage.Length(route) * i / 32f, right));
                    if (i == 0)
                        Check($"duel spawn is covered route={route} fromRight={right}", DuelStage.IsCover(stop));
                    if (!stop)
                        open++;
                    else if (DuelStage.IsCover(stop))
                        covered++;
                }
                Check($"duel sight samples route={route} fromRight={right} open={open} covered={covered}",
                    open >= 2 && covered >= 2);
            }
        }
    }

    private static Collider DuelHitbox(RatController target) => target.GetComponentsInChildren<Collider>()
        .FirstOrDefault(c => c.enabled && c.CompareTag("GunHitbox"));

    private static IEnumerator DuelWalk()
    {
        var body = Exercises.Chef.CharacterController.transform;
        var start = body.position;
        DrillInput.Move = Vector2.up;
        float until = Time.time + .75f;
        while (Time.time < until && LayoutDrills.Flat(body.position - start).magnitude < .4f)
            yield return null;
        DrillInput.Move = Vector2.zero;
        yield return Delay(.2f);
        Check("duel simulated forward input takes the chef away from spawn",
            LayoutDrills.Flat(body.position - DuelStage.ChefStart).magnitude > .3f);
    }

    private static IEnumerator DuelShot(RatController target, DuelAim aim, int before)
    {
        DuelTrigger.Aim = aim;
        DuelTrigger.Fired = false;
        DuelTrigger.Pressed = -1;
        DuelTrigger.Hitbox = DuelHitbox(target);
        float until = Time.time + 5f;
        while (DuelTrigger.Hitbox && Time.time < until && DuelLab.Running)
            yield return null;
        DuelTrigger.Hitbox = null;
        Check($"duel native {aim} click spends one bullet from {before} and stops at the expected surface",
            DuelTrigger.Fired && DuelTrigger.Before == before);
        if (before > 1)
        {
            yield return Delay(.12f);
            yield break;
        }
        // 原版在 LateUpdate 问左键。此处是下一帧 Tick 刚结束，特意不等动画或贴花销毁。
        int frames = Time.frameCount - DuelTrigger.Pressed;
        Check($"duel third {aim} resolves on the next update ({frames} frame)", frames == 1 &&
            DuelLab.Finished && DuelLab.Won == (aim == DuelAim.Target) && DuelLab.Gun && !DuelStage.Root);
    }

    private static IEnumerator DuelTimeout(RatController target, float began)
    {
        const float speed = 3f;
        var last = TrialFeet(target);
        int route = DuelLab.Route, changes = 0;
        bool right = DuelLab.FromRight, continuous = true, loaded = true;
        float distance = 0;
        float start = Time.time;
        while (!DuelLab.Finished && Time.time - began < 11f)
        {
            loaded &= DuelLab.Gun && DuelLab.Gun.BulletCountVar.Value == 3;
            var feet = TrialFeet(target);
            float step = LayoutDrills.Flat(feet - last).magnitude;
            continuous &= step <= speed * Time.deltaTime + .025f;
            distance += step;
            last = feet;
            if (route != DuelLab.Route)
            {
                changes++;
                Room.Trace($"Duel turn route={route} right={right} next={DuelLab.Route} at {feet:F3}");
                right ^= DuelStage.Crosses(route);
                route = DuelLab.Route;
            }
            continuous &= right == DuelLab.FromRight;
            yield return null;
        }
        float elapsed = Time.time - start;
        Check("duel timeout keeps all three bullets until return", loaded);
        Check($"duel rat changes routes without jumping between them ({changes} turns, {distance:F2}m in {elapsed:F2}s)",
            continuous && changes >= 1 && distance > elapsed * 2.5f && distance <= elapsed * speed + .1f);
    }
}
