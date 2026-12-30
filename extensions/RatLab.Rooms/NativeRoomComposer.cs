using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RatLab.Rooms;

/// <summary>在餐厅内组合完整的原生房间。只引用本局已有的网格、材质和碰撞，扩建根负责统一回收。</summary>
internal static class NativeRoomComposer
{
    private const string Prefix = "RatLab · ";
    private const float Height = 4.4f;

    // 所有输入均为世界坐标。门位取原房外围任意两米格边的中心。跨缝木套由 NativeDoorways 统一放置。
    internal static GameObject Build(Transform root, Bounds source, Vector3 sourceDoor, Vector3 destinationDoor,
        int yaw, params Vector3[] moreDoors) => Assemble(root, source, sourceDoor, destinationDoor, yaw, moreDoors, false, false);

    internal static GameObject BuildAnnex(Transform root, Bounds source, Vector3 sourceDoor, Vector3 destinationDoor,
        Vector3 second, int passageRoom)
    {
        bool turned = passageRoom is 4 or 5;
        if (turned)
        {
            // 房间转半圈时先反推两处源门，世界中的办公室门和储藏室门保持原位。
            var twiceCenter = Vector3.Scale(source.center, new Vector3(2, 0, 2));
            sourceDoor = twiceCenter - sourceDoor;
            second = twiceCenter - second;
        }
        return Assemble(root, source, sourceDoor, destinationDoor, turned ? 180 : 0, new[] { second },
            false, false, passageRoom);
    }

#if RATLAB_PRACTICE
    // 南北双厨只连两扇门，同样需要移开西墙货架。
    internal static GameObject BuildKitchenPassage(Transform root, Bounds source, Vector3 sourceDoor,
        Vector3 destinationDoor, int yaw, Vector3 otherDoor) =>
        Assemble(root, source, sourceDoor, destinationDoor, yaw, new[] { otherDoor }, true, false);
#endif

    // 借原储藏室的结构和照明。室内货物是随刷物点搬来的原件。
    internal static void ReorderedShell(Transform root, bool east)
    {
        var source = new Bounds(new Vector3(-2, 2.4f, -18), new Vector3(8, 5.2f, 10));
        var area = east ? NativeEastLoop.Area : NativeDispatch.Area;
        var doors = east ? new List<Vector3> { NativeEastLoop.Storage, NativeEastLoop.Wash }
            : new List<Vector3> { NativeDoorways.Office, NativeDoorways.Store, NativeDispatch.Kitchen };
        int visuals = 0, solids = 0;
        Perimeter(root, source, doors, new List<Bounds>(), false, 0, ref visuals, ref solids, area);

        // 与原补光保持同一偏移，只借吊灯的静态部件，不复制开关、灯控或声音。
        var offset = east ? new Vector3(5.859f, 0, .974f) : area.center - source.center;
        NativeRoomLights.Build(root, source, Vector3.zero, offset, 0);
        var original = Array.Find(root.gameObject.scene.GetRootGameObjects(), go => go.name == "Lamp (6)");
        if (!original || !original.activeInHierarchy || !original.GetComponent<Lamp>())
            throw new InvalidOperationException("Missing active storage pendant.");
        var lamp = new GameObject(Prefix + "Pendant").transform;
        lamp.SetParent(root, false);
        lamp.SetPositionAndRotation(original.transform.position + offset, original.transform.rotation);
        lamp.localScale = original.transform.lossyScale;
        Copy(original.transform.Find("lampje"), lamp);
        Copy(original.transform.Find("Sphere"), lamp);

        static void Copy(Transform from, Transform parent)
        {
            if (!from || !from.TryGetComponent<MeshRenderer>(out var mesh) || mesh.isPartOfStaticBatch ||
                !from.TryGetComponent<MeshFilter>(out var filter) || !filter.sharedMesh)
                throw new InvalidOperationException("Missing storage pendant mesh.");
            var target = new GameObject(Prefix + from.name).transform;
            target.SetParent(parent, false);
            target.SetLocalPositionAndRotation(from.localPosition, from.localRotation);
            target.localScale = from.localScale;
            Visual(target.gameObject, mesh, filter.sharedMesh);
            if (from.TryGetComponent<MeshCollider>(out var collider) && collider.enabled && !collider.isTrigger)
                Solid(target.gameObject, collider);
            foreach (Transform child in from)
                if (child.gameObject.activeSelf)
                    Copy(child, target);
        }
    }

    internal static GameObject BuildKitchenPassage(Transform root, Bounds source, Vector3 sourceDoor,
        Vector3 destinationDoor, int yaw, Vector3 otherDoor, Vector3 link, bool mouseOnly) =>
        Assemble(root, source, sourceDoor, destinationDoor, yaw, new[] { otherDoor, link }, true, mouseOnly);

    private static GameObject Assemble(Transform root, Bounds source, Vector3 sourceDoor, Vector3 destinationDoor,
        int yaw, Vector3[] moreDoors, bool kitchenPassage, bool mouseOnly, int passageRoom = 0)
    {
        bool passage = passageRoom != 0;
        var group = new GameObject(Prefix + "Native room");
        group.SetActive(false);
        try
        {
            group.transform.SetParent(root, false);
            group.transform.SetPositionAndRotation(destinationDoor, Quaternion.Euler(0, yaw, 0));
            var origin = new GameObject(Prefix + "Structure").transform;
            origin.SetParent(group.transform, false);
            origin.localPosition = -sourceDoor;
            var nodes = new Dictionary<Transform, Transform>();
            var eligible = new Dictionary<Transform, bool>();
            var scene = root.gameObject.scene;
            var lo = source.min;
            var hi = source.max;
            var doors = new List<Vector3>(moreDoors) { sourceDoor };
            var clear = new List<Bounds>();
            var omitted = new HashSet<Transform>();
            var renderers = Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None);
            var colliders = Object.FindObjectsByType<Collider>(FindObjectsSortMode.None);
            int visuals = 0, solids = 0;

            // 中间地板铺满整个房间，墙面、门洞和踢脚线单独沿外围放置。
            Perimeter(origin, source, doors, clear, mouseOnly, passageRoom, ref visuals, ref solids);
            // 这里是两间厨房之间的第三个出口。门旁的架子和物品要一起搬，不能按门洞截掉一半。
            if (kitchenPassage && clear.RemoveAll(b => b.Contains(new Vector3(-5, 1.57f, -10))) != 1)
                throw new InvalidOperationException("Kitchen shelf slot not found.");
            foreach (var part in renderers)
                if (part.gameObject.scene == scene && part.enabled)
                    ClearPath(part.transform, part.bounds);
            foreach (var part in colliders)
                if (part.gameObject.scene == scene && part.enabled && !part.isTrigger)
                    ClearPath(part.transform, part.bounds);

            foreach (var part in renderers)
            {
                if (part.gameObject.scene != scene || !part.enabled || part.isPartOfStaticBatch ||
                    !Inside(part.bounds) || !Allowed(part.transform) ||
                    !part.TryGetComponent<MeshFilter>(out var filter) || !filter.sharedMesh)
                    continue;
                Visual(Node(part.transform).gameObject, part, filter.sharedMesh);
                visuals++;
            }

            foreach (var part in colliders)
            {
                if (part.gameObject.scene != scene || !part.enabled || part.isTrigger || part.attachedRigidbody ||
                    !Inside(part.bounds) || !Allowed(part.transform))
                    continue;
                if (Solid(Node(part.transform).gameObject, part))
                    solids++;
            }

            if (kitchenPassage)
                MoveShelves(origin, nodes);
            if (passageRoom == 3)
                ArrangeSortingRoom(origin, nodes);
            int lights = NativeRoomLights.Build(group.transform, source, sourceDoor, destinationDoor, yaw);
            group.SetActive(true);
            Debug.Log($"[RatLab.Rooms] Native {sourceDoor} -> {destinationDoor}, yaw {yaw}: " +
                $"{visuals} renderers, {solids} colliders, {lights} lights.");
            return group;

            // 原版地面和墙由两米小块及整房地板组成。按几何中心选，跳过门槛、跨房梁和地下鼠道。
            bool Inside(Bounds b)
            {
                var p = b.center;
                return p.x > lo.x + .002f && p.x < hi.x - .002f && p.z > lo.z + .002f && p.z < hi.z - .002f &&
                    p.y >= lo.y && p.y <= hi.y && b.min.y < sourceDoor.y + Height && b.max.y >= sourceDoor.y &&
                    b.min.x >= lo.x - .22f && b.max.x <= hi.x + .22f &&
                    b.min.z >= lo.z - .22f && b.max.z <= hi.z + .22f;
            }

            // 新开的口子可能原本摆有整架杂物。按家具根移除，节日布置仅移除对应的一件。
            void ClearPath(Transform t, Bounds bounds)
            {
                if (!Inside(bounds) || !clear.Exists(bounds.Intersects))
                    return;
                while (t.parent && !t.parent.GetComponent<SetActiveBasedOnTheme>())
                    t = t.parent;
                if (!Shell(t.name))
                    omitted.Add(t);
            }

            bool Allowed(Transform t)
            {
                if (eligible.TryGetValue(t, out bool result))
                    return result;
                if (t == root || omitted.Contains(t) || (!t.parent && Shell(t.name)) ||
                    (passage && ShortcutRoute.SkipAnnexCopy(t.name, t.parent ? t.parent.name : null)) ||
                    (passageRoom == ShortcutRoute.Pantry && !t.parent && NativePantry.AtHatch(t.name)) ||
                    t.gameObject.layer != 0 || t.name.StartsWith(Prefix, StringComparison.Ordinal) ||
                    t.name is "ChefBlocker" or "WaterPlane" or "HauntedTapePlane" ||
                    t.name.StartsWith("doorframe", StringComparison.Ordinal) ||
                    (t.parent && t.parent.name == "PlayTapeInteractable" && t.name != "vhs_player") ||
                    (t.parent && !Allowed(t.parent)))
                    return eligible[t] = false;
                // 柜台和吊柜的根也挂有网络组件。只有已核对的固定家具可借用几何，脚本一概不复制。
                foreach (var c in t.GetComponents<Component>())
                    if (!c || c is Rigidbody || c.GetType().Name is "Animation" or "Animator" ||
                        c is MonoBehaviour and not (SurfaceData or Lamp or SetActiveBasedOnTheme or
                            HideInObject or CeilingFanRotater) && !Fixture(t.root.name, c))
                        return eligible[t] = false;
                return eligible[t] = true;
            }

            // 保留祖先局部变换，避免非均匀缩放或镜像家具用 lossyScale 重建后碰撞错位。
            Transform Node(Transform original)
            {
                if (nodes.TryGetValue(original, out var known))
                    return known;
                var parent = original.parent ? Node(original.parent) : origin;
                var copy = new GameObject(Prefix + original.name).transform;
                copy.SetParent(parent, false);
                // 原版抽屉可能开局随机拉开。副本不跟随网络插值，柜门和抽屉固定在闭合姿态。
                copy.localPosition = original.TryGetComponent<DrawerInteractable>(out var drawer)
                    ? drawer.NormalPos : original.localPosition;
                copy.localRotation = original.TryGetComponent<RotatingDoorInteractable>(out var door)
                    ? Quaternion.Euler(door.NormalAngle) : original.localRotation;
                // 吊扇在开局遮罩下也在转动。不同端建图时刻不同，副本统一取原静止姿态。
                if (passage && original.TryGetComponent<CeilingFanRotater>(out _))
                    copy.localRotation = Quaternion.Euler(180, 0, 0);
                copy.localScale = original.localScale;
                CopySurface(original, copy.gameObject);
                return nodes[original] = copy;
            }
        }
        catch
        {
            group.SetActive(false);
            Object.Destroy(group);
            throw;
        }
    }

    // 货架下沿离地约 32 cm。两排对齐办公室门，鼠能直穿，厨师可绕两侧或在架间横切。
    // 坐标沿用原储藏室。架上的罐头、袋装食品、箱子和节日礼物各有独立的根，需跟随整排转动。
    private static void ArrangeSortingRoom(Transform origin, Dictionary<Transform, Transform> nodes)
    {
        var turn = Quaternion.Euler(0, 90, 0);
        bool north = false, south = false;
        int chairs = 0;
        foreach (var (source, copy) in nodes)
        {
            if (source.parent && !source.parent.GetComponent<SetActiveBasedOnTheme>())
                continue;
            var p = source.position;
            if (source.name is "chair_v2 (31)" or "chair_v2 (32)")
            {
                // 同一摞椅子移向东墙，给右侧保留完整通道。
                copy.position = origin.TransformPoint(p + new Vector3(.35f, 0, .10f));
                chairs++;
                continue;
            }
            if (p.y is < .1f or > 3.2f)
                continue;
            Vector3 pivot, target;
            if (p.x is > -2.34f and < -1.20f && p.z is > -21.20f and < -19.23f)
            {
                pivot = new Vector3(-1.770f, 0, -20.224f);
                target = new Vector3(-1.48f, 0, -17.02f);
                north |= source.name == "stellingkast (2)";
            }
            else if (p.x is > .76f and < 1.86f && p.z is > -20.68f and < -18.87f)
            {
                pivot = new Vector3(1.310f, 0, -19.774f);
                target = new Vector3(-1.48f, 0, -19.42f);
                south |= source.name == "stellingkast (9)";
            }
            else
                continue;
            copy.SetPositionAndRotation(origin.TransformPoint(target + turn * (p - pivot)),
                origin.rotation * turn * source.rotation);
        }
        if (!north || !south || chairs != 2)
            throw new InvalidOperationException("Missing sorting room shelves or chairs.");
    }

    // 全部坐标为原厨房世界坐标。只变换副本的静态根，食品和节日礼物保持相对架子的原始姿态。
    private static void MoveShelves(Transform origin, Dictionary<Transform, Transform> nodes)
    {
        bool north = false, east = false, box = false;
        foreach (var (source, copy) in nodes)
        {
            var pos = source.position;
            if (source.name == "cardboardbox_with_hole (1)" && source.parent &&
                source.parent.name == "CardboardStack (1)")
            {
                // 东墙的纸箱移到原货架后角，开口转向可通行的一侧。
                Shift(pos, new Vector3(-5.19f, pos.y, -11.65f), 90);
                box = true;
                continue;
            }
            if (source.parent && !source.parent.GetComponent<SetActiveBasedOnTheme>())
                continue;
            if (pos.x is < -5.76f or > -4.72f || pos.z is < -11.86f or > -8.30f || pos.y is < .1f or > 3.1f)
                continue;
            if (pos.z < -10.08f)
            {
                Shift(new Vector3(-5.243f, 0, -10.978f), new Vector3(-3, 0, 2.20f), 90);
                north |= source.name == "stellingkast (11)";
            }
            else
            {
                Shift(new Vector3(-5.243f, 0, -9.179226f), new Vector3(1.22f, 0, -4.29f), 180);
                east |= source.name == "stellingkast (12)";
            }

            void Shift(Vector3 pivot, Vector3 target, int yaw)
            {
                var turn = Quaternion.Euler(0, yaw, 0);
                copy.SetPositionAndRotation(origin.TransformPoint(target + turn * (pos - pivot)),
                    origin.rotation * turn * source.rotation);
            }
        }
        if (!north || !east || !box)
            throw new InvalidOperationException("Missing original kitchen shelves or cardboard box.");
    }

    private static bool Fixture(string root, Component component)
    {
        // 原房重组里录像机托住电视，电脑托住节日礼物。餐厅扩建已在 Allowed 中排除这些设备。
        if (root == "PlayTapeInteractable")
            return component is Unity.Netcode.NetworkObject or PlayTapeInteractable or HighlightIfActive;
        if (root == "ComputerInteractable")
            return component is Unity.Netcode.NetworkObject or Computer or HighlightIfActive or
                NumpadInteractable or ComputerSpecialKeyInteractable;
        if (root is not ("SinkInteractable" or "GasLeakGoal" or "moccamaster" or "Microwave" or "Microwave (1)" or
            "Fridge" or "Fridge (1)" or "Fridge (2)") && !root.StartsWith("Kastje (", StringComparison.Ordinal) &&
            !root.StartsWith("Cabinet (", StringComparison.Ordinal))
            return false;
        return component is Unity.Netcode.NetworkObject or RotatingDoorInteractable or DrawerInteractable or
            FMODUnity.StudioEventEmitter or SetEmitterOcclusion or HighlightIfActive or SinkOverflow or
            RequireBotInteraction_Faucet or OpenFaucetInteractable or GasLeakGoal or FurnaceDialInteractable or
            MicrowaveTimerInteractable or CoffeeMachineInteractable;
    }

    private static void CopySurface(Component original, GameObject copy)
    {
        if (!original.TryGetComponent<SurfaceData>(out var surface))
            return;
        var data = copy.AddComponent<SurfaceData>();
        data.MySurfaceType = surface.MySurfaceType;
        data.DisplacementType = surface.DisplacementType;
    }

    private static void Visual(GameObject target, MeshRenderer part, Mesh mesh)
    {
        target.AddComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = target.AddComponent<MeshRenderer>();
        renderer.sharedMaterials = NativeRoomLights.Materials(part);
        renderer.shadowCastingMode = part.shadowCastingMode;
        renderer.receiveShadows = part.receiveShadows;
        renderer.renderingLayerMask = part.renderingLayerMask;
        renderer.allowOcclusionWhenDynamic = false;
    }

    // 隔断与传菜间共用。按世界轴对齐的包围盒放一块原板，正反两面的可见网格与碰撞同源。
    internal static void Panel(Transform parent, Transform donor, Quaternion rotation, Vector3 center, Vector3 size)
    {
        if (!donor || !donor.TryGetComponent<MeshFilter>(out var filter) || !filter.sharedMesh ||
            !donor.TryGetComponent<MeshCollider>(out var collider) || collider.sharedMesh != filter.sharedMesh ||
            collider.isTrigger || collider.convex || !collider.enabled ||
            !donor.TryGetComponent<MeshRenderer>(out var mesh) || mesh.isPartOfStaticBatch)
            throw new InvalidOperationException("Missing restaurant divider mesh.");

        var box = filter.sharedMesh.bounds;
        var local = Quaternion.Inverse(rotation) * size;
        var scale = new Vector3(Mathf.Abs(local.x) / box.size.x, Mathf.Abs(local.y) / box.size.y,
            Mathf.Abs(local.z) / box.size.z);
        var item = new GameObject(Prefix + donor.name);
        item.transform.SetParent(parent, false);
        item.transform.localScale = scale;
        item.transform.SetPositionAndRotation(center - rotation * Vector3.Scale(box.center, scale), rotation);
        Visual(item, mesh, filter.sharedMesh);
        Solid(item, collider);
    }

    private static bool Solid(GameObject target, Collider part)
    {
        Collider copy;
        if (part is MeshCollider mesh && mesh.sharedMesh)
        {
            var collider = target.AddComponent<MeshCollider>();
            collider.cookingOptions = mesh.cookingOptions;
            collider.convex = mesh.convex;
            collider.sharedMesh = mesh.sharedMesh;
            copy = collider;
        }
        else if (part is BoxCollider box)
        {
            var collider = target.AddComponent<BoxCollider>();
            collider.center = box.center;
            collider.size = box.size;
            copy = collider;
        }
        else
            return false;
        copy.sharedMaterial = part.sharedMaterial;
        copy.contactOffset = part.contactOffset;
        return true;
    }

    // 原房的地面、墙片和转角统一由 Perimeter 装配，不再随家具复制第二次。
    private static bool Shell(string name)
    {
        int suffix = name.IndexOf(" (", StringComparison.Ordinal);
        string model = suffix < 0 ? name : name.Substring(0, suffix);
        return model is "wall" or "doorway" or "orderwindow" or "wall_with_rathole" or "wall_ventilation_hole" or
            "corner_90_degrees" or "corner_90_degrees_with_rathole" or "floor_hole" or "floor_ceiling_hole" or
            "ceiling_wall" or "floor" or "floor_new";
    }

    private static void Perimeter(Transform origin, Bounds source, List<Vector3> doors, List<Bounds> clear,
        bool mouseOnly, int passageRoom, ref int visuals, ref int solids, Bounds? footprint = null)
    {
        bool turned = passageRoom is 4 or 5;
        var area = footprint ?? source;
        var originals = origin.gameObject.scene.GetRootGameObjects();
        var (wall, gate, corner, middle) = (Mathf.RoundToInt(source.min.x), Mathf.RoundToInt(source.min.z)) switch
        {
            (-14, -7) => (Find("wall (46)"), Find("doorway (10)"), Find("corner_90_degrees (18)"), Find("floor (9)")),
            (-6, -23) => (Find("wall (60)"), Find("doorway (9)"), Find("corner_90_degrees (16)"), Find("floor_new (1)")),
            (-6, -13) => (Find("wall (29)"), Find("doorway (4)"), Find("corner_90_degrees (10)"), Find("floor (10)")),
            _ => throw new ArgumentException($"Unknown restaurant room at {source.min}.")
        };
        var core = middle.GetComponent<MeshRenderer>();
        if (!core || !core.enabled || !middle.GetComponent<MeshCollider>() ||
            Mathf.Abs(core.bounds.size.x + 4 - source.size.x) > .01f ||
            Mathf.Abs(core.bounds.size.z + 4 - source.size.z) > .01f)
            throw new InvalidOperationException("Missing native restaurant floor.");
        var lo = area.min;
        int rowCount = Mathf.RoundToInt(area.size.z * .5f);
        int colCount = Mathf.RoundToInt(area.size.x * .5f);
        int parts = 0, exits = 0;
        // 三个原房的整块地面沿局部 X/Y 铺设，Z 为高度。地板、吊顶与夹层都用世界三平面投射，
        // 扩大水平尺寸不改变木纹密度。整间只留一份原生水平网格和它的碰撞，避免分块接缝。
        var deck = new GameObject(Prefix + middle.name).transform;
        deck.SetParent(origin, false);
        deck.localPosition = new Vector3(area.center.x, 0, area.center.z);
        deck.localRotation = middle.rotation;
        deck.localScale = Vector3.Scale(middle.lossyScale, new Vector3(
            area.size.x / core.bounds.size.x, area.size.z / core.bounds.size.z, 1));
        Copy(middle, deck);

        for (int x = 0; x < colCount; x++)
        {
            for (int z = 0; z < rowCount; z++)
            {
                var dx = x == 0 ? Vector3.left : x == colCount - 1 ? Vector3.right : Vector3.zero;
                var dz = z == 0 ? Vector3.back : z == rowCount - 1 ? Vector3.forward : Vector3.zero;
                if (dx == Vector3.zero && dz == Vector3.zero)
                    continue;
                var center = new Vector3(lo.x + 1 + 2 * x, 0, lo.z + 1 + 2 * z);
                // 洗杯后廊的北门排前移 55 厘米，只有正中的两块直墙加长。门洞、转角保持原比例。
                if (footprint.HasValue && NativeReorder.WithEastLoop)
                {
                    float extra = area.size.z - 2 * rowCount;
                    if (z == rowCount - 1)
                        center.z += extra;
                    else if (z == 1)
                    {
                        center.z += extra * .5f;
                        Tile(wall, center, dx, Vector3.zero, span: 2 + extra);
                        continue;
                    }
                }
                bool doorX = dx != Vector3.zero && Open(center, dx);
                bool doorZ = dz != Vector3.zero && Open(center, dz);
                if (passageRoom == ShortcutRoute.Pantry && x == colCount - 1 && z >= rowCount - 2)
                {
                    // 东北两格和原厨房共用 NativePantry 的开孔墙。转角只补北面直墙。
                    if (dz == Vector3.forward)
                        Tile(wall, center, dz, dx);
                    continue;
                }
                if (mouseOnly && x == 0 && z < 2)
                {
                    // 两间厨房用同一套局部坐标，另一间整体转 180°。原孔偏 0.60，横向放大后反向补 0.90。
                    if (z == 0)
                    {
                        Tile(wall, center, Vector3.back, Vector3.zero, clipTile: true);
                        Tile(wall, new Vector3(-5, 0, -12.7f), Vector3.left, Vector3.back, span: .60f);
                    }
                    else
                    {
                        if (!doorX || doorZ || wall.name != "wall (29)")
                            throw new InvalidOperationException("Unexpected kitchen mouse passage.");
                        var arch = Find("wall_with_rathole (2)");
                        Tile(arch, new Vector3(-5, 0, -10.9f), Vector3.left, Vector3.zero, span: 3f);
                        Tile(wall, new Vector3(-5, 0, -9.2f), Vector3.left, Vector3.zero, span: .40f);
                    }
                    continue;
                }
                if (dx != Vector3.zero && dz != Vector3.zero && !doorX && !doorZ)
                {
                    Tile(corner, center, dx + dz, Vector3.zero);
                    continue;
                }
                // 转角的一侧开门时，另一侧的直墙只延伸到门墙内面。
                if (dx != Vector3.zero)
                    Tile(doorX ? gate : wall, center, dx, doorZ && !doorX ? dz : Vector3.zero);
                if (dz != Vector3.zero)
                    Tile(doorZ ? gate : wall, center, dz, doorX && !doorZ ? dx : Vector3.zero);
            }
        }
        if (exits != doors.Count)
            throw new ArgumentException("Each restaurant door must occupy a separate two-metre wall segment.");
        visuals += parts;
        solids += parts;
        return;

        Transform Find(string name)
        {
            var found = Array.Find(originals, go => go.name == name);
            if (!found)
                throw new InvalidOperationException($"Missing restaurant piece: {name}.");
            return found.transform;
        }

        bool Open(Vector3 center, Vector3 outward)
        {
            if (!doors.Exists(point => (point - center - outward).sqrMagnitude < .0001f))
                return false;
            exits++;
            // 现成门口已留出通道。宽一些的清理范围可能只碰到箱堆下层，让上层悬空。
            if (Array.Exists(originals, go => go.name.StartsWith("doorway (", StringComparison.Ordinal) &&
                (go.transform.position - center).sqrMagnitude < .0001f &&
                Vector3.Dot(go.transform.right, outward) > .99f))
                return true;
            var size = new Vector3(1.65f, 3.1f, 1.65f) +
                new Vector3(Mathf.Abs(outward.x), 0, Mathf.Abs(outward.z)) * .37f;
            // 仅调整转向副本。备货间避开旁侧整架货物，值班室多清掉出口处的盆栽和地上酒瓶。
            if (turned && center == new Vector3(-3, 0, -22))
                size.x = 1.30f;
            if (turned && center == new Vector3(-13, 0, 2))
            {
                center.x += .75f;
                size.x += 1.50f;
            }
            clear.Add(new Bounds(center + Vector3.up * 1.57f, size));
            return true;
        }

        void Tile(Transform donor, Vector3 center, Vector3 outward, Vector3 stopAt, float span = 2f, bool clipTile = false)
        {
            var facing = donor == corner
                ? (donor.position.x < source.center.x ? Vector3.left : Vector3.right) + Vector3.forward
                : donor == gate && donor.name == "doorway (9)" ? Vector3.forward : Vector3.right;
            var rotation = Quaternion.LookRotation(outward) * Quaternion.Inverse(Quaternion.LookRotation(facing));
            var holder = new GameObject(Prefix + donor.name).transform;
            holder.SetParent(origin, false);
            holder.localPosition = center;
            holder.localRotation = rotation * donor.rotation;
            holder.localScale = donor.lossyScale;
            CopySurface(donor, holder.gameObject);
            if (stopAt != Vector3.zero)
            {
                // 只缩短与相邻墙体相接的一端。
                holder.localPosition -= stopAt * .10f;
                span -= .20f;
            }
            holder.localScale = Vector3.Scale(holder.localScale, new Vector3(1, span * .5f, 1));
            if (donor.name == "wall_with_rathole (2)")
            {
                // 只借原生开孔墙体、弧面瓷砖和分段踢脚线。地板与地下墙不重复铺设。
                Trim(donor.Find("Plane.045"), holder);
            }
            else if (donor == gate)
            {
                Trim(donor.Find("Plane.036"), holder);
                Trim(donor.Find("Cube.102"), holder);
            }
            else
                Trim(donor.Find(donor == corner ? "Plane.043" : "Plane.021"), holder, stopAt, span, clipTile);
        }

        void Trim(Transform part, Transform parent, Vector3 stopAt = default, float span = 2f, bool clipTile = false)
        {
            if (!part)
                throw new InvalidOperationException("Missing restaurant wall panel.");
            var copy = new GameObject(Prefix + part.name).transform;
            copy.SetParent(parent, false);
            copy.localPosition = part.localPosition;
            copy.localRotation = part.localRotation;
            copy.localScale = part.localScale;
            if (stopAt != Vector3.zero && part.name == "Cube.332")
            {
                copy.localPosition -= parent.InverseTransformVector(origin.TransformVector(stopAt * .025f));
                copy.localScale = Vector3.Scale(copy.localScale, new Vector3(1, (span - .05f) / span, 1));
            }
            else if (clipTile && part.name == "Plane.042")
            {
                // 西墙瓷砖已覆盖南墙最左侧的 21 cm。回缩盖面，保留底墙和原有踢脚线。
                copy.localPosition += parent.InverseTransformVector(origin.TransformVector(Vector3.right * .105f));
                copy.localScale = Vector3.Scale(copy.localScale, new Vector3(1, .895f, 1));
            }
            Copy(part, copy);
            foreach (Transform child in part)
                if (child.gameObject.activeSelf)
                    Trim(child, copy, stopAt, span, clipTile);
        }

        void Copy(Transform part, Transform target)
        {
            if (!part.TryGetComponent<MeshRenderer>(out var renderer) || !renderer.enabled ||
                renderer.isPartOfStaticBatch || !part.TryGetComponent<MeshFilter>(out var filter) || !filter.sharedMesh ||
                !part.TryGetComponent<MeshCollider>(out var collider) || !collider.enabled || collider.isTrigger ||
                !Solid(target.gameObject, collider))
                throw new InvalidOperationException($"Incomplete restaurant panel: {part.name}.");
            Visual(target.gameObject, renderer, filter.sharedMesh);
            CopySurface(part, target.gameObject);
            parts++;
        }
    }
}
