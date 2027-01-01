using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RatLab.API;
using RatLab.Advanced;
using UnityEngine;
using Aim = RatLab.Advanced.DuelAim;
using Object = UnityEngine.Object;

namespace RatLab.Practice;

// 枪手的圈套着谁、按下去拉走谁，-ratlab-mark-check。真按冲刺键，走正式的选鼠、画圈、房主复核和进场。
internal static partial class RoomChecks
{
    // 鼠身胶囊的半径 10 厘米。两侧各偏 7 厘米取一点，都看得见才算「两边露出来」。
    private const float RingSide = .07f;
    private static readonly int RingWalls = LayerMask.GetMask("Default", "DontPush", "Cage", "SmellovisionHighlight");

    [HarmonyPatch]
    private static class RingProbe
    {
        internal static RatController Entered;
        internal static RingShot Shot;

        [HarmonyPrepare]
        private static bool Prepare() => Room.HasArg("-ratlab-mark-check");

        // 练习房的身体都归本机，正式的对手资格检查会因此全部排除。只去掉这一条，其余照正式规则。
        [HarmonyPrefix, HarmonyPatch(typeof(Aim), nameof(Aim.Eligible))]
        private static bool Eligible(RatController rat, bool tube, ref bool __result)
        {
            __result = rat && rat.CharacterController && rat.CharacterController.enabled && RatStatus.CanLocate(rat, tube) &&
                !Puppet.IsActor(rat) && rat != Projection.Body;
            return false;
        }

        // 两人进场的那一刻。同一个连接控制不了两具身体，所以练习房的决斗随后会自动取消。
        [HarmonyPostfix, HarmonyPatch(typeof(Gunslinger), nameof(Gunslinger.Entered))]
        private static void Enter(RatController rat) => Entered = rat;

        // 每次按下都从这里过，打中打空都算。
        [HarmonyPrefix, HarmonyPatch(typeof(DuelMark), nameof(DuelMark.Fire))]
        private static void Fire(Vector3 end, RatController rat)
        {
            if (Shot != null)
                (Shot.Fired, Shot.Target, Shot.End) = (true, rat, end);
        }
    }

    private static T MarkPart<T>(string field) where T : class =>
        AccessTools.Field(typeof(DuelMark), field).GetValue(AccessTools.Field(typeof(DuelMark), "_mark").GetValue(null)) as T;
    private static bool MarkLit() => AccessTools.Field(typeof(DuelMark), "_mark").GetValue(null) as DuelMark &&
        MarkPart<LineRenderer>("_line").enabled;
    // 现在圈套着谁，没套就是空的。
    private static RatController Ringed() => MarkPart<MeshRenderer>("_ring").enabled ? MarkPart<RatController>("_rat") : null;

    // 自己发一根线，看最先碰到的是不是这只鼠。不借用正式的遮挡判断。
    private static bool RingSees(Vector3 eye, Vector3 point, RatController rat, out Collider stop)
    {
        stop = Physics.RaycastAll(eye, point - eye, 100f, PrefabManager.instance.GunPrefab.ShootMask | RingWalls,
                QueryTriggerInteraction.Collide).OrderBy(h => h.distance).Select(h => h.collider)
            .FirstOrDefault(c => c.GetComponentInParent<RatController>() ? c.CompareTag("GunHitbox") :
                !c.isTrigger && !c.GetComponentInParent<ChefController>());
        return stop && stop.GetComponentInParent<RatController>() == rat;
    }

    // 从镜头看过去，把鼠身的轮廓铺成一片点，数看得见几个。
    private static (int Seen, int All, bool Middle, bool Left, bool Right, Collider Front) RingView(Vector3 eye, RatController rat)
    {
        var box = DuelHitbox(rat);
        var center = box.bounds.center;
        var sight = (center - eye).normalized;
        var right = Vector3.Cross(Vector3.up, sight).normalized;
        var up = Vector3.Cross(sight, right);
        int seen = 0, all = 0;
        for (int x = -12; x <= 12; x++)
            for (int y = -12; y <= 12; y++)
            {
                var point = center + (right * x + up * y) * .01f;
                if (!box.Raycast(new Ray(eye, point - eye), out _, 100f))
                    continue;
                all++;
                seen += RingSees(eye, point, rat, out _) ? 1 : 0;
            }
        bool middle = RingSees(eye, center, rat, out var front);
        return (seen, all, middle, RingSees(eye, center - right * RingSide, rat, out _),
            RingSees(eye, center + right * RingSide, rat, out _), front);
    }

    private static void RingPlace(RatController rat, Vector3 floor, Vector3 look)
    {
        rat.TeleportTo(floor + Vector3.up * .11f, Quaternion.LookRotation(LayoutDrills.Flat(look - floor)));
        rat.Velocity = Vector3.zero;
    }

    private static IEnumerator RingStand(Vector3 floor, Vector3 look)
    {
        var chef = Exercises.Chef;
        var body = chef.CharacterController;
        var feet = floor + Vector3.up * (body.height * .5f - body.center.y);
        for (int i = 0; i < 3; i++)
        {
            var eye = i == 0 ? floor + Vector3.up * 2.04f : chef.CameraPositionTransform.position;
            var delta = look - eye;
            var flat = LayoutDrills.Flat(delta);
            Exercises.PlaceChef(feet, flat, Mathf.Atan2(-delta.y, flat.magnitude) * Mathf.Rad2Deg);
            yield return Delay(.25f);
        }
    }

    // 每个场景都重开一课，冷却和上一场决斗不带过来。其余鼠先送到大厅另一头。
    private static IEnumerator RingReset()
    {
        // 正式对局换局时会重建职业画面，练习房换课不会。画面里记着的上一场冷却在这里清掉。
        LocalView.Receive(default);
        Room.Select(Course.Listening);
        AccessTools.Property(typeof(Exercises), nameof(Exercises.Moving)).SetValue(null, false);
        yield return Delay(.5f);
        var chef = Exercises.Chef;
        for (int i = 0; i < Exercises.Mice.Length; i++)
            RingPlace(Exercises.Mice[i], new Vector3(6.5f + i * .4f, 0, -1.5f), new Vector3(9, 0, -1.5f));
        chef.FlashlightOnVar.Value = true;
        if (Duel.CanChallenge(chef))
            yield break;
        var gun = Object.FindObjectsByType<GunInteractable>(FindObjectsSortMode.None).First(g => g.IsSpawned);
        var pickup = gun.GetComponent<PickUpInteractable>();
        pickup.HoldableByChef = true;
        pickup.CompleteInstantInteraction(chef);
        pickup.HardSetPosition();
        yield return null;
    }

    private sealed class RingShot
    {
        internal bool Fired;
        internal bool Hit => Target;
        internal RatController Before, Target;
        internal Vector3 End, Ring;
    }

    private static IEnumerator RingPress(RingShot shot, string picture = null)
    {
        RingProbe.Entered = null;
        RingProbe.Shot = shot;
        bool dark = !MarkLit();
        DrillInput.PressSprint = DrillInput.HoldSprint = true;
        yield return null;
        DrillInput.PressSprint = false;
        yield return null;
        shot.Before = Ringed();
        Check("the laser sight shows only while the key is held, and holding it fires nothing", dark && MarkLit() && !shot.Fired);
        DrillInput.HoldSprint = false;
        yield return null;
        RingProbe.Shot = null;
        Check("the ring under the held key is already on whatever letting go takes", shot.Fired && shot.Before == shot.Target);
        if (!shot.Fired)
            yield break;
        yield return null;
        if (shot.Hit)
            shot.Ring = MarkPart<MeshRenderer>("_ring").transform.position;
        if (picture != null)
        {
            yield return Delay(.1f);
            PracticeHud.Hide();
            Snapshot(picture, width: 1920, height: 1080);
        }
        while (DuelMark.Lit)
            yield return null;
        yield return Delay(.1f);
    }

    private static GameObject RingBlock(Vector3 floor, Vector3 size, Vector3 toward)
    {
        var block = GameObject.CreatePrimitive(PrimitiveType.Cube);
        block.name = "RatLab · ring block";
        block.transform.SetPositionAndRotation(floor + Vector3.up * size.y * .5f,
            Quaternion.LookRotation(LayoutDrills.Flat(toward - floor)));
        block.transform.localScale = size;
        // 借厨房台面的材质，图里看得清。
        block.GetComponent<Renderer>().sharedMaterial = GameObject.Find("preptable (3)").GetComponentInChildren<Renderer>().sharedMaterial;
        Physics.SyncTransforms();
        return block;
    }

    private static IEnumerator CheckDuelMark()
    {
        var style = Session.Style;
        var chef = Exercises.Chef;
        float push = chef.Acceleration;
        try
        {
            Session.Style = ChefStyle.Gunslinger;
            chef.Acceleration = 0;
            yield return RingReset();
            Check("ring lesson gives the chef the Gunslinger and the restaurant gun", chef.IsControlled &&
                Duel.CanChallenge(chef) && Jobs.State(chef) is { Style: ChefStyle.Gunslinger, Wait: 0 });
            yield return RingPosts();
            yield return RingClose();
            yield return RingCovered();
            yield return RingPair();
            yield return RingCage();
            yield return RingSweep();
        }
        finally
        {
            DrillInput.PressSprint = DrillInput.HoldSprint = false;
            chef.Acceleration = push;
            Session.Style = style;
        }
    }

    private static readonly Vector3 RingChef = new(-1.23f, 0, -11.4f), RingRat = new(-2, 0, -8.5f);

    // 一根柱子挡住鼠的正中，两侧都露着。
    private static IEnumerator RingPosts()
    {
        var chef = Exercises.Chef;
        var rat = Exercises.Mice[1];
        foreach (float width in new[] { .03f, .05f, .08f, .11f })
            foreach (float aside in width == .05f ? new[] { 0f, .1f, .2f } : new[] { 0f })
            {
                yield return RingReset();
                RingPlace(rat, RingRat, RingChef);
                var toward = LayoutDrills.Flat(RingChef - RingRat).normalized;
                var across = Vector3.Cross(Vector3.up, toward);
                var post = RingBlock(RingRat + toward * .3f, new Vector3(width, 1.1f, width), RingChef);
                try
                {
                    yield return RingStand(RingChef, RingRat + Vector3.up * .1f + across * aside);
                    var eye = GameCamera.instance.Cam.transform.position;
                    var view = RingView(eye, rat);
                    string name = $"ring past a {width * 100:F0} cm post, aim {aside * 100:F0} cm off";
                    Room.Trace($"{name} seen={view.Seen}/{view.All} left={view.Left} middle={view.Middle} right={view.Right} front={view.Front?.name}");
                    Check(name + " starts with the middle covered and both sides showing",
                        !view.Middle && view.Left && view.Right && view.Front == post.GetComponent<Collider>());
                    var shot = new RingShot();
                    yield return RingPress(shot, width == .05f && aside == 0 ? "mark-post" : null);
                    var center = DuelHitbox(rat).bounds.center;
                    Room.Trace($"{name} hit={shot.Hit} end={shot.End:F3} ring={shot.Ring:F3} rat={center:F3} entered={RingProbe.Entered}");
                    Check(name + " hits that rat", shot.Fired && shot.Hit && shot.Target == rat);
                    Check(name + " brings that rat into the duel", RingProbe.Entered == rat);
                    Check(name + " ends on the visible part with the ring around the rat", RingSees(eye, shot.End, rat, out _) &&
                        Vector3.Distance(shot.End, center) < .2f && Vector3.Distance(shot.Ring, center) < .06f);
                }
                finally
                {
                    Object.Destroy(post);
                }
            }
    }

    // 近处再来一次，鼠横着站，准星偏开一点，图里看得清光停在哪、圈套着谁。
    private static IEnumerator RingClose()
    {
        var rat = Exercises.Mice[1];
        yield return RingReset();
        var toward = LayoutDrills.Flat(RingChef - RingRat).normalized;
        var across = Vector3.Cross(Vector3.up, toward);
        RingPlace(rat, RingRat, RingRat + across);
        var post = RingBlock(RingRat + toward * .25f, new Vector3(.05f, .6f, .05f), RingChef);
        try
        {
            var stand = RingRat + toward * 1.7f;
            yield return RingStand(stand, RingRat + Vector3.up * .1f + across * .17f);
            var eye = GameCamera.instance.Cam.transform.position;
            var view = RingView(eye, rat);
            var shot = new RingShot();
            yield return RingPress(shot, "mark-close");
            var center = DuelHitbox(rat).bounds.center;
            Room.Trace($"ring close seen={view.Seen}/{view.All} middle={view.Middle} end={shot.End:F3} ring={shot.Ring:F3} rat={center:F3}");
            Check("ring near the chef hits past the post and the ring sits on the rat", !view.Middle && view.Left && view.Right &&
                shot.Hit && RingProbe.Entered == rat && RingSees(eye, shot.End, rat, out _) && Vector3.Distance(shot.Ring, center) < .06f);
        }
        finally
        {
            Object.Destroy(post);
        }
    }

    // 整只都在一块挡板后面。落空不扣冷却，马上能再打。
    private static IEnumerator RingCovered()
    {
        var chef = Exercises.Chef;
        var rat = Exercises.Mice[1];
        yield return RingReset();
        RingPlace(rat, RingRat, RingChef);
        var toward = LayoutDrills.Flat(RingChef - RingRat).normalized;
        var board = RingBlock(RingRat + toward * .3f, new Vector3(.5f, 1.1f, .05f), RingChef);
        try
        {
            yield return RingStand(RingChef, RingRat + Vector3.up * .1f);
            var view = RingView(GameCamera.instance.Cam.transform.position, rat);
            Check($"ring board covers the whole rat ({view.Seen}/{view.All})", view.Seen == 0 && view.All > 100);
            for (int i = 1; i <= 2; i++)
            {
                var shot = new RingShot();
                yield return RingPress(shot);
                Check($"ring shot {i} at a fully covered rat fires and misses", shot.Fired && !shot.Hit && !RingProbe.Entered);
                Check($"ring miss {i} spends no cooldown", Jobs.State(chef).Wait == 0 && Duel.Idle && Duel.CanChallenge(chef));
            }
        }
        finally
        {
            Object.Destroy(board);
        }
        yield return Delay(.1f);
        var open = new RingShot();
        yield return RingPress(open);
        Check("ring hits the same rat right after the misses once the board is gone",
            open.Fired && open.Hit && open.Target == rat && RingProbe.Entered == rat);
    }

    // 两只都在光里，取离准星近的。近的那只整个被挡住时才轮到另一只。
    private static IEnumerator RingPair()
    {
        var toward = LayoutDrills.Flat(RingChef - RingRat).normalized;
        var across = Vector3.Cross(Vector3.up, toward);
        foreach (int near in new[] { 1, 2 })
            foreach (bool covered in new[] { false, true })
            {
                var (close, far) = (Exercises.Mice[near], Exercises.Mice[3 - near]);
                yield return RingReset();
                var spot = RingRat - across * .2f;
                RingPlace(close, spot, RingChef);
                RingPlace(far, RingRat + across * .3f, RingChef);
                var board = covered ? RingBlock(spot + toward * .3f, new Vector3(.3f, 1.1f, .05f), RingChef) : null;
                try
                {
                    yield return RingStand(RingChef, RingRat + Vector3.up * .1f);
                    var eye = GameCamera.instance.Cam.transform.position;
                    var (a, b) = (RingView(eye, close), RingView(eye, far));
                    Room.Trace($"ring pair near={near} covered={covered} near seen={a.Seen}/{a.All} far seen={b.Seen}/{b.All}");
                    var shot = new RingShot();
                    yield return RingPress(shot);
                    var expected = covered ? far : close;
                    Check($"ring between two rats takes the {(covered ? "visible" : "nearer")} one (nearer is mouse {near})",
                        (a.Seen == 0) == covered && b.Seen == b.All && shot.Hit && shot.Target == expected &&
                        RingProbe.Entered == expected);
                }
                finally
                {
                    if (board)
                        Object.Destroy(board);
                }
            }
    }

    // 笼里的鼠不算。关着门站着看一次，再趴在敞开的笼门前，线直直够得着也不选它。
    private static IEnumerator RingCage()
    {
        var chef = Exercises.Chef;
        var rat = Exercises.Mice[1];
        foreach (bool open in new[] { false, true })
        {
            yield return RingReset();
            var gate = Exercises.Door;
            var cage = GameManager.instance.RatCage;
            var door = gate.GetComponent<Collider>().bounds.center;
            var way = LayoutDrills.Flat(door - cage.transform.position).normalized;
            if (open)
            {
                chef.MovementStateVar.Value = ChefMovementState.Prone;
                yield return Delay(.5f);
            }
            rat.TeleportTo(cage.RatTargetTransform.position, Quaternion.LookRotation(way));
            yield return RingStand(LayoutDrills.Flat(door + way * 1.5f), cage.RatTargetTransform.position);
            if (open)
            {
                // 原版靠这只表让门开着，门板逐帧转到位。
                AccessTools.FieldRefAccess<CageDoorInteractable, float>(gate, "openTimer") = 5f;
                gate.IsOpenVar.Value = true;
                yield return Delay(1.5f);
                // 门板朝外斜着，正前方仍被它挡住。换到开口那一侧趴下。
                var inside = DuelHitbox(rat).bounds.center;
                foreach (int turn in new[] { 20, -20, 40, -40, 60, -60 })
                {
                    var spot = LayoutDrills.Flat(door + Quaternion.Euler(0, turn, 0) * way * 1.2f);
                    if (Physics.Linecast(spot + Vector3.up * .18f, inside, RingWalls, QueryTriggerInteraction.Ignore))
                        continue;
                    yield return RingStand(spot, inside);
                    break;
                }
            }
            var eye = GameCamera.instance.Cam.transform.position;
            var view = RingView(eye, rat);
            var direct = Aim.Hit(eye, (DuelHitbox(rat).bounds.center - eye).normalized, chef, out _);
            Room.Trace($"ring cage open={gate.IsOpenVar.Value} caged={rat.IsInCage()} seen={view.Seen}/{view.All} direct={direct == rat} " +
                $"front={view.Front?.name}/{view.Front?.gameObject.layer} eye={eye:F2} rat={DuelHitbox(rat).bounds.center:F2}");
            if (open)
                Check("ring line through the open cage door reaches the caged rat", view.Middle && direct == rat && rat.IsInCage());
            var shot = new RingShot();
            yield return RingPress(shot, open ? "mark-cage" : null);
            Check($"ring never takes a caged rat (door {(open ? "open" : "closed")})",
                shot.Fired && !shot.Hit && !RingProbe.Entered);
        }
        chef.MovementStateVar.Value = ChefMovementState.Default;
    }

    // 在真实餐厅里逐格放鼠。自己发的线当答案，和正式判定逐个对。
    private static IEnumerator RingSweep()
    {
        var rat = Exercises.Mice[1];
        yield return RingReset();
        float beam = BeamRules.Radius(ExileAim.BodyRadius());
        var blockers = new Dictionary<string, int>();
        int spots = 0, hidden = 0, split = 0, wrong = 0, missed = 0, open = 0, lost = 0, partial = 0, partialMissed = 0;
        var cage = GameManager.instance.RatCage.transform.position;
        var stands = new List<Vector3> { RingChef, new(-.14f, 0, -5.52f), new(-.5f, 0, -1.5f), new(9, 0, -5.83f), new(5.91f, 0, -4.16f) };
        for (int i = 0; i < 8; i++)
            stands.Add(LayoutDrills.Flat(cage) + Quaternion.Euler(0, i * 45, 0) * Vector3.forward * 1.9f);
        foreach (var stand in stands)
        {
            if (Physics.CheckCapsule(stand + Vector3.up * .45f, stand + Vector3.up * 1.6f, .28f, RingWalls, QueryTriggerInteraction.Ignore))
            {
                Room.Trace($"ring sweep skips a blocked stand {stand:F2}");
                continue;
            }
            yield return RingStand(stand, stand + Vector3.forward * 3);
            var eye = Exercises.Chef.CameraPositionTransform.position;
            for (float x = -5; x <= 5; x += .4f)
                for (float z = -5; z <= 5; z += .4f)
                {
                    var floor = stand + new Vector3(x, 0, z);
                    if (new Vector2(x, z).magnitude is < 1 or > 5 ||
                        Physics.CheckSphere(floor + Vector3.up * .14f, .1f, RingWalls, QueryTriggerInteraction.Ignore) ||
                        !Physics.Raycast(floor + Vector3.up * .14f, Vector3.down, .3f, RingWalls, QueryTriggerInteraction.Ignore))
                        continue;
                    RingPlace(rat, floor, stand);
                    Physics.SyncTransforms();
                    if (rat.IsInCage())
                        continue;
                    spots++;
                    var center = DuelHitbox(rat).bounds.center;
                    var view = RingView(eye, rat);
                    var side = Vector3.Cross(Vector3.up, center - eye).normalized;
                    bool both = !view.Middle && view.Left && view.Right;
                    if (view.Seen == 0)
                        hidden++;
                    if (both)
                        split++;
                    if (!view.Middle)
                    {
                        string key = (view.Seen == 0 ? "hidden " : both ? "split " : "partial ") +
                            LayerMask.LayerToName(view.Front.gameObject.layer) + "/" + view.Front.name;
                        blockers[key] = blockers.GetValueOrDefault(key) + 1;
                    }
                    foreach (float aside in new[] { 0f, -.2f, .2f })
                    {
                        bool hit = Aim.Reaches(eye, (center + side * aside - eye).normalized, Exercises.Chef, beam, rat, out var point);
                        // 判中就必须真看得见那一点。一条细缝也算露出来，所以不拿格点数当答案。
                        if (hit && !RingSees(eye, point, rat, out var stop) && !RingSees(eye, Vector3.Lerp(point, center, .02f), rat, out stop))
                        {
                            wrong++;
                            Room.Trace($"ring WRONG HIT eye={eye:F3} rat={center:F3} aside={aside} point={point:F3} stop={stop?.name} seen={view.Seen}/{view.All}");
                        }
                        if (hit && view.Seen == 0)
                            Room.Trace($"ring slit eye={eye:F3} rat={center:F3} aside={aside} point={point:F3} front={view.Front?.name}");
                        if (aside == 0 && both && !hit)
                        {
                            missed++;
                            Room.Trace($"ring MISSED SPLIT eye={eye:F3} rat={center:F3} front={view.Front?.name} seen={view.Seen}/{view.All}");
                        }
                        if (aside == 0 && view.Seen == view.All)
                        {
                            open++;
                            lost += hit ? 0 : 1;
                        }
                        if (aside == 0 && !view.Middle && view.Seen * 4 >= view.All)
                        {
                            partial++;
                            partialMissed += hit ? 0 : 1;
                        }
                    }
                }
            // 桌腿、凳腿太细，上面的格子碰不巧。先不搬鼠，只拿三根线找正中被挡、两侧通透的位置。
            for (float x = -4; x <= 4; x += .05f)
                for (float z = -4; z <= 4; z += .05f)
                {
                    var floor = stand + new Vector3(x, 0, z);
                    var middle = floor + Vector3.up * .083f;
                    var side = Vector3.Cross(Vector3.up, middle - eye).normalized * RingSide;
                    bool Clear(Vector3 point) => !Physics.Linecast(eye, point, RingWalls, QueryTriggerInteraction.Ignore);
                    if (new Vector2(x, z).magnitude < 1 || Clear(middle) || !Clear(middle + side) || !Clear(middle - side) ||
                        Physics.CheckSphere(floor + Vector3.up * .14f, .1f, RingWalls, QueryTriggerInteraction.Ignore) ||
                        !Physics.Raycast(floor + Vector3.up * .14f, Vector3.down, .3f, RingWalls, QueryTriggerInteraction.Ignore))
                        continue;
                    RingPlace(rat, floor, stand);
                    Physics.SyncTransforms();
                    var view = RingView(eye, rat);
                    if (rat.IsInCage() || view.Middle || !view.Left || !view.Right)
                        continue;
                    split++;
                    string key = "split " + LayerMask.LayerToName(view.Front.gameObject.layer) + "/" + view.Front.name;
                    blockers[key] = blockers.GetValueOrDefault(key) + 1;
                    var center = DuelHitbox(rat).bounds.center;
                    if (Aim.Reaches(eye, (center - eye).normalized, Exercises.Chef, beam, rat, out var point) && RingSees(eye, point, rat, out _))
                        continue;
                    missed++;
                    Room.Trace($"ring MISSED SPLIT eye={eye:F3} rat={center:F3} front={view.Front.name} seen={view.Seen}/{view.All}");
                }
            yield return null;
        }
        foreach (var pair in blockers.OrderByDescending(p => p.Value))
            Room.Trace($"ring sweep blocker {pair.Key} x{pair.Value}");
        Room.Trace($"ring sweep spots={spots} open={open} hidden={hidden} split={split} partial={partial} partialMissed={partialMissed}");
        Check($"ring sweep never hits through cover ({spots} spots, {hidden} fully hidden)", wrong == 0 && hidden > 50);
        Check($"ring sweep hits every rat with only its middle covered by real furniture ({split})", missed == 0 && split > 0);
        Check($"ring sweep hits every rat in the open ({open})", lost == 0 && open > 50);
    }
}
