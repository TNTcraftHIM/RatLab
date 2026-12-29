using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RatLab.API;
using RatLab.Rooms;
using TMPro;
using UnityEngine;
using static RatLab.Rooms.RoomPlan;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    // 原版只在非鼠视角绘制警报。单机操作时只记录两条原生 RPC 的世界坐标，不替厨师生成标记。
    [HarmonyPatch]
    private static class BranchAlerts
    {
        internal static Vector3? Bell, Tap;
        internal static Interactable Use;

        [HarmonyPrepare]
        private static bool Prepare() => Room.HasArg("-ratlab-verify") && Room.HasArg("-ratlab-branch-check");

        [HarmonyPostfix, HarmonyPatch(typeof(GameManager), nameof(GameManager.ShowAlertWithIdClientRpc))]
        private static void Ring(Vector3 worldPos) => Bell = worldPos;

        [HarmonyPostfix, HarmonyPatch(typeof(GameManager), nameof(GameManager.ShowAlertClientRpc))]
        private static void Open(Vector3 worldPos) => Tap = worldPos;

        [HarmonyPostfix, HarmonyPatch(typeof(InputController), nameof(InputController.GetInteractionStartTriggered))]
        private static void Press(InteractionKey key, ref bool __result)
        {
            if (Use && key == Use.InteractionKey && Exercises.Chef.PossibleInteractables.Contains(Use))
            {
                __result = true;
                Use = null;
            }
        }
    }

    private static Vector3 BranchCell(int index) => new(X(index), FloorY, Z(index));

    private static IEnumerator CheckBranch()
    {
        if (!Room.HasArg("-ratlab-verify") || !Room.Silent || !Round.Active || RoomsGeometry.Root)
        {
            Check("branch requires an isolated practice round before selecting the course", false);
            yield break;
        }
        var rat = Exercises.Mice[0];
        var chef = Exercises.Chef;
        var bell = Object.FindAnyObjectByType<BellInteractable>();
        var sink = Object.FindObjectsByType<SinkOverflow>(FindObjectsSortMode.None)
            .SingleOrDefault(item => item.GameGoal == GameGoal.OverflowSinkKitchen);
        if (!bell || !sink || !bell.IsSpawned || !sink.IsSpawned)
        {
            Check("branch native stations present", false);
            yield break;
        }
        var homeBell = new Pose(bell.transform.position, bell.transform.rotation);
        var homeSink = new Pose(sink.transform.position, sink.transform.rotation);
        var water = AccessTools.FieldRefAccess<SinkOverflow, Vector3>(sink, "waterPlaneStart");
        var cage = GameManager.instance.RatCage;
        var homeCage = new Pose(cage.transform.position, cage.transform.rotation);
        var stock = Object.FindObjectsByType<PickUpInteractable>(FindObjectsSortMode.None)
            .Where(item => item.IsSpawned && item.GetComponent<RatEatable>()).ToDictionary(item => item, item => item.transform.position);
        var moved = new HashSet<PickUpInteractable>();
        var screen = GameCanvas.instance.GetScreen<GameScreen>();
        var original = LayoutGoals();
        var oldMove = DrillInput.Move;
        bool oldMap = BranchLab.ShowMap;
        GameObject last = null;
        RoomPlan first = null;
        try
        {
            DrillInput.Move = Vector2.zero;
            BranchLab.ShowMap = true;
            Room.Select(Course.Branch);
            for (int turn = 0; turn < 2; turn++)
            {
                if (turn == 1)
                    BranchLab.Next();
                yield return Delay(.65f);
                var root = RoomsGeometry.Root;
                var plan = BranchLab.Plan;
                if (!root || !root.activeInHierarchy || plan == null || RoomStations.Bell != bell ||
                    RoomStations.Sink != sink || !RoomStations.Tap || !RoomStations.Tap.IsSpawned)
                {
                    Check("branch built with original network stations " + turn, false);
                    yield break;
                }
                if (turn == 0)
                    first = plan;
                else
                    Check("branch reroll replaces all partitions and changes the seed", !last && first.Seed != plan.Seed &&
                        !first.Edges.Select(e => e.Kind).SequenceEqual(plan.Edges.Select(e => e.Kind)));
                last = root;
                Room.Trace($"Branch seed={plan.Seed} rooms={string.Join("", plan.Rooms)} bell={plan.Bell} valve={plan.Valve} " +
                    $"rat={rat.CharacterController.bounds.center:F3} chef={chef.CharacterController.bounds.center:F3}");
                Check($"branch {plan.Seed} starts at nest with fresh stations", LayoutDrills.Standing(rat, BranchCell(RoomPlan.Nest), .22f) &&
                    bell.RingTimesVar.Value == 0 && !sink.IsOpenVar.Value && !sink.IsCompleted && sink.FillAmountVar.Value == 0 &&
                    !sink.CompletedBy && !bell.CompletedBy);
                Check($"branch {plan.Seed} bell and valve follow their cells",
                    Near(bell.transform.position, BranchCell(plan.Bell) + new Vector3(0, .511f, 1.025f)) &&
                    Near(sink.transform.position, BranchCell(plan.Valve) + new Vector3(.47f, .2332f, -1.405f)) &&
                    Vector3.Distance(RoomStations.Tap.transform.position, BranchCell(plan.Valve) + new Vector3(.30f, 1.49f, -1.44f)) < .22f &&
                    Near(sink.WaterPlane.position, AccessTools.FieldRefAccess<SinkOverflow, Vector3>(sink, "waterPlaneStart")));
                CheckBranchGeometry(plan, root, rat.CharacterController, chef.CharacterController);
                var meals = stock.Keys.Where(item => item && item.IsSpawned &&
                    LayoutDrills.Flat(item.transform.position - root.transform.position).magnitude < 14).ToArray();
                moved.UnionWith(meals);
                Room.Trace($"Branch {plan.Seed} meals " + string.Join(", ", meals.Select(item =>
                    $"{item.NetworkObjectId}@{item.transform.position:F2}")));
                Check($"branch {plan.Seed} four original meals occupy separate food cells", meals.Length == Food.Count &&
                    Food.All(cell => meals.Count(item => !item.HeldBy && item.transform.position.y > FloorY - .1f &&
                        LayoutDrills.Flat(item.transform.position - BranchCell(cell)).magnitude < Step * .48f) == 1));
                Check($"branch {plan.Seed} relocated cage starts empty", GameManager.instance.RatCage == cage &&
                    Near(cage.transform.position, BranchCell(Cage) + Vector3.right * .84f) && Exercises.Trapped == 0 &&
                    !chef.HeldRat && Exercises.Mice.All(r => !r.IsInCage() && !r.IsHeldByChef));
                string label = turn == 0 ? "branch-spawn" : "branch-reroll";
                Check(label + " rendered in HDRP", BranchPicture(root, label));
                Check(label + " map follows rat", BranchMapAt(rat, RoomPlan.Nest));
                yield return BranchBook(plan, screen);

                // 两局分别从鼠窝实走到铃和水槽。另一项走练习巡览，不能用巡览补算失败的路线。
                bool toBell = turn == 0;
                int before = _failed;
                yield return BranchRoute(plan, toBell);
                if (_failed == before)
                    yield return UseBranchStation(toBell, true);
                BranchLab.Focus();
                yield return Delay(.55f);
                Check("branch tour stops on the bell table", LayoutDrills.Standing(rat,
                    BranchCell(plan.Bell) + new Vector3(0, .5102f, .78f), .16f));
                if (!toBell)
                    yield return UseBranchStation(true, false);
                BranchLab.Focus();
                yield return Delay(.45f);
                Check("branch tour stops by the faucet", LayoutDrills.Standing(rat,
                    BranchCell(plan.Valve) + new Vector3(.04f, 1.3994f, -1.45f), .14f));
                if (toBell)
                    yield return UseBranchStation(false, false);

                BranchLab.SwitchSide();
                yield return Delay(.5f);
                Check($"branch {plan.Seed} chef takes over without resetting progress", chef.CanControlCharacter() &&
                    !rat.IsControlled && sink.IsOpenVar.Value && sink.CompletedBy == rat &&
                    bell.RingTimesVar.Value == 1 && bell.CompletedBy == rat);
                label = turn == 0 ? "branch-chef" : "branch-chef-reroll";
                Check(label + " rendered in HDRP", BranchPicture(root, label));
                Check(label + " map follows chef", BranchMapAt(chef, Cage));
                if (chef.CanControlCharacter())
                {
                    yield return BranchDelivery(plan, chef, cage);
                    if (chef.HeldRat)
                    {
                        // 当送笼检查已失败时，收回残留的抓持，仍要让后续门洞和第二张图接受检查。
                        var held = chef.HeldRat;
                        Room.Trace("Clearing the remaining grip after failed branch delivery");
                        held.GetComponentInChildren<RatPickupInteractable>().DropRatServerRpc(new(held), new(chef));
                        yield return Delay(.25f);
                    }
                    yield return BranchChefPass(plan, RoomKind.Door);
                    yield return BranchChefPass(plan, RoomKind.Hole);
                }
                BranchLab.SwitchSide();
                yield return Delay(.2f);
                Check("branch returns control to the original rat", rat.CanControlCharacter() && !chef.IsControlled &&
                    RoomStations.Bell == bell && RoomStations.Sink == sink && sink.IsOpenVar.Value);
                yield return BranchMove(BranchCell(plan.Valve) + new Vector3(-.49f, 1.3984f, -1.18f), false,
                    "leave valve after switching back to the rat");
            }
        }
        finally
        {
            LayoutInput.Jump = LayoutInput.Book = false;
            BranchAlerts.Use = null;
            BranchLab.ShowMap = oldMap;
            DrillInput.Move = oldMove;
            Room.Select(Course.Sprint);
        }
        yield return Delay(.55f);
        Check("leaving branch removes the last walls, lights and temporary furniture", !last && !RoomsGeometry.Root &&
            !GameObject.Find("RatLab · Station furniture") && !RoomStations.Bell && !RoomStations.Sink && !RoomStations.Tap);
        Check("branch returns the cage and frees the practice rat", Near(cage.transform.position, homeCage.position) &&
            Quaternion.Angle(cage.transform.rotation, homeCage.rotation) < .1f && !chef.HeldRat && Exercises.Trapped == 0);
        foreach (var item in moved)
            if (item)
                Room.Trace($"Meal {item.NetworkObjectId} home={stock[item]:F3} end={item.transform.position:F3}");
        Check("branch returns all surviving meals to the original restaurant", moved.Count >= Food.Count &&
            moved.All(item => item && item.IsSpawned && !item.HeldBy &&
                LayoutDrills.Flat(item.transform.position - stock[item]).magnitude < 1));
        Check("branch returns both original devices and water level", bell && sink && bell.IsSpawned && sink.IsSpawned &&
            Near(bell.transform.position, homeBell.position) && Quaternion.Angle(bell.transform.rotation, homeBell.rotation) < .1f &&
            Near(sink.transform.position, homeSink.position) && Quaternion.Angle(sink.transform.rotation, homeSink.rotation) < .1f &&
            Near(AccessTools.FieldRefAccess<SinkOverflow, Vector3>(sink, "waterPlaneStart"), water) &&
            Near(sink.WaterPlane.position, water) && !sink.IsOpenVar.Value && sink.FillAmountVar.Value == 0 &&
            bell.RingTimesVar.Value == 0 && !bell.CompletedBy && !sink.CompletedBy);
        Check("branch returns to native restaurant and cards", rat.CanControlCharacter() &&
            LayoutDrills.Flat(rat.CharacterController.bounds.center - BranchCell(RoomPlan.Nest)).magnitude > Width * Step &&
            LayoutGoals().SequenceEqual(original) && !screen.transform.Find("Branch map") && screen.TodoList.gameObject.activeSelf);
    }

    private static bool BranchMapAt(PlayerController actor, int cell)
    {
        var map = GameCanvas.instance.GetScreen<GameScreen>().transform.Find("Branch map");
        var board = map ? map.Find("Floor plan") as RectTransform : null;
        var arrow = board ? board.Find("You") as RectTransform : null;
        var title = map ? map.Find("Here")?.GetComponent<TextMeshProUGUI>() : null;
        if (!map || !map.gameObject.activeInHierarchy || !board || !arrow || !title || !title.isActiveAndEnabled)
            return false;
        var p = actor.CharacterController.transform.position;
        var expected = new Vector2((p.x - CenterX) * board.rect.width / (Width * Step),
            (p.z - CenterZ) * board.rect.height / (Height * Step));
        var look = actor is ChefController chef ? chef.CameraPositionTransform : ((RatController)actor).FirstPersonCameraPosition;
        float offset = Vector2.Distance(expected, arrow.anchoredPosition);
        float yaw = Mathf.Abs(Mathf.DeltaAngle(arrow.localEulerAngles.z, -look.eulerAngles.y));
        var plan = BranchLab.Plan;
        string place = Room.Lessons[cell == RoomPlan.Nest ? "map.nest" : cell == Cage ? "map.cage" :
            cell == plan.Bell ? "map.bell" : "map.sink"];
        Room.Trace($"Branch map {title.text} lines={title.textInfo.lineCount} arrowError={offset:F2} yawError={yaw:F2}");
        return title.textInfo.lineCount == 1 && !title.isTextTruncated && title.text.Contains(place) &&
            title.text.StartsWith(((char)('A' + plan.Rooms[cell])).ToString(), System.StringComparison.Ordinal) &&
            offset < 1f && yaw < 2;
    }

    private static IEnumerator BranchBook(RoomPlan plan, GameScreen screen)
    {
        var map = screen.transform.Find("Branch map") as RectTransform;
        if (!map)
        {
            Check("branch minimap created", false);
            yield break;
        }
        float normal = map.localScale.x;
        LayoutInput.Book = true;
        yield return Delay(.35f);
        Check($"branch {plan.Seed} Tab expands the map instead of overlaying the native book",
            map.gameObject.activeInHierarchy && !screen.TodoList.gameObject.activeSelf && map.localScale.x > normal &&
            map.anchoredPosition.sqrMagnitude < .01f && map.pivot == new Vector2(.5f, .5f));
        Snapshot("branch-map-" + plan.Seed);
        LayoutInput.Book = false;
        yield return Delay(.25f);
        Check($"branch {plan.Seed} releasing Tab restores the corner map",
            map.gameObject.activeInHierarchy && map.pivot == Vector2.one && Mathf.Abs(map.localScale.x - normal) < .01f);
    }

    // 在同一帧只隐藏本图的网格，保留灯、碰撞、玩家和 HUD。中央像素得有场景细节、非黑且非报错粉色。
    private static bool BranchPicture(GameObject root, string label)
    {
        var meshes = root.GetComponentsInChildren<MeshRenderer>().Where(m => m.enabled && !m.forceRenderingOff).ToArray();
        var visible = Snapshot(label, true);
        Color32[] empty;
        try
        {
            foreach (var mesh in meshes)
                mesh.forceRenderingOff = true;
            empty = Snapshot(null, true);
        }
        finally
        {
            foreach (var mesh in meshes)
                mesh.forceRenderingOff = false;
        }
        int changed = 0, lit = 0, pink = 0, samples = 0;
        var tones = new HashSet<int>();
        for (int y = 130; y < 770; y += 4)
            for (int x = 240; x < 1360; x += 4)
            {
                int i = y * 1600 + x;
                var a = visible[i];
                var b = empty[i];
                samples++;
                if (a.r > 190 && a.b > 190 && a.g < 40)
                    pink++;
                int luma = (a.r + 2 * a.g + a.b) / 4;
                if (luma > 20)
                    lit++;
                tones.Add(luma / 12);
                if (Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b) > 45)
                    changed++;
            }
        var pipeline = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline;
        Room.Trace($"Branch {label} pipeline={pipeline?.GetType().Name} meshes={meshes.Length} changed={changed}/{samples} " +
            $"lit={lit} tones={tones.Count} pink={pink}");
        return pipeline && pipeline.GetType().Name.Contains("HDRenderPipeline") && changed > samples / 8 &&
            lit > samples / 5 && tones.Count >= 6 && pink < samples / 50;
    }

    private static void CheckBranchGeometry(RoomPlan plan, GameObject root, CharacterController rat, CharacterController chef)
    {
        bool Structure(RaycastHit hit) => hit.collider.transform.IsChildOf(root.transform);
        bool Floor(int i) => Physics.RaycastAll(BranchCell(i) + Vector3.up * .3f, Vector3.down, .4f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
            .Any(h => Structure(h) && h.normal.y > .99f && Mathf.Abs(h.point.y - FloorY) < .005f);
        Check($"branch {plan.Seed} all 24 cell centers have real level flooring", Enumerable.Range(0, Count).All(Floor));
        int mismatch = 0;
        var paths = new List<RoomEdge>[2] { new(), new() };
        foreach (var edge in plan.Edges)
        {
            var a = BranchCell(edge.A);
            var b = BranchCell(edge.B);
            var heading = (b - a).normalized;
            bool Blocked(float height) => Physics.RaycastAll((a + b) * .5f - heading * .35f + Vector3.up * height,
                heading, .7f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore).Any(Structure);
            // 三层实测区分房间内通道、普通门、鼠洞与整墙。再用两具角色的实际尺寸从格心扫到格心。
            var shape = Blocked(.20f) ? RoomKind.Wall : Blocked(1.25f) ? RoomKind.Hole :
                Blocked(WallHeight - .1f) ? RoomKind.Door : RoomKind.Open;
            bool Clear(CharacterController cc)
            {
                float radius = cc.bounds.extents.x;
                float height = cc.bounds.size.y;
                if (radius < .01f || height < .05f)
                    return false;
                var bottom = a + Vector3.up * (radius + .02f);
                var top = bottom + Vector3.up * Mathf.Max(0, height - 2 * radius);
                return !Physics.CapsuleCastAll(bottom, top, radius, heading, Step, Physics.DefaultRaycastLayers,
                    QueryTriggerInteraction.Ignore).Any(h => Structure(h) || h.collider.transform.IsChildOf(RoomStations.Sink.transform) ||
                        h.collider.transform.IsChildOf(RoomStations.Bell.transform) || h.collider.transform.root.name == "RatLab · Station furniture");
            }
            bool mouse = Clear(rat), cook = Clear(chef);
            if (mouse)
                paths[0].Add(edge);
            if (cook)
                paths[1].Add(edge);
            if (shape == edge.Kind && mouse == (edge.Kind != RoomKind.Wall) && cook == (edge.Kind is RoomKind.Open or RoomKind.Door))
                continue;
            mismatch++;
            Room.Trace($"Branch edge {edge.A}-{edge.B} plan={edge.Kind} measured={shape} rat={mouse} chef={cook}");
        }
        int Reach(int start, List<RoomEdge> open)
        {
            var seen = new HashSet<int> { start };
            var queue = new Queue<int>();
            queue.Enqueue(start);
            while (queue.Count > 0)
            {
                int here = queue.Dequeue();
                foreach (var edge in open)
                {
                    int next = edge.A == here ? edge.B : edge.B == here ? edge.A : -1;
                    if (next >= 0 && seen.Add(next))
                        queue.Enqueue(next);
                }
            }
            return seen.Count;
        }
        int ratCells = Reach(RoomPlan.Nest, paths[0]), chefCells = Reach(Cage, paths[1]);
        Room.Trace($"Branch seed={plan.Seed} rat={rat.bounds.size:F3} chef={chef.bounds.size:F3} " +
            $"edges={plan.Edges.Length} mismatches={mismatch} ratCells={ratCells} chefCells={chefCells}");
        Check($"branch {plan.Seed} 38 shared boundaries match both controllers", plan.Edges.Length == 38 && mismatch == 0);
        Check($"branch {plan.Seed} all cells connected by measured clearances", ratCells == 24 && chefCells == 24);
    }

    private static IEnumerator BranchRoute(RoomPlan plan, bool toBell)
    {
        var rat = Exercises.Mice[0];
        int goal = toBell ? plan.Bell : plan.Valve;
        int before = _failed;
        // 两张自检图各有一条从出生格到机关的最短路线同时经过门和鼠洞。
        var queue = new Queue<(int Cell, int Seen, List<RoomEdge> Path)>();
        var visited = new HashSet<(int, int)>();
        queue.Enqueue((RoomPlan.Nest, 0, new List<RoomEdge>()));
        List<RoomEdge> route = null;
        while (queue.Count > 0)
        {
            var (cell, seen, path) = queue.Dequeue();
            if (!visited.Add((cell, seen)))
                continue;
            if (cell == goal && seen == 3)
            {
                route = path;
                break;
            }
            foreach (var edge in plan.Edges)
            {
                if (edge.Kind == RoomKind.Wall || (edge.A != cell && edge.B != cell))
                    continue;
                int flag = edge.Kind == RoomKind.Door ? 1 : edge.Kind == RoomKind.Hole ? 2 : 0;
                queue.Enqueue((edge.A == cell ? edge.B : edge.A, seen | flag, new List<RoomEdge>(path) { edge }));
            }
        }
        if (route == null || !LayoutDrills.Standing(rat, BranchCell(RoomPlan.Nest), .22f))
        {
            Check("branch route from the nest includes both kinds of passage", false);
            yield break;
        }
        int here = RoomPlan.Nest;
        bool hole = false, door = false;
        foreach (var edge in route)
        {
            int next = edge.A == here ? edge.B : edge.A;
            var direction = BranchCell(next) - BranchCell(here);
            rat.FirstPersonCameraPosition.rotation = Quaternion.LookRotation(direction);
            GameCamera.instance.HardsetPosition();
            if ((edge.Kind == RoomKind.Door && !door) || (edge.Kind == RoomKind.Hole && !hole))
            {
                yield return Delay(.12f);
                Snapshot($"branch-{plan.Seed}-{edge.Kind}");
            }
            yield return BranchMove(BranchCell(next), false, $"{plan.Seed} {here}-{next} {edge.Kind}");
            if (before != _failed)
                yield break;
            door |= edge.Kind == RoomKind.Door;
            hole |= edge.Kind == RoomKind.Hole;
            here = next;
        }
        Check($"branch {plan.Seed} rat walked through a door and hole from the nest", door && hole && here == goal);
        var target = BranchCell(goal);
        if (toBell)
        {
            yield return BranchMove(target + new Vector3(0, .5102f, .78f), true, "jump onto bell table");
            yield break;
        }
        yield return BranchMove(target + Vector3.left * 1.28f, false, "walk to stool");
        if (before != _failed)
            yield break;
        yield return BranchMove(target + new Vector3(-1.28f, .667f, -1.12f), true, "jump onto stool");
        if (before != _failed)
            yield break;
        yield return BranchMove(target + new Vector3(-.49f, 1.3984f, -1.18f), true, "jump to prep counter");
        if (before != _failed)
            yield break;
        yield return BranchMove(target + new Vector3(.02f, 1.3994f, -1.44f), false, "walk to valve");
    }

    // 自出生至操作处仅改变朝向、移动和跳跃输入。每个物理步留意穿墙、掉落和错误落台。
    private static IEnumerator BranchMove(Vector3 finish, bool jump, string label)
    {
        var rat = Exercises.Mice[0];
        var cc = rat.CharacterController;
        var start = cc.bounds.center;
        var previous = start;
        var direction = LayoutDrills.Flat(finish - start).normalized;
        rat.FirstPersonCameraPosition.rotation = Quaternion.LookRotation(direction);
        GameCamera.instance.HardsetPosition();
        var tick = new WaitForFixedUpdate();
        float high = cc.bounds.min.y, maxStep = 0;
        bool pressed = false, air = false, done = false;
        int steps = 0;
        try
        {
            for (; steps < 285; steps++)
            {
                var current = cc.bounds.center;
                var delta = LayoutDrills.Flat(finish - current);
                high = Mathf.Max(high, cc.bounds.min.y);
                maxStep = Mathf.Max(maxStep, Vector3.Distance(previous, current));
                previous = current;
                if (!rat.CanControlCharacter() || rat.IsHeldByChef || rat.IsStunnedOrDead() || rat.GetCurrentTeleport() ||
                    maxStep > .15f || cc.bounds.min.y < FloorY - .04f)
                    break;
                if (pressed && !cc.isGrounded)
                {
                    LayoutInput.Jump = false;
                    air = true;
                }
                if (air && cc.isGrounded && Mathf.Abs(cc.bounds.min.y - finish.y) > .05f)
                    break;
                if ((!jump || (air && cc.isGrounded)) && delta.magnitude < .055f)
                {
                    done = true;
                    break;
                }
                var desired = jump && !cc.isGrounded ? delta - LayoutDrills.Flat(rat.Velocity) * 3 : delta;
                var heading = desired.normalized;
                var cam = GameCamera.instance.transform;
                DrillInput.Move = desired.magnitude < .035f ? Vector2.zero :
                    new Vector2(Vector3.Dot(heading, LayoutDrills.Flat(cam.right).normalized),
                        Vector3.Dot(heading, LayoutDrills.Flat(cam.forward).normalized));
                if (jump && !pressed && cc.isGrounded && Vector3.Dot(current - start, direction) > .10f)
                    pressed = LayoutInput.Jump = true;
                yield return tick;
            }
        }
        finally
        {
            LayoutInput.Jump = false;
            DrillInput.Move = Vector2.zero;
        }
        yield return Delay(.16f);
        Room.Trace($"Branch {label} start={start:F3} end={cc.bounds.center:F3} goal={finish:F3} steps={steps} " +
            $"jump={pressed} airborne={air} peak={high:F3} maxStep={maxStep:F3}");
        Check("branch " + label, done && steps >= 3 && (!jump || (air && pressed)) && LayoutDrills.Standing(rat, finish));
    }

    private static IEnumerator UseBranchStation(bool bell, bool walked)
    {
        var rat = Exercises.Mice[0];
        var sink = RoomStations.Sink;
        var button = RoomStations.Bell;
        Interactable control = bell ? button : RoomStations.Tap;
        string name = bell ? "branch-bell" : "branch-valve";
        name += walked ? "" : "-tour";
        foreach (var delay in LayoutDrills.Aim(rat, control, bell ? Vector3.forward : Vector3.right))
            yield return delay;
        bool selected = LayoutDrills.Selected(rat, control);
        var screen = GameCanvas.instance.GetScreen<GameScreen>();
        bool hint = screen.InteractElements.Any(row => row && row.isActiveAndEnabled && row.Enable &&
            row.ControlText.text == InputController.instance.GetActionDisplayString(control.InteractionKey) &&
            row.InteractText.text == control.GetText(rat));
        Room.Trace($"Branch {name} eye={rat.FirstPersonCameraPosition.position:F3} target={control.transform.position:F3} " +
            $"grounded={rat.CharacterController.isGrounded} selected={selected} hint={hint}");
        Check(name + " map station name fits one line", BranchMapAt(rat, bell ? BranchLab.Plan.Bell : BranchLab.Plan.Valve));
        Snapshot(name);
        Check(name + " selected by native ray with matching prompt", selected && hint && rat.CharacterController.isGrounded);
        if (!selected || !rat.CharacterController.isGrounded)
            yield break;
        BranchAlerts.Bell = BranchAlerts.Tap = null;
        control.StartInteract(rat);
        var alert = bell ? BranchAlerts.Bell : BranchAlerts.Tap;
        yield return Delay(.24f);
        Check(name + " native alert originates at the moved control", alert.HasValue &&
            Near(alert.Value, bell ? button.AlertTransform.position : control.transform.position));
        if (bell)
        {
            Check(name + " one native ring enters cooldown", button.RingTimesVar.Value == 1 &&
                button.CompletedBy == rat && !button.CanBeInteractedBy(rat) && !screen.GetAlertWithId("bell"));
        }
        else
        {
            var start = AccessTools.FieldRefAccess<SinkOverflow, Vector3>(sink, "waterPlaneStart");
            float fill = sink.FillAmountVar.Value;
            Check(name + " running water and rising local level", sink.IsOpenVar.Value && sink.CompletedBy == rat &&
                fill is > 0 and < 1 && sink.Water.Scale > .5f && sink.WaterPlane.position.y > start.y &&
                Near(sink.WaterPlane.position, Vector3.Lerp(start, sink.WaterPlaneTarget.position, fill)) &&
                Vector3.Distance(sink.WaterTapRunningSound.transform.position, sink.transform.position) < 2);
            Snapshot(name + "-running");
        }
    }

    // 两个验收种子在 F3 笼位的北边都有一条 F2 → E2 的普通门路线。抓取现有陪练，原路送回。
    private static IEnumerator BranchDelivery(RoomPlan plan, ChefController chef, TrapRatInteractable cage)
    {
        var rat = Exercises.Mice[3];
        var grip = rat.GetComponentInChildren<RatPickupInteractable>();
        int before = _failed;
        var corner = BranchCell(Cage - Width);
        var mouse = rat.CharacterController.bounds.center;
        var pickup = mouse + LayoutDrills.Flat(BranchCell(Cage - Width - 1) - mouse).normalized * .92f;
        Check($"branch {plan.Seed} chef starts beside the relocated cage",
            LayoutDrills.Flat(chef.CharacterController.bounds.center - RoomProps.ChefSpawn).magnitude < .15f &&
            plan.Edges.Any(e => e.A == Cage - Width - 1 && e.B == Cage - Width && e.Kind == RoomKind.Door));
        yield return BranchChefWalk(chef, corner, null, "leave cage");
        if (_failed != before)
            yield break;
        yield return BranchChefWalk(chef, pickup, null, "through door toward helper");
        if (_failed != before)
            yield break;
        yield return BranchChefUse(chef, grip, rat.CharacterController.bounds.center, "branch-grab-" + plan.Seed);
        Check($"branch {plan.Seed} real pickup held by both controllers", chef.HeldRat == rat &&
            rat.IsHeldByChef && !rat.IsInCage() && Exercises.Trapped == 0);
        if (_failed != before)
            yield break;
        yield return BranchChefWalk(chef, corner, rat, "carry helper through door");
        if (_failed != before)
            yield break;
        var door = cage.CageDoorInteractable.GetComponent<Collider>().bounds.center;
        var doorstep = door + LayoutDrills.Flat(door - cage.transform.position).normalized * .85f;
        yield return BranchChefWalk(chef, doorstep, rat, "carry helper to cage");
        if (_failed != before)
            yield break;
        yield return BranchChefUse(chef, cage, cage.RatTargetTransform.position, "branch-deliver-" + plan.Seed);
        Check($"branch {plan.Seed} original cage accepts exactly one passenger", !chef.HeldRat && !rat.IsHeldByChef &&
            rat.IsInCage() && Exercises.Trapped == 1 && !cage.CageDoorInteractable.IsOpenVar.Value);
        Snapshot("branch-caged-" + plan.Seed);
    }

    private static IEnumerator BranchChefWalk(ChefController chef, Vector3 target, RatController passenger, string leg)
    {
        var body = chef.CharacterController;
        var start = body.bounds.center;
        var previous = start;
        var heading = LayoutDrills.Flat(target - start).normalized;
        body.transform.rotation = Quaternion.LookRotation(heading);
        chef.CameraPositionTransform.localEulerAngles = new Vector3(12, 0, 0);
        var tick = new WaitForFixedUpdate();
        float peak = 0;
        bool arrived = false;
        int steps = 0;
        try
        {
            for (; steps < 160; steps++)
            {
                var current = body.bounds.center;
                var remaining = LayoutDrills.Flat(target - current);
                peak = Mathf.Max(peak, Vector3.Distance(previous, current));
                previous = current;
                if (!chef.CanControlCharacter() || peak > .16f || chef.HeldRat != passenger ||
                    (passenger && !passenger.IsHeldByChef) || Mathf.Abs(body.bounds.min.y - FloorY) > .18f)
                    break;
                if (remaining.magnitude < .085f && LayoutDrills.Flat(chef.Velocity).magnitude < .012f)
                {
                    arrived = true;
                    break;
                }
                // 厨师的 Velocity 记录单步位移，松键后仍会滑行。用原版 Drag 估算余程，避免冲过笼门。
                var coast = LayoutDrills.Flat(chef.Velocity) * (chef.Drag / Mathf.Max(.01f, 1 - chef.Drag));
                var desired = remaining - coast;
                var direction = desired.normalized;
                DrillInput.Move = desired.magnitude < .04f ? Vector2.zero :
                    new Vector2(Vector3.Dot(direction, body.transform.right), Vector3.Dot(direction, body.transform.forward));
                yield return tick;
            }
        }
        finally { DrillInput.Move = Vector2.zero; }
        yield return Delay(.2f);
        float error = LayoutDrills.Flat(target - body.bounds.center).magnitude;
        Room.Trace($"Branch chef {leg} start={start:F3} end={body.bounds.center:F3} steps={steps} " +
            $"error={error:F3} maxStep={peak:F3} carrying={chef.HeldRat?.NetworkObjectId}");
        Check("branch chef walks " + leg, arrived && steps > 3 && error < .14f && body.isGrounded &&
            chef.HeldRat == passenger && (!passenger || passenger.IsHeldByChef));
    }

    private static IEnumerator BranchChefUse(ChefController chef, Interactable control, Vector3 point, string label)
    {
        var body = chef.CharacterController;
        var eye = chef.CameraPositionTransform;
        body.transform.rotation = Quaternion.LookRotation(LayoutDrills.Flat(point - body.bounds.center));
        float until = Time.time + .42f;
        do
        {
            eye.LookAt(point);
            yield return null;
        } while (Time.time < until);
        bool offered = control && control.CanBeInteractedBy(chef) && chef.PossibleInteractables.Contains(control);
        Room.Trace($"Branch {label} eye={eye.position:F3} aim={point:F3} distance={Vector3.Distance(point, eye.position):F3} " +
            $"native={string.Join(",", chef.PossibleInteractables.Select(c => c.GetType().Name))}");
        Snapshot(label);
        Check(label + " native action in reach", offered && control.InteractionKey == InteractionKey.Use);
        if (!offered)
            yield break;
        BranchAlerts.Use = control;
        yield return null;
        BranchAlerts.Use = null;
        yield return Delay(.48f);
    }

    private static IEnumerator BranchChefPass(RoomPlan plan, RoomKind kind)
    {
        var chef = Exercises.Chef;
        var cc = chef.CharacterController;
        var edge = plan.Edges.First(e => e.Kind == kind);
        var center = new Vector3(edge.X, FloorY, edge.Z);
        var heading = (BranchCell(edge.B) - BranchCell(edge.A)).normalized;
        float feet = cc.transform.position.y - cc.bounds.min.y;
        chef.TeleportTo(center - heading * 1.25f + Vector3.up * (feet + .025f), Quaternion.LookRotation(heading));
        chef.CameraPositionTransform.localRotation = Quaternion.Euler(kind == RoomKind.Hole ? 34 : 8, 0, 0);
        yield return Delay(.36f);
        var from = cc.bounds.center;
        var previous = from;
        var tick = new WaitForFixedUpdate();
        float peak = 0;
        Snapshot($"branch-chef-{plan.Seed}-{kind}");
        try
        {
            DrillInput.Move = Vector2.up;
            for (int i = 0; i < 75; i++)
            {
                yield return tick;
                peak = Mathf.Max(peak, Vector3.Distance(previous, cc.bounds.center));
                previous = cc.bounds.center;
                if (Vector3.Dot(previous - center, heading) > .65f)
                    break;
            }
        }
        finally { DrillInput.Move = Vector2.zero; }
        yield return Delay(.16f);
        float end = Vector3.Dot(cc.bounds.center - center, heading);
        Room.Trace($"Branch {plan.Seed} chef {kind} from={from:F3} end={cc.bounds.center:F3} beyond={end:F3} maxStep={peak:F3}");
        Check($"branch {plan.Seed} chef {(kind == RoomKind.Hole ? "blocked by hole" : "crosses door")}",
            chef.CanControlCharacter() && cc.isGrounded && peak < .18f && Vector3.Dot(from - center, heading) < -1 &&
            (kind == RoomKind.Hole ? end is > -.95f and < -.08f : end > .6f));
        if (kind == RoomKind.Hole)
            yield return BranchChefWalk(chef, from, null, "away from the blocked hole");
    }
}
