#if RATLAB_TRIALS
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace RatLab.Rooms;

/// <summary>
/// 跃层餐厅。原来的天花板就是二楼的楼板，中间敞开一块能看见楼下。厨师走两座对角的楼梯，
/// 老鼠还能钻吧台顶上的原版鼠道、爬东北角的花架，也敢从中空往下跳。
/// </summary>
internal static class NativeLoft
{
    internal const int Layout = ShortcutRoute.LoftLayout;
    internal const string RootName = "RatLab · Loft";

    // 原版顶板厚 4.30～4.40 米，房梁顶 4.45 米。二楼地板盖过房梁，只有中空那一段房梁露在外面，老鼠能走。
    internal const float Floor = 4.46f;
    private const float Under = NativeReorder.CeilingY, DuctRoof = 4.90f, West = 6f, RailTop = .95f, RailLow = .45f;
    // 二楼的外墙照一楼翻一份，门也翻，只是画面，推不开。
    // 二楼：x 6～16，z -11～9。中空和两处梯井从里面挖掉。
    private static readonly Rect Hall = Rect.MinMaxRect(West, -11f, 16f, 9f);
    private static readonly Rect Atrium = Rect.MinMaxRect(7.7f, 1f, 14f, 7f), StairsA = Rect.MinMaxRect(6.1f, 1f, 7.7f, 7f), StairsB = Rect.MinMaxRect(14f, -9f, 16f, -5f),
        Shaft = Rect.MinMaxRect(12.6f, 7.9f, 13.3f, 8.7f);
    internal static readonly Vector3 RingSpot = new(8.1f, Floor + 1.58f, -5.2f);
    private static readonly string[] Shell = { "wall", "corner_", "floor", "doorway", "BigWindow", "zuil", "WorkingDoor", "door_to_outside" };
    private static readonly string[] Passes = { "GBuffer", "DepthOnly", "DepthForwardOnly", "Forward", "ForwardOnly", "MotionVectors", "ShadowCaster" };

    private static GameObject _root;
    private static Material _clear;
    private static readonly List<Action> Undo = new();
    private static readonly List<Object> Owned = new();

    internal static bool Active => _root && _root.activeSelf;

    internal static void Select(NativeReorder.Plan plan)
    {
        var up = Vector3.up * Floor;
        // 东窗两张长桌挡着楼梯 B，和高脚桌一起搬上二楼。
        Carry(plan, new Vector2(14.55f, 1f), 1.55f, new Vector2(11.6f, -3.4f), up);
        Carry(plan, new Vector2(14.55f, -2.82f), 1.55f, new Vector2(11.6f, -7.6f), up);
        Carry(plan, new Vector2(14.32f, 5.03f), 1.5f, new Vector2(8.1f, -5.6f), up);
        // 两张圆桌摆到吊灯正下方，从灯上跳下来刚好落在桌面。
        Carry(plan, new Vector2(10.735f, 4.94f), 1.5f, new Vector2(9.6f, 4f), default);
        Carry(plan, new Vector2(10.035f, 1.04f), 1.5f, new Vector2(12.4f, 5.2f), default);
        // 戒指搁在楼上的高脚桌上，鼠窝都在楼下。桌面高 1.54 米，盒子和戒指照原来的高低差放。
        plan.Move(plan.Find("ring_box", -10.668f, -6.436f), RingSpot, Quaternion.identity);
        plan.Move(plan.Find("RingInteractable", -10.664f, -6.429f), RingSpot + new Vector3(.004f, .023f, .007f), Quaternion.identity);
        // 北窗那盏灯的吊点没有了，升到二楼的顶上。
        var lamp = plan.Find("Lamp (7)", 11.61f, 5.28f);
        plan.Move(lamp, lamp.position + Vector3.up * Floor, Quaternion.identity);
    }

    // 一桌连椅子、蜡烛、餐具和刷物点整组搬。按原位置的半径认，只认家具和刷物点。
    private static void Carry(NativeReorder.Plan plan, Vector2 from, float radius, Vector2 to, Vector3 lift)
    {
        string[] kinds = { "ReadyTable", "stoel_thick", "chair_v2", "kruk_round", "menu (", "FoodSpawn", "ItemSpawn", "ReservedSignSpawn", "Pepermolen", "Zoutmolen",
            "table_high", "Candle", "bierglas", "viltje" };
        var taken = new HashSet<Transform>();
        foreach (var t in plan.All)
        {
            if (!t || t.position.y is < -.2f or > 2.6f || (new Vector2(t.position.x, t.position.z) - from).magnitude > radius || !Array.Exists(kinds, kind => t.name.StartsWith(kind, StringComparison.Ordinal)))
                continue;
            bool inside = false;
            for (var parent = t.parent; parent && !inside; parent = parent.parent)
                inside = taken.Contains(parent);
            if (inside)
                continue;
            taken.Add(t);
            plan.Move(t, t.position + new Vector3(to.x - from.x, 0, to.y - from.y) + lift, Quaternion.identity);
        }
        if (taken.Count == 0)
            throw new InvalidOperationException($"No furniture near {from} for the loft.");
    }

    internal static void Build(NativeReorder.Plan plan)
    {
        var roots = plan.Scene.GetRootGameObjects();
        _root = new GameObject(RootName);
        var root = _root.transform;
        var meshes = roots.Where(go => go != _root).SelectMany(go => go.GetComponentsInChildren<MeshRenderer>()).Where(mesh => mesh.enabled && mesh.sharedMaterial).ToArray();
        var ceiling = meshes.SelectMany(mesh => mesh.sharedMaterials).First(look => look && look.name == "Ceiling");
        var planks = meshes.SelectMany(mesh => mesh.sharedMaterials).First(look => look && look.name == "FloorPlanks");
        var paint = meshes.SelectMany(mesh => mesh.sharedMaterials).First(look => look && look.name == "Wall2_Painted");
        var wood = meshes.First(mesh => mesh.name == "plankje (4)").sharedMaterial;
        _clear = new Material(ceiling) { name = "RatLab · Open", hideFlags = HideFlags.DontSave };
        foreach (string pass in Passes)
            _clear.SetShaderPassEnabled(pass, false);
        Owned.Add(_clear);

        foreach (var mesh in meshes)
        {
            var box = mesh.bounds;
            string kind = mesh.transform.root.name, look = mesh.sharedMaterial.name;
            bool tile = mesh.sharedMaterials.Any(part => part && part.name == "Ceiling");
            bool open = tile && (box.Overlaps(Atrium) || box.Overlaps(StairsB) || box.Overlaps(Shaft));
            if (mesh.name == "Ceiling")
            {
                // 夹层的顶盖着整间餐厅，只给西边的鼠道留下。
                Off(mesh);
                Off(mesh.GetComponent<Collider>());
                Sheet(root, look: mesh.sharedMaterial, DuctRoof, Rect.MinMaxRect(box.min.x, box.min.z, West, box.max.z), down: true);
                Solid(root, new Vector3((box.min.x + West) * .5f, DuctRoof + .05f, box.center.z), new Vector3(West - box.min.x, .1f, box.size.z));
                continue;
            }
            // 横在楼梯 B 头顶的那根房梁截到梯井边上，不然厨师走到一半会撞头。
            if (look == "CeilingBalk" && box.center.z > StairsB.yMin + .5f && box.center.z < StairsB.yMax - .5f)
            {
                Off(mesh);
                Off(mesh.GetComponent<Collider>());
                Block(root, mesh.sharedMaterial, new Vector3((box.min.x + StairsB.xMin) * .5f, box.center.y, box.center.z), new Vector3(StairsB.xMin - box.min.x, box.size.y, box.size.z));
                continue;
            }
            // 一楼东侧有一道两米宽的隔墙，二楼不砌，不然东边的走廊就断了。
            bool nib = box.center.x is > 13.7f and < 16f && box.center.z is > 2.7f and < 3.3f && box.size.z < .5f;
            if (look == "CeilingWall" && box.max.x > West + .05f && box.min.x > West - .2f)
            {
                Off(mesh);
                if (nib)
                    Off(mesh.GetComponent<Collider>());
                continue;
            }
            if (nib)
                continue;
            if (!Array.Exists(Shell, name => kind.StartsWith(name, StringComparison.Ordinal)) || box.center.x < West || box.center.x > 16.2f || box.center.z is < -11.1f or > 9.1f || box.min.y < -.2f || look == "MuurKruipruimte")
                continue;
            var looks = mesh.sharedMaterials;
            // 敞开的几块不铺二楼地板，只留着当屋顶。
            Copy(root, mesh, open ? looks.Select(part => part.name == "Ceiling" ? part : _clear).ToArray() : looks.Select(part => part.name == "CeilingKruipruimte" ? _clear : part).ToArray());
            if (!open)
                continue;
            Undo.Add(() => { if (mesh) mesh.sharedMaterials = looks; });
            mesh.sharedMaterials = looks.Select(part => part.name == "Ceiling" ? _clear : part).ToArray();
            // 这块地砖的碰撞连着地板和顶板，换成两块平板。
            Off(mesh.GetComponent<Collider>());
            Solid(root, new Vector3(box.center.x, -.05f, box.center.z), new Vector3(box.size.x, .1f, box.size.z));
        }

        // 楼板：二楼整块，减去中空、两处梯井和花架的洞。原来的顶板留着的地方也铺，走起来是同一层。
        foreach (var part in Cut(Rect.MinMaxRect(West, -11f, 16f, 9f), Atrium, StairsA, StairsB, Shaft))
            Solid(root, new Vector3(part.center.x, (Under + Floor) * .5f, part.center.y), new Vector3(part.width, Floor - Under, part.height));
        // 敞开的地砖里没挖掉的边角，补上顶板和地板的画面。
        foreach (var tile in new[] { Rect.MinMaxRect(4f, 1f, 14f, 7f), Rect.MinMaxRect(14f, -9f, 16f, -5f), Rect.MinMaxRect(10f, 7f, 14f, 9f) })
            foreach (var part in Cut(tile, Atrium, StairsA, StairsB, Shaft))
            {
                Sheet(root, ceiling, Under, part, down: true);
                if (part.xMax > West + .01f)
                    Sheet(root, planks, Floor, part, down: false);
            }
        Solid(root, new Vector3(5f, (Under + 4.4f) * .5f, 4f), new Vector3(2f, 4.4f - Under, 6f));
        foreach (var hole in new[] { Atrium, StairsA, StairsB, Shaft })
            Lip(root, wood, hole);

        // 四面墙和屋顶。西墙留一个鼠洞，通进原版鼠道。
        float top = Floor + Under, mid = (4.4f + top) * .5f, tall = top - 4.4f;
        Solid(root, new Vector3(11f, mid, 8.9f), new Vector3(10f, tall, .2f));
        Solid(root, new Vector3(11f, mid, -10.9f), new Vector3(10f, tall, .2f));
        Solid(root, new Vector3(15.9f, mid, -1f), new Vector3(.2f, tall, 20f));
        Solid(root, new Vector3(11f, top + .05f, -1f), new Vector3(10.4f, .1f, 20.4f));
        Block(root, paint, new Vector3(5.9f, mid, -4.1f), new Vector3(.2f, tall, 13.8f));
        Block(root, paint, new Vector3(5.9f, mid, 6.1f), new Vector3(.2f, tall, 5.8f));
        Block(root, paint, new Vector3(5.9f, (4.86f + top) * .5f, 3f), new Vector3(.2f, top - 4.86f, .4f));

        // 楼梯 A 在中空西侧往北上，楼梯 B 在东南窗边往南上。上口对角，下口也对角。
        Stairs(root, wood, new Vector3(6.9f, 0, 1.3f), new Vector3(6.9f, Floor, 7f), 1.5f);
        Stairs(root, wood, new Vector3(14.85f, 0, -3.3f), new Vector3(14.85f, Floor, -9f), 1.5f);

        // 栏杆挡厨师，不挡老鼠：下杆离地 0.45 米。往里退一截，外面留一圈窄沿，老鼠站得住、跳得出去。
        const float ledge = .3f;
        Rail(root, wood, new Vector3(StairsA.xMax + .05f, Floor, Atrium.yMax + ledge), new Vector3(Atrium.xMax + ledge, Floor, Atrium.yMax + ledge));
        Rail(root, wood, new Vector3(Atrium.xMax + ledge, Floor, Atrium.yMax + ledge), new Vector3(Atrium.xMax + ledge, Floor, Atrium.yMin - ledge));
        Rail(root, wood, new Vector3(Atrium.xMax + ledge, Floor, Atrium.yMin - ledge), new Vector3(StairsA.xMin, Floor, Atrium.yMin - ledge));
        Rail(root, wood, new Vector3(StairsB.xMin - .05f, Floor, StairsB.yMin), new Vector3(StairsB.xMin - .05f, Floor, StairsB.yMax + .05f));
        Rail(root, wood, new Vector3(StairsB.xMin - .05f, Floor, StairsB.yMax + .05f), new Vector3(StairsB.xMax - .2f, Floor, StairsB.yMax + .05f));

        // 两盏吊灯：二楼到灯 1.55 米，灯到桌 1.75 米，都没到摔晕的 2 米。
        Chandelier(root, meshes, wood, new Vector3(9.6f, 2.9f, 4f));
        Chandelier(root, meshes, wood, new Vector3(12.4f, 2.9f, 5.4f));

        // 花架：一级级跳上去，顶上穿过楼板。
        float[] shelves = { .95f, 1.85f, 2.75f, 3.6f };
        for (int i = 0; i < shelves.Length; i++)
            Block(root, wood, new Vector3(i % 2 == 0 ? 12.55f : 13.35f, shelves[i], 8.45f), new Vector3(.62f, .05f, .5f));
        foreach (float x in new[] { 12.2f, 13.7f })
            Block(root, wood, new Vector3(x, Under * .5f, 8.66f), new Vector3(.07f, Under, .07f));

        // 二楼四盏暖灯，吊灯下面各一盏照亮楼下的桌子。亮度待试玩。
        var warm = new Color(1f, .78f, .5f);
        foreach (var (at, strength, range) in new[] { (new Vector3(8.5f, 7.4f, -7.5f), 3f, 9f), (new Vector3(12.5f, 7.4f, -3f), 3f, 9f), (new Vector3(10f, 7.4f, 8f), 3f, 9f), (new Vector3(15f, 7.4f, 3f), 2.5f, 8f),
            (new Vector3(9.6f, 2.5f, 4f), 1.5f, 6f), (new Vector3(12.4f, 2.5f, 5.4f), 1.5f, 6f), (new Vector3(9.5f, 3.6f, -4f), 1.5f, 8f) })
            NativeMoonlight.Lamp(roots, root, "RatLab · Loft light", at, warm, strength, range);
        Physics.SyncTransforms();
        Debug.Log($"[RatLab.Rooms] Loft ready: {root.childCount} pieces.");
    }

    private static bool Overlaps(this Bounds box, Rect rect) => box.min.x < rect.xMax - .05f && box.max.x > rect.xMin + .05f && box.min.z < rect.yMax - .05f && box.max.z > rect.yMin + .05f;

    // 一块矩形挖掉几个洞，剩下的切成不重叠的小块。
    private static List<Rect> Cut(Rect whole, params Rect[] holes)
    {
        var parts = new List<Rect> { whole };
        foreach (var hole in holes)
            parts = parts.SelectMany(part =>
            {
                float x0 = Mathf.Max(part.xMin, hole.xMin), x1 = Mathf.Min(part.xMax, hole.xMax), y0 = Mathf.Max(part.yMin, hole.yMin), y1 = Mathf.Min(part.yMax, hole.yMax);
                if (x0 >= x1 || y0 >= y1)
                    return new[] { part };
                return new[] { Rect.MinMaxRect(part.xMin, part.yMin, part.xMax, y0), Rect.MinMaxRect(part.xMin, y1, part.xMax, part.yMax),
                    Rect.MinMaxRect(part.xMin, y0, x0, y1), Rect.MinMaxRect(x1, y0, part.xMax, y1) }.Where(piece => piece.width > .001f && piece.height > .001f);
            }).ToList();
        return parts;
    }

    private static void Copy(Transform root, MeshRenderer mesh, Material[] looks)
    {
        var copy = new GameObject($"RatLab · {mesh.name}").transform;
        copy.SetParent(root, false);
        copy.SetPositionAndRotation(mesh.transform.position + Vector3.up * Floor, mesh.transform.rotation);
        copy.localScale = mesh.transform.lossyScale;
        NativeMirrorHall.AddVisualMesh(copy.gameObject, mesh.GetComponent<MeshFilter>().sharedMesh, mesh, looks, receiveShadows: true);
        if (mesh.bounds.size.y > 2f)
            copy.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.TwoSided;
    }

    private static void Off(Renderer item)
    {
        item.enabled = false;
        Undo.Add(() => { if (item) item.enabled = true; });
    }

    private static void Off(Collider item)
    {
        if (!item)
            return;
        item.enabled = false;
        Undo.Add(() => { if (item) item.enabled = true; });
    }

    private static BoxCollider Solid(Transform root, Vector3 center, Vector3 size)
    {
        var part = new GameObject("RatLab · Loft solid");
        part.transform.SetParent(root, false);
        part.transform.position = center;
        var box = part.AddComponent<BoxCollider>();
        box.size = size;
        part.AddComponent<SurfaceData>().MySurfaceType = SurfaceType.Wood;
        return box;
    }

    private static Transform Block(Transform root, Material look, Vector3 center, Vector3 size, Quaternion? turn = null, bool solid = true)
    {
        var part = GameObject.CreatePrimitive(PrimitiveType.Cube);
        part.name = "RatLab · Loft block";
        part.transform.SetParent(root, false);
        part.transform.SetPositionAndRotation(center, turn ?? Quaternion.identity);
        part.transform.localScale = size;
        part.GetComponent<MeshRenderer>().sharedMaterial = look;
        part.GetComponent<MeshRenderer>().allowOcclusionWhenDynamic = false;
        if (solid)
            part.AddComponent<SurfaceData>().MySurfaceType = SurfaceType.Wood;
        else
            Object.DestroyImmediate(part.GetComponent<BoxCollider>());
        return part.transform;
    }

    private static void Sheet(Transform root, Material look, float y, Rect at, bool down)
    {
        var mesh = new Mesh { name = "RatLab · Loft sheet", hideFlags = HideFlags.DontSave };
        mesh.SetVertices(new[] { new Vector3(at.xMin, y, at.yMin), new Vector3(at.xMax, y, at.yMin), new Vector3(at.xMax, y, at.yMax), new Vector3(at.xMin, y, at.yMax) });
        mesh.SetUVs(0, new[] { at.min, new Vector2(at.xMax, at.yMin), at.max, new Vector2(at.xMin, at.yMax) });
        mesh.SetTriangles(down ? new[] { 0, 1, 2, 0, 2, 3 } : new[] { 0, 2, 1, 0, 3, 2 }, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateTangents();
        Owned.Add(mesh);
        var sheet = new GameObject(mesh.name);
        sheet.transform.SetParent(root, false);
        sheet.AddComponent<MeshFilter>().sharedMesh = mesh;
        var drawn = sheet.AddComponent<MeshRenderer>();
        drawn.sharedMaterial = look;
        drawn.shadowCastingMode = ShadowCastingMode.TwoSided;
        drawn.allowOcclusionWhenDynamic = false;
    }

    // 洞口的封边，不然看得见楼板是空心的。
    private static void Lip(Transform root, Material look, Rect hole)
    {
        float y = (Under + Floor) * .5f, h = Floor - Under + .01f;
        Block(root, look, new Vector3(hole.center.x, y, hole.yMin - .02f), new Vector3(hole.width + .08f, h, .04f), solid: false);
        Block(root, look, new Vector3(hole.center.x, y, hole.yMax + .02f), new Vector3(hole.width + .08f, h, .04f), solid: false);
        Block(root, look, new Vector3(hole.xMin - .02f, y, hole.center.y), new Vector3(.04f, h, hole.height), solid: false);
        Block(root, look, new Vector3(hole.xMax + .02f, y, hole.center.y), new Vector3(.04f, h, hole.height), solid: false);
    }

    // 脚下是一整块斜板，走起来不颠。踏步只是画面。
    private static void Stairs(Transform root, Material look, Vector3 foot, Vector3 crest, float width)
    {
        var along = (crest - foot).normalized;
        var turn = Quaternion.LookRotation(along);
        float length = (crest - foot).magnitude;
        const float thick = .1f;
        Block(root, look, (foot + crest) * .5f - turn * Vector3.up * (thick * .5f), new Vector3(width, thick, length + .1f), turn);
        var flat = Vector3.ProjectOnPlane(along, Vector3.up).normalized;
        var side = Vector3.Cross(Vector3.up, flat);
        int steps = Mathf.RoundToInt(crest.y / .18f);
        for (int i = 0; i < steps; i++)
            Block(root, look, Vector3.Lerp(foot, crest, (i + .5f) / steps) + Vector3.up * .01f, new Vector3(width, .035f, .2f), Quaternion.LookRotation(flat), solid: false);
        // 扶手顺着斜板走。
        foreach (int s in new[] { -1, 1 })
        {
            var edge = side * (s * (width * .5f - .03f)) + Vector3.up * RailTop;
            Block(root, look, (foot + crest) * .5f + edge, new Vector3(.06f, .06f, length), turn);
            for (float t = .06f; t < 1f; t += .22f)
                Block(root, look, Vector3.Lerp(foot, crest, t) + side * (s * (width * .5f - .03f)) + Vector3.up * (RailTop * .5f), new Vector3(.05f, RailTop, .05f));
        }
    }

    private static void Rail(Transform root, Material look, Vector3 a, Vector3 b)
    {
        var along = b - a;
        var turn = Quaternion.LookRotation(along);
        foreach (float y in new[] { RailLow, RailTop })
            Block(root, look, (a + b) * .5f + Vector3.up * y, new Vector3(.06f, .06f, along.magnitude + .06f), turn);
        int posts = Mathf.Max(1, Mathf.RoundToInt(along.magnitude / 1.4f));
        for (int i = 0; i <= posts; i++)
            Block(root, look, Vector3.Lerp(a, b, i / (float)posts) + Vector3.up * (RailTop * .5f), new Vector3(.07f, RailTop, .07f));
    }

    private static void Chandelier(Transform root, MeshRenderer[] meshes, Material look, Vector3 top)
    {
        var table = meshes.First(mesh => mesh.name == "table_round");
        var copy = new GameObject("RatLab · Chandelier").transform;
        copy.SetParent(root, false);
        copy.SetPositionAndRotation(table.transform.position, table.transform.rotation);
        copy.localScale = table.transform.lossyScale * (1.76f / table.bounds.size.x);
        NativeMirrorHall.AddVisualMesh(copy.gameObject, table.GetComponent<MeshFilter>().sharedMesh, table, table.sharedMaterials, receiveShadows: true);
        var box = copy.GetComponent<MeshRenderer>().bounds;
        copy.position += top - new Vector3(box.center.x, box.max.y, box.center.z);
        Solid(root, top + Vector3.down * .07f, new Vector3(1.24f, .14f, 1.24f));
        Solid(root, top + Vector3.down * .07f, new Vector3(1.7f, .14f, .7f));
        Solid(root, top + Vector3.down * .07f, new Vector3(.7f, .14f, 1.7f));
        float roof = Floor + Under;
        Block(root, look, new Vector3(top.x, (top.y + roof) * .5f, top.z), new Vector3(.05f, roof - top.y, .05f));
    }

    internal static void Reset()
    {
        foreach (var undo in Undo)
            undo();
        Undo.Clear();
        foreach (var item in Owned)
            Object.Destroy(item);
        Owned.Clear();
        if (_root)
        {
            _root.SetActive(false);
            Object.Destroy(_root);
        }
        _root = null;
        _clear = null;
    }
}
#endif
