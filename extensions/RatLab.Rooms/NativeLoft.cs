#if RATLAB_TRIALS
using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using Object = UnityEngine.Object;

namespace RatLab.Rooms;

/// <summary>
/// 跃层餐厅。原来的天花板就是二楼的楼板。二楼南边隔成两间：西边办公室，东边厕所，中间的墙只留一个鼠洞。北边整块敞着，站在走廊上看得见大半个餐厅。
/// 老厕所东墙有一条通风管，绕到楼外爬上来，通进男厕隔间。网罩是原版那个，老鼠拆，厨师装回去。
/// 办公室走西楼梯，厕所走东楼梯，厨师换边要绕一楼，老鼠钻洞就到。厨师还能从走廊的缺口直接跳下去。
/// 老鼠还能钻吧台顶上的原版鼠道、爬柱子上的搁板，从吊灯落到桌上不会摔晕。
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
    internal static readonly Vector3 FootA = new(7f, 0, 4.85f), CrestA = new(7f, Floor, -.85f), FootB = new(14.3f, 0, 1.25f), CrestB = new(14.3f, Floor, -4.75f);
    private const float Wide = 1.6f;
    // 走廊栏杆的缺口，厨师从这里跳下去。落点在两根房梁之间，离吊灯五米远。
    internal static readonly Vector3 Drop = new(Gallery.xMax, Floor, -4f);
    private const float DropWidth = 1.4f;
    internal static readonly Vector3 LampA = new(9.45f, 2.9f, .35f), LampB = new(10.45f, 2.9f, 4.5f), RatHole = new(West, Floor, -6.4f), ShelfTop = new(10.4f, 3.625f, -4.37f);
    // 两间房中间的墙，和墙上的鼠洞。洞的一头在办公桌北边，让开桌腿；另一头在厕所门框和垃圾桶之间。
    private const float Split = 11.3f, Thick = .2f;
    internal static readonly Vector3 Gap = new(Split, Floor, -7.95f);
    // 原版实物按整组平移。厕所前室往东 5.3、往北 6 米，门口正对东楼梯。隔间少两米进深，马桶和后墙多挪两米。
    private static readonly Vector3 Wash = new(5.3f, Floor, 6f), Stall = new(5.3f, Floor, 8f), Desk = new(17.3f, Floor, -9.94f), Drawer = new(18.1f, Floor, -4f);
    // 通风管两头洞口的中心，都在墙面上。洞口宽 0.56、高 0.44 米，照原版墙板量的。
    internal static readonly Vector3 VentLow = new(11.8f, .37f, -13.46f), VentHigh = new(12.84f, Floor + .37f, -10.796f);
    // 管子的中线，从楼下洞口到楼上洞口。检查时照着它走。
    internal static IReadOnlyList<Vector3> VentLine { get; private set; }
    private const float VentWide = .56f, VentTall = .44f, VentRound = .2f, VentMouth = .38f;
    internal static readonly Vector3 RingSpot = new Vector3(-10.668f, .879f, -6.436f) + Drawer;
    private static readonly string[] Shell = { "wall", "corner_", "floor", "doorway", "BigWindow", "zuil" };
    private static readonly string[] Passes = { "GBuffer", "DepthOnly", "DepthForwardOnly", "Forward", "ForwardOnly", "MotionVectors", "ShadowCaster" };

    private static GameObject _root;
    private static Material _clear;
    private static readonly List<Action> Undo = new();
    private static readonly List<Object> Owned = new();

    internal static bool Active => _root && _root.activeSelf;

    internal static void Select(NativeReorder.Plan plan)
    {
        // 厕所：真马桶、真水池、真门。隔间的灯原来在四米深的隔间正中，跟着往里收。
        Shift(plan, Wash, ("bathroom_sink_2", 6.557f, -12.548f), ("paper dispenser", 6.299f, -13.187f), ("wc_bin", 6.512f, -13.324f), ("WorkingDoor (2)", 7f, -17f), ("WorkingDoor (4)", 9f, -17f),
            ("LightSwitch (4)", 7.795f, -11.201f), ("ToiletLamp", 9f, -13f), ("TrashSpawnArea (1)", 9.07f, -13.06f), ("Plane (6)", 6.213f, -11.993f), ("Plane.110 (1)", 6.209f, -11.797f), ("Plane.111 (1)", 6.226f, -12.188f));
        Shift(plan, Stall, ("Toilet", 7.022f, -17.962f), ("Toilet (1)", 9.019f, -17.962f), ("wc_rol_op_houder", 7.65f, -17.899f), ("wc_rol_op_houder (1)", 9.657f, -17.899f),
            ("wc_rol_stack (1)", 8.476f, -17.622f), ("wcemmertje", 9.518f, -18.175f), ("graff1", 7.324f, -18.785f), ("graff2", 6.214f, -18.251f), ("graff3", 6.861f, -18.799f), ("graff4", 7.79f, -18.442f), ("graff5", 7.795f, -18.168f),
            ("gift2", 6.972f, -18.495f), ("gift3", 9.03f, -18.468f));
        // 通风管的出口在马桶东边，卷纸换到西边。网罩从原来那条管子搬到新洞口，那条管子的另一头还有一个，厨师照样能封。
        Shift(plan, Stall + Vector3.left * 1.1f, ("wc_rol_stack", 7.551f, -18.105f));
        // 洞口那面墙上原来有一组三米长的暖气片，拆下来靠在旧隔间里。
        plan.Move(Piece(plan, "radiator (2)", 11.647f, -12.882f), new Vector3(7.647f, .6f, -17.13f), Quaternion.identity);
        plan.Move(Piece(plan, "RoosterInteractable", 6.327f, -11.599f), VentLow + Vector3.left * .127f, Quaternion.Euler(0, 180f, 0));
        Shift(plan, Stall + Vector3.back * .95f, ("ToiletLamp (1)", 9f, -16.949f), ("ToiletLamp (2)", 7.077f, -16.949f));
        // 办公室：电脑桌靠着中间那堵墙，戒指柜靠南墙，电话从壁炉台搬到柜子上。
        Shift(plan, Desk, ("computerTable", -6.964f, .668f), ("ComputerInteractable", -6.785f, .85f), ("stoel_thick (19)", -7.861f, .545f), ("a4_tape (1)", -6.205f, 1.388f), ("painting (1)", -6.202f, -.148f), ("mug_new", -7.135f, 1.335f),
            ("plant0 (1)", -6.465f, -.323f), ("plate_new (1)", -6.618f, .115f), ("tax_letter", -6.886f, 1.579f), ("tax_letter (1)", -6.857f, 1.516f), ("Stekkerdoos", -6.387f, .546f), ("ThickPlugWithCord (5)", -6.397f, .658f),
            ("Outlet (1)", -6.2f, .984f), ("ItemSpawn (14)", -6.872f, 1.608f), ("ItemSpawn (2)", -7.428f, .06f), ("gift2 (6)", -6.751f, .786f));
        Shift(plan, Drawer, ("kast_laag", -10.947f, -6.577f), ("ring_box", -10.668f, -6.436f), ("RingInteractable", -10.664f, -6.429f), ("small_lamp", -10.359f, -6.519f), ("small_plant", -10.051f, -6.485f));
        // 空出来的老办公室放两张餐桌。东窗那两张长桌挡着楼梯 B，挪到这里靠墙，靠墙那边的椅子收进老厕所的隔间。
        plan.Set(14.55f, 1f, -7f, .66f, 90f, ("ReadyTable (4)", 14.55f, 1.195f), ("ReservedSignSpawn (2)", 13.528f, 1.031f), ("chair_v2 (27)", 15.079f, .037f), ("stoel_thick (18)", 13.967f, .233f));
        plan.Set(14.55f, -2.82f, -10.95f, -6f, 0f, ("ReadyTable (5)", 14.55f, -2.626f), ("ReservedSignSpawn (1)", 13.524f, -2.832f), ("chair_v2 (24)", 13.881f, -2.355f), ("chair_v2 (26)", 15.093f, -1.936f));
        void Store(string name, float x, float z, float toX, float toZ)
        {
            var item = Piece(plan, name, x, z);
            plan.Move(item, new Vector3(toX, item.position.y, toZ), Quaternion.identity);
        }
        Store("chair_v2 (20)", 15.093f, 1.885f, 6.75f, -18.1f);
        Store("chair_v2 (25)", 13.881f, -3.786f, 6.75f, -17.2f);
        Store("stoel_thick (14)", 14.801f, -3.704f, 8.8f, -18.1f);
        Store("chair_v2 (21)", 13.881f, 1.61f, 8.8f, -17f);
        // 高脚桌也在楼梯 B 边上，搬进办公室，靠着栏杆这头，两张凳子放西边。第三张凳子收进隔间。
        Carry(plan, new Vector2(14.32f, 5.03f), .75f, new Vector2(10.35f, -6.3f), Vector3.up * Floor);
        void Stool(string name, float x, float z, Vector3 to)
        {
            var item = Piece(plan, name, x, z);
            plan.Move(item, to + Vector3.up * item.position.y, Quaternion.identity);
        }
        Stool("kruk_round (6)", 13.55f, 4.024f, new Vector3(9.35f, Floor, -6.75f));
        Stool("kruk_round (5)", 14.511f, 6.206f, new Vector3(9.45f, Floor, -5.8f));
        Stool("kruk_round (7)", 13.265f, 5.571f, new Vector3(9.4f, 0, -18.2f));
        // 大厅的笼子原来可能刷在楼梯 A 脚下，挪到高脚桌腾出来的东北角，旁边就是原版的鼠洞。
        plan.Move(Piece(plan, "CageSpawn (2)", 8.03f, 4.154f), new Vector3(13.7f, 0, 5.1f), Quaternion.identity);
        // 电话原来背靠烟囱，搬到柜子左头，背靠南墙，转半圈。号码便签原来贴在壁炉西边的墙上，改贴到柜子上方。节日主题那个礼物让到柜子旁边的地上。
        plan.Move(Piece(plan, "PhoneInteractable", 3.064f, -1.102f), new Vector3(6.376f, Floor + .893f, -10.578f), Quaternion.Euler(0, 180f, 0));
        plan.Move(Piece(plan, "postit (1)", 2.209f, -1.066f), new Vector3(6.55f, Floor + 1.45f, -10.79f), Quaternion.Euler(0, -90f, 0));
        plan.Move(Piece(plan, "gift1", -11.396f, -6.48f), new Vector3(8.6f, Floor + .145f, -10.45f), Quaternion.identity);
    }

    // 一组实物按同一段距离搬走。名字和原来的位置都要对得上，少一件就停。
    private static void Shift(NativeReorder.Plan plan, Vector3 by, params (string Name, float X, float Z)[] items)
    {
        foreach (var (name, x, z) in items)
        {
            var item = Piece(plan, name, x, z);
            plan.Move(item, item.position + by, Quaternion.identity);
        }
    }

    // 好几样东西同名，按名字和位置一起认。节日礼物挂在主题容器下面，其他都在最外层。
    private static Transform Piece(NativeReorder.Plan plan, string name, float x, float z) => plan.All.Single(t => t && t.name == name &&
        (!t.parent || t.parent.name == "ActiveForHolidays") && Mathf.Abs(t.position.x - x) < .025f && Mathf.Abs(t.position.z - z) < .025f);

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
            .Where(mesh => mesh.bounds.size.y > .05f && mesh.sharedMaterial.name is not ("CeilingWall" or "MuurKruipruimte") && !mesh.sharedMaterials.Any(part => part && part.name.Equals("Ceiling", StringComparison.OrdinalIgnoreCase)) && mesh.bounds.max.y > .05f).ToArray();
        var board = Panel("wall (26)", 7f, -10f);
        var hole = Panel("wall_with_rathole (2)", 1f, -10f);
        var corner = Panel("corner_90_degrees (3)", 15f, -10f);
        var tiled = Panel("wall (66)", 7f, -14f);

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
                if (nib || kind == "wall (15)")
                    Off(mesh.GetComponent<Collider>());
                continue;
            }
            if (nib || look == "MuurKruipruimte" || box.min.y < -.2f || box.center.x < West || box.center.x > 16.2f || box.center.z is < -11.1f or > 9.1f ||
                !Array.Exists(Shell, name => kind.StartsWith(name, StringComparison.Ordinal)))
                continue;
            var looks = mesh.sharedMaterials;
            // 一楼的门洞，二楼改成普通墙。敞开的几块不铺二楼地板，只留着当屋顶。
            // 通风管出口后面那块也不搬，洞口那块墙板自己带墙。
            if (!kind.StartsWith("doorway", StringComparison.Ordinal) && kind != "wall (15)" || tile)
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
        Holed(root, new Vector3(6f, 4.4f, -11f), new Vector3(16f, top, -10.8f), VentHigh);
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
        foreach (var mesh in board)
            Turn(root, mesh, new Vector3(7f, 0, -10f), new Vector3(9f, Floor, -10f), 0, yellow, panel);

        // 中间的墙：西面是办公室的墙纸，东面贴厕所瓷砖，两面各用一块现成的鼠洞墙板，东面那块前后翻过来，洞才对得上。
        // 洞要让开厕所那边的门框和垃圾桶，墙板不在两米的格子上，两头用压窄的整板补齐。
        var peeled = Look("PeeledWall");
        var tiles = Look("ToiletTiles");
        float plate = Gap.z + .6f;
        foreach (var (z, wide) in new[] { (-10f, 1f), ((plate - 10f) * .5f, (plate + 8f) * .5f), ((plate - 4f) * .5f, (-6f - plate) * .5f) })
        {
            foreach (var mesh in board)
                Turn(root, mesh, new Vector3(7f, 0, -10f), new Vector3(Split - 1f, Floor, z), -90f, yellow, panel, new Vector3(1, 1, wide));
            foreach (var mesh in tiled)
                Turn(root, mesh, new Vector3(7f, 0, -14f), new Vector3(Split + 1f, Floor, z), 0, null, null, new Vector3(1, 1, wide));
        }
        foreach (var mesh in hole)
        {
            Turn(root, mesh, new Vector3(1f, 0, -10f), new Vector3(Split - 1f, Floor, plate), 0, yellow, panel);
            Turn(root, mesh, new Vector3(1f, 0, -10f), new Vector3(Split + 1f, Floor, plate), 180f, peeled, tiles, new Vector3(1, 1, -1));
        }
        Solid(root, new Vector3(Split, mid, (-11f + Gap.z - half) * .5f), new Vector3(Thick * 2f, tall, Gap.z - half + 11f));
        Solid(root, new Vector3(Split, mid, (Gap.z + half - 4.8f) * .5f), new Vector3(Thick * 2f, tall, -4.8f - Gap.z - half));
        Solid(root, new Vector3(Split, (Floor + lintel + top) * .5f, Gap.z), new Vector3(Thick * 2f, top - Floor - lintel, half * 2f));

        // 厕所四面墙都用原来那几块。东墙外面到窗边半米封死，当作管道间。
        void Wall(string name, float x, float z, Vector3 to, float yaw = 0)
        {
            foreach (var mesh in Panel(name, x, z))
                Turn(root, mesh, new Vector3(x, 0, z), to, yaw);
        }
        foreach (var (to, yaw) in new[] { (new Vector3(12.3f, Floor, -6f), 90f), (new Vector3(14.3f, Floor, -8f), 180f), (new Vector3(14.3f, Floor, -6f), 180f) })
            foreach (var mesh in tiled)
                Turn(root, mesh, new Vector3(7f, 0, -14f), to, yaw);
        Wall("doorway (2)", 9f, -12f, new Vector3(14.3f, Floor, -6f));
        Wall("doorway (11)", 7f, -14f, new Vector3(12.3f, Floor, -8f));
        Wall("doorway (12)", 9f, -14f, new Vector3(14.3f, Floor, -8f));
        // 隔间的后墙和二楼南墙在同一个面上，往外让 4 毫米，不然会闪。
        foreach (var mesh in tiled)
            Turn(root, mesh, new Vector3(7f, 0, -14f), new Vector3(12.3f, Floor, -10f), 180f);
        Vent(root, plan, meshes, peeled, tiles);
        Wall("walls_3_sides (1)", 9f, -18f, new Vector3(14.3f, Floor, -9.996f));
        // 朝大厅那一面。门洞宽 1.6 米，和楼梯一样宽。
        foreach (var mesh in Panel("wall (16)", 11f, -10f))
        {
            Turn(root, mesh, new Vector3(11f, 0, -10f), new Vector3(12.3f, Floor, -4f), 0, yellow, panel);
            Turn(root, mesh, new Vector3(11f, 0, -10f), new Vector3(15.55f, Floor, -4f), 0, yellow, panel, new Vector3(.25f, 1, 1));
        }
        Wall("doorway (1)", 9f, -10f, new Vector3(14.3f, Floor, -4f));
        const float jambW = 13.5f, jambE = 15.1f, head = 3.1f;
        void Brick(float x0, float x1, float y0, float y1, float z0, float z1) =>
            Solid(root, new Vector3((x0 + x1) * .5f, (y0 + y1) * .5f, (z0 + z1) * .5f), new Vector3(x1 - x0, y1 - y0, z1 - z0));
        Brick(Split, jambW, Floor, top, -5.2f, -4.8f);
        Brick(jambE, 15.8f, Floor, top, -11f, -4.8f);
        Brick(jambW, jambE, Floor + head, top, -5.2f, -4.8f);
        Brick(13.1f, 13.5f, Floor, top, -11f, -8.8f);
        Brick(11.5f, jambE, Floor + head, top, -9f, -8.8f);
        Sheet(root, Look("FloorPlanksToilet"), Floor + .004f, Rect.MinMaxRect(11.5f, -10.8f, 15.1f, -5.2f), down: false);
        // 墙头和门洞的断面包木头，墙脚下垫一根横木，也是门槛。
        Block(root, wood, new Vector3(Split - .1f, mid, -4.89f), new Vector3(.22f, tall, .2f), solid: false);
        Block(root, wood, new Vector3((11.1f + 15.8f) * .5f, Floor - .06f, -4.9f), new Vector3(4.7f, .12f, .22f));
        foreach (float x in new[] { jambW + .02f, jambE - .02f })
            Block(root, wood, new Vector3(x, Floor + head * .5f, -5f), new Vector3(.05f, head, .42f), solid: false);
        Block(root, wood, new Vector3((jambW + jambE) * .5f, Floor + head - .02f, -5f), new Vector3(jambE - jambW, .05f, .42f), solid: false);

        Stairs(root, wood, FootA, CrestA);
        Stairs(root, wood, FootB, CrestB);

        // 栏杆只拦厨师。横杆离地 0.95 米，老鼠从底下过。往里退一截，外面留一圈窄沿，老鼠站得住、跳得出去。
        float rail = Gallery.xMax - Edge, south = -5f - Edge;
        Rail(root, wood, new Vector3(rail, Floor, south), new Vector3(rail, Floor, Drop.z - DropWidth * .5f));
        Rail(root, wood, new Vector3(rail, Floor, Drop.z + DropWidth * .5f), new Vector3(rail, Floor, Gallery.yMax));
        Rail(root, wood, new Vector3(rail, Floor, south), new Vector3(Split - .24f, Floor, south));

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

        // 水面的零点原版按世界坐标缓存，水池搬上楼，一起抬上去。没联网生成时还是空的，生成那一刻会自己量。
        var basin = Object.FindObjectsByType<SinkOverflow>(FindObjectsSortMode.None).Single(sink => sink.Location == Location.RestRoom);
        if (AccessTools.FieldRefAccess<SinkOverflow, Vector3>(basin, "waterPlaneStart") != Vector3.zero)
        {
            void Lift(Vector3 by)
            {
                ref var start = ref AccessTools.FieldRefAccess<SinkOverflow, Vector3>(basin, "waterPlaneStart");
                start += by;
                basin.WaterPlane.position = Vector3.Lerp(start, basin.WaterPlaneTarget.position, basin.FillAmountVar.Value);
            }
            Lift(Wash);
            Undo.Add(() => { if (basin) Lift(-Wash); });
        }
        // 电话线、柜子上那盏灯的线都还连着老地方，收起来。
        foreach (var (name, x, z) in new[] { ("PlugWithCord (6)", 2.4f, -1.848f), ("PlugWithCord (7)", -12.389f, -6.757f) })
            foreach (var cord in plan.Find(name, x, z).GetComponentsInChildren<MeshRenderer>())
                Off(cord);

        // 走廊一盏暖灯，大厅高处一盏，吊灯下面各一盏照亮桌子，老厕所留一盏小灯。厕所用原来那三盏，开关也跟着搬。亮度待试玩。
        var warm = new Color(1f, .78f, .5f);
        foreach (var (at, strength, range) in new[] { (new Vector3(9f, 3.3f, -13.1f), .8f, 5.5f), (new Vector3(7.1f, 7.4f, -2.8f), 2f, 7f), (new Vector3(12f, 7.6f, 3f), 3f, 10f),
            (LampA + Vector3.down * .4f, 1.5f, 6f), (LampB + Vector3.down * .4f, 1.5f, 6f) })
            NativeMoonlight.Lamp(roots, root, "RatLab · Loft light", at, warm, strength, range);
        // 办公室这盏要开影子，不然会透过中间那堵墙照亮厕所。
        var office = NativeMoonlight.Lamp(roots, root, "RatLab · Loft light", new Vector3(8.6f, 7.4f, -7.8f), warm, 3f, 9f);
        office.shadows = LightShadows.Soft;
        office.GetComponent<HDAdditionalLightData>().EnableShadows(true);
        Physics.SyncTransforms();
        Debug.Log($"[RatLab.Rooms] Loft ready: {root.childCount} pieces.");
    }

    // 楼梯在 z 处的踏面有多高。
    private static float Tread(Vector3 foot, Vector3 crest, float z) => Mathf.Lerp(foot.y, crest.y, (foot.z - z) / (foot.z - crest.z));

    // 两头的墙板是原版储藏室那块带洞口的，墙裙在原处关着，取的时候要一起拿。管子在楼外绕半圈爬上来，坡度不到 36 度，老鼠最多能走 45 度。
    private static void Vent(Transform root, NativeReorder.Plan plan, MeshRenderer[] meshes, Material paint, Material tiles)
    {
        foreach (var old in plan.Find("wall (65)", 11f, -14f).GetComponentsInChildren<MeshRenderer>().Where(mesh => mesh.sharedMaterial.name is "PeeledWall" or "Plint" or "ToiletTiles"))
        {
            Off(old);
            Off(old.GetComponent<Collider>());
        }
        Holed(root, new Vector3(11.8f, 0, -15f), new Vector3(12f, 4.4f, -13f), VentLow);
        foreach (var mesh in plan.Find("wall_ventilation_hole (3)", -5f, -16f).GetComponentsInChildren<MeshRenderer>(true))
        {
            string look = mesh.sharedMaterial.name;
            if (look is not ("Wall2" or "Plint" or "DefaultHDMaterial" or "Rooster2"))
                continue;
            foreach (var (to, yaw) in new[] { (new Vector3(11f, 0, -14f), 180f), (new Vector3(12.3f, Floor, -9.996f), -90f) })
                Turn(root, mesh, new Vector3(-5f, 0, -16f), to, yaw).sharedMaterial = look switch { "Wall2" => paint, "DefaultHDMaterial" => tiles, _ => mesh.sharedMaterial };
        }
        // 中线：出墙往东，绕半圈往西，再往北进二楼。先画俯视的走向。
        const float turnX = 14.8f, wide = .7f, tight = .5f;
        var flat = new List<Vector2> { new(VentLow.x, VentLow.z), new(turnX, VentLow.z) };
        void Arc(Vector2 center, float radius, float from, float to)
        {
            for (int i = 1; i <= 12; i++)
            {
                float turn = Mathf.Lerp(from, to, i / 12f) * Mathf.Deg2Rad;
                flat.Add(center + new Vector2(Mathf.Cos(turn), Mathf.Sin(turn)) * radius);
            }
        }
        Arc(new Vector2(turnX, VentLow.z + wide), wide, -90f, 90f);
        Arc(new Vector2(VentHigh.x + tight, VentLow.z + wide * 2f + tight), tight, 270f, 180f);
        flat.Add(new Vector2(VentHigh.x, VentHigh.z));
        float length = 0;
        for (int i = 1; i < flat.Count; i++)
            length += (flat[i] - flat[i - 1]).magnitude;
        // 两头平着出洞口，上坡和收坡各用 ease 米慢慢变。转得太急，管底会挤出一道坎，老鼠卡在那里。
        const float level = .6f, ease = .7f;
        float run = length - level * 2f, steep = (VentHigh.y - VentLow.y) / (run - ease);
        float Rise(float gone) => gone <= 0 ? 0 : gone < ease ? steep * gone * gone / (2f * ease) :
            gone < run - ease ? steep * (gone - ease * .5f) : VentHigh.y - VentLow.y - steep * Mathf.Pow(Mathf.Max(0, run - gone), 2) / (2f * ease);
        var line = new List<Vector3>();
        int rings = Mathf.CeilToInt(length / .2f), leg = 1;
        float before = 0;
        for (int i = 0; i <= rings; i++)
        {
            float gone = length * i / rings;
            while (leg < flat.Count - 1 && before + (flat[leg] - flat[leg - 1]).magnitude < gone)
                before += (flat[leg] - flat[leg++ - 1]).magnitude;
            var at = Vector2.MoveTowards(flat[leg - 1], flat[leg], gone - before);
            line.Add(new Vector3(at.x, VentLow.y + Rise(gone - level), at.y));
        }
        VentLine = line;
        // 看得见的从洞口里头接起，碰撞一直通到墙面。
        int mouth = Mathf.CeilToInt(VentMouth / (length / rings));
        Pipe(root, line.GetRange(mouth, line.Count - mouth * 2), meshes.SelectMany(mesh => mesh.sharedMaterials).First(look => look && look.name == "PipeStripes"));
        Pipe(root, line, null);
    }

    // 一面开了通风口的墙。
    private static void Holed(Transform root, Vector3 low, Vector3 high, Vector3 hole)
    {
        bool alongX = high.x - low.x > high.z - low.z;
        float at = alongX ? hole.x : hole.z;
        void Piece(float a, float b, float y0, float y1)
        {
            var min = alongX ? new Vector3(a, y0, low.z) : new Vector3(low.x, y0, a);
            var max = alongX ? new Vector3(b, y1, high.z) : new Vector3(high.x, y1, b);
            Solid(root, (min + max) * .5f, max - min);
        }
        float left = at - VentWide * .5f, right = at + VentWide * .5f;
        Piece(alongX ? low.x : low.z, left, low.y, high.y);
        Piece(right, alongX ? high.x : high.z, low.y, high.y);
        Piece(left, right, low.y, hole.y - VentTall * .5f);
        Piece(left, right, hole.y + VentTall * .5f, high.y);
    }

    // 沿中线拉一根圆管，只有朝里的一面。给材质就画出来，不给就只当碰撞。
    private static void Pipe(Transform root, List<Vector3> line, Material look)
    {
        const int sides = 16;
        var points = new List<Vector3>();
        var normals = new List<Vector3>();
        var wraps = new List<Vector2>();
        var order = new List<int>();
        float along = 0;
        for (int i = 0; i < line.Count; i++)
        {
            var ahead = (line[Mathf.Min(i + 1, line.Count - 1)] - line[i]).normalized;
            var behind = (line[i] - line[Mathf.Max(i - 1, 0)]).normalized;
            var way = (ahead + behind).normalized;
            var side = Vector3.Cross(Vector3.up, way).normalized;
            var rise = Vector3.Cross(way, side);
            if (i > 0)
                along += (line[i] - line[i - 1]).magnitude;
            for (int k = 0; k <= sides; k++)
            {
                float turn = k * Mathf.PI * 2f / sides;
                var outward = side * Mathf.Cos(turn) + rise * Mathf.Sin(turn);
                points.Add(line[i] + outward * VentRound);
                normals.Add(-outward);
                wraps.Add(new Vector2(k / (float)sides, along));
                if (i == line.Count - 1 || k == sides)
                    continue;
                int a = i * (sides + 1) + k, b = a + sides + 1;
                order.AddRange(new[] { a, b, a + 1, a + 1, b, b + 1 });
            }
        }
        var mesh = new Mesh { name = "RatLab · Loft pipe", hideFlags = HideFlags.DontSave };
        mesh.SetVertices(points);
        mesh.SetNormals(normals);
        mesh.SetUVs(0, wraps);
        mesh.SetTriangles(order, 0);
        mesh.RecalculateTangents();
        Owned.Add(mesh);
        var pipe = new GameObject(mesh.name);
        pipe.transform.SetParent(root, false);
        if (!look)
        {
            pipe.AddComponent<MeshCollider>().sharedMesh = mesh;
            pipe.AddComponent<SurfaceData>().MySurfaceType = SurfaceType.Metal;
            return;
        }
        pipe.AddComponent<MeshFilter>().sharedMesh = mesh;
        var drawn = pipe.AddComponent<MeshRenderer>();
        drawn.sharedMaterial = look;
        drawn.allowOcclusionWhenDynamic = false;
    }

    // 一块现成的墙板转个方向贴到别处，可以换墙漆和墙裙。fit 按世界方向压窄，负数是翻面。
    private static MeshRenderer Turn(Transform root, MeshRenderer mesh, Vector3 from, Vector3 to, float yaw, Material paint = null, Material panel = null, Vector3? fit = null)
    {
        var turn = Quaternion.Euler(0, yaw, 0);
        var scale = fit ?? Vector3.one;
        var spin = turn * mesh.transform.rotation;
        var copy = Copy(root, mesh, mesh.sharedMaterials.Select(part => !paint ? part : part.name is "KitchenTilesWall" or "PlankenHoog" ? panel : part.name.StartsWith("Wall", StringComparison.Ordinal) ? paint : part).ToArray(),
            to + Vector3.Scale(turn * (mesh.transform.position - from), scale), spin);
        var size = copy.localScale;
        for (int axis = 0; axis < 3; axis++)
        {
            var way = spin * (axis == 0 ? Vector3.right : axis == 1 ? Vector3.up : Vector3.forward);
            size[axis] *= Mathf.Abs(way.x) > .7f ? scale.x : Mathf.Abs(way.y) > .7f ? scale.y : scale.z;
        }
        copy.localScale = size;
        return copy.GetComponent<MeshRenderer>();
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

    private static Transform Copy(Transform root, MeshRenderer mesh, Material[] looks, Vector3 position, Quaternion rotation)
    {
        var copy = new GameObject($"RatLab · {mesh.name}").transform;
        copy.SetParent(root, false);
        copy.SetPositionAndRotation(position, rotation);
        copy.localScale = mesh.transform.lossyScale;
        NativeMirrorHall.AddVisualMesh(copy.gameObject, mesh.GetComponent<MeshFilter>().sharedMesh, mesh, looks, receiveShadows: true);
        if (mesh.bounds.size.y > 2f)
            copy.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.TwoSided;
        return copy;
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
