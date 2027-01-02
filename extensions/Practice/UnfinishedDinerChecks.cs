using System.Collections;
using System.Linq;
using HarmonyLib;
using RatLab.Rooms;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.SceneManagement;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    // 原图厨房墙洞 x=1.80～2.20，背柜洞 x=2.26～3.26。两洞轴线差 1 cm，各取两端和中段。
    private static readonly Vector3 KitchenTunnel = new(1.98f, .124f, -10.60f), BarTunnel = new(2.75f, .124f, -10.61f);
    private static readonly Vector3[] UnfinishedTunnelPoints =
    {
        new(1.86f, KitchenTunnel.y, KitchenTunnel.z), KitchenTunnel, new(2.14f, KitchenTunnel.y, KitchenTunnel.z),
        new(2.36f, BarTunnel.y, BarTunnel.z), BarTunnel, new(3.16f, BarTunnel.y, BarTunnel.z)
    };

    // 没画完的餐厅：两种状态都用真身试。白的那半老鼠直着穿过家具，厨师照样被挡，厨师的手够得到桌子底下的老鼠。
    private static IEnumerator CheckUnfinishedDiner()
    {
        var chef = Exercises.Chef;
        var rat = Exercises.Mice[0];
        var grip = rat ? rat.GetComponentInChildren<RatPickupInteractable>() : null;
        var root = SceneManager.GetActiveScene().GetRootGameObjects().FirstOrDefault(o => o && o.name == NativeUnfinishedDiner.RootName);
        Check("unfinished live chef, rat and map root", chef && rat && grip && root && NativeUnfinishedDiner.Active &&
            NativeReorder.WithUnfinishedDiner);
        if (!chef || !rat || !grip || !root)
            yield break;
        static Vector3 P(float x, float z) => new(x, 0f, z);
        // 自检自己拨表，免得走到一半地图自己对调。
        NativeUnfinishedDiner.Seek(0, true);
        yield return Delay(.2f);

        // 西半边：吧台、圆凳、三张圆桌。东半边：长桌、高脚桌、两张四人桌。开局东半边白。
        var crack = root.transform.Find(NativeUnfinishedDiner.CrackName);
        var twins = Object.FindObjectsByType<Collider>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .Where(c => c.name == NativeUnfinishedDiner.TwinName).ToArray();
        Check("unfinished has furniture on both sides, a glowing crack and one twin per collider",
            NativeUnfinishedDiner.Count(false) >= 20 && NativeUnfinishedDiner.Count(true) >= 20 && crack &&
            crack.GetComponent<MeshFilter>().sharedMesh.vertexCount >= 4 * (NativeUnfinishedDiner.Crack.Length - 1) &&
            !crack.GetComponent<Collider>() && twins.Length >= 150 && twins.All(t => t.gameObject.layer == 2) &&
            NativeUnfinishedDiner.Half == 0 && NativeUnfinishedDiner.EastWhite);
        Room.Trace($"Unfinished west={NativeUnfinishedDiner.Count(false)} east={NativeUnfinishedDiner.Count(true)} twins={twins.Length}");
        UnfinishedStretch(root.transform);
        UnfinishedClay(chef, rat);
        yield return UnfinishedSeen();
        Rigidbody[] OnTables() => Object.FindObjectsByType<Rigidbody>(FindObjectsSortMode.None)
            .Where(b => !b.isKinematic && b.position.y > 1f && b.position.x > 2.2f && b.position.z > -10.8f && b.position.z < 8.6f &&
                !b.GetComponentInParent<PlayerController>() &&
                LayoutDrills.Flat(b.position - rat.CharacterController.bounds.center).magnitude > .6f).ToArray();
        int kept = 0;

        // 状态一：东半边白，西半边实。
        if (GameManager.instance.GetControlledPlayerController() != rat)
            ReorderLab.SwitchSide();
        yield return Delay(.25f);
        UnfinishedKitchenWall(rat, "painted");
        // 只调用原版清除碎屑的完成动作，不跳过任何墙的碰撞。这里不测按住交互键的过程。
        var debris = GameObject.Find("Debris (1)")?.GetComponent<ClearDebrisInteractable>();
        if (debris && debris.IsSpawned)
        {
            debris.CompleteStatusInteraction(rat);
            yield return Delay(.2f);
            Check("unfinished clears only the loose debris in the bar hole", !debris || !debris.gameObject.activeInHierarchy);
        }
        yield return UnfinishedTunnelWalk(rat, "painted");
        yield return ReorderWalk("unfinished-rat-through-white-high-table", rat, new[] { P(13.30f, 5.03f), P(15.15f, 5.03f) }, null,
            oneWay: true);
        yield return UnfinishedPush(rat, P(6.75f, -9.30f), Vector3.left, 75);
        Check("unfinished rat is stopped by the painted bar", rat.CharacterController.bounds.center.x > 6.2f);

        ReorderLab.SwitchSide();
        yield return Delay(.25f);
        var table = new Vector3(5.663f, 0f, -.632f);
        var edge = P(3.35f, .25f);
        yield return UnfinishedPush(chef, edge, table - edge, 90, watch: table);
        Check("unfinished chef is stopped by the painted round table", _unfinishedClosest > 1.25f);
        yield return UnfinishedReach(chef, rat, grip, false, "painted");

        // 西半边变白，桌上的食物和盘子留在桌面上。
        var items = OnTables();
        NativeUnfinishedDiner.Seek(NativeUnfinishedDiner.Swap(0) + 1, true);
        yield return Delay(1.2f);
        Check("unfinished swaps to the second state", NativeUnfinishedDiner.Half == 1 && !NativeUnfinishedDiner.EastWhite);
        Check("unfinished food and plates stay on the tables that turned white", items.Length > 0 &&
            items.All(b => b && b.position.y > 1f));
        kept += items.Length;

        // 状态二：西半边白，东半边实。
        UnfinishedClay(chef, rat);
        yield return UnfinishedPush(chef, edge, table - edge, 90, watch: table);
        Check("unfinished chef is still stopped by the white round table", _unfinishedClosest > 1.25f);
        Room.Trace($"Unfinished chef closest to the white table centre {_unfinishedClosest:F2} m");
        yield return UnfinishedReach(chef, rat, grip, true, "white");

        ReorderLab.SwitchSide();
        yield return Delay(.25f);
        yield return ReorderWalk("unfinished-rat-through-white-bar", rat, new[] { P(6.75f, -9.30f), P(4.30f, -9.30f) }, null,
            oneWay: true);
        UnfinishedKitchenWall(rat, "white");
        yield return UnfinishedTunnelWalk(rat, "white");
        yield return UnfinishedPush(rat, P(13.30f, 5.03f), Vector3.right, 75);
        Check("unfinished rat is stopped by the painted high table", rat.CharacterController.bounds.center.x < 14.2f);

        // 老鼠停在白吧台里等到对调：吧台先留着白，厨师的手照样够得到；老鼠不卡住，走出来以后吧台才变实，重新挡它。
        ReorderPosition(rat, P(5.90f, -9.75f), Vector3.right);
        yield return Delay(.4f);
        items = OnTables();
        NativeUnfinishedDiner.Seek(NativeUnfinishedDiner.Swap(1) + 1, true);
        yield return Delay(.5f);
        Check("unfinished swaps back to the first state", NativeUnfinishedDiner.Half == 2 && NativeUnfinishedDiner.EastWhite);
        ReorderLab.SwitchSide();
        yield return Delay(.25f);
        yield return UnfinishedReach(chef, rat, grip, true, "occupied");
        ReorderLab.SwitchSide();
        yield return Delay(.25f);
        yield return UnfinishedPush(rat, rat.CharacterController.bounds.center - Vector3.up * rat.CharacterController.bounds.extents.y,
            Vector3.right, 110, false);
        Check("unfinished rat inside the bar walks out after the swap", rat.CharacterController.bounds.center.x > 6.45f &&
            !rat.IsStunnedOrDead());
        yield return Delay(.3f);
        yield return UnfinishedPush(rat, P(6.75f, -9.30f), Vector3.left, 75);
        Check("unfinished bar stops the rat again once it has left", rat.CharacterController.bounds.center.x > 6.2f);

        Check("unfinished food and plates stay on the tables that turned solid again", items.Length > 0 &&
            items.All(b => b && b.position.y > 1f));
        Room.Trace($"Unfinished items on tables={kept + items.Length}");

        yield return UnfinishedCarry(rat);
        yield return UnfinishedTops(rat);

        // 换边时刻只由房主时钟算出：相邻两次隔 18～32 秒，长短不一，平均约 25 秒。对调过几次跟着时刻走。
        var swaps = Enumerable.Range(0, 401).Select(n => NativeUnfinishedDiner.Swap(n)).ToArray();
        var gaps = Enumerable.Range(0, 400).Select(n => swaps[n + 1] - swaps[n]).ToArray();
        Room.Trace($"Unfinished swaps first={swaps[0]:F2},{swaps[1]:F2},{swaps[2]:F2},{swaps[3]:F2} gap={gaps.Min():F2}..{gaps.Max():F2} mean={gaps.Average():F2}");
        Check("unfinished halves swap 18 to 32 seconds apart, unevenly, 25 on average", gaps.Min() >= NativeUnfinishedDiner.MinHalf &&
            gaps.Max() <= NativeUnfinishedDiner.MaxHalf && gaps.Max() - gaps.Min() > 8 && System.Math.Abs(gaps.Average() - 25) < .1 &&
            Enumerable.Range(0, 400).All(n => NativeUnfinishedDiner.HalfAt(swaps[n] - .001) == n && NativeUnfinishedDiner.HalfAt(swaps[n]) == n + 1));

        // 换之前 2 秒预告：裂缝变亮，响原版书柜挪动的声音，对调那一刻停。表放开自己走。
        NativeUnfinishedDiner.Seek(NativeUnfinishedDiner.Swap(2) - NativeUnfinishedDiner.Warning - .6f, false);
        yield return Delay(.2f);
        bool quiet = !NativeUnfinishedDiner.Warned && !NativeUnfinishedDiner.Rumbling;
        yield return Delay(1f);
        Check("unfinished warns two seconds before the swap with the bookcase rumble", quiet && NativeUnfinishedDiner.Warned &&
            NativeUnfinishedDiner.Rumbling && NativeUnfinishedDiner.Half == 2);
        yield return Delay(1.8f);
        Check("unfinished rumble stops at the swap", NativeUnfinishedDiner.Half == 3 && !NativeUnfinishedDiner.Rumbling);
        NativeUnfinishedDiner.Seek(NativeUnfinishedDiner.Swap(1) + 1, true);
        yield return ReorderBookView("unfinished");
        Room.Trace($"UNFINISHED CHECKS COMPLETE failures={_failed}");
    }

    private static IEnumerator UnfinishedTunnelWalk(RatController rat, string phase)
    {
        // 沿两条轴线的中间往返，只在吧台外定位一次。ReorderWalk 逐步查落脚、离地和瞬移。
        float z = (KitchenTunnel.z + BarTunnel.z) / 2;
        yield return ReorderWalk($"unfinished-{phase}-bar-kitchen", rat,
            new[] { new Vector3(3.6f, 0f, z), new Vector3(1.45f, 0f, z) }, null);

        // 两段之间原本就有 6 cm 缝，射线会漏过去，另用真鼠试。保持按键时记录最远偏移，不能穿墙后又被推回。
        var seam = new Vector3(2.23f, BarTunnel.y, z);
        var body = rat.CharacterController;
        foreach (var at in UnfinishedTunnelPoints.Append(seam))
            foreach (var direction in new[] { Vector3.forward, Vector3.back })
            {
                var start = new Vector3(at.x, 0f, at.z);
                yield return UnfinishedPush(rat, start, direction, 30, watch: at);
                string side = direction.z > 0 ? "north" : "south";
                Check($"unfinished {phase} tunnel stops {side} push from {at:F3}, farthest={_unfinishedFarthest:F3} actual={body.bounds.center:F3}",
                    rat.IsControlled && rat.CanControlCharacter() && !rat.IsStuck && body.isGrounded &&
                    _unfinishedFarthest < body.radius && LayoutDrills.Flat(body.bounds.center - at).magnitude < body.radius);
                if (at == BarTunnel || at == KitchenTunnel)
                {
                    var camera = GameCamera.instance.Cam;
                    string view = $"unfinished-{phase}-{(at == BarTunnel ? "bar" : "kitchen")}-{side}";
                    Room.Trace($"{view} eye={camera.transform.position:F3} facing={camera.transform.forward:F3} near={camera.nearClipPlane:F3}");
                    Snapshot(view, width: 640, height: 360);
                }
            }
    }

    // 从吧台向厨房看，鼠洞与门之间有两段原墙。贴墙背柜的底座也是鼠道的一部分，不能把它和前柜一起穿掉。
    private static void UnfinishedKitchenWall(RatController rat, string phase)
    {
        var body = rat.CharacterController;
        var plinth = GameObject.Find("new_bar")?.transform.Find("Plane.154/Plane.155")?.GetComponent<Collider>();
        // 能挡住鼠身的底座也必须挡住视线。只查射线会漏掉墙面跟着白家具换成半透明材质的情况。
        var wallPaint = plinth ? plinth.GetComponent<MeshRenderer>() : null;
        if (wallPaint)
            foreach (var look in wallPaint.sharedMaterials)
                Room.Trace($"Unfinished {phase} bar tunnel {wallPaint.name} material={look.name} " +
                    $"surface={look.GetFloat("_SurfaceType")} alpha={look.GetColor("_BaseColor").a:F2} queue={look.renderQueue}");
        Check($"unfinished {phase} bar tunnel keeps opaque walls", wallPaint && wallPaint.sharedMaterials.Length > 0 &&
            wallPaint.sharedMaterials.All(look => look.GetFloat("_SurfaceType") == 0 &&
                look.renderQueue <= (int)UnityEngine.Rendering.RenderQueue.GeometryLast));
        bool Solid(Collider c) => !Physics.GetIgnoreLayerCollision(body.gameObject.layer, c.gameObject.layer) &&
            !Physics.GetIgnoreCollision(body, c);
        foreach (var at in UnfinishedTunnelPoints)
            foreach (var direction in new[] { Vector3.forward, Vector3.back, Vector3.up })
            {
                bool Wall(Collider c) => at.x > 2.2f ? c == plinth : c.transform.root.name is
                    "wall_with_rathole (2)" or "corner_90_degrees_with_rathole (2)";
                Check($"unfinished {phase} tunnel at {at:F3} blocks {direction}",
                    Physics.RaycastAll(at, direction, .14f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                        .Any(hit => Wall(hit.collider) && Solid(hit.collider) && hit.distance > .095f));
            }
        foreach (var (z, wall) in new[] { (-8f, "wall (24)"), (-6f, "wall (32)") })
        {
            var hits = Physics.RaycastAll(new Vector3(4f, .124f, z), Vector3.left, 2.4f, ~0, QueryTriggerInteraction.Ignore);
            Check($"unfinished {phase} plinth and kitchen wall both block the rat at z={z}",
                hits.Any(h => h.collider == plinth && Mathf.Abs(h.point.x - 3.26f) < .02f && Solid(h.collider)) &&
                hits.Any(h => h.collider.transform.root.name == wall && Mathf.Abs(h.point.x - 2.2f) < .02f && Solid(h.collider)));
        }
        // 原洞口可有待咬掉的碎屑，厨房门也可能关着。只查有没有额外的固定障碍封路。
        bool Clear(Vector3 at, Vector3 half, string allowed) => !Physics.OverlapBox(at, half, Quaternion.identity,
            ~0, QueryTriggerInteraction.Ignore).Any(c => c.transform.root.name != allowed && !c.attachedRigidbody &&
                !c.GetComponentInParent<PlayerController>() && Solid(c));
        Check($"unfinished {phase} keeps the bar rat hole open behind its debris",
            Clear(BarTunnel, new Vector3(1.1f, .06f, .055f), "Debris (1)"));
        Check($"unfinished {phase} keeps the kitchen doorway clear of fixed walls",
            Clear(new Vector3(2f, 1.25f, -4f), new Vector3(.28f, 1.15f, .4f), "WorkingDoor (5)"));
    }

    // 画好的那半三处拉歪：阶梯凳 0.60、1.20、1.78 米，瞭望椅座面 1.80 米，南门框只歪外观。
    private static void UnfinishedStretch(Transform root)
    {
        // 白的那半原碰撞体是关着的，量不出高度。量外观。
        static float Top(string name, float x, float z)
        {
            var item = UnfinishedFind(name, x, z);
            return item ? item.GetComponentsInChildren<MeshRenderer>().Max(r => r.bounds.max.y) : -1f;
        }
        float low = Top("kruk_round (4)", 6.96f, -5.32f), mid = Top("kruk_round (3)", 6.96f, -6.22f),
            high = Top("kruk_round", 6.96f, -7.12f);
        // 瞭望椅的座面和靠背是一个网格，从座面正上方往下打一条线量。白的那半碰撞在第 2 层的替身上。
        var legs = UnfinishedFind("stoel_thick (14)", 14.80f, -3.75f)?.Find("Cube.591")?.GetComponent<Renderer>();
        float seat = legs && Physics.Raycast(new Vector3(legs.bounds.center.x, 2.6f, legs.bounds.center.z), Vector3.down,
            out var sit, 3f, 1 | 1 << 2) ? sit.point.y : -1f;
        var frame = UnfinishedFind("WorkingDoor", 9f, -10.983f)?.Find("doorframe")?.GetComponent<MeshRenderer>();
        var crooked = root.Find(NativeUnfinishedDiner.FrameName);
        Room.Trace($"Unfinished stools={low:F3},{mid:F3},{high:F3} seat={seat:F3}");
        Check("unfinished stools form steps of at most 0.7 m and no foothold is above 1.8 m",
            Mathf.Abs(low - .60f) < .03f && Mathf.Abs(mid - 1.20f) < .03f && Mathf.Abs(high - 1.78f) < .03f &&
            Mathf.Abs(seat - 1.80f) < .03f);
        Check("unfinished south door frame only looks crooked", frame && !frame.enabled && crooked &&
            !crooked.GetComponent<Collider>() && Quaternion.Angle(crooked.rotation, frame.transform.rotation) is > 3.5f and < 4.5f &&
            frame.GetComponent<Collider>().enabled);
    }

    // 厨师站在圆桌边，老鼠在桌面底下。有颜色时桌面挡着手，变白以后伸手就够得到。
    private static IEnumerator UnfinishedReach(ChefController chef, RatController rat, RatPickupInteractable grip, bool reachable,
        string state)
    {
        // 厨师贴着吧台柜台的东面站，老鼠在柜台里面。从眼睛到老鼠的连线要穿过柜台的面板。
        ReorderPosition(chef, new Vector3(6.72f, 0f, -9.75f), Vector3.left);
        rat.TeleportTo(new Vector3(5.90f, .125f, -9.75f), Quaternion.identity);
        Physics.SyncTransforms();
        yield return Delay(.45f);
        var target = rat.CharacterController.bounds.center;
        Exercises.AimAtPrint(target);
        yield return Delay(.35f);
        bool offered = grip.CanBeInteractedBy(chef) && chef.PossibleInteractables.Contains(grip);
        var eye = chef.GetCameraPosition();
        float reach = Vector3.Distance(eye, target);
        var first = Physics.RaycastAll(eye, target - eye, reach).OrderBy(h => h.distance).FirstOrDefault().collider;
        Room.Trace($"Unfinished reach {state} offered={offered} distance={reach:F2} max={chef.MaxGrabDistance:F2} " +
            $"first={(first ? first.name : "-")} native={string.Join(",", chef.PossibleInteractables.Select(x => x.GetType().Name))}");
        Check($"unfinished chef {(reachable ? "can pick" : "cannot pick")} a rat inside the {state} bar",
            reach < chef.MaxGrabDistance && offered == reachable);
    }

    // 白模只盖白的那半，边跟着裂缝走；玩家、物品和任务机关不收白模，地板和天花板收。
    private static void UnfinishedClay(ChefController chef, RatController rat)
    {
        bool east = NativeUnfinishedDiner.EastWhite;
        var boxes = Object.FindObjectsByType<DecalProjector>(FindObjectsSortMode.None)
            .Where(box => box.name == NativeUnfinishedDiner.ClayName).ToArray();
        var strips = boxes.Where(box => box.size.y < .5f).ToArray();
        bool Hugs(DecalProjector strip)
        {
            var at = strip.transform.position;
            float crack = NativeUnfinishedDiner.CrackX(at.z);
            return at.x > crack == east && Mathf.Abs(at.x + (east ? -.5f : .5f) * strip.size.x - crack) < .001f;
        }
        string side = east ? "east" : "west";
        Check($"unfinished clay covers only the {side} half and its edge follows the crack",
            strips.Length >= 200 && boxes.Length - strips.Length == (east ? 2 : 3) && strips.All(Hugs));
        const uint bit = 1u << NativeUnfinishedDiner.ClayLayer;
        bool Clay(Component item) => item.GetComponentsInChildren<Renderer>().Any(paint => (paint.renderingLayerMask & bit) != 0);
        var floors = UnfinishedFloors();
        Room.Trace($"Unfinished floors={floors.Length} clay={floors.Count(floor => (floor.renderingLayerMask & bit) != 0)} " +
            $"shut={floors.Count(floor => floor.sharedMaterials.Any(look => look.IsKeywordEnabled("_DISABLE_DECALS")))}");
        Check($"unfinished floor and ceiling take the clay with the {side} half white", floors.Length >= 30 && floors.All(floor =>
            (floor.renderingLayerMask & bit) != 0 && floor.sharedMaterials.All(look => !look.IsKeywordEnabled("_DISABLE_DECALS"))));
        var hearth = GameObject.Find("Hearth");
        var kept = new[] { "Outlet", "Safe", "PhoneInteractable", "TAP", "TeleportTube", "RatCage" };
        Check($"unfinished players, items, doors and task objects keep their colours with the {side} half white", !Clay(chef) && !Clay(rat) &&
            Object.FindObjectsByType<Rigidbody>(FindObjectsSortMode.None).All(body => !Clay(body)) &&
            Object.FindObjectsByType<Interactable>(FindObjectsSortMode.None).All(action => action is RatEnterable || !Clay(action)) &&
            Object.FindObjectsByType<NetworkObject>(FindObjectsSortMode.None)
                .Where(item => kept.Any(name => item.transform.root.name.StartsWith(name, System.StringComparison.Ordinal))).All(item => !Clay(item)));
        // 能躲的箱子和纸箱垛和别的摆件一样变灰白。能钻的碗是拿得动的物品，留原色。
        var hall = new Bounds(new Vector3(9f, 2f, -1f), new Vector3(13.6f, 4f, 19.6f));
        var hides = Object.FindObjectsByType<RatEnterable>(FindObjectsSortMode.None).Cast<Component>()
            .Concat(Object.FindObjectsByType<HideInObject>(FindObjectsSortMode.None))
            .Where(box => !box.GetComponentInParent<Rigidbody>() && box.gameObject.layer == 0 &&
                box.GetComponentsInChildren<MeshRenderer>().Any(paint => hall.Contains(paint.bounds.center))).ToArray();
        Room.Trace($"Unfinished hideouts={hides.Length} clay={hides.Count(Clay)} " +
            string.Join(" ", hides.Select(box => $"{box.name}@{box.transform.position:F1}:{box.gameObject.layer}:{(Clay(box) ? "clay" : "plain")}")));
        Check($"unfinished hide boxes and crate stacks take the clay with the {side} half white", hides.Length > 0 && hides.All(Clay));
        Check($"unfinished hearth body and chimney take the clay with the {side} half white", hearth &&
            hearth.GetComponentsInChildren<MeshRenderer>().Count(part => (part.renderingLayerMask & bit) != 0) >= 5 &&
            hearth.GetComponentsInChildren<Interactable>().Length > 0);
    }

    // 垫光只照布景。白的那半最暗的角落里，老鼠和鼠夹不能跟地板一个颜色。有它、没它各拍一张，数变了的像素。
    private static IEnumerator UnfinishedSeen()
    {
        var spot = new Vector3(11f, 0f, -.5f);
        var mouse = Exercises.Mice[1];
        var trap = Object.FindObjectsByType<Mousetrap>(FindObjectsSortMode.None).First(t => t.Pickup).Pickup.transform;
        var cam = GameCamera.instance;
        foreach (var (name, thing) in new[] { ("rat", mouse.RatAnimation.transform), ("mousetrap", trap) })
        {
            var home = new Pose(thing == trap ? trap.position : mouse.CharacterController.transform.position, trap.rotation);
            if (thing == trap)
                trap.position = spot;
            else
                mouse.TeleportTo(spot + Vector3.up * .11f, Quaternion.LookRotation(Vector3.right));
            yield return Delay(.5f);
            var parts = thing.GetComponentsInChildren<Renderer>().Where(part => part.enabled).ToArray();
            cam.enabled = false;
            cam.Cam.transform.SetPositionAndRotation(spot + new Vector3(0f, 1.1f, -.5f), Quaternion.LookRotation(new Vector3(0f, -1f, .5f)));
            var with = Snapshot($"unfinished-{name}-with", true, 480, 270);
            foreach (var part in parts)
                part.forceRenderingOff = true;
            var without = Snapshot($"unfinished-{name}-without", true, 480, 270);
            foreach (var part in parts)
                part.forceRenderingOff = false;
            cam.enabled = true;
            if (thing == trap)
                trap.SetPositionAndRotation(home.position, home.rotation);
            else
                mouse.TeleportTo(home.position, Quaternion.identity);
            // 只数画面正中那三分之一，底下全是地板。外圈有半透明的家具，边缘每帧都在抖。
            int seen = with.Where((p, i) => i % 480 is >= 160 and < 320 && i / 480 is >= 90 and < 180 && Mathf.Abs(p.g - without[i].g) > 15).Count();
            Check($"unfinished {name} stands out from the dark white floor, {seen} pixels", seen > 400);
        }
    }

    // 大堂里带地板和天花板的那些格子，普通主题里量到 39 块。
    private static MeshRenderer[] UnfinishedFloors() => Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None)
        .Where(paint => paint.bounds.center.x is > 2.2f and < 15.9f && paint.bounds.center.z is > -11f and < 8.9f &&
            paint.sharedMaterials.Any(look => look && look.name.EndsWith("FloorPlanks", System.StringComparison.Ordinal))).ToArray();

    private static float _unfinishedClosest, _unfinishedFarthest;
    // 叼着的东西离嘴最远落后了多少。原版落后满 1 米才把它瞬移回来。
    private static float _unfinishedLag;

    // 叼着东西穿白家具：东西跟着嘴走。在家具肚子里松口，东西不留在里面；在桌子底下松口，照常掉在地上。死鼠不占着家具。
    private static IEnumerator UnfinishedCarry(RatController rat)
    {
        static Vector3 P(float x, float z) => new(x, 0f, z);
        var cheese = Object.FindObjectsByType<PickUpInteractable>(FindObjectsSortMode.None).FirstOrDefault(item =>
            item.IsSpawned && item.ItemId == "cheese" && !item.HeldBy && item.HoldableByRat && item.GetComponent<Rigidbody>());
        Check("unfinished has a loose cheese to carry", cheese);
        if (!cheese)
            yield break;
        var body = cheese.GetComponent<Rigidbody>();
        var inBar = P(5.90f, -9.75f);
        float Lag() => Vector3.Distance(body.position, rat.GetItemPosition());
        float X() => rat.CharacterController.bounds.center.x;
        bool White(Vector3 point) => Object.FindObjectsByType<Collider>(FindObjectsSortMode.None)
            .Any(twin => twin.name == NativeUnfinishedDiner.TwinName && twin.bounds.Contains(point + Vector3.up * .3f));
        if (GameManager.instance.GetControlledPlayerController() != rat)
            ReorderLab.SwitchSide();
        yield return Delay(.25f);

        // 西半边白：叼着奶酪直穿吧台。
        NativeUnfinishedDiner.Seek(NativeUnfinishedDiner.Swap(0) + 1, true);
        ReorderPosition(rat, P(6.75f, -9.30f), Vector3.left);
        yield return Delay(.5f);
        cheese.StartInteract(rat);
        yield return Delay(.6f);
        float rest = Lag();
        Check("unfinished rat picks up the cheese", rat.HeldObject == cheese);
        yield return UnfinishedPush(rat, P(6.75f, -9.30f), Vector3.left, 150, carried: body);
        Room.Trace($"Unfinished carry bar rest={rest:F2} lag={_unfinishedLag:F2} x={X():F2} held={rat.HeldObject == cheese}");
        Check("unfinished cheese stays in the mouth through the white bar", rat.HeldObject == cheese && X() < 4.9f &&
            _unfinishedLag < rest + .35f);

        // 在吧台肚子里松口，再从里面叼起来。
        ReorderPosition(rat, inBar, Vector3.right);
        yield return Delay(.5f);
        cheese.Drop(rat);
        yield return Delay(1.2f);
        Room.Trace($"Unfinished drop in bar at={body.position:F2} speed={body.linearVelocity.magnitude:F2} held={(bool)cheese.HeldBy}");
        Check("unfinished cheese dropped inside the white bar ends on the counter", !rat.HeldObject && body.position.y > .8f &&
            LayoutDrills.Flat(body.position - inBar).magnitude < .8f);
        cheese.StartInteract(rat);
        yield return Delay(.7f);
        Room.Trace($"Unfinished pick in bar lag={Lag():F2} held={rat.HeldObject == cheese}");
        Check("unfinished rat inside the white bar pulls the cheese to its mouth", rat.HeldObject == cheese && Lag() < rest + .15f);

        // 叼着奶酪站在吧台里等到对调：吧台先留着白，奶酪还在嘴里；走出来以后吧台才变实。
        NativeUnfinishedDiner.Seek(NativeUnfinishedDiner.Swap(1) + 1, true);
        yield return Delay(.6f);
        Check("unfinished bar stays white around a carrying rat", White(inBar) && rat.HeldObject == cheese && Lag() < rest + .15f);
        yield return UnfinishedPush(rat, rat.CharacterController.bounds.center - Vector3.up * rat.CharacterController.bounds.extents.y,
            Vector3.right, 110, false, carried: body);
        yield return Delay(.4f);
        Room.Trace($"Unfinished carry out lag={_unfinishedLag:F2} x={X():F2} white={White(inBar)}");
        Check("unfinished rat carries the cheese out and the bar turns solid behind it", X() > 6.45f &&
            rat.HeldObject == cheese && _unfinishedLag < rest + .35f && !White(inBar));

        // 东半边白：穿高脚桌和椅子。在桌子底下松口，奶酪掉在地上，不上桌面。
        yield return UnfinishedPush(rat, P(13.30f, 5.03f), Vector3.right, 140, carried: body);
        Room.Trace($"Unfinished carry table lag={_unfinishedLag:F2} x={X():F2}");
        Check("unfinished cheese stays in the mouth through the white high table", rat.HeldObject == cheese && X() > 14.9f &&
            _unfinishedLag < rest + .35f);
        // 椅腿在椅子两侧，贴着南侧那排腿走。
        yield return UnfinishedPush(rat, P(10.85f, -7.52f), Vector3.right, 110, carried: body);
        Room.Trace($"Unfinished carry chair lag={_unfinishedLag:F2} x={X():F2}");
        Check("unfinished cheese stays in the mouth through a white chair", rat.HeldObject == cheese && X() > 12.3f &&
            _unfinishedLag < rest + .35f);
        ReorderPosition(rat, P(14.65f, 5.03f), Vector3.right);
        yield return Delay(.5f);
        cheese.Drop(rat);
        yield return Delay(1.2f);
        Room.Trace($"Unfinished drop under table at={body.position:F2}");
        Check("unfinished cheese dropped under the white table lies on the floor", !rat.HeldObject && body.position.y < .3f);

        // 死鼠躺在白吧台里，不拦着它变实。
        ReorderPosition(rat, P(6.75f, -9.30f), Vector3.left);
        NativeUnfinishedDiner.Seek(NativeUnfinishedDiner.Swap(2) + 1, true);
        var helper = Exercises.Mice[1];
        var home = helper.CharacterController.transform.position;
        helper.TeleportTo(inBar + Vector3.up * .125f, Quaternion.identity);
        yield return Delay(.5f);
        helper.RatStateVar.Value = RatController.RatState.Dead;
        yield return Delay(.5f);
        Room.Trace($"Unfinished corpse body={helper.CharacterController.enabled} bounds={helper.CharacterController.bounds.center:F2}/{helper.CharacterController.bounds.size:F2} white={White(inBar)}");
        NativeUnfinishedDiner.Seek(NativeUnfinishedDiner.Swap(3) + 1, true);
        yield return Delay(.6f);
        Check("unfinished bar turns solid over a dead rat", !White(inBar));
        helper.RatStateVar.Value = RatController.RatState.Normal;
        helper.TeleportTo(home, Quaternion.identity);
        yield return Delay(.3f);
    }

    private static float _unfinishedDrift;

    // 白家具从侧面和底下能穿，从上面能站。东半边的一张四人桌和它的椅子。
    private static IEnumerator UnfinishedTops(RatController rat)
    {
        static Vector3 P(float x, float z) => new(x, 0f, z);
        var body = rat.CharacterController;
        float Feet() => body.bounds.min.y;
        float Off(Vector3 at) => LayoutDrills.Flat(body.bounds.center - at).magnitude;
        // 从上往下量白家具的顶面，只看替身那层。家具是实的时候替身关着，量不到。
        static float Top(Vector3 at) => Physics.Raycast(new Vector3(at.x, 2.4f, at.z), Vector3.down, out var hit, 2.4f, 1 << 2)
            ? hit.point.y : -1f;
        var cheese = Object.FindObjectsByType<PickUpInteractable>(FindObjectsSortMode.None).FirstOrDefault(item =>
            item.IsSpawned && item.ItemId == "cheese" && !item.HeldBy && item.HoldableByRat && item.GetComponent<Rigidbody>());
        Check("unfinished has a loose cheese to take onto a table", cheese);
        if (!cheese)
            yield break;
        var food = cheese.GetComponent<Rigidbody>();
        if (GameManager.instance.GetControlledPlayerController() != rat)
            ReorderLab.SwitchSide();
        NativeUnfinishedDiner.Seek(NativeUnfinishedDiner.Swap(3) + 1, true);
        yield return Delay(.4f);
        var seatAt = P(UnfinishedSeat.x, UnfinishedSeat.y);
        var tableAt = P(UnfinishedTable.x, UnfinishedTable.y);
        float seat = Top(seatAt), table = Top(tableAt);
        Room.Trace($"Unfinished tops seat={seat:F3} table={table:F3}");
        Check("unfinished has a white chair seat beside a white table top within one jump", seat is > .3f and < 1f &&
            table > seat + .1f && table < seat + 1f);

        // 从地上跳上白椅子，再从椅子跳上白桌子。
        var floor = seatAt + LayoutDrills.Flat(seatAt - tableAt).normalized * .55f;
        ReorderPosition(rat, floor, seatAt - floor);
        yield return Delay(.45f);
        yield return UnfinishedJump(rat, seatAt);
        Room.Trace($"Unfinished on chair feet={Feet():F3} off={Off(seatAt):F2}");
        Check("unfinished rat jumps onto a white chair", Mathf.Abs(Feet() - seat) < .06f && Off(seatAt) < .25f);
        yield return UnfinishedJump(rat, tableAt);
        Room.Trace($"Unfinished on table feet={Feet():F3} off={Off(tableAt):F2}");
        Check("unfinished rat jumps from the white chair onto the white table", Mathf.Abs(Feet() - table) < .06f && Off(tableAt) < .3f);
        // 桌上摆着餐垫、盘子和刀叉，一直是实的。从上面跳上去是踩在它们上面，不是陷进去。
        var feet = new Vector3(body.bounds.center.x, Feet() + .03f, body.bounds.center.z);
        var plate = Physics.Raycast(feet, Vector3.down, out var rest, .1f, 1, QueryTriggerInteraction.Ignore) ? rest.collider : null;
        bool laid = plate && plate.GetComponentsInParent<Transform>().Any(part => part.name.StartsWith("PlacematWithCutlery", System.StringComparison.Ordinal));
        Room.Trace($"Unfinished on plates feet={Feet():F3} table={table:F3} under={(plate ? plate.name : "-")} laid={laid}");
        Check("unfinished rat that jumps onto a laid white table stands on the plates, not in them", laid &&
            Feet() > table + .02f && Feet() < table + .08f && !Physics.GetIgnoreCollision(body, plate));

        // 站在白桌上等它变实：不动也不弹。站在顶上的不算在里面，桌子照常变实。
        NativeUnfinishedDiner.Seek(NativeUnfinishedDiner.Swap(4) + 1, true);
        yield return UnfinishedStill(body, 50);
        Room.Trace($"Unfinished solid under feet drift={_unfinishedDrift:F3} top={Top(tableAt):F3} feet={Feet():F3}");
        Check("unfinished white table turns solid under a standing rat without moving it", NativeUnfinishedDiner.Half == 5 &&
            Top(tableAt) < 0 && _unfinishedDrift < .03f && Mathf.Abs(Feet() - table) < .06f && !rat.IsStunnedOrDead());
        // 站在桌上等它变白：留在桌面上。
        NativeUnfinishedDiner.Seek(NativeUnfinishedDiner.Swap(5) + 1, true);
        yield return UnfinishedStill(body, 60);
        Room.Trace($"Unfinished white under feet drift={_unfinishedDrift:F3} top={Top(tableAt):F3} feet={Feet():F3}");
        Check("unfinished rat standing on a table stays on it when the table turns white", NativeUnfinishedDiner.Half == 6 &&
            Top(tableAt) > 0 && _unfinishedDrift < .03f && Mathf.Abs(Feet() - table) < .06f && !rat.IsStunnedOrDead());

        // 在白桌上叼起奶酪、松口：奶酪留在桌面上。
        cheese.StartInteract(rat);
        yield return Delay(.7f);
        bool held = rat.HeldObject == cheese;
        cheese.Drop(rat);
        yield return Delay(1.2f);
        Room.Trace($"Unfinished drop on table held={held} at={food.position:F2} feet={Feet():F3}");
        Check("unfinished cheese dropped by a rat standing on a white table stays on the table", held && !rat.HeldObject &&
            food.position.y > table - .05f && LayoutDrills.Flat(food.position - tableAt).magnitude < .8f && Mathf.Abs(Feet() - table) < .06f);

        // 从桌子底下起跳，穿过桌面落在桌面上。满跳 1.16 米，桌面 1.15 米。
        rat.TeleportTo(tableAt + Vector3.up * .125f, Quaternion.identity);
        Physics.SyncTransforms();
        yield return Delay(.5f);
        yield return UnfinishedJump(rat, tableAt);
        Room.Trace($"Unfinished up through table feet={Feet():F3} off={Off(tableAt):F2}");
        Check("unfinished rat jumps from under a white table through the top and lands on it", Mathf.Abs(Feet() - table) < .06f &&
            Off(tableAt) < .3f && !rat.IsStunnedOrDead());
        // 从底下钻上来时连盘子一起穿；走开以后盘子又是实的。
        bool through = plate && Physics.GetIgnoreCollision(body, plate);
        yield return UnfinishedPush(rat, tableAt, Vector3.forward, 22, false);
        yield return Delay(.2f);
        Room.Trace($"Unfinished off plates through={through} feet={Feet():F3} off={Off(tableAt):F2} solid={(plate ? !Physics.GetIgnoreCollision(body, plate) : false)}");
        Check("unfinished plates are solid again once the rat that came up through them walks off", through && plate &&
            !Physics.GetIgnoreCollision(body, plate) && Off(tableAt) > .3f && Feet() > table - .02f);

        // 叼着奶酪从椅子底下起跳，穿过椅面落在椅面上，再跳上桌子。
        rat.TeleportTo(seatAt + Vector3.up * .125f, Quaternion.identity);
        Physics.SyncTransforms();
        yield return Delay(.5f);
        cheese.StartInteract(rat);
        yield return Delay(.7f);
        yield return UnfinishedJump(rat, seatAt);
        float lag = Vector3.Distance(food.position, rat.GetItemPosition());
        Room.Trace($"Unfinished up through seat feet={Feet():F3} off={Off(seatAt):F2} held={rat.HeldObject == cheese} lag={lag:F2}");
        Check("unfinished rat carrying cheese jumps from under a white chair through the seat and lands on it",
            Mathf.Abs(Feet() - seat) < .06f && Off(seatAt) < .25f && rat.HeldObject == cheese && lag < .5f && !rat.IsStunnedOrDead());
        yield return UnfinishedJump(rat, tableAt);
        lag = Vector3.Distance(food.position, rat.GetItemPosition());
        Room.Trace($"Unfinished carry onto table feet={Feet():F3} off={Off(tableAt):F2} held={rat.HeldObject == cheese} lag={lag:F2}");
        Check("unfinished rat carries the cheese from the white chair onto the white table", Mathf.Abs(Feet() - table) < .06f &&
            Off(tableAt) < .3f && rat.HeldObject == cheese && lag < .5f);

        // 站在白桌上把嘴里的奶酪吃掉，和原版一样按住右键 1.5 秒。无窗口运行时没有鼠标，临时接一个。
        var added = Mouse.current == null ? InputSystem.AddDevice<Mouse>() : null;
        var mouse = new MouseState { position = Mouse.current.position.ReadValue() };
        InputSystem.QueueStateEvent(Mouse.current, mouse.WithButton(MouseButton.Right));
        yield return Delay(2f);
        InputSystem.QueueStateEvent(Mouse.current, mouse.WithButton(MouseButton.Right, false));
        yield return Delay(.3f);
        if (added != null)
            InputSystem.RemoveDevice(added);
        Room.Trace($"Unfinished eat on table gone={!cheese || !cheese.IsSpawned} feet={Feet():F3}");
        Check("unfinished rat eats cheese while standing on a white table", (!cheese || !cheese.IsSpawned) && !rat.HeldObject &&
            Mathf.Abs(Feet() - table) < .06f);

        // 从侧面走：贴着地面直穿椅子和桌子。
        var side = tableAt + LayoutDrills.Flat(seatAt - tableAt).normalized * 1.6f;
        yield return UnfinishedPush(rat, side, tableAt - side, 170);
        Room.Trace($"Unfinished side pass feet={Feet():F3} off={Off(side):F2}");
        Check("unfinished rat walks through the white chair and table from the side", Off(side) > 2.9f && Feet() < .1f);
    }

    // 练习副本里量的：东半边长桌西侧一把椅子的椅面中心（高 0.77 米）和它旁边的桌面（高 1.15 米），(x, z)。
    private static readonly Vector2 UnfinishedSeat = new(11.75f, -6.3f), UnfinishedTable = new(12.45f, -6.3f);

    // 按住跳跃键起跳（满跳），朝目标走，到了正上方就松开方向。
    private static IEnumerator UnfinishedJump(RatController rat, Vector3 to)
    {
        var tick = new WaitForFixedUpdate();
        AccessTools.FieldRefAccess<RatController, bool>(rat, "inputJumpStart") = true;
        DrillInput.HoldJump = true;
        try
        {
            for (int i = 0; i < 70; i++)
            {
                var gap = LayoutDrills.Flat(to - rat.CharacterController.bounds.center);
                var heading = gap.magnitude > .06f ? gap.normalized : Vector3.zero;
                var basis = GameCamera.instance.transform;
                DrillInput.Move = new Vector2(Vector3.Dot(heading, LayoutDrills.Flat(basis.right).normalized),
                    Vector3.Dot(heading, LayoutDrills.Flat(basis.forward).normalized));
                yield return tick;
            }
        }
        finally
        {
            DrillInput.Move = Vector2.zero;
            DrillInput.HoldJump = false;
        }
        yield return Delay(.3f);
    }

    // 站着不动，记下这段时间里离原地最远到多少。
    private static IEnumerator UnfinishedStill(CharacterController body, int ticks)
    {
        _unfinishedDrift = 0f;
        var from = body.bounds.center;
        var tick = new WaitForFixedUpdate();
        for (int i = 0; i < ticks; i++)
        {
            yield return tick;
            _unfinishedDrift = Mathf.Max(_unfinishedDrift, (body.bounds.center - from).magnitude);
        }
    }

    private static Transform UnfinishedFind(string name, float x, float z) =>
        SceneManager.GetActiveScene().GetRootGameObjects().FirstOrDefault(o => o && o.name == name &&
            o.GetComponentInChildren<MeshRenderer>() is { } paint &&
            Mathf.Abs(paint.bounds.center.x - x) < .4f && Mathf.Abs(paint.bounds.center.z - z) < .4f)?.transform;

    // 只给前进键，不帮它绕。回来以后由调用处看停在哪。watch 记下途中离参照点最近和最远到多少。
    private static IEnumerator UnfinishedPush(PlayerController actor, Vector3 from, Vector3 direction, int ticks, bool place = true,
        Vector3? watch = null, Rigidbody carried = null)
    {
        _unfinishedClosest = float.MaxValue;
        _unfinishedFarthest = 0f;
        _unfinishedLag = 0f;
        if (place)
            ReorderPosition(actor, from, direction);
        yield return Delay(.42f);
        var tick = new WaitForFixedUpdate();
        var heading = LayoutDrills.Flat(direction).normalized;
        try
        {
            for (int i = 0; i < ticks; i++)
            {
                // 和 ReorderWalk 一样按当前镜头方向折算输入，不依赖放人时的朝向。
                var basis = actor is ChefController ? actor.CharacterController.transform : GameCamera.instance.transform;
                DrillInput.Move = new Vector2(Vector3.Dot(heading, LayoutDrills.Flat(basis.right).normalized),
                    Vector3.Dot(heading, LayoutDrills.Flat(basis.forward).normalized));
                yield return tick;
                if (watch.HasValue)
                {
                    float distance = LayoutDrills.Flat(actor.CharacterController.bounds.center - watch.Value).magnitude;
                    _unfinishedClosest = Mathf.Min(_unfinishedClosest, distance);
                    _unfinishedFarthest = Mathf.Max(_unfinishedFarthest, distance);
                }
                if (carried)
                    _unfinishedLag = Mathf.Max(_unfinishedLag, Vector3.Distance(carried.position, actor.GetItemPosition()));
            }
        }
        finally { DrillInput.Move = Vector2.zero; }
        yield return Delay(.2f);
    }

    private static void UnfinishedRestored()
    {
        UnfinishedKitchenWall(Exercises.Mice[0], "restored");
        var all = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        var bar = GameObject.Find("new_bar");
        var stool = UnfinishedFind("kruk_round", 6.89f, -9.21f);
        var frame = UnfinishedFind("WorkingDoor", 9f, -10.983f)?.Find("doorframe")?.GetComponent<MeshRenderer>();
        var floors = UnfinishedFloors();
        Check("unfinished double reset takes the clay off every renderer and gives the ceiling its own material back",
            Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .All(paint => (paint.renderingLayerMask & 1u << NativeUnfinishedDiner.ClayLayer) == 0) &&
            floors.Length >= 30 && floors.All(floor => floor.sharedMaterials.Any(look => look.name == "Ceiling" &&
                look.IsKeywordEnabled("_DISABLE_DECALS"))) &&
            Exercises.Mice[0].RatAnimation.RatMaterials.All(fur => fur.IsKeywordEnabled("_DISABLE_DECALS")));
        Check("unfinished double reset leaves no root, crack, twin, clay or white material and puts the stools back",
            !NativeUnfinishedDiner.Active && all.Count(t => t.name is NativeUnfinishedDiner.RootName or NativeUnfinishedDiner.TwinName
                or NativeUnfinishedDiner.CrackName or NativeUnfinishedDiner.FrameName or NativeUnfinishedDiner.ClayName) == 0 &&
            bar && bar.GetComponentsInChildren<Collider>().All(c => c.enabled) &&
            bar.GetComponentsInChildren<MeshRenderer>()
                .All(r => r.sharedMaterials.All(m => m && !m.name.StartsWith("RatLab · ", System.StringComparison.Ordinal))) &&
            stool && frame && frame.enabled);
    }
}
