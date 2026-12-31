using System.Collections;
using System.Linq;
using RatLab.Rooms;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.SceneManagement;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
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
        Rigidbody[] OnTables() => Object.FindObjectsByType<Rigidbody>(FindObjectsSortMode.None)
            .Where(b => !b.isKinematic && b.position.y > 1f && b.position.x > 2.2f && b.position.z > -10.8f && b.position.z < 8.6f &&
                !b.GetComponentInParent<PlayerController>() &&
                LayoutDrills.Flat(b.position - rat.CharacterController.bounds.center).magnitude > .6f).ToArray();
        int kept = 0;

        // 状态一：东半边白，西半边实。
        if (GameManager.instance.GetControlledPlayerController() != rat)
            ReorderLab.SwitchSide();
        yield return Delay(.25f);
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

        // 老鼠站在桌面上等它变白：掉到地上，落差 1.15 米，不到原版 2 米的摔晕线。
        // 桌上的食物还是实的，踩着它不会掉。挑桌面上一块没放东西的地方站。
        var food = Object.FindObjectsByType<Rigidbody>(FindObjectsSortMode.None).Where(b => b.position.y > 1f).ToArray();
        var perchAt = new[] { new Vector3(5.663f, 0, -.20f), new Vector3(5.20f, 0, -.63f), new Vector3(5.663f, 0, -1.10f),
                new Vector3(6.15f, 0, -.63f), new Vector3(5.30f, 0, -.25f), new Vector3(6.00f, 0, -1.00f) }
            .OrderByDescending(spot => food.Min(b => LayoutDrills.Flat(b.position - spot).magnitude)).First();
        rat.TeleportTo(perchAt + Vector3.up * 1.30f, Quaternion.identity);
        Physics.SyncTransforms();
        yield return Delay(.6f);
        float perch = rat.CharacterController.bounds.min.y;
        bool onTop = perch > 1f;
        var items = OnTables();
        NativeUnfinishedDiner.Seek(NativeUnfinishedDiner.HalfCycle, true);
        yield return Delay(1.2f);
        Room.Trace($"Unfinished perch={perch:F3} landed={rat.CharacterController.bounds.min.y:F3} at={rat.CharacterController.bounds.center:F2} " +
            $"stunned={rat.IsStunnedOrDead()} half={NativeUnfinishedDiner.Half}");
        Check("unfinished swap drops a rat off a table that turned white without stunning it", onTop &&
            NativeUnfinishedDiner.Half == 1 && !NativeUnfinishedDiner.EastWhite &&
            rat.CharacterController.bounds.min.y < .2f && !rat.IsStunnedOrDead());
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
        yield return UnfinishedPush(rat, P(13.30f, 5.03f), Vector3.right, 75);
        Check("unfinished rat is stopped by the painted high table", rat.CharacterController.bounds.center.x < 14.2f);

        // 老鼠停在白吧台里等到对调：吧台先留着白，厨师的手照样够得到；老鼠不卡住，走出来以后吧台才变实，重新挡它。
        ReorderPosition(rat, P(5.90f, -9.75f), Vector3.right);
        yield return Delay(.4f);
        items = OnTables();
        NativeUnfinishedDiner.Seek(2 * NativeUnfinishedDiner.HalfCycle, true);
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

        // 换之前 2 秒预告。表放开自己走。
        NativeUnfinishedDiner.Seek(3 * NativeUnfinishedDiner.HalfCycle - NativeUnfinishedDiner.Warning - .6f, false);
        yield return Delay(.2f);
        bool quiet = !NativeUnfinishedDiner.Warned;
        yield return Delay(1f);
        Check("unfinished warns two seconds before the swap", quiet && NativeUnfinishedDiner.Warned && NativeUnfinishedDiner.Half == 2);
        NativeUnfinishedDiner.Seek(2 * NativeUnfinishedDiner.HalfCycle, true);
        yield return ReorderBookView("unfinished");
        Room.Trace($"UNFINISHED CHECKS COMPLETE failures={_failed}");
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
            Object.FindObjectsByType<Interactable>(FindObjectsSortMode.None).All(action => !Clay(action)) &&
            Object.FindObjectsByType<NetworkObject>(FindObjectsSortMode.None)
                .Where(item => kept.Any(name => item.transform.root.name.StartsWith(name, System.StringComparison.Ordinal))).All(item => !Clay(item)));
        Check($"unfinished hearth body and chimney take the clay with the {side} half white", hearth &&
            hearth.GetComponentsInChildren<MeshRenderer>().Count(part => (part.renderingLayerMask & bit) != 0) >= 5 &&
            hearth.GetComponentsInChildren<Interactable>().Length > 0);
    }

    // 大堂里带地板和天花板的那些格子，普通主题里量到 39 块。
    private static MeshRenderer[] UnfinishedFloors() => Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None)
        .Where(paint => paint.bounds.center.x is > 2.2f and < 15.9f && paint.bounds.center.z is > -11f and < 8.9f &&
            paint.sharedMaterials.Any(look => look && look.name.EndsWith("FloorPlanks", System.StringComparison.Ordinal))).ToArray();

    private static float _unfinishedClosest;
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
        NativeUnfinishedDiner.Seek(NativeUnfinishedDiner.HalfCycle, true);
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
        NativeUnfinishedDiner.Seek(2 * NativeUnfinishedDiner.HalfCycle, true);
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
        NativeUnfinishedDiner.Seek(3 * NativeUnfinishedDiner.HalfCycle, true);
        var helper = Exercises.Mice[1];
        var home = helper.CharacterController.transform.position;
        helper.TeleportTo(inBar + Vector3.up * .125f, Quaternion.identity);
        yield return Delay(.5f);
        helper.RatStateVar.Value = RatController.RatState.Dead;
        yield return Delay(.5f);
        Room.Trace($"Unfinished corpse body={helper.CharacterController.enabled} bounds={helper.CharacterController.bounds.center:F2}/{helper.CharacterController.bounds.size:F2} white={White(inBar)}");
        NativeUnfinishedDiner.Seek(4 * NativeUnfinishedDiner.HalfCycle, true);
        yield return Delay(.6f);
        Check("unfinished bar turns solid over a dead rat", !White(inBar));
        helper.RatStateVar.Value = RatController.RatState.Normal;
        helper.TeleportTo(home, Quaternion.identity);
        yield return Delay(.3f);
    }

    private static Transform UnfinishedFind(string name, float x, float z) =>
        SceneManager.GetActiveScene().GetRootGameObjects().FirstOrDefault(o => o && o.name == name &&
            o.GetComponentInChildren<MeshRenderer>() is { } paint &&
            Mathf.Abs(paint.bounds.center.x - x) < .4f && Mathf.Abs(paint.bounds.center.z - z) < .4f)?.transform;

    // 只给前进键，不帮它绕。回来以后由调用处看停在哪。watch 是家具的中心，记下途中离它最近到多少。
    private static IEnumerator UnfinishedPush(PlayerController actor, Vector3 from, Vector3 direction, int ticks, bool place = true,
        Vector3? watch = null, Rigidbody carried = null)
    {
        _unfinishedClosest = float.MaxValue;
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
                    _unfinishedClosest = Mathf.Min(_unfinishedClosest,
                        LayoutDrills.Flat(actor.CharacterController.bounds.center - watch.Value).magnitude);
                if (carried)
                    _unfinishedLag = Mathf.Max(_unfinishedLag, Vector3.Distance(carried.position, actor.GetItemPosition()));
            }
        }
        finally { DrillInput.Move = Vector2.zero; }
        yield return Delay(.2f);
    }

    private static void UnfinishedRestored()
    {
        var all = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        var bar = GameObject.Find("new_bar");
        var stool = UnfinishedFind("kruk_round", 6.89f, -9.21f);
        var frame = UnfinishedFind("WorkingDoor", 9f, -10.983f)?.Find("doorframe")?.GetComponent<MeshRenderer>();
        var floors = UnfinishedFloors();
        Check("unfinished double reset takes the clay off every renderer and gives the ceiling its own material back",
            Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .All(paint => (paint.renderingLayerMask & 1u << NativeUnfinishedDiner.ClayLayer) == 0) &&
            floors.Length >= 30 && floors.All(floor => floor.sharedMaterials.Any(look => look.name == "Ceiling" &&
                look.IsKeywordEnabled("_DISABLE_DECALS"))));
        Check("unfinished double reset leaves no root, crack, twin, clay or white material and puts the stools back",
            !NativeUnfinishedDiner.Active && all.Count(t => t.name is NativeUnfinishedDiner.RootName or NativeUnfinishedDiner.TwinName
                or NativeUnfinishedDiner.CrackName or NativeUnfinishedDiner.FrameName or NativeUnfinishedDiner.ClayName) == 0 &&
            bar && bar.GetComponentsInChildren<Collider>().All(c => c.enabled) &&
            bar.GetComponentsInChildren<MeshRenderer>()
                .All(r => r.sharedMaterials.All(m => m && !m.name.StartsWith("RatLab · ", System.StringComparison.Ordinal))) &&
            stool && frame && frame.enabled);
    }
}
