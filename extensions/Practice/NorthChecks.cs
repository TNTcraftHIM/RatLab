using System.Collections;
using System.Linq;
using RatLab.Rooms;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    // 以原场景实测点作对照，不从造景方法回读预期位置。ReorderWalk 只在起点定位。
    private static readonly Vector3[] NorthWalk =
    {
        new(-9, 0, .50f), new(-9, 0, 3.95f), new(-7.39f, 0, 3.95f),
        new(-7.39f, 0, 4.21f), new(-4.20f, 0, 4.21f), new(-4.20f, 0, 4.85f)
    };

    // 只在预览专项的去程停步处转身。保留实际角色、门框和两端参照，不另放相机。
    private static IEnumerator NorthPreview(string id, PlayerController actor, int stop)
    {
        var rat = actor as RatController;
        var target = stop switch
        {
            0 => new Vector3(-9, rat ? .96f : 1.34f, 3.95f),
            1 => new Vector3(-4.20f, rat ? .65f : 1.35f, 4.21f),
            _ => new Vector3(-9.60f, rat ? .65f : 1.35f, 3.95f)
        };
        string view = stop switch { 0 => "office", 1 => "east", _ => "west" };
        if (rat)
        {
            rat.FirstPersonCameraPosition.LookAt(target);
            GameCamera.instance.HardsetPosition();
        }
        else
            Exercises.AimAtPrint(target);
        yield return Delay(.28f);
        Room.Trace($"North preview {id} {view} feet={actor.CharacterController.bounds.center:F3} target={target:F3}");
        Snapshot($"reorder-{NativeReorder.Layout}-{id}-{view}", width: 960, height: 540);
    }

    // 在前厅门回望北廊时打开原生任务书。组合图即使不保存截图也要实际翻开 Tab。
    private static IEnumerator NorthBook()
    {
        var old = LayoutInput.Book;
        try
        {
            LayoutInput.Book = true;
            yield return Delay(.50f);
            var screen = GameCanvas.instance.GetScreen<GameScreen>();
            var map = screen.TodoList.Find("GameObject/Map");
            Check("north opens the native task book with map", InputController.instance.GetShowTodo() &&
                screen.TodoList.localScale.x > .5f && map && map.gameObject.activeInHierarchy);
            Snapshot($"reorder-{NativeReorder.Layout}-north-rat-tab", width: 1280, height: 720);
        }
        finally { LayoutInput.Book = old; }
        yield return Delay(.45f);
    }

    // 原柜底拱洞沿 Z 轴。走过开启后的最北端，再向东拐出夹层，避开纸箱和北墙。
    private static readonly Vector3[] NorthTunnelWalk =
    {
        new(-5.46f, 0, 4.65f), new(-5.46f, 0, 8.54f), new(-4.90f, 0, 8.54f)
    };

    // 原版鼠身直径 20 cm，和传菜间一样让探测底面离地 1 cm。
    private static bool NorthRatTunnel()
    {
        var height = Vector3.up * .11f;
        for (int i = 1; i < NorthTunnelWalk.Length; i++)
            if (Physics.OverlapCapsule(NorthTunnelWalk[i - 1] + height, NorthTunnelWalk[i] + height,
                .10f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                .Any(c => !c.attachedRigidbody && !c.GetComponentInParent<PlayerController>()))
                return false;
        return true;
    }

    private static void NorthFixtures(string phase, int variant, BookInteractable book, bool opened)
    {
        bool active = variant is 6 or 10 or NativeEastLoop.Layout;
        bool pantry = variant is 5 or 10;
        void Expect(string what, bool ok) => Check($"north {phase} {what}", ok);
        var roots = SceneManager.GetActiveScene().GetRootGameObjects();
        Transform Find(string name) => roots.Single(o => o.name == name).transform;
        var hall = roots.SingleOrDefault(o => o.name == NativeNorth.RootName);
        Expect("passage state", NativeNorth.Active == active && NativeReorder.WithNorth == active &&
            (active ? hall && hall.activeInHierarchy : !hall) &&
            NativeAnnex.Room == (pantry ? 6 : 0) && NativeReorder.WithPantry == pantry);
        Expect("original control and network object", book && book.IsSpawned &&
            book.BookCaseTransform == Find("MovingBookcase") && book.BookCaseTarget == Find("BookCaseTarget") &&
            book.IsOpenVar.Value == opened);
        if (!book)
            return;
        var target = active ? new Vector3(-5.62f, 1.400215f, 7.38f) : new Vector3(-5.615f, 1.451f, 4.515f);
        var closed = active ? new Vector3(-5.62f, 1.400215f, 5.89f) : new Vector3(-5.61f, 1.451f, 5.89f);
        var moving = book.BookCaseTransform;
        var adjacent = Find("FilledBookcase (3)");
        Expect("bookcase world pose and scale", Near(book.BookCaseTarget.position, target) &&
            Near(moving.position, opened ? target : closed) &&
            Near(moving.localScale, Vector3.one) &&
            Near(adjacent.position, new Vector3(active ? -5.265f : -5.66f, 1.451f, 7.872f)) &&
            Near(adjacent.localScale, Vector3.one));
        void Shelf(Transform shelf, int parts, Vector3 scale)
        {
            var model = shelf.Find("RatLab · Bookcase");
            var meshes = shelf.GetComponentsInChildren<MeshRenderer>();
            var solids = shelf.GetComponentsInChildren<MeshCollider>(true);
            // 固定柜的旧底座会堵住出口。仅收起显示副本，复原时仍应找回所有原件。
            int visible = active && shelf == adjacent ? parts - 1 : parts;
            Expect($"{shelf.name} original solids and visible parts", solids.Length == parts &&
                solids.All(c => c.enabled && c.gameObject.activeInHierarchy == !active) &&
                meshes.Length == visible && meshes.All(m => m.enabled) &&
                (active ? model && Near(model.localScale, scale) && Near(model.localPosition, Vector3.zero) &&
                    meshes.All(m => m.transform.IsChildOf(model) && !m.forceRenderingOff) : !model));
        }
        Shelf(moving, 34, new Vector3(.58f, .965f, 1));
        Shelf(adjacent, 37, new Vector3(.25f, 1, 1));
        var supports = adjacent.GetComponentsInChildren<BoxCollider>();
        Expect("fixed bookcase and stack support", active ? supports.Length == 2 &&
            supports.Any(c => c.enabled && Near(c.bounds.center, new Vector3(-5.235f, 1.8175f, 7.872f)) &&
                Near(c.bounds.size, new Vector3(.145f, 3.123f, 1.843f))) &&
            supports.Any(c => c.enabled && Near(c.bounds.center, new Vector3(-5.233f, 3.556f, 7.756f)) &&
                Near(c.bounds.size, new Vector3(.127f, .353f, .523f))) : supports.Length == 0);
        var guard = NativeNorth.Guard;
        Expect("moving guard covers the shelves above the arch", active
            ? moving.GetComponents<BoxCollider>().Length == 1 && guard && guard.enabled && !guard.isTrigger &&
                guard.transform == moving && Near(guard.size, new Vector3(.36f, 3.046f, 1.87f)) &&
                Near(guard.bounds.center, new Vector3(-5.55f, 1.747f, opened ? 7.39f : 5.90f))
            : !guard && moving.GetComponentsInChildren<BoxCollider>(true).Length == 0);
        if (variant != 0 && !active)
            return; // 其它布局可能移动暖气、办公室和任务点。
        Expect("radiator, underground tunnel and tube", Near(Find("radiator").position,
            active ? new Vector3(-9.76f, .61f, 4.59f) : new Vector3(-8.98f, .61f, 2.59f)) &&
            Near(Find("minitunnel").position, new Vector3(-7, .0018f, 2)) &&
            Near(Find("TeleportTube_Short (12)").position, new Vector3(-5.615f, 3.423f, 8.677f)));
        void Wall(string name, string panel, string edge)
        {
            var wall = Find(name);
            var cap = wall.Find(edge).GetComponent<MeshCollider>();
            Expect(name, wall.Find(panel).gameObject.activeSelf == !active && cap.enabled &&
                Mathf.Abs(cap.bounds.max.y - (active ? -.02f : 0f)) < .001f);
        }
        Wall("wall (50)", "Plane.021", "Plane.087");
        Wall("corner_90_degrees_with_rathole (4)", "Plane.052", "Plane.163");
        static bool Block(float x, float z, float dx, float dz) =>
            Physics.OverlapBox(new Vector3(x, 1.24f, z), new Vector3(dx, 1.18f, dz), Quaternion.identity,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                .Any(c => !c.attachedRigidbody && !c.GetComponentInParent<PlayerController>());
        // 两个门洞均测中心和两侧挡墙。回收后旧墙应再次挡住两处中心。
        Expect("office opening and jambs", Block(-9, 3, .54f, .40f) != active &&
            Block(-9.80f, 3, .04f, .20f) && Block(-8.20f, 3, .04f, .20f));
        // 非凸网格只检测相交的三角面。北柱的前表面在 4.80，4.91 处的测试盒完全埋在柱内。
        Expect("front opening and posts", Block(-6, 4.21f, .40f, .54f) != active &&
            Block(-6, 3.51f, .20f, .04f) && Block(-6, active ? 4.80f : 4.91f, .20f, .04f));
        var map = Find("Minimap");
        var paper = map.Find("Quad").GetComponent<MeshFilter>().sharedMesh;
        Expect("one minimap and original paper on exit", map.GetComponentsInChildren<Transform>()
            .Count(t => t.name == "RatLab · Floor plan") == (active ? 1 : 0) &&
            (paper.name == "RatLab · Floor plan") == active);
        if (!active || !hall)
            return;
        var original = moving.Find("bookcase/Cube.494");
        var arch = moving.Find("RatLab · Bookcase/bookcase/Cube.494");
        // 原底座内沿净宽 23.48 cm。按两端贴地后的网格包围盒核对显示，防止只挖空碰撞盒。
        const float halfWidth = .2348f / 2;
        var middle = new Vector3(NorthTunnelWalk[0].x, .11f, moving.position.z);
        bool Side(Vector3 direction) => Physics.RaycastAll(middle, direction, .20f, Physics.DefaultRaycastLayers,
            QueryTriggerInteraction.Ignore).Any(h => h.collider.transform.IsChildOf(moving) &&
                Mathf.Abs(h.distance - halfWidth) < .003f);
        Expect("visible arch keeps the original opening", arch && original &&
            arch.GetComponent<MeshFilter>().sharedMesh == original.GetComponent<MeshFilter>().sharedMesh &&
            Near(arch.lossyScale, original.lossyScale) &&
            Near(arch.GetComponent<MeshRenderer>().bounds.center, new Vector3(-5.448f, .1735f, moving.position.z)));
        Expect("both tunnel sides follow the bookcase at the original width", Side(Vector3.left) && Side(Vector3.right));
        Expect("20 cm rat fits under both bookcase arches and out the far side", NorthRatTunnel());
        Expect("the rat cannot cut through the books", Physics.OverlapCapsule(
            new Vector3(-5, 1.24f, moving.position.z), new Vector3(-5.95f, 1.24f, moving.position.z),
            .10f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore).Contains(guard));
        var finish = Find("wall (46)").Find("Plane.021").GetComponent<MeshRenderer>().sharedMaterial;
        var timber = Find("plankje (4)").GetComponent<MeshRenderer>().sharedMaterial;
        bool Face(float x, float y, Material material, float distance)
        {
            var hits = Physics.RaycastAll(new Vector3(x, y, 4.21f), Vector3.forward, .74f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                .Where(h => !h.rigidbody && !h.collider.GetComponentInParent<PlayerController>()).ToArray();
            return hits.Length == 1 && Mathf.Abs(hits[0].distance - distance) < .002f &&
                hits[0].collider is MeshCollider solid && solid.transform.IsChildOf(hall.transform) &&
                solid.TryGetComponent<MeshFilter>(out var filter) && filter.sharedMesh == solid.sharedMesh &&
                solid.TryGetComponent<MeshRenderer>(out var mesh) && mesh.enabled && !mesh.forceRenderingOff &&
                mesh.sharedMaterial == material;
        }
        // 跨接缝两侧各 3 毫米，保留倒角的真实深度。原来墙纸与木板共面的区域只应命中木柱。
        foreach (float y in new[] { .14f, 1.48f, 2.55f })
            Expect($"north post and wallpaper seam y={y:F2}", Face(-6.203f, y, finish, .59f) &&
                Face(-6.197f, y, timber, .61248f) && Face(-6.10f, y, timber, .59f) && Face(-6, y, timber, .59f));
        Expect("no dining or rear changes", !NativeReorder.LongTableMoved && !NativeReorder.BackRoomsSwapped);
        var torch = hall.transform.Find(NativeNorth.TorchName);
        Expect("single threshold, two lights and one lit torch beside the dining entrance",
            hall.GetComponentsInChildren<MeshRenderer>().Length == 29 &&
            hall.GetComponentsInChildren<Light>().Length == 3 && torch && torch.gameObject.activeInHierarchy &&
            Near(torch.position, NativeNorth.TorchPoint) && !torch.GetComponentInChildren<Collider>() &&
            torch.GetComponentsInChildren<Renderer>().Length == 3 &&
            torch.GetComponentsInChildren<Renderer>().All(r => r.enabled && !r.forceRenderingOff) &&
            torch.GetComponentInChildren<Light>().enabled &&
            hall.GetComponentsInChildren<BoxCollider>().Count(c => c.name == "Flush threshold" &&
                c.enabled && Near(c.bounds.center, new Vector3(-9, -.05f, 3))) == 1);
    }

    private static IEnumerator NorthOpen(BookInteractable book, RatController rat)
    {
        yield return ReorderWalk("north-closed-tunnel", rat, NorthTunnelWalk, null, oneWay: true);
        // 定位到旧夹点附近。直接调用原拉书动作，验证原动画和位移，不把这一步算作瞄准检查。
        ReorderPosition(rat, new Vector3(-5.50f, 0, 4.21f), Vector3.forward);
        yield return Delay(.35f);
        bool ready = book.IsSpawned && !book.IsOpenVar.Value && book.CanBeInteractedBy(rat) &&
            !book.CanBeInteractedBy(Exercises.Chef) && LayoutDrills.Standing(rat, new Vector3(-5.5f, 0, 4.21f), .08f);
        Check("north rat at old pinch point and original book available", ready);
        if (!ready)
            yield break;
        book.CompleteInstantInteraction(rat);
        float deadline = Time.unscaledTime + Mathf.Max(3f, book.MoveTime * 2 + 1);
        float last = book.BookCaseTransform.position.z;
        bool clear = true, tunnelClear = true;
        while (Time.unscaledTime < deadline)
        {
            yield return null;
            var p = book.BookCaseTransform.position;
            Physics.SyncTransforms();
            tunnelClear &= NorthRatTunnel();
            clear &= Mathf.Abs(p.x + 5.62f) < .003f && p.z >= last - .001f && p.z <= 7.381f &&
                !rat.IsStuck && LayoutDrills.Flat(rat.CharacterController.bounds.center -
                    new Vector3(-5.5f, 0, 4.21f)).magnitude < .10f;
            last = p.z;
            if (book.IsOpenVar.Value && p.z >= 7.379f)
                break;
        }
        yield return Delay(.18f);
        Check("north rat tunnel stays clear while the bookcase slides", tunnelClear);
        Check("north book slides north without moving the rat", clear && book.IsOpenVar.Value &&
            Near(book.BookCaseTransform.position, new Vector3(-5.62f, 1.400215f, 7.38f)) &&
            !book.CanBeInteractedBy(rat));
        yield return ReorderWalk("north-open-tunnel", rat, NorthTunnelWalk, null, oneWay: true);
    }
}
