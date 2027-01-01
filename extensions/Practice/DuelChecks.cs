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
        var sprint = DrillInput.PressSprint;
        IEnumerator PressRecall()
        {
            DrillInput.PressSprint = true;
            yield return null;
            DrillInput.PressSprint = false;
            yield return null;
        }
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
        bool RangeOnly() => !Room.ShowSkills && Jobs.State(chef) is
        { Style: ChefStyle.Gunslinger, GunRecallUntil: 0, Wait: 0 } && Jobs.State(target).Job == Job.None &&
            Duel.State.Phase == DuelPhase.None && Session.Epoch != 0 && Round.ControlledPlayer(chef.OwnerClientId) == chef;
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
            DuelLab.Gun == gun && Held() && gun.BulletCountVar.Value == 4 && DuelGun.OriginalAmmo == expected &&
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
            Check("solo range starts with a controlled gunslinger and no multiplayer challenge", RangeOnly());
            yield return PressRecall();
            Check("Sprint cannot export the four range shots or start a live duel", RangeOnly() &&
                DuelLab.Running && Held() && gun.BulletCountVar.Value == 4 && Intact());
            foreach (var rat in Exercises.Mice)
                rat.RatStateVar.OnValueChanged += TrackDeath;
            TrialSnapshot("duel-start");
            CheckDuelRoutes(target, gun);
            Room.Trace("Duel live shots use forced camera aim and simulated input. No actor placement.");
            yield return DuelShot(target, DuelAim.Cover, 4);
            Check("duel cover keeps the round alive without a reward", !target.IsStunnedOrDead() && !DuelLab.Won &&
                !DuelLab.Finished && gun && gun.BulletCountVar.Value == 3);
            // 原枪先扣弹再发命中请求。末发能否赢必须由一次完整的左键交互证明。
            if (!DuelLab.Finished)
            {
                yield return DuelWalk();
                yield return DuelShot(target, DuelAim.Floor, 3);
                yield return DuelShot(target, DuelAim.Floor, 2);
                yield return DuelShot(target, DuelAim.Target, 1);
            }
            yield return Delay(.25f);
            Check("duel third hit wins before empty-gun loss and returns both alive without scoring",
                DuelLab.Won && !DuelLab.Exhausted && !DuelLab.Stunned && chef.CanControlCharacter() && Returned());
            Check("duel third hit adds two rounds to the same held gun without spawning a bullet",
                Held() && gun.BulletCountVar.Value == expected + 2 && Intact());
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
                bool retry = !stage && Ready() && DuelLab.Remaining is > 9 and <= 10 && RangeOnly() && Intact();
                Check($"duel retry before {reason} clears earlier rewards and starts with four shots", retry);
                if (!retry)
                    yield break;
                stage = DuelStage.Root;
                yield return DuelWalk();
                if (empty)
                {
                    yield return DuelShot(target, DuelAim.Floor, 4);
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
                yield return PressRecall();
                Check($"duel {reason} stun blocks recall without spending cooldown", Dropped() &&
                    Jobs.State(chef).GunRecallUntil == 0 && DuelLab.Stunned);
                DrillInput.Move = Vector2.up;
                yield return Delay(.35f);
                DrillInput.Move = Vector2.zero;
                Check($"duel {reason} stun blocks pickup and movement", DuelLab.Stunned && Dropped() && Returned());
                TrialSnapshot("duel-" + reason);
                while (DuelLab.Stunned && Time.time - stunned < 2.5f)
                    yield return null;
                float duration = Time.time - stunned;
                yield return Delay(.25f);
                Check($"duel {reason} control returns after 1.5 seconds without auto-pickup ({duration:F3}s)",
                    DuelLab.StunSeconds == 1.5f && duration is >= 1.4f and < 1.85f &&
                    chef.CanControlCharacter() && !DuelLab.Stunned && Dropped() && Returned());
                if (empty)
                {
                    if (pickup.CanBeInteractedBy(chef))
                        pickup.StartInteract(chef);
                    yield return Delay(.15f);
                    Check("duel manual pickup leaves recall unused", Held() && Intact() &&
                        Jobs.State(chef).GunRecallUntil == 0 && gun.BulletCountVar.Value == expected);
                }
                double before = chef.NetworkManager.ServerTime.Time;
                yield return PressRecall();
                double until = Jobs.State(chef).GunRecallUntil;
                if (empty)
                {
                    Check("held gun cannot be recalled or open a multiplayer duel", until == 0 && Held() &&
                        Duel.State.Phase == DuelPhase.None && gun.BulletCountVar.Value == expected && Intact());
                    continue;
                }
                Check("Sprint recalls the original loaded gun without range ammo and starts only recall cooldown",
                    Held() && Intact() && gun.BulletCountVar.Value == expected && Jobs.State(chef).Wait == 0 &&
                    until >= before + 90 && until <= chef.NetworkManager.ServerTime.Time + 90 &&
                    Duel.State.Phase == DuelPhase.None && DuelLab.Hint == Room.Lessons["duel.reclaimed"]);
                if (Held())
                    pickup.Drop(chef);
                yield return null;
                yield return PressRecall();
                Check("repeat recall during cooldown leaves the gun on the ground and the deadline unchanged",
                    !chef.HeldObject && !pickup.HeldBy && gun.BulletCountVar.Value == expected &&
                    Jobs.State(chef).GunRecallUntil == until && until > 0 && Intact());
            }
            Room.Retry();
            chefOrigin = DuelLab.Origin;
            ratOrigin = DuelLab.RatOrigin;
            yield return Delay(.3f);
            stage = DuelStage.Root;
            Check("duel retry retrieves the dropped gun after timeout", Ready() && DuelLab.Remaining is > 9 and <= 10 &&
                RangeOnly() && Intact());
            yield return DuelShot(target, DuelAim.Target, 4);
            Check("duel first hit clears unused range shots and adds two ordinary rounds",
                DuelLab.Won && Held() && gun.BulletCountVar.Value == expected + 2 && Returned());
            GameCamera.instance.transform.LookAt(chef.CharacterController.bounds.center + Vector3.forward);
            gun.StartInteract(chef);
            Check("one shot in the restaurant leaves one bonus round", Held() && gun.BulletCountVar.Value == expected + 1);
            Room.Retry();
            chefOrigin = DuelLab.Origin;
            yield return Delay(.3f);
            stage = DuelStage.Root;
            Check("duel retry removes only the unspent bonus round", Ready() && Intact());
            yield return DuelShot(target, DuelAim.Target, 4);
            Check("the next win again awards two rounds", DuelLab.Won && Held() &&
                gun.BulletCountVar.Value == expected + 2);
            for (int fired = 1; fired <= 2; fired++)
            {
                GameCamera.instance.transform.LookAt(chef.CharacterController.bounds.center + Vector3.forward);
                gun.StartInteract(chef);
                Check($"bonus shot {fired} spends one ordinary round", Held() &&
                    gun.BulletCountVar.Value == expected + 2 - fired);
                yield return null;
            }
            Room.Retry();
            chefOrigin = DuelLab.Origin;
            yield return Delay(.3f);
            Check("retry after both bonus shots preserves the preloaded rounds", Ready() && Intact());
        }
        finally
        {
            DuelTrigger.Hitbox = null;
            foreach (var rat in Exercises.Mice)
                if (rat)
                    rat.RatStateVar.OnValueChanged -= TrackDeath;
            DrillInput.Move = move;
            DrillInput.PressSprint = sprint;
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

        // 从站立出生点看鼠身。长桌挡住中线和后排中央，左右探出或从桌前横穿仍能瞄到。
        var front = DuelStage.ChefStart + Vector3.forward * 3.1f;
        var middle = DuelStage.ChefStart + Vector3.forward * 5f;
        var side = Vector3.right * .9f;
        foreach (float x in new[] { -.5f, 0f, .5f })
            Check($"duel table shields a crossing rat at x={x}",
                DuelStage.IsCover(Obstacle(middle + Vector3.right * x)));
        Check("duel table shields the far center", DuelStage.IsCover(Obstacle(DuelStage.ChefStart + Vector3.forward * 7f)));
        Check("duel both flanks and the front of the table are exposed",
            !Obstacle(middle - side) && !Obstacle(middle + side) && !Obstacle(front));

        // 从地板上方向上量底板，再用实际鼠身的移动胶囊检查桌腿之间和沿途的空隙。
        var shelf = Physics.RaycastAll(middle + Vector3.up * .02f, Vector3.up, .5f, gun.ShootMask,
            QueryTriggerInteraction.Ignore).FirstOrDefault(h => DuelStage.IsCover(h.collider));
        Check("duel table has a 35 cm gap under its shelf",
            shelf.collider && Mathf.Abs(shelf.point.y - middle.y - .35f) < .01f);
        bool CanPass(Vector3 from, Vector3 to)
        {
            var bounds = target.CharacterController.bounds;
            float radius = bounds.extents.x;
            if (radius <= 0)
                return false;
            var bottom = from + Vector3.up * (radius + .02f);
            var top = bottom + Vector3.up * Mathf.Max(0, bounds.size.y - 2 * radius);
            var path = to - from;
            return !Physics.CapsuleCastAll(bottom, top, radius, path.normalized, path.magnitude,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore).Any(h => DuelStage.IsCover(h.collider));
        }
        Check("duel rat can cross in front of and under the table",
            CanPass(front - side, front + side) && CanPass(middle - side, middle + side));
        Check("duel rat can turn around either side of the table",
            CanPass(front - side, middle - side) && CanPass(front + side, middle + side));

        for (int route = 0; route < DuelStage.Routes; route++)
        {
            foreach (bool right in new[] { false, true })
            {
                int open = 0, covered = 0;
                bool clear = true;
                var point = DuelStage.Track(route, 0, right);
                for (int i = 0; i < 32; i++)
                {
                    var stop = Obstacle(point);
                    if (i == 0)
                        Check($"duel spawn is covered route={route} fromRight={right}", DuelStage.IsCover(stop));
                    if (!stop)
                        open++;
                    else if (DuelStage.IsCover(stop))
                        covered++;
                    var next = DuelStage.Track(route, DuelStage.Length(route) * (i + 1) / 32f, right);
                    clear &= CanPass(point, next);
                    point = next;
                }
                bool exitRight = right ^ DuelStage.Crosses(route);
                for (int next = 0; next < DuelStage.Routes; next++)
                    if (next != route)
                        clear &= Vector3.Distance(point, DuelStage.Track(next, 0, exitRight)) < .01f;
                Check($"duel route={route} fromRight={right} clears cover and joins both exits", clear);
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
        Check($"duel last {aim} resolves on the next update ({frames} frame)", frames == 1 &&
            DuelLab.Finished && DuelLab.Won == (aim == DuelAim.Target) && DuelLab.Gun && !DuelStage.Root);
    }

    private static IEnumerator DuelTimeout(RatController target, float began)
    {
        const float speed = 3f;
        var last = TrialFeet(target);
        int route = DuelLab.Route, changes = 0;
        bool right = DuelLab.FromRight, continuous = true, loaded = true;
        float distance = 0, elapsed = 0;
        float start = Time.time;
        while (!DuelLab.Finished && Time.time - began < 11f)
        {
            loaded &= DuelLab.Gun && DuelLab.Gun.BulletCountVar.Value == 3;
            var feet = TrialFeet(target);
            float step = LayoutDrills.Flat(feet - last).magnitude;
            continuous &= step <= speed * Time.deltaTime + .025f;
            distance += step;
            // 只量到最后一次场内采样，回场那一帧没有对应的移动距离。
            elapsed = Time.time - start;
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
        float pace = distance / Mathf.Max(elapsed, .001f);
        Check("duel timeout keeps every bullet until return", loaded);
        Check($"duel rat averages close to 3 m/s including turns ({pace:F2} m/s)", pace is >= 2.8f and <= 3.05f);
        Check($"duel rat changes routes without jumping between them ({changes} turns, {distance:F2}m in {elapsed:F2}s)",
            continuous && changes >= 1 && elapsed > 0);
    }
}
