using System.Collections;
using System.Linq;
using RatLab.Advanced;
using RatLab.API;
using RatLab.Rooms;
using UnityEngine;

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
        yield return Route("chef up stairs A", chef, At(6.9f, 0, .6f), At(6.9f, 0, 1.3f), At(6.9f, floor, 7.5f));
        yield return Route("chef down stairs A", chef, At(6.9f, floor, 7.9f), At(6.9f, 0, .9f));
        yield return Route("chef loop", chef, At(6.9f, 0, .6f), At(6.9f, floor, 7.9f), At(14.9f, floor, 7.6f), At(14.9f, floor, 0f), At(13.2f, floor, -1.5f), At(13.2f, floor, -10f), At(14.85f, floor, -10f), At(14.85f, 0, -2.6f));
        yield return Route("chef crosses the hall", chef, At(6.9f, 0, .6f), At(13f, 0, -1f), At(14.85f, 0, -2.6f));
        yield return Route("chef from the east gallery back to the hall centre", chef, At(14.9f, floor, 2f), At(14.9f, floor, 7.6f), At(6.9f, floor, 7.9f), At(6.9f, 0, .9f), At(9f, 0, .6f));
        yield return Route("chef from the south floor back to the hall centre", chef, At(13.2f, floor, -1f), At(13.2f, floor, -10f), At(14.85f, floor, -10f), At(14.85f, 0, -2.8f), At(9f, 0, .6f));
        var passenger = Exercises.Mice[1];
        var grip = passenger.GetComponentInChildren<RatPickupInteractable>(true);
        ReorderPosition(chef, At(6.9f, 0, .6f), Vector3.forward);
        yield return Delay(.4f);
        grip.PickUpRatServerRpc(new(passenger), new(chef));
        yield return Delay(.5f);
        Check("loft chef picks up the practice rat", chef.HeldRat == passenger && passenger.IsHeldByChef);
        yield return Route("chef carrying a rat up stairs A", chef, At(6.9f, 0, .6f), At(6.9f, floor, 7.5f));
        Check("loft chef still holds the same rat upstairs", chef.HeldRat == passenger && passenger.IsHeldByChef);

        if (chef.IsControlled)
            ReorderLab.SwitchSide();
        yield return Delay(.5f);
        rat = Exercises.Mice.First(mouse => mouse.IsControlled);
        yield return Route("rat up stairs A", rat, At(6.5f, 0, .9f), At(6.5f, floor, 7.4f));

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
            yield return March(rat, goal, .35f, sprint, run, 4f);
            yield return Delay(.8f);
            var feet = rat.CharacterController.bounds;
            string below = Physics.Raycast(goal + Vector3.up * .2f, Vector3.down, out var hit, 5f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ? $"{hit.collider.name}@{hit.point.y:F2}" : "nothing";
            Check($"loft {name} ({below}) lands at {feet.center:F2} feet {feet.min.y:F2}, wanted {top:F2}, stunned={rat.IsStunnedOrDead()}", !rat.IsStunnedOrDead() && Mathf.Abs(feet.min.y - top) < .15f);
        }
        // 花架：朝下一层起跳，落稳再跳。最后一跳穿过楼板的洞。
        IEnumerator Shelves(Vector3 start)
        {
            float began = Time.time;
            ReorderPosition(rat, start, Vector3.right);
            yield return Delay(.4f);
            foreach (var (x, y) in new[] { (12.55f, .975f), (13.35f, 1.875f), (12.55f, 2.775f), (13.3f, 3.625f) })
            {
                yield return March(rat, At(x, y, 8.45f), .18f, false, .02f, 2.5f);
                yield return Delay(.35f);
                float feet = rat.CharacterController.bounds.min.y;
                Room.Trace($"Loft shelf {y:F2} at={rat.CharacterController.bounds.center:F2} feet={feet:F2}");
            }
            yield return March(rat, At(13.0f, floor, 7.4f), .2f, false, 0f, 2.5f);
            yield return Delay(.4f);
            float top = rat.CharacterController.bounds.min.y;
            Check($"loft rat climbs the shelves in {Time.time - began - .4f:F1}s, feet={top:F2}", Mathf.Abs(top - floor) < .2f);
        }
        yield return Leap("rail to chandelier", At(12.4f, floor, 8.4f), At(12.4f, 2.9f, 5.2f), 2.9f, false, 1.25f);
        yield return Leap("chandelier to table", At(12.4f, 2.9f, 5.1f), At(12.4f, 1.14f, 4.12f), 1.14f, false, -1);
        yield return Leap("beam to chandelier", At(9.7f, floor, 3f), At(9.6f, 2.9f, 3.9f), 2.9f, false, -1);
        yield return Awake();
        yield return Route("rat along the beam into the duct", rat, At(14.5f, floor, 3f), At(9f, 4.45f, 3f), At(5.6f, 4.4f, 3f));
        yield return Shelves(At(11.6f, 0, 8.45f));
        yield return Awake();
        yield return Route("rat out of the duct onto the beam", rat, At(5.0f, 4.4f, 3f), At(9f, 4.45f, 3f), At(14.6f, floor, 3f));
        ReorderPosition(rat, At(10.6f, floor, 6.9f), Vector3.back);
        yield return Delay(.4f);
        yield return March(rat, At(10.6f, 0, 6f), .3f, limit: 3f);
        yield return Delay(.8f);
        Check($"loft a straight drop to the floor still stuns, stunned={rat.IsStunnedOrDead()} feet={rat.CharacterController.bounds.min.y:F2}", rat.IsStunnedOrDead());

        // 偷戒指：楼上叼起来，跳吊灯、落桌面都不松口，再送进楼下的鼠窝。
        yield return Awake();
        var ring = Ring();
        Room.Trace($"Loft ring at={ring.transform.position:F3} spot={NativeLoft.RingSpot:F3} box={GameObject.Find("ring_box").transform.position:F3} held={(bool)ring.HeldBy} kinematic={ring.GetComponent<Rigidbody>().isKinematic} below={(Physics.Raycast(NativeLoft.RingSpot, Vector3.down, out var under, 9f) ? under.collider.name + "@" + under.point.y.ToString("F3") : "-")}");
        ReorderPosition(rat, NativeLoft.RingSpot + new Vector3(0, -.04f, -.34f), Vector3.forward);
        yield return Delay(.4f);
        foreach (var step in LayoutDrills.Aim(rat, ring, Vector3.forward))
            yield return step;
        yield return ReorderPress(rat, ring, "pick up ring upstairs");
        Check($"loft rat takes the ring from the table upstairs, feet={rat.CharacterController.bounds.min.y:F2}", rat.HeldObject == ring && !ring.IsCompleted);
        float carried = Time.time;
        ReorderPosition(rat, NativeLoft.RingSpot + new Vector3(0, -.04f, -.34f), Vector3.back);
        yield return Route("rat carrying the ring to the north railing", rat, At(8.6f, floor, -3.8f), At(13.6f, floor, -1f), At(15f, floor, 1f), At(15f, floor, 7.7f), At(12.2f, floor, 7.6f));
        Room.Trace($"Loft ring to the railing {Time.time - carried:F1}s");
        yield return Leap("ring: rail to chandelier", At(12.4f, floor, 8.4f), At(12.4f, 2.9f, 5.2f), 2.9f, false, 1.25f);
        Check("loft ring survives the first jump", rat.HeldObject == ring);
        yield return Leap("ring: chandelier to table", At(12.4f, 2.9f, 5.1f), At(12.4f, 1.14f, 4.12f), 1.14f, false, -1);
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
        ReorderPosition(rat, At(6.5f, 0, .9f), Vector3.forward);
        yield return Delay(.5f);

        var game = GameManager.instance;
        var loft = GameObject.Find(NativeLoft.RootName);
        var parts = loft.GetComponentsInChildren<Transform>(true);
        var sheets = loft.GetComponentsInChildren<MeshFilter>().Select(m => m.sharedMesh)
            .Where(m => m && m.name == "RatLab · Loft sheet").ToArray();
        var lamp = GameObject.Find("Lamp (7)").transform;
        var home = lamp.position - Vector3.up * floor;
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
        Check("loft double reset removes the whole upper floor and its lights and returns the window lamp",
            !NativeReorder.Active && NativeReorder.Layout == 0 && !NativeLoft.Active &&
            parts.All(t => !t) && sheets.All(m => !m) && lamp && Near(lamp.position, home));
        Check("loft restores the stock ceiling and floor colliders", tiles.All(t => t &&
            t.sharedMaterials.Any(m => m && m.name == "Ceiling")) && solids.All(c => c && c.enabled));
        ClosingFloor();
        // 原楼梯 A 中段现在应当是平地。
        yield return March(rat, At(6.5f, 0, 4f));
        var ratBody = rat.CharacterController;
        Check($"loft rat walks through the former stairs on the original floor, feet={ratBody.bounds.min.y:F2}",
            arrived && ratBody.isGrounded && Mathf.Abs(ratBody.bounds.min.y) < .15f && Round.Active &&
            GameManager.instance == game && game.GetControlledPlayerController() == rat && rat.CanControlCharacter() &&
            chef.IsSpawned && !chef.IsControlled && !chef.HeldRat && !passenger.IsHeldByChef);
    }
}
