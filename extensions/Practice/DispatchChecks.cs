using System.Collections;
using System.Linq;
using RatLab.Rooms;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    // 菜单重练、普通图、同场复位和重建共用原场景的坐标。后场对调另有自己的锚点。
    private static void DispatchFixtures(string phase, int layout)
    {
        bool moved = layout == NativeDispatch.Layout;
        var roots = SceneManager.GetActiveScene().GetRootGameObjects();
        Transform Root(string name) => roots.Single(o => o.name == name).transform;
        void Expect(string name, bool ok) => Check($"dispatch {phase} {name}", ok);
        void Position(Transform item, Vector3 stock, Vector3 target)
        {
            var expected = moved ? target : stock;
            Expect($"{item.name} at {expected:F3}, got {item.position:F3}",
                item.gameObject.activeInHierarchy && Near(item.position, expected));
        }

        var north = Root("stellingkast (12)");
        var south = Root("stellingkast (11)");
        var supply = Root("ItemSpawn (15)");
        var notice = Root("Plane (2)");
        Position(north, new(-5.243f, .353f, -9.179f), new(-9, .353f, -11.599f));
        Position(south, new(-5.243f, .353f, -10.978f), new(-9, .353f, -13.398f));
        Position(supply, new(-5.34f, 1.074f, -15.34f), new(-11.09f, 1.074f, -15.94f));
        Position(Root("cardboardbox (16)"), new(-9.037f, -.03f, -6.029f), new(-7.987f, -.03f, -8.299f));
        Position(Root("CardboardStack (1)").Find("cardboardbox_with_hole (3)"),
            new(-4.1994f, 0, -8.4303f), new(-10.9494f, 0, -8.3303f));
        Position(notice, new(-5.359f, .0014f, -9.37466f), new(-11.796f, 1.72f, -10));
        Expect("notice faces the kitchen or lies flat at home", moved
            ? Near(notice.up, Vector3.right) && Near(notice.forward, Vector3.down) : Near(notice.up, Vector3.up));

        // 按实际刷点向下找固定支撑，不依赖本局是否抽到食品。3、5 号在储藏室另有同名点。
        static bool Supported(Transform marker, Transform owner, float depth) =>
            Physics.RaycastAll(marker.position, Vector3.down, depth, Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore).Any(h => !h.rigidbody && h.collider.transform.IsChildOf(owner));
        for (int i = 1; i <= 5; i++)
        {
            var marker = roots.Single(o => o.name == $"FoodSpawn ({i})" && o.transform.position.x < -4);
            Expect($"food marker {i} over its shelf", marker.GetComponent<FoodSpawn>() &&
                Supported(marker.transform, i < 3 ? north : south, .30f));
        }
        bool winter = GameManager.instance.LevelThemeVar.Value == LevelTheme.Holidays;
        var crate = Root(winter ? "ActiveForHolidays" : "InactiveForHolidays").GetComponentsInChildren<Transform>()
            .Single(t => t.name == (winter ? "gift_enterable" : "kratje (10)") &&
                LayoutDrills.Flat(t.position - supply.position).sqrMagnitude < .04f);
        Expect("item marker over the seasonal crate", supply.GetComponent<ItemSpawn>().MySpawnType == ItemSpawnType.Any &&
            Supported(supply, crate, .50f));

        var room = roots.SingleOrDefault(o => o.name == NativeDispatch.RootName);
        var trim = roots.SingleOrDefault(o => o.name == "RatLab · Native doorways");
        var map = Root("Minimap");
        var ink = map.Find("RatLab · Floor plan");
        var quad = map.Find("Quad");
        var paper = quad.GetComponent<MeshFilter>().sharedMesh;
        var storage = map.Find("Text (TMP) (2)");
        Expect("storage label clears the cage and returns on exit", storage && (moved
            ? LayoutDrills.Flat(storage.position - new Vector3(-2.9f, 0, -19.75f)).magnitude < .01f
            : Mathf.Abs(storage.position.z + 17.58f) < .01f));
        Expect("one shell, door set and map only while active", NativeReorder.WithDispatch == moved &&
            NativeAnnex.Room == 0 && (moved ? room && room.activeInHierarchy && trim && trim.activeInHierarchy &&
                ink && ink.gameObject.activeInHierarchy : !room && !trim && !ink) &&
            (paper.name == "RatLab · Floor plan") == moved);
        Expect("office, store and kitchen openings", AnnexGates(moved) &&
            Root("wall (39)").Find("Plane.021").gameObject.activeInHierarchy != moved);
        var region = roots.Single(o => o.name == "InPipeRegion" && o.transform.position.x < 0);
        bool Grille(string name)
        {
            var cover = Root(name).GetComponent<RemoveRoosterInteractable>();
            return cover && cover.IsSpawned && cover.GetComponentsInChildren<Collider>(true).Any(c => c.enabled) != moved;
        }
        Expect("west pipe, sound trigger and both original grilles", region.GetComponent<BoxCollider>().enabled != moved &&
            Root("pipe_90_degrees (2)").gameObject.activeInHierarchy != moved &&
            Grille("RoosterInteractable (2)") && Grille("RoosterInteractable (3)"));
        if (!moved || !room || !trim || !ink)
            return;

        bool Solid(float y, float radius) =>
            Physics.OverlapCapsule(new Vector3(-10.18f, y, -11.60f), new Vector3(-7.55f, y, -11.60f),
                radius, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                .Any(c => c.transform.IsChildOf(north));
        Expect("only a rat fits below the shelf", !Solid(.115f, .10f) && Solid(.415f, .40f));

        // 底纸上的原墙线也得在三扇门处断开。门牌两面分别写穿过这扇门后的目的地。
        var panels = paper.vertices;
        bool Gap(Vector3 point)
        {
            var p = quad.InverseTransformPoint(point);
            for (int i = 0; i < panels.Length; i += 4)
                if (p.x >= panels[i].x && p.x <= panels[i + 2].x && p.y >= panels[i].y && p.y <= panels[i + 2].y)
                    return false;
            return true;
        }
        var frames = trim.GetComponentsInChildren<Transform>().Where(t => t.Find("Cube.330")).ToArray();
        var signs = room.GetComponentsInChildren<TextMeshPro>();
        void Door(Vector3 center, Vector3 outside, Location destination)
        {
            bool Sign(Vector3 side, string title) => signs.Any(s => s.isActiveAndEnabled && s.text == title &&
                LayoutDrills.Flat(s.transform.position - center).magnitude < .6f &&
                Vector3.Dot(s.transform.position - center, side) > 0 && Vector3.Dot(s.transform.forward, side) < -.99f);
            Expect($"{destination} frame and two facing signs", frames.Any(t => Near(t.position, center)) &&
                Sign(outside, NativeDispatch.Name) && Sign(-outside, destination.TranslateEnum()));
            var side = Vector3.Cross(Vector3.up, outside) * .75f;
            Expect($"{destination} gap in the map wall", Gap(center) && !Gap(center - side) && !Gap(center + side));
        }
        Door(new(-9, 0, -7), Vector3.forward, Location.BackOffice);
        Door(new(-6, 0, -10), Vector3.right, Location.Kitchen);
        Door(new(-6, 0, -16), Vector3.right, Location.StorageRoom);
        Expect("map names the new room above the shelves", ink.GetComponentsInChildren<TextMeshPro>().Any(label =>
            label.isActiveAndEnabled && label.text == NativeDispatch.Name &&
            LayoutDrills.Flat(label.transform.position - new Vector3(-9, 0, -9.2f)).sqrMagnitude < .01f));
    }

    private static IEnumerator DispatchWalk(PlayerController actor)
    {
        static Vector3 P(float x, float z) => new(x, 0, z);
        // 先从配货间朝东看穿厨房门。原图的矮柜在 x=-8 两侧跨格时消失，
        // 厨师测南排 220→219，鼠测北排 256→255，均对同一件未挪动的原件做画面差分。
        var cabinet = GameObject.Find("/Kastje (9)");
        if (cabinet)
        {
            string id = actor is ChefController ? "dispatch-chef-kitchen" : "dispatch-rat-kitchen";
            float z = actor is ChefController ? -10.30f : -9.70f;
            var target = new Vector3(1.18f, .78f, -9.46f);
            yield return ReorderSight(id + "-near", actor, P(-7.70f, z), target, cabinet.transform);
            yield return ReorderSight(id + "-far", actor, P(-8.30f, z), target, cabinet.transform);
        }
        else
            Check("dispatch kitchen original cabinet Kastje (9) present", false);

        // 各自只在办公室内定位一次。厨师绕架去储藏室再进厨房，鼠在架底中心停步后去厨房和储藏室。
        // 到达第三间原房后沿整条路线折返，所有过门、钻架与转弯都交给原控制器。
        if (actor is ChefController chef)
        {
            var path = new[] { P(-9, -5), P(-9, -9.85f), P(-10.18f, -9.85f),
                P(-10.18f, -14.94f), P(-9, -14.94f), P(-9, -16), P(-4.05f, -16),
                P(-7.55f, -16), P(-7.55f, -10), P(-4, -10) };
            int before = _failed;
            yield return ReorderWalk("dispatch-chef", chef, path, null);
            if (_failed == before)
                yield return DispatchCarry(chef, path);
            yield break;
        }
        yield return ReorderWalk("dispatch-under-rat", actor, new[] { P(-9, -5), P(-9, -9.85f), P(-10.18f, -9.85f),
            P(-10.18f, -11.6f), P(-9, -11.6f), P(-7.55f, -11.6f), P(-7.55f, -10), P(-4, -10),
            P(-7.55f, -10), P(-7.55f, -16), P(-4.05f, -16) }, null);
    }

    private static IEnumerator DispatchCarry(ChefController chef, Vector3[] path)
    {
        var rat = Exercises.Mice[0];
        var grip = rat.GetComponentInChildren<RatPickupInteractable>();
        ulong id = rat.NetworkObjectId;
        bool SameRat() => rat && rat.IsSpawned && rat.NetworkObjectId == id && !rat.IsStunnedOrDead() &&
            grip && grip.Rat == rat;
        bool Held() => SameRat() && chef.HeldRat == rat &&
            rat.HeldByVar.Value.TryGet(out ChefController holder) && holder == chef;

        // 厨师已经空手走回办公室。仅在抓取前放鼠，之后沿用原版手位，直至在厨房松手。
        ReorderPosition(rat, path[0] + Vector3.back * .94f, Vector3.forward);
        yield return Delay(.35f);
        Exercises.AimAtPrint(rat.CharacterController.bounds.center);
        yield return Delay(.30f);
        yield return ReorderPress(chef, grip, "dispatch-grab");
        Check($"dispatch picks up rat {id} in the office", Held());
        if (!Held())
            yield break;
        Exercises.AimAtPrint(path[1] + Vector3.up * 1.45f);

        // 手上的鼠和厨师不在同一帧过门。分别取两具身体穿过门心平面的交点，储藏室须先入后出。
        var gates = new[]
        {
            ("office-out", NativeDoorways.Office, Vector3.back),
            ("store-in", NativeDoorways.Store, Vector3.right),
            ("store-out", NativeDoorways.Store, Vector3.left),
            ("kitchen-in", NativeDispatch.Kitchen, Vector3.right)
        };
        int chefGate = 0, ratGate = 0;
        var previousChef = chef.CharacterController.bounds.center;
        var previousRat = rat.CharacterController.transform.position;
        void Cross(ref int index, Vector3 previous, Vector3 current, bool passenger)
        {
            if (index == gates.Length)
                return;
            var (name, center, direction) = gates[index];
            float a = Vector3.Dot(previous - center, direction), b = Vector3.Dot(current - center, direction);
            if (a >= 0 || b < 0)
                return;
            var point = Vector3.Lerp(previous, current, a / (a - b));
            float lateral = LayoutDrills.Flat(point - center).magnitude;
            // 门洞净宽 1.20 米。厨师沿中线走，鼠在右手，另核对身体和手位是否同步。
            if (passenger)
            {
                float gap = Vector3.Distance(current, chef.RatHoldTransform.position);
                Check($"dispatch {name} rat {id} at {point:F3} grip gap={gap:F3}",
                    lateral < .60f && point.y is > 0 and < 2.4f && gap < .08f);
            }
            else
                Check($"dispatch {name} chef carrying rat {id} at {point:F3}", lateral < .25f);
            index++;
        }

        bool Carrying()
        {
            if (!Held())
                return false;
            var cook = chef.CharacterController.bounds.center;
            var mouse = rat.CharacterController.transform.position;
            Cross(ref chefGate, previousChef, cook, false);
            Cross(ref ratGate, previousRat, mouse, true);
            previousChef = cook;
            previousRat = mouse;
            return true;
        }

        yield return ReorderWalk("dispatch-carry", chef, path, null, carrying: Carrying);
        string Next(int index) => index == gates.Length ? "done" : gates[index].Item1;
        Check($"dispatch rat {id} still held in the kitchen, next chef={Next(chefGate)} rat={Next(ratGate)}",
            Held() && chefGate == gates.Length && ratGate == gates.Length &&
            LayoutDrills.Flat(chef.CharacterController.bounds.center - path[path.Length - 1]).magnitude < .15f);
        if (!Held())
            yield break;
        yield return ReorderPress(chef, grip, "dispatch-drop");
        Check($"dispatch releases rat {id} on the kitchen side", SameRat() && !chef.IsHoldingItem &&
            !rat.IsHeldByChef && !rat.IsInCage() && rat.CharacterController.transform.position.x > NativeDispatch.Kitchen.x &&
            LayoutDrills.Flat(rat.CharacterController.bounds.center - chef.CharacterController.bounds.center).magnitude <
                chef.MaxGrabDistance);
    }

    // 去程走到路点才取景。厨师从架旁和厨房门外回望，鼠在钻进货架前、后各拍一次。
    private static IEnumerator DispatchPreview(PlayerController actor, int leg)
    {
        var rat = actor as RatController;
        var (view, target) = (rat != null, leg) switch
        {
            (false, 8) => ("chef-room", new Vector3(-9.30f, 1.40f, -13.4f)),
            (false, 9) => ("chef-kitchen", new Vector3(-9, 1.40f, -10.48f)),
            (true, 3) => ("rat-shelf", new Vector3(-7.55f, .15f, -11.6f)),
            (true, 4) => ("rat-under", new Vector3(-7.55f, .12f, -11.6f)),
            _ => (null, Vector3.zero)
        };
        string prefix = $"reorder-{NativeReorder.Layout}-dispatch-";
        if (view != null)
        {
            if (rat)
            {
                rat.FirstPersonCameraPosition.LookAt(target);
                GameCamera.instance.HardsetPosition();
            }
            else
                Exercises.AimAtPrint(target);
            yield return Delay(.28f);
            Room.Trace($"Dispatch {view} feet={actor.CharacterController.bounds.center:F3} eye={actor.GetCameraPosition():F3}");
            Snapshot(prefix + view, width: 960, height: 540);
        }
        if (!rat || leg != 7)
            yield break;
        bool old = LayoutInput.Book;
        try
        {
            LayoutInput.Book = true;
            yield return Delay(.5f);
            var book = GameCanvas.instance.GetScreen<GameScreen>().TodoList;
            var map = book.Find("GameObject/Map");
            Check("dispatch opens the native task book with map", InputController.instance.GetShowTodo() &&
                book.localScale.x > .5f && map && map.gameObject.activeInHierarchy);
            Snapshot(prefix + "rat-tab", width: 1280, height: 720);
        }
        finally { LayoutInput.Book = old; }
        yield return Delay(.45f);
    }
}
