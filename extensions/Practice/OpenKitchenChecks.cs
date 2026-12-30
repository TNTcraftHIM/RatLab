using System.Collections;
using System.Linq;
using RatLab.Rooms;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    // 从北拱和东拱进厨房，检查转过的备餐岛、服务铃和南巷。
    private static IEnumerator CheckOpenKitchen()
    {
        var chef = Exercises.Chef;
        var rat = Exercises.Mice[0];
        if (!chef || !rat)
        {
            Check("openkitchen live chef and rat present", false);
            Room.Trace($"OPENKITCHEN CHECKS COMPLETE failures={_failed}");
            yield break;
        }

        OpenKitchenFixtures();

        // 1. 厨师实走：北拱门 -> 旋转备餐岛西/东双过道 -> 东拱门。
        if (GameManager.instance.GetControlledPlayerController() != chef)
            ReorderLab.SwitchSide();
        yield return Delay(.25f);

        yield return ReorderWalk("openkitchen-chef-north-arch", chef, new[]
        {
            new Vector3(-2f, 0f, 4.5f),
            new Vector3(-2f, 0f, 1f)
        }, null, oneWay: true);
        yield return ReorderWalk("openkitchen-chef-island-west", chef, new[]
        {
            new Vector3(-3.45f, 0f, 0.5f),
            new Vector3(-3.45f, 0f, -4.5f)
        }, null, oneWay: true);
        yield return ReorderWalk("openkitchen-chef-island-east", chef, new[]
        {
            new Vector3(-0.55f, 0f, -4.5f),
            new Vector3(-0.55f, 0f, 0.5f)
        }, null, oneWay: true);
        var eastExit = new Vector3(4f, 0f, -3.5f);
        yield return ReorderWalk("openkitchen-chef-east-arch", chef, new[]
        {
            new Vector3(0f, 0f, -3.5f),
            eastExit
        }, null, oneWay: true);

        // 2. 厨师实走南巷：储藏室 (-1, -18) -> 西门 -> 绕开 stellingkast (8) -> 东门 -> 洗手间 (8, -13.45)。
        yield return ReorderWalk("openkitchen-chef-south-alley", chef, new[]
        {
            new Vector3(-1f, 0f, -18f),
            new Vector3(2f, 0f, -18f),
            new Vector3(3f, 0f, -18f),
            new Vector3(3f, 0f, -14.45f),
            new Vector3(4.95f, 0f, -14.45f),
            new Vector3(4.95f, 0f, -13.45f),
            new Vector3(6f, 0f, -13.45f),
            new Vector3(8f, 0f, -13.45f)
        }, null, oneWay: true);

        // 取景只在行走结束后改变角色位置。
        if (Room.HasArg("-ratlab-preview"))
            yield return OpenKitchenPreviews(chef);

        // 南巷取景点正挡在储藏室门口。换边前将厨师送回刚走过的东拱外。
        ReorderPosition(chef, eastExit, Vector3.right);

        // 3. 鼠实走：钻过旋转备餐岛底部 (y < 0.25m) 以及南巷货架东西两侧与架底。
        if (GameManager.instance.GetControlledPlayerController() != rat)
            ReorderLab.SwitchSide();
        yield return Delay(.25f);

        yield return ReorderWalk("openkitchen-rat-under-island", rat, new[]
        {
            new Vector3(-3.35f, 0f, -2.5f),
            new Vector3(-0.65f, 0f, -2.5f)
        }, null, oneWay: true);
        yield return ReorderWalk("openkitchen-rat-alley-west", rat, new[]
        {
            new Vector3(3f, 0f, -18f),
            new Vector3(3f, 0f, -14.5f)
        }, null, oneWay: true);
        yield return ReorderWalk("openkitchen-rat-alley-east", rat, new[]
        {
            new Vector3(5f, 0f, -18f),
            new Vector3(5f, 0f, -14.5f)
        }, null, oneWay: true);
        yield return ReorderWalk("openkitchen-rat-under-shelf", rat, new[]
        {
            new Vector3(3f, 0f, -16f),
            new Vector3(5f, 0f, -16f)
        }, null, oneWay: true);

        yield return OpenKitchenStorageView(rat);
        if (Room.HasArg("-ratlab-preview"))
            yield return OpenKitchenRatGatePreviews(rat);
        yield return ReorderBookView("openkitchen");

        Room.Trace($"OPENKITCHEN CHECKS COMPLETE failures={_failed}");
    }

    private static void OpenKitchenFixtures(int expectedLayout = NativeOpenKitchen.Layout)
    {
        void Expect(string what, bool ok) => Check($"openkitchen {what}", ok);
        var roots = SceneManager.GetActiveScene().GetRootGameObjects();
        Transform RootFirst(string name) => roots.FirstOrDefault(o => o && o.name == name)?.transform;
        Transform RootNear(string name, Vector3 target, float maxDist = 0.5f) =>
            roots.Where(o => o && o.name == name &&
                (o.transform.position - target).sqrMagnitude <= maxDist * maxDist)
                .OrderBy(o => (o.transform.position - target).sqrMagnitude)
                .FirstOrDefault()?.transform;

        var root = RootFirst(NativeOpenKitchen.RootName);
        Expect("active layout and root", NativeOpenKitchen.Active &&
            NativeReorder.Layout == expectedLayout && root && root.gameObject.activeInHierarchy);

        // 两扇原版工作门网络对象须保持存活且拱洞无阻塞碰撞。
        foreach (var doorName in new[] { "WorkingDoor (5)", "WorkingDoor (6)" })
        {
            var doorRoot = RootFirst(doorName);
            var doorNet = doorRoot ? doorRoot.GetComponentInChildren<BigRotatingDoorInteractable>(true) : null;
            bool collidersOff = doorRoot && doorRoot.GetComponentsInChildren<Collider>(true).All(c => !c.enabled);
            Expect($"{doorName} networked and non-blocking", doorNet && doorNet.IsSpawned && collidersOff);
        }

        static Collider[] Hits(Vector3 center, Vector3 halfExtents) =>
            Physics.OverlapBox(center, halfExtents, Quaternion.identity,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                .Where(c => !c.attachedRigidbody && !c.GetComponentInParent<PlayerController>())
                .ToArray();

        static bool Blocked(Vector3 center, Vector3 halfExtents) => Hits(center, halfExtents).Length > 0;

        void CheckClear(string label, Vector3 center, Vector3 halfExtents)
        {
            var hits = Hits(center, halfExtents);
            if (hits.Length > 0)
                Room.Trace($"OpenKitchen {label} BLOCKED by [{string.Join(", ", hits.Select(c => c.name))}]");
            Expect(label, hits.Length == 0);
        }

        CheckClear("north arch clear 3.6m x 2.4m", new Vector3(-2f, 1.3f, 3f), new Vector3(1.8f, 1.2f, 0.35f));
        // 东拱门净空在 x ∈ [1.78, 2.22], z ∈ [-4.60, -2.25]（避开外侧吧台 new_bar z<=-4.645 与北侧 preptable (4) z>=-2.204）。
        CheckClear("east arch clear 2.35m x 2.4m", new Vector3(2f, 1.3f, -3.425f), new Vector3(0.22f, 1.2f, 1.175f));
        Expect("north pier solid to protect hearth", Blocked(new Vector3(2f, 1.5f, -1.275f), new Vector3(0.15f, 1f, 0.2f)));

        // 核心机关与互动件完好且落点正确。
        var bell = Object.FindAnyObjectByType<BellInteractable>();
        var island = RootFirst("preptable (2)");
        bool bellGrounded = bell && island && Physics.RaycastAll(bell.transform.position + Vector3.up * 0.2f,
            Vector3.down, 0.5f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
            .Any(h => !h.rigidbody && h.collider.transform.IsChildOf(island));
        Expect("bell alive and grounded on island", bell && bell.IsSpawned &&
            Near(bell.transform.position, NativeOpenKitchen.BellTarget) && bellGrounded);

        // 视线屏风验收：吧台与北拱门入口均不得直瞄服务铃，灶台西侧近身通道须直视无遮挡。
        var bellEye = NativeOpenKitchen.BellTarget + Vector3.up * 0.077f;
        bool BarScreenHit = Physics.Linecast(new Vector3(4f, 1.5f, -3.5f), bellEye, out var barHit,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) &&
            root && barHit.collider && barHit.collider.transform.IsChildOf(root);
        bool NorthScreenHit = Physics.Linecast(new Vector3(-2f, 1.5f, 4.5f), bellEye, out var northHit,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) &&
            root && northHit.collider && northHit.collider.transform.IsChildOf(root);
        bool WestClear = !Physics.Linecast(new Vector3(-3.5f, 1.5f, -2.42f), bellEye, out var westHit,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ||
            (bell && westHit.collider && westHit.collider.transform.IsChildOf(bell.transform));
        Room.Trace($"OpenKitchen sightlines barBlocked={BarScreenHit}({barHit.collider?.name}) " +
            $"northBlocked={NorthScreenHit}({northHit.collider?.name}) westClear={WestClear}({westHit.collider?.name})");
        Expect("bar-to-bell sightline blocked by island screen", BarScreenHit);
        Expect("north-arch-to-bell sightline blocked by island screen", NorthScreenHit);
        Expect("west-aisle-to-bell sightline clear", WestClear);

        var phone = Object.FindAnyObjectByType<PhoneInteractable>();
        Expect("phone alive and untouched", phone && phone.IsSpawned &&
            phone.transform.position.z is >= -1.45f and <= -0.90f);

        var sink = Object.FindObjectsByType<SinkOverflow>(FindObjectsSortMode.None)
            .FirstOrDefault(s => s && s.GameGoal == GameGoal.OverflowSinkKitchen);
        var bathSink = RootFirst("bathroom_sink_2")?.GetComponent<SinkOverflow>();
        Expect("kitchen sink and gas leak alive", sink && sink.IsSpawned &&
            Object.FindAnyObjectByType<GasLeakGoal>() is GasLeakGoal gas && gas.IsSpawned);
        Expect("bathroom sink shifted north and spawned", bathSink && bathSink.IsSpawned &&
            Near(bathSink.transform.position, new Vector3(6.557f, 1.268f, -11.898f)));

        var lightSwitch = RootNear("LightSwitch", NativeOpenKitchen.SwitchTarget)?.GetComponent<LightSwitchInteractable>();
        Expect("light switch alive on east pier", lightSwitch && lightSwitch.IsSpawned &&
            Near(lightSwitch.transform.position, NativeOpenKitchen.SwitchTarget));

        var shelf = RootFirst("stellingkast (8)");
        Expect("stellingkast (8) centered in south alley", shelf &&
            Near(shelf.position, new Vector3(4f, 0.353f, -16f)));

        // 鼠可钻过岛底与架底。
        bool UnderBlocked(Vector3 a, Vector3 b, Transform target) =>
            Physics.OverlapCapsule(a, b, 0.09f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                .Any(c => c.transform.IsChildOf(target));
        Expect("rat fits under rotated island", island &&
            !UnderBlocked(new Vector3(-2.7f, 0.115f, -2.5f), new Vector3(-1.3f, 0.115f, -2.5f), island));
        Expect("rat fits under alley shelf", shelf &&
            !UnderBlocked(new Vector3(3.3f, 0.115f, -16f), new Vector3(4.7f, 0.115f, -16f), shelf));

        // 东侧旧管触发盒与两副网罩已关闭碰撞，但保留网络根。
        var eastRegion = roots.Where(o => o && o.name == "InPipeRegion" &&
                o.transform.position.x > 0f && o.transform.position.z < -12f)
            .OrderBy(o => (o.transform.position - new Vector3(3.99f, 0.36f, -16.08f)).sqrMagnitude)
            .FirstOrDefault();
        Expect("east pipe trigger disabled", eastRegion &&
            eastRegion.TryGetComponent<BoxCollider>(out var regionBox) && !regionBox.enabled);
        foreach (var roosterName in new[] { "RoosterInteractable", "RoosterInteractable (1)" })
        {
            var r = RootFirst(roosterName)?.GetComponent<RemoveRoosterInteractable>();
            Expect($"{roosterName} alive with colliders off", r && r.IsSpawned &&
                r.GetComponentsInChildren<Collider>(true).All(c => !c.enabled));
        }

        // 小地图叠加层已绘制。
        var map = roots.FirstOrDefault(o => o && o.name == "Minimap" && o.transform.Find("Quad"))?.transform;
        Expect("floor plan layer active", map && map.Find("RatLab · Floor plan") &&
            map.Find("Quad")?.GetComponent<MeshFilter>()?.sharedMesh?.name == "RatLab · Floor plan");
    }

    // 南巷跨过 x=4 时，原版烘焙数据会把储藏室隐藏。两处都从门外瞄准原货架前半部，
    // 避开近处右侧的架脚。已移到巷内的 8 号架不能证明门内仍有画面。
    private static IEnumerator OpenKitchenStorageView(RatController rat)
    {
        var racks = new[] { 2, 6, 9 }.Select(i => GameObject.Find($"/stellingkast ({i})")).ToArray();
        var bulb = GameObject.Find("/Lamp (6)/Sphere")?.GetComponent<MeshRenderer>();
        if (!bulb || racks.Any(r => !r))
        {
            Check("openkitchen original storage racks and lamp present", false);
            yield break;
        }
        var fixtures = racks.SelectMany(r => r.GetComponentsInChildren<MeshRenderer>(true)).Append(bulb).ToArray();
        var target = new Vector3(-1.77f, 1.32f, -19.68f);
        IEnumerator View(string id, float x, float turn = 0)
        {
            if (turn != 0)
                rat.FirstPersonCameraPosition.Rotate(Vector3.up, turn, Space.World);
            yield return ReorderView(id, rat);
            var camera = GameCamera.instance.Cam.transform;
            var eye = camera.position;
            Check(id + " mouse looks through the open storage entrance from the alley",
                Mathf.Abs(eye.x - x) < .2f && eye.z is > -18 and < -16 && rat.CharacterController.isGrounded &&
                Mathf.Abs(Vector3.Angle(camera.forward, target - eye) - turn) < 3);
            Check(id + " original racks and lamp stay enabled", fixtures.All(m =>
                m && m.enabled && !m.forceRenderingOff && m.gameObject.activeInHierarchy));
            ReorderVisible(id, racks[0].transform);
        }
        foreach (float x in new[] { 3.8f, 4.2f })
        {
            var start = new Vector3(x, 0, -17.22f);
            ReorderPosition(rat, start, target - start);
            yield return Delay(.28f);
            rat.FirstPersonCameraPosition.LookAt(target);
            yield return View(x < 4 ? "storage-near" : "storage-far", x);
        }
        yield return View("storage-turn", 4.2f, 22);
    }

    private static IEnumerator OpenKitchenPreviews(ChefController chef)
    {
        IEnumerator Shoot(string name, Vector3 feet, Vector3 lookAt)
        {
            ReorderPosition(chef, feet, lookAt - feet);
            yield return Delay(.35f);
            Exercises.AimAtPrint(lookAt);
            yield return Delay(.28f);
            Room.Trace($"OpenKitchen preview {name} eye={chef.GetCameraPosition():F3} target={lookAt:F3}");
            Snapshot(name, width: 1600, height: 900);
        }

        // 北拱主视角：展示无接缝 Cube.320 拱门、台面 L 形屏风遮住西侧服务铃、保留东北礼物传菜口。
        yield return Shoot("openkitchen-arch-hero", new Vector3(-2f, 0f, 5.95f), new Vector3(-1.9f, 1.30f, -2.5f));
        // 厨师西侧视角：服务铃在岛西边一览无余，屏风两翼与双拱门同时入镜。
        yield return Shoot("openkitchen-chef-sightline", new Vector3(-3.35f, 0f, -4.75f), new Vector3(0.4f, 1.25f, -0.8f));
        yield return Shoot("openkitchen-south-alley", new Vector3(2.35f, 0f, -18f), new Vector3(5.4f, 1.30f, -14.8f));
    }

    private static IEnumerator OpenKitchenRatGatePreviews(RatController rat)
    {
        IEnumerator ShootRat(string name, Vector3 feet, Vector3 lookAt)
        {
            ReorderPosition(rat, feet, lookAt - feet);
            yield return Delay(.28f);
            rat.FirstPersonCameraPosition.LookAt(lookAt);
            yield return Delay(.22f);
            var camera = GameCamera.instance;
            if (camera.HasThunderLight || camera.ThunderT > 0)
            {
                float until = Time.unscaledTime + Mathf.Max(1f, camera.TotalThunderDuration + .35f);
                while ((camera.HasThunderLight || camera.ThunderT > 0) && Time.unscaledTime < until)
                    yield return null;
                yield return Delay(.25f);
            }
            Room.Trace($"OpenKitchen preview {name} eye={rat.FirstPersonCameraPosition.position:F3} target={lookAt:F3}");
            Snapshot(name, width: 1600, height: 900);
        }

        // 分别从鼠眼高度检查东门踢脚线和洗手间门套接缝。
        yield return ShootRat("openkitchen-east-gate-rat", new Vector3(7.35f, 0f, -13.45f), new Vector3(6.00f, 0.16f, -13.45f));
        yield return ShootRat("openkitchen-doorway11-rat", new Vector3(7.00f, 0f, -15.60f), new Vector3(7.00f, 0.45f, -14.80f));
    }

    private static void OpenKitchenRestored()
    {
        var bell = Object.FindAnyObjectByType<BellInteractable>();
        var sink = GameObject.Find("bathroom_sink_2");
        var shelf = GameObject.Find("stellingkast (8)");
        Check("openkitchen restores the bell, sink and shelf", bell && bell.IsSpawned &&
            LayoutDrills.Flat(bell.transform.position - new Vector3(-1.429f, 0, 2.898f)).magnitude < .02f &&
            sink && Near(sink.transform.position, new Vector3(6.557f, 1.268f, -12.548f)) &&
            shelf && Near(shelf.transform.position, new Vector3(1.31f, .353f, -17.98f)));
        foreach (string name in new[] { "WorkingDoor (5)", "WorkingDoor (6)" })
        {
            var door = GameObject.Find(name);
            var interaction = door ? door.GetComponentInChildren<BigRotatingDoorInteractable>(true) : null;
            Check($"openkitchen restores {name}", interaction && interaction.IsSpawned &&
                door.GetComponentsInChildren<Collider>().Any(c => c.enabled && !c.isTrigger));
        }
    }
}
