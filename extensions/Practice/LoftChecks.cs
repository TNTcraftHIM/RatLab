using System.Collections;
using System.Linq;
using RatLab.Advanced;
using RatLab.API;
using RatLab.Rooms;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    // 跃层餐厅：真人厨师和老鼠各走一遍上下楼的路，记下用时。走的是正式移动，不改位置。
    private static IEnumerator CheckLoft()
    {
        const float floor = NativeLoft.Floor;
        var chef = Exercises.Chef;
        var rat = Exercises.Mice[0];
        var tick = new WaitForFixedUpdate();
        float taken = 0;
        bool arrived = false;

        // 朝目标走到水平距离 near 以内。老鼠可以在离起点 leap 米处起跳。
        IEnumerator March(PlayerController actor, Vector3 target, float near = .25f, bool sprint = false, float leap = -1, float limit = 12f, bool stop = true)
        {
            var body = actor.CharacterController;
            var from = body.bounds.center;
            float began = Time.fixedTime, best = float.MaxValue;
            int stalled = 0;
            bool leapt = false;
            arrived = false;
            DrillInput.HoldSprint = sprint;
            while (Time.fixedTime - began < limit)
            {
                var delta = Vector3.ProjectOnPlane(target - body.bounds.center, Vector3.up);
                if (delta.magnitude < near)
                {
                    arrived = true;
                    break;
                }
                if (delta.magnitude < best - .005f)
                    (best, stalled) = (delta.magnitude, 0);
                else if (++stalled > 60)
                    break;
                if (actor is ChefController cook)
                {
                    body.transform.rotation = Quaternion.LookRotation(delta);
                    cook.CameraPositionTransform.localRotation = Quaternion.Euler(9, 0, 0);
                }
                else
                {
                    ((RatController)actor).FirstPersonCameraPosition.rotation = Quaternion.LookRotation(delta);
                    GameCamera.instance.HardsetPosition();
                }
                DrillInput.Move = Vector2.up;
                if (!leapt && leap >= 0 && Vector3.ProjectOnPlane(body.bounds.center - from, Vector3.up).magnitude >= leap)
                {
                    leapt = LayoutInput.Jump = true;
                    yield return null;
                    LayoutInput.Jump = false;
                }
                yield return tick;
            }
            taken = Time.fixedTime - began;
            DrillInput.HoldSprint = false;
            if (stop)
                DrillInput.Move = Vector2.zero;
        }

        IEnumerator Route(string name, PlayerController actor, params Vector3[] points)
        {
            ReorderPosition(actor, points[0], points[1] - points[0]);
            yield return Delay(.6f);
            float total = 0;
            foreach (var point in points.Skip(1))
            {
                yield return March(actor, point, stop: point == points[^1]);
                total += taken;
                var feet = actor.CharacterController.bounds;
                bool level = Mathf.Abs(feet.min.y - point.y) < .25f;
                Room.Trace($"Loft {name} to {point:F2} took={taken:F2}s at={feet.center:F2} feet={feet.min.y:F2}");
                if (!arrived || !level)
                {
                    Check($"loft {name} reaches {point:F2}, stopped at {feet.center:F2} feet {feet.min.y:F2}", false);
                    yield break;
                }
            }
            Check($"loft {name} walks the whole route in {total:F2}s", true);
        }

        Vector3 At(float x, float y, float z) => new(x, y, z);
        if (!chef.IsControlled)
            ReorderLab.SwitchSide();
        yield return Delay(.3f);
        yield return Route("chef up stairs A", chef, At(7f, 0, 5.6f), At(7f, 0, 4.9f), At(7f, floor, -1.6f));
        yield return Route("chef down stairs A", chef, At(7f, floor, -1.9f), At(7f, 0, 5.4f));
        // 两间房不通，厨师换边要绕一楼，老鼠钻洞。这一圈要走完，也要明显比老鼠慢。
        yield return Route("chef from the upstairs desk around the hall to the restroom", chef, At(8.6f, floor, -8.6f), At(7.2f, floor, -6f), At(7f, floor, -1.6f), At(7f, 0, 5.5f), At(8.45f, 0, 5.6f), At(8.45f, 0, 2.9f), At(12.7f, 0, 2.9f), At(14.3f, 0, 1.9f), At(14.3f, floor, -6.2f));
        yield return Route("chef from B back to A across the hall", chef, At(14.3f, 0, 1.6f), At(12.7f, 0, 2.9f), At(8.45f, 0, 2.9f), At(8.45f, 0, 5.6f), At(7f, 0, 5.8f));
        yield return Route("chef from the restroom down B", chef, At(13.2f, floor, -7.4f), At(14.3f, floor, -6.2f), At(14.3f, 0, 1.9f));
        // 从走廊的缺口直接走下去。落稳就算，不该晕，也不该卡在房梁上。
        ReorderPosition(chef, At(8.8f, floor, -8f), Vector3.left);
        yield return Delay(.6f);
        float stepped = Time.fixedTime;
        yield return March(chef, At(7.3f, floor, NativeLoft.Drop.z), .3f, stop: false);
        yield return March(chef, At(8.75f, 0, NativeLoft.Drop.z), .12f, limit: 3f);
        for (int still = 0; still < 10 && Time.fixedTime - stepped < 6f; still = chef.CharacterController.isGrounded ? still + 1 : 0)
            yield return tick;
        var landed = chef.CharacterController.bounds;
        Check($"loft chef steps off the gap and lands in {Time.fixedTime - stepped:F2}s from the upstairs office, at {landed.center:F2} feet {landed.min.y:F2}", landed.min.y < .6f && chef.CanControlCharacter());
        // 节日主题落点旁边有个小礼物，落在上面也要走得开。
        yield return March(chef, At(8.3f, 0, -2.2f));
        Check($"loft chef walks on after landing, feet {chef.CharacterController.bounds.min.y:F2}", arrived && chef.CharacterController.bounds.min.y < .2f);
        var passenger = Exercises.Mice[1];
        var grip = passenger.GetComponentInChildren<RatPickupInteractable>(true);
        ReorderPosition(chef, At(7f, 0, 5.8f), Vector3.back);
        yield return Delay(.4f);
        grip.PickUpRatServerRpc(new(passenger), new(chef));
        yield return Delay(.5f);
        Check("loft chef picks up the practice rat", chef.HeldRat == passenger && passenger.IsHeldByChef);
        yield return Route("chef carrying a rat up stairs A", chef, At(7f, 0, 5.6f), At(7f, floor, -1.6f));
        Check("loft chef still holds the same rat upstairs", chef.HeldRat == passenger && passenger.IsHeldByChef);

        if (chef.IsControlled)
            ReorderLab.SwitchSide();
        yield return Delay(.5f);
        rat = Exercises.Mice.First(mouse => mouse.IsControlled);
        yield return Route("rat up stairs A", rat, At(6.6f, 0, 5.5f), At(6.6f, floor, -1.5f));

        // 从北栏杆下面起跳，落到东边那盏灯，再轻轻走下去落在桌上，最后下地。
        // 上一项摔晕了就叫醒，不然后面几项都动不了。
        IEnumerator Awake()
        {
            rat.StunTimer = 0f;
            for (int i = 0; i < 50 && rat.IsStunnedOrDead(); i++)
                yield return tick;
        }
        IEnumerator Leap(string name, Vector3 start, Vector3 goal, float top, bool sprint, float run)
        {
            yield return Awake();
            ReorderPosition(rat, start, goal - start);
            yield return Delay(.5f);
            yield return March(rat, goal, .2f, sprint, run, 4f);
            yield return Delay(.8f);
            var feet = rat.CharacterController.bounds;
            string below = Physics.Raycast(goal + Vector3.up * .2f, Vector3.down, out var hit, 5f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ? $"{hit.collider.name}@{hit.point.y:F2}" : "nothing";
            Check($"loft {name} ({below}) lands at {feet.center:F2} feet {feet.min.y:F2}, wanted {top:F2}, stunned={rat.IsStunnedOrDead()}", !rat.IsStunnedOrDead() && Mathf.Abs(feet.min.y - top) < .15f);
        }
        // 柱子上的搁板：朝下一层起跳，落稳再跳。最后一跳绕过柱子上二楼。
        IEnumerator Shelves(Vector3 start)
        {
            float began = Time.time, z = NativeLoft.ShelfTop.z;
            ReorderPosition(rat, start, Vector3.right);
            yield return Delay(.4f);
            foreach (var (x, y) in new[] { (9.6f, .975f), (10.4f, 1.875f), (9.6f, 2.775f), (10.4f, 3.625f) })
            {
                yield return March(rat, At(x, y, z), .18f, false, .02f, 2.5f);
                yield return Delay(.35f);
                float feet = rat.CharacterController.bounds.min.y;
                Room.Trace($"Loft shelf {y:F2} at={rat.CharacterController.bounds.center:F2} feet={feet:F2}");
            }
            yield return March(rat, At(10.8f, floor, -5.5f), .2f, false, 0f, 2.5f);
            yield return Delay(.4f);
            float top = rat.CharacterController.bounds.min.y;
            Check($"loft rat climbs the shelves in {Time.time - began - .4f:F1}s, feet={top:F2}", Mathf.Abs(top - floor) < .2f);
        }
        var lampA = NativeLoft.LampA;
        var lampB = NativeLoft.LampB;
        yield return Leap("beam to chandelier", At(9.2f, 4.45f, -1f), lampA, lampA.y, false, -1);
        yield return Leap("chandelier to table", lampA, At(10.35f, 1.14f, 1.25f), 1.14f, false, -1);
        yield return Awake();
        yield return Route("rat over the beams to the north lamp", rat, At(8.1f, floor, -2f), At(8.11f, 4.45f, .2f), At(8.11f, 4.45f, 3f), At(10.4f, 4.45f, 3f));
        yield return Leap("north beam to chandelier", At(10.4f, 4.45f, 3f), lampB, lampB.y, false, .02f);
        yield return Leap("north chandelier to table", lampB, At(10.95f, 1.14f, 5.5f), 1.14f, false, -1);
        yield return Shelves(At(8.7f, 0, -4.37f));
        yield return Awake();
        yield return Route("rat through the partition hole to the restroom", rat, At(10.3f, floor, NativeLoft.Gap.z), At(12.1f, floor, NativeLoft.Gap.z));
        yield return Route("rat through the partition hole to the office", rat, At(12.1f, floor, NativeLoft.Gap.z), At(10.3f, floor, NativeLoft.Gap.z));
        // 通风管：网罩没拆进不去，拆了能从老厕所爬到男厕隔间，再爬回来。
        var cover = Object.FindObjectsByType<RemoveRoosterInteractable>(FindObjectsSortMode.None).Single(c => Vector3.Distance(c.transform.position, NativeLoft.VentLow) < .5f);
        IEnumerator Vent(string name, Vector3 start, Vector3[] line, bool open)
        {
            yield return Awake();
            ReorderPosition(rat, start, line[0] - start);
            yield return Delay(.5f);
            float total = 0;
            yield return March(rat, line[1], .12f, leap: .2f, limit: 4f, stop: false);
            total += taken;
            for (int i = 2; i < line.Length && arrived; i++)
            {
                yield return March(rat, line[i], .12f, stop: false);
                total += taken;
                if (!arrived)
                    Room.Trace($"Loft vent stopped at point {i} {line[i]:F2} after {taken:F2}s, rat {rat.CharacterController.bounds.center:F2} grounded={rat.CharacterController.isGrounded} state={rat.RatStateVar.Value}");
            }
            DrillInput.Move = Vector2.zero;
            yield return Delay(.3f);
            var feet = rat.CharacterController.bounds;
            Check($"loft rat {name} in {total:F1}s, at {feet.center:F2} feet {feet.min.y:F2}", open == arrived &&
                (!open || Mathf.Abs(feet.min.y - line[^1].y) < .2f));
        }
        var below = NativeLoft.VentLow + At(-.7f, -NativeLoft.VentLow.y, 0);
        var above = At(NativeLoft.VentHigh.x, floor, NativeLoft.VentHigh.z + .8f);
        var pipe = NativeLoft.VentLine.ToArray();
        yield return Vent("is stopped by the closed vent cover", below, pipe.Take(4).ToArray(), false);
        ReorderPosition(rat, NativeLoft.VentLow + At(-.33f, -NativeLoft.VentLow.y, 0), Vector3.right);
        yield return Delay(.4f);
        foreach (var step in LayoutDrills.Aim(rat, cover, Vector3.right))
            yield return step;
        yield return null;
        yield return null;
        Check("loft rat can work on the vent cover", rat.PossibleInteractables.Contains(cover) && !cover.IsRemovedVar.Value);
        cover.ToggleOpenServerRpc();
        yield return Delay(.6f);
        yield return Vent("climbs the vent to the upstairs stall", below, pipe.Append(above).ToArray(), true);
        yield return Vent("climbs back down the vent", above, pipe.Reverse().Append(below).ToArray(), true);
        cover.ToggleOpenServerRpc();
        yield return Delay(.6f);
        yield return Route("rat out of the duct into the upstairs office", rat, At(5f, 4.4f, -6.4f), At(5.7f, 4.4f, -6.4f), At(7.2f, floor, -6.4f));
        yield return Route("rat from the upstairs office into the duct", rat, At(7.2f, floor, -6.4f), At(5.7f, 4.4f, -6.4f), At(5f, 4.4f, -6.4f));
        ReorderPosition(rat, At(8.9f, floor, -5.1f), Vector3.forward);
        yield return Delay(.4f);
        yield return March(rat, At(8.9f, 0, -4.3f), .3f, limit: 3f);
        yield return Delay(.8f);
        Check($"loft a straight drop to the floor still stuns, stunned={rat.IsStunnedOrDead()} feet={rat.CharacterController.bounds.min.y:F2}", rat.IsStunnedOrDead());

        // 偷戒指：楼上叼起来，跳吊灯、落桌面都不松口，再送进楼下的鼠窝。
        yield return Awake();
        var ring = Ring();
        Room.Trace($"Loft ring at={ring.transform.position:F3} spot={NativeLoft.RingSpot:F3} box={GameObject.Find("ring_box").transform.position:F3} held={(bool)ring.HeldBy} kinematic={ring.GetComponent<Rigidbody>().isKinematic} below={(Physics.Raycast(NativeLoft.RingSpot, Vector3.down, out var under, 9f) ? under.collider.name + "@" + under.point.y.ToString("F3") : "-")}");
        ReorderPosition(rat, NativeLoft.RingSpot + new Vector3(-.25f, -.03f, .14f), At(.25f, 0, -.14f));
        yield return Delay(.4f);
        foreach (var step in LayoutDrills.Aim(rat, ring, At(.25f, 0, -.14f).normalized))
            yield return step;
        yield return ReorderPress(rat, ring, "pick up ring upstairs");
        Check($"loft rat takes the ring from the cabinet upstairs, feet={rat.CharacterController.bounds.min.y:F2}", rat.HeldObject == ring && !ring.IsCompleted);
        float carried = Time.time;
        yield return Route("rat carrying the ring to the gallery", rat, At(7.3f, floor, -9.6f), At(7.3f, floor, -2.6f));
        Room.Trace($"Loft ring to the gallery {Time.time - carried:F1}s");
        yield return Route("rat carrying the ring along the beam", rat, At(7.9f, floor, -1.9f), At(8.05f, 4.45f, -1f), At(9.2f, 4.45f, -1f));
        yield return Leap("ring: beam to chandelier", At(9.2f, 4.45f, -1f), lampA, lampA.y, false, -1);
        Check("loft ring survives the first jump", rat.HeldObject == ring);
        yield return Leap("ring: chandelier to table", lampA, At(10.35f, 1.14f, 1.25f), 1.14f, false, -1);
        Check("loft ring survives the landing on the table", rat.HeldObject == ring);
        if (rat.HeldObject == ring)
        {
            yield return CarryRingHome(rat, ring, "loft");
            Check("loft ring counts in the nest downstairs", ring.IsCompleted);
            yield return ReorderPress(rat, ring, "drop ring in nest");
        }

        // 收好上一项的摔晕和抱鼠，把厨师移出即将封上的夹层。复位后不再传送角色。
        yield return Awake();
        ReorderPosition(chef, At(-3, 0, -8.5f), Vector3.forward);
        if (chef.HeldRat == passenger)
            grip.DropRatServerRpc(new(passenger), new(chef));
        ReorderPosition(rat, At(7f, 0, 5.6f), Vector3.back);
        yield return Delay(.5f);

        // 搬上楼的任务：都在二楼，水池的水面跟着盆走，开关还管着那三盏灯。
        var basin = Object.FindObjectsByType<SinkOverflow>(FindObjectsSortMode.None).Single(sink => sink.Location == Location.RestRoom);
        var toilets = Object.FindObjectsByType<ClogToiletInteractable>(FindObjectsSortMode.None);
        Component[] tasks = { basin, Object.FindAnyObjectByType<Computer>(), Object.FindAnyObjectByType<PhoneInteractable>(), ring };
        Check("loft keeps both toilets, the sink, the computer and the phone upstairs", toilets.Length == 2 &&
            toilets.All(t => t.transform.position.y > floor) && tasks.Take(3).All(t => t.transform.position.y > floor));
        float water = basin.WaterPlane.position.y - basin.transform.position.y;
        Check($"loft sink water stays inside the basin, {water:F2} from its rim", Mathf.Abs(water) < .3f);

        var game = GameManager.instance;
        var loft = GameObject.Find(NativeLoft.RootName);
        var parts = loft.GetComponentsInChildren<Transform>(true);
        var sheets = loft.GetComponentsInChildren<MeshFilter>().Select(m => m.sharedMesh)
            .Where(m => m && m.name == "RatLab · Loft sheet").ToArray();
        var lamp = GameObject.Find("Lamp (7)").transform;
        var home = lamp.position;
        var tiles = UnfinishedFloors().Where(t => !t.transform.IsChildOf(loft.transform) &&
            t.sharedMaterials.Any(m => m && m.name == "RatLab · Open")).ToArray();
        var solids = tiles.Select(t => t.GetComponent<Collider>()).Where(c => c && !c.enabled).ToArray();
        Check("loft has floor sheets, chandeliers, lights and open ceiling tiles", NativeLoft.Active &&
            sheets.Length > 0 && parts.Any(t => t.name == "RatLab · Chandelier") &&
            loft.GetComponentsInChildren<Light>().Any(l => l.isActiveAndEnabled) && solids.Length > 0);

        ReorderLab.Reset();
        ReorderLab.Reset();
        yield return Delay(.3f);
        CheckReorderInk(0);
        ReorderFourTables("loft restored", 0, GameObject.Find("BigTable"));
        Check("loft double reset removes the whole upper floor and its lights and leaves the hall lamp alone",
            !NativeReorder.Active && NativeReorder.Layout == 0 && !NativeLoft.Active &&
            parts.All(t => !t) && sheets.All(m => !m) && lamp && Near(lamp.position, home));
        Check("loft puts the vent cover back on the stock duct", Near(cover.transform.position, At(6.327f, .37f, -11.599f)) && !GameObject.Find("RatLab · Loft pipe"));
        Check($"loft puts the restroom and its water back downstairs, water at {basin.WaterPlane.position.y:F2}",
            toilets.All(t => t.transform.position.y < .5f) && basin.transform.position.y < 1.5f &&
            Mathf.Abs(basin.WaterPlane.position.y - basin.transform.position.y - water) < .01f);
        Check("loft restores the stock ceiling and floor colliders", tiles.All(t => t &&
            t.sharedMaterials.Any(m => m && m.name == "Ceiling")) && solids.All(c => c && c.enabled));
        ClosingFloor();
        // 原楼梯 A 中段现在应当是平地。
        yield return March(rat, At(7f, 0, 2.5f));
        var ratBody = rat.CharacterController;
        Check($"loft rat walks through the former stairs on the original floor, feet={ratBody.bounds.min.y:F2}",
            arrived && ratBody.isGrounded && Mathf.Abs(ratBody.bounds.min.y) < .15f && Round.Active &&
            GameManager.instance == game && game.GetControlledPlayerController() == rat && rat.CanControlCharacter() &&
            chef.IsSpawned && !chef.IsControlled && !chef.HeldRat && !passenger.IsHeldByChef);
    }
}
