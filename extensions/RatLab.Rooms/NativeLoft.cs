#if RATLAB_TRIALS
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace RatLab.Rooms;

/// <summary>
/// 跃层餐厅。原来的天花板就是二楼的楼板。二楼只有南边一间，加西边一小段走廊，北边整块敞着，站在走廊上看得见大半个餐厅。
/// 厨师走两座楼梯，也能从走廊的缺口直接跳下去。老鼠还能钻吧台顶上的原版鼠道、爬柱子上的搁板，从吊灯落到桌上不会摔晕。
/// </summary>
internal static class NativeLoft
{
    internal const int Layout = ShortcutRoute.LoftLayout;
    internal const string RootName = "RatLab · Loft";

    // 原版顶板厚 4.30～4.40 米，房梁顶 4.45 米。二楼地板盖过房梁，敞开的地方房梁露在外面，老鼠能走。
    internal const float Floor = 4.46f;
    private const float Under = NativeReorder.CeilingY, DuctRoof = 4.90f, West = 6f, RailTop = .95f, Edge = .25f;
    // 原版最窄的主过道半径 0.7 米（东窗边）。二楼的过道都按 1.7 米以上留。
    private static readonly Rect South = Rect.MinMaxRect(West, -11f, 16f, -5f), Gallery = Rect.MinMaxRect(West, -5f, 8.2f, -.85f);
    private static readonly Rect[] Open = { Rect.MinMaxRect(Gallery.xMax, -5f, 16f, 9f), Rect.MinMaxRect(West, Gallery.yMax, Gallery.xMax, 9f) };
    // 楼梯 A 贴着走廊北头往南上，底下留着原版通西边那条路。楼梯 B 在东窗边往南上，让开 15.14 米处的两根壁柱。
    internal static readonly Vector3 FootA = new(7f, 0, 4.85f), CrestA = new(7f, Floor, -.85f), FootB = new(14.3f, 0, 1f), CrestB = new(14.3f, Floor, -5f);
    private const float Wide = 1.6f;
    // 走廊栏杆的缺口，厨师从这里跳下去。落点在两根房梁之间，离吊灯五米远。
    internal static readonly Vector3 Drop = new(Gallery.xMax, Floor, -4f);
    private const float DropWidth = 1.4f;
    internal static readonly Vector3 LampA = new(9.45f, 2.9f, .35f), LampB = new(10.45f, 2.9f, 4.5f), RatHole = new(West, Floor, -6.4f), ShelfTop = new(10.4f, 3.625f, -4.37f);
    internal static readonly Vector3 RingSpot = new(7.45f, Floor + 1.58f, -9.1f);
    private static readonly string[] Shell = { "wall", "corner_", "floor", "doorway", "BigWindow", "zuil", "WorkingDoor" };
    private static readonly string[] Passes = { "GBuffer", "DepthOnly", "DepthForwardOnly", "Forward", "ForwardOnly", "MotionVectors", "ShadowCaster" };

    private static GameObject _root;
    private static Material _clear;
    private static readonly List<Action> Undo = new();
    private static readonly List<Object> Owned = new();

    internal static bool Active => _root && _root.activeSelf;

    internal static void Select(NativeReorder.Plan plan)
    {
        var up = Vector3.up * Floor;
        // 东窗两张长桌挡着楼梯 B，和高脚桌一起搬上二楼，靠南墙排成一行，北边留一条 2.7 米宽的过道。
        Carry(plan, new Vector2(14.55f, 1f), 1.55f, new Vector2(11.55f, -9.3f), up);
        Carry(plan, new Vector2(14.55f, -2.82f), 1.55f, new Vector2(14.35f, -9.3f), up);
        Carry(plan, new Vector2(14.32f, 5.03f), 1.5f, new Vector2(7.45f, -9.5f), up);
        // 大厅的笼子原来可能刷在楼梯 A 脚下，挪到高脚桌腾出来的东北角，旁边就是原版的鼠洞。
        plan.Move(plan.Find("CageSpawn (2)", 8.03f, 4.154f), new Vector3(13.7f, 0, 5.1f), Quaternion.identity);
        // 戒指搁在楼上的高脚桌上，鼠窝都在楼下。桌面高 1.54 米，盒子和戒指照原来的高低差放。
        plan.Move(plan.Find("ring_box", -10.668f, -6.436f), RingSpot, Quaternion.identity);
        plan.Move(plan.Find("RingInteractable", -10.664f, -6.429f), RingSpot + new Vector3(.004f, .023f, .007f), Quaternion.identity);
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
        Material Look(string name) => meshes.SelectMany(mesh => mesh.sharedMaterials).First(look => look && look.name == name);
        var ceiling = Look("Ceiling");
        var planks = Look("FloorPlanks");
        var yellow = Look("Wall2_Painted");
        var red = Look("Wall_Painted2");
        var panel = Look("PlankenHoog");
        var balk = Look("CeilingBalk");
        var wood = meshes.First(mesh => mesh.name == "plankje (4)").sharedMaterial;
        _clear = new Material(ceiling) { name = "RatLab · Open", hideFlags = HideFlags.DontSave };
        foreach (string pass in Passes)
            _clear.SetShaderPassEnabled(pass, false);
        Owned.Add(_clear);
        // 西墙和东北角借南墙的整块墙板，鼠洞借厨房那块。先记下来，下面的循环会关掉其中几片。
        MeshRenderer[] Panel(string name, float x, float z) => plan.Find(name, x, z).GetComponentsInChildren<MeshRenderer>()
            .Where(mesh => mesh.bounds.size.y > .05f && mesh.sharedMaterial.name is not ("CeilingWall" or "MuurKruipruimte") && !mesh.sharedMaterials.Any(part => part && part.name == "Ceiling") && mesh.bounds.max.y > .05f).ToArray();
        var board = Panel("wall (26)", 7f, -10f);
        var hole = Panel("wall_with_rathole (2)", 1f, -10f);
        var corner = Panel("corner_90_degrees (3)", 15f, -10f);

        foreach (var mesh in meshes)
        {
            var box = mesh.bounds;
            string kind = mesh.transform.root.name, look = mesh.sharedMaterial.name;
            bool tile = mesh.sharedMaterials.Any(part => part && part.name == "Ceiling");
            bool open = tile && Open.Any(area => box.Overlaps(area));
            if (mesh.name == "Ceiling")
            {
                // 夹层的顶盖着整间餐厅，只给西边的鼠道留下。
                Off(mesh);
                Off(mesh.GetComponent<Collider>());
                Sheet(root, look: mesh.sharedMaterial, DuctRoof, Rect.MinMaxRect(box.min.x, box.min.z, West, box.max.z), down: true);
                Solid(root, new Vector3((box.min.x + West) * .5f, DuctRoof + .05f, box.center.z), new Vector3(West - box.min.x, .1f, box.size.z));
                continue;
            }
            // 房梁横在楼梯头顶的那几段截掉，不然厨师走到一半会撞头。
            if (look == "CeilingBalk")
            {
                foreach (var (foot, crest) in new[] { (FootA, CrestA), (FootB, CrestB) })
                    if (box.center.z > crest.z + .01f && box.center.z < foot.z && Tread(foot, crest, box.center.z - .6f) > box.min.y - 2.5f)
                    {
                        Off(mesh);
                        Off(mesh.GetComponent<Collider>());
                        foreach (var (from, to) in new[] { (box.min.x, foot.x - Wide * .5f - .1f), (foot.x + Wide * .5f + .1f, box.max.x) })
                            Block(root, mesh.sharedMaterial, new Vector3((from + to) * .5f, box.center.y, box.center.z), new Vector3(to - from, box.size.y, box.size.z));
                    }
                continue;
            }
            // 鼠道东头原来封死在西墙这条线上，二楼的西墙自己会挡，只在鼠洞那里放行。
            if (kind.StartsWith("ceiling_wall", StringComparison.Ordinal) && Mathf.Abs(box.center.x - West) < .15f)
            {
                Off(mesh);
                Off(mesh.GetComponent<Collider>());
                continue;
            }
            // 一楼东侧有一道两米宽的隔墙，只到一楼的顶，上面盖一条木头。
            bool nib = box.center.x is > 13.7f and < 16f && box.center.z is > 2.7f and < 3.3f && box.size.z < .5f;
            if (look == "CeilingWall" && box.max.x > West + .05f && box.min.x > West - .2f)
            {
                Off(mesh);
                if (nib)
                    Off(mesh.GetComponent<Collider>());
                continue;
            }
            if (nib || look == "MuurKruipruimte" || box.min.y < -.2f || box.center.x < West || box.center.x > 16.2f || box.center.z is < -11.1f or > 9.1f ||
                !Array.Exists(Shell, name => kind.StartsWith(name, StringComparison.Ordinal)))
                continue;
            var looks = mesh.sharedMaterials;
            // 大门那个斜角，二楼改成普通墙角。敞开的几块不铺二楼地板，只留着当屋顶。
            if (!kind.StartsWith("doorway_45", StringComparison.Ordinal) || tile)
                Copy(root, mesh, open ? looks.Select(part => part.name == "Ceiling" ? part : _clear).ToArray() : looks.Select(part => part.name == "CeilingKruipruimte" ? _clear : part).ToArray(),
                    mesh.transform.position + Vector3.up * Floor, mesh.transform.rotation);
            if (!open)
                continue;
            Undo.Add(() => { if (mesh) mesh.sharedMaterials = looks; });
            mesh.sharedMaterials = looks.Select(part => part.name == "Ceiling" ? _clear : part).ToArray();
            // 这块地砖的碰撞连着地板和顶板，换成平板。没挖掉的边角补上顶板和地板。
            Off(mesh.GetComponent<Collider>());
            Solid(root, new Vector3(box.center.x, -.05f, box.center.z), new Vector3(box.size.x, .1f, box.size.z));
            foreach (var part in Cut(Rect.MinMaxRect(box.min.x, box.min.z, box.max.x, box.max.z), Open))
            {
                Sheet(root, ceiling, Under, part, down: true);
                if (part.xMax > West + .01f)
                    Sheet(root, planks, Floor, part, down: false);
                else
                    Solid(root, new Vector3(part.center.x, (Under + 4.4f) * .5f, part.center.y), new Vector3(part.width, 4.4f - Under, part.height));
            }
        }

        // 楼板是两整块平板，原来的顶板留着的地方也铺，走起来是同一层。
        foreach (var part in new[] { South, Gallery })
            Solid(root, new Vector3(part.center.x, (Under + Floor) * .5f, part.center.y), new Vector3(part.width, Floor - Under, part.height));
        void Trim(float x0, float z0, float x1, float z1, float y, float h, float t) =>
            Block(root, wood, new Vector3((x0 + x1) * .5f, y, (z0 + z1) * .5f), new Vector3(Mathf.Max(t, x1 - x0), h, Mathf.Max(t, z1 - z0)), solid: false);
        // 楼板的断面包一圈木头。一楼墙顶和二楼墙脚之间差 6 厘米，用一条腰线盖住。
        float side = (Under + Floor) * .5f, thick = Floor - Under + .02f;
        Trim(Gallery.xMax - .02f, -5f, 16f, -5f, side, thick, .05f);
        Trim(Gallery.xMax, -5f, Gallery.xMax, Gallery.yMax, side, thick, .05f);
        Trim(West, Gallery.yMax, Gallery.xMax, Gallery.yMax, side, thick, .05f);
        Trim(West, 8.78f, 15.8f, 8.78f, Floor - .04f, .2f, .06f);
        Trim(15.78f, -5f, 15.78f, 8.8f, Floor - .04f, .2f, .06f);
        Trim(West + .02f, Gallery.yMax, West + .02f, 8.8f, Floor - .08f, .28f, .06f);
        Block(root, wood, new Vector3(14.9f, 4.42f, 3f), new Vector3(2.2f, .05f, .46f), solid: false);

        // 四面墙和屋顶。西墙留一个鼠洞，通进吧台顶上的原版鼠道。
        float top = Floor + Under, mid = (4.4f + top) * .5f, tall = top - 4.4f;
        Solid(root, new Vector3(11f, mid, 8.9f), new Vector3(10f, tall, .2f));
        Solid(root, new Vector3(11f, mid, -10.9f), new Vector3(10f, tall, .2f));
        Solid(root, new Vector3(15.9f, mid, -1f), new Vector3(.2f, tall, 20f));
        Solid(root, new Vector3(11f, top + .05f, -1f), new Vector3(10.4f, .1f, 20.4f));
        const float half = .18f, lintel = .32f;
        Solid(root, new Vector3(6.1f, mid, (-11f + RatHole.z - half) * .5f), new Vector3(.2f, tall, RatHole.z - half + 11f));
        Solid(root, new Vector3(6.1f, mid, (9f + RatHole.z + half) * .5f), new Vector3(.2f, tall, 9f - RatHole.z - half));
        Solid(root, new Vector3(6.1f, (Floor + lintel + top) * .5f, RatHole.z), new Vector3(.2f, top - Floor - lintel, half * 2f));
        // 墙板一块两米，往南错开一米，鼠洞才对得上鼠道。厨房那块的瓷砖换成大厅的木墙裙。
        for (float z = -11f; z < 10f; z += 2f)
        {
            bool rats = Mathf.Abs(RatHole.z - z) < 1f;
            foreach (var mesh in rats ? hole : board)
                Turn(root, mesh, rats ? new Vector3(1f, 0, -10f) : new Vector3(7f, 0, -10f), new Vector3(7f, Floor, z), rats ? 180f : 90f, z > 2.9f ? red : yellow, panel);
        }
        foreach (var mesh in corner)
            Turn(root, mesh, new Vector3(15f, 0, -10f), new Vector3(15f, Floor, 8f), -90f, red, panel);

        Stairs(root, wood, FootA, CrestA);
        Stairs(root, wood, FootB, CrestB);

        // 栏杆只拦厨师。横杆离地 0.95 米，老鼠从底下过。往里退一截，外面留一圈窄沿，老鼠站得住、跳得出去。
        float rail = Gallery.xMax - Edge, south = -5f - Edge;
        Rail(root, wood, new Vector3(rail, Floor, south), new Vector3(rail, Floor, Drop.z - DropWidth * .5f));
        Rail(root, wood, new Vector3(rail, Floor, Drop.z + DropWidth * .5f), new Vector3(rail, Floor, Gallery.yMax));
        Rail(root, wood, new Vector3(rail, Floor, south), new Vector3(FootB.x - Wide * .5f - .05f, Floor, south));

        Chandelier(root, meshes, wood, LampA);
        Chandelier(root, meshes, wood, LampB);
        // 截断的房梁搭在顺着楼梯的短梁上。西边那根接着走廊栏杆外的窄沿，老鼠踩着它走到北边那盏灯。
        foreach (var (x, from, to) in new[] { (Gallery.xMax - .09f, Gallery.yMax, 3.09f), (FootB.x - Wide * .5f - .18f, -4.91f, 1.09f) })
            Block(root, balk, new Vector3(x, 4.31f, (from + to) * .5f), new Vector3(.18f, .28f, to - from));
        // 大厅原来那盏灯留在原处，吊绳接到新的屋顶。
        Block(root, wood, new Vector3(11.61f, (4.45f + top) * .5f, 5.28f), new Vector3(.03f, top - 4.45f, .03f), solid: false);

        // 南边那根柱子北面钉四块搁板，老鼠一级级跳上二楼。
        float[] shelves = { .95f, 1.85f, 2.75f, ShelfTop.y - .025f };
        for (int i = 0; i < shelves.Length; i++)
            Block(root, wood, new Vector3(i % 2 == 0 ? 9.6f : ShelfTop.x, shelves[i], ShelfTop.z), new Vector3(.56f, .05f, .52f));

        // 打不开的厕所门贴上原版那张故障告示。
        var notice = meshes.First(mesh => mesh.name == "a4_tape");
        Copy(root, notice, notice.sharedMaterials, new Vector3(9f, Floor + 1.5f, -10.915f), notice.transform.rotation);

        // 楼上三盏暖灯，大厅高处一盏，吊灯下面各一盏照亮桌子。亮度待试玩。
        var warm = new Color(1f, .78f, .5f);
        foreach (var (at, strength, range) in new[] { (new Vector3(8.2f, 7.4f, -7.6f), 3f, 9f), (new Vector3(12.9f, 7.4f, -7.6f), 3f, 9f), (new Vector3(7.1f, 7.4f, -2.8f), 2f, 7f), (new Vector3(12f, 7.6f, 3f), 3f, 10f),
            (LampA + Vector3.down * .4f, 1.5f, 6f), (LampB + Vector3.down * .4f, 1.5f, 6f) })
            NativeMoonlight.Lamp(roots, root, "RatLab · Loft light", at, warm, strength, range);
        Physics.SyncTransforms();
        Debug.Log($"[RatLab.Rooms] Loft ready: {root.childCount} pieces.");
    }

    // 楼梯在 z 处的踏面有多高。
    private static float Tread(Vector3 foot, Vector3 crest, float z) => Mathf.Lerp(foot.y, crest.y, (foot.z - z) / (foot.z - crest.z));

    // 一块现成的墙板转个方向贴到别处，只换墙漆的颜色和墙裙。
    private static void Turn(Transform root, MeshRenderer mesh, Vector3 from, Vector3 to, float yaw, Material paint, Material panel)
    {
        var turn = Quaternion.Euler(0, yaw, 0);
        Copy(root, mesh, mesh.sharedMaterials.Select(part => part.name == "KitchenTilesWall" ? panel : part.name.StartsWith("Wall", StringComparison.Ordinal) ? paint : part).ToArray(),
            to + turn * (mesh.transform.position - from), turn * mesh.transform.rotation);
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

    private static void Copy(Transform root, MeshRenderer mesh, Material[] looks, Vector3 position, Quaternion rotation)
    {
        var copy = new GameObject($"RatLab · {mesh.name}").transform;
        copy.SetParent(root, false);
        copy.SetPositionAndRotation(position, rotation);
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

    // 脚下是一整块斜板，走起来不颠。踏步只是画面。
    private static void Stairs(Transform root, Material look, Vector3 foot, Vector3 crest)
    {
        const float width = Wide;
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
        Block(root, look, (a + b) * .5f + Vector3.up * RailTop, new Vector3(.06f, .06f, along.magnitude + .06f), turn);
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
        // 插三支桌上的蜡烛，远看才像一盏灯。
        var candle = meshes.First(mesh => mesh.name == "candleholder").transform.parent;
        for (int i = 0; i < 3; i++)
            foreach (var mesh in meshes.Where(mesh => mesh.transform.IsChildOf(candle)))
                Copy(root, mesh, mesh.sharedMaterials, top + Quaternion.Euler(0, 120f * i + 30f, 0) * Vector3.forward * .62f + mesh.transform.position - new Vector3(candle.position.x, Top(candle, meshes), candle.position.z), mesh.transform.rotation);
    }

    // 烛台的底面有多高。
    private static float Top(Transform candle, MeshRenderer[] meshes) => meshes.Where(mesh => mesh.transform.IsChildOf(candle)).Min(mesh => mesh.bounds.min.y);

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
