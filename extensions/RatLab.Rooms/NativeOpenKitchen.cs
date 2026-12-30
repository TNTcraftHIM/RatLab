using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Koenigz.PerfectCulling;
using RatLab.API;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;
using Object = UnityEngine.Object;
using static RatLab.Rooms.NativeRoomComposer;

namespace RatLab.Rooms;

/// <summary>隔离练习的开放厨房 v2（屏风博弈）与南巷捷径。保留全部网络根与机关，撤墙、开拱、移岛、装屏风、建南巷皆可完整复原。</summary>
internal static class NativeOpenKitchen
{
    internal const int Layout = 13;
    internal const string RootName = "RatLab · OpenKitchen";
    internal const float Slide = .55f;

    internal static readonly Vector3 NorthArchCenter = new(-2f, 0f, 3f);
    internal static readonly Vector3 EastArchCenter = new(2f, 0f, -3.275f);
    internal static readonly Vector3 IslandPivot = new(-2.009f, 1.12f, -2.392f);
    internal static readonly Vector3 IslandTarget = new(-2f, 1.12f, -2.5f);
    internal static readonly Vector3 WestGate = new(2f, 0f, -18f);
    internal static readonly Vector3 EastGate = new(6f, 0f, -13.45f);
    // 服务铃内收至旋转岛西侧中段，配合台面 L 形木屏风阻断吧台/东拱/北拱直瞄，厨师绕入西侧灶道仍一览无余。
    internal static readonly Vector3 BellTarget = new(-2.52f, 1.143f, -2.42f);
    internal static readonly Vector3 SwitchTarget = new(1.796f, 1.554f, -1.30f);

    private static readonly Vector3 ShelfDelta = new(2.69f, 0f, 1.98f);
    // 紧贴旋转岛南沿 (-2.00, 0, -4.00)，消除岛后 0.35m 死角；保持西/东通道 (>= 1.49m) 与笼点 (2.46m) 全通。
    private static readonly Vector3 BoxDelta = new(0.0144f, 0f, -0.20f);
    private static readonly Vector3 CrateDelta = new(-1.60f, 0f, -2.95f);
    private static readonly Vector3 SinkDelta = new(0f, 0f, 0.65f);

    private static GameObject _root;
    private static BellInteractable _bell;
    private static SinkOverflow _sink;
    private static Vector3 _waterHome;
    private static bool _hasWater;
    private static Transform _bin;
    private static Transform _binLid;
    private static Pose _binLidHome;

    private static readonly List<Action> _restoreWalls = new();
    private static readonly List<(GameObject Item, bool Active)> _hiddenObjects = new();
    private static readonly List<(Renderer Item, bool Enabled)> _hiddenRenderers = new();
    private static readonly List<(Collider Item, bool Enabled)> _hiddenColliders = new();
    private static readonly List<(Behaviour Item, bool Enabled)> _hiddenBehaviours = new();
    private static readonly List<(PerfectCullingBakeGroup Group, Renderer Mesh)> _detached = new();

    internal static bool Active => _root && _root.activeSelf;

    private static string ArchLabel =>
        TextTable.Language is "Chinese (Simplified)" or "Chinese (Traditional)" ? "开放厨房" : "Open Kitchen";
    private static string AlleyLabel =>
        TextTable.Language is "Chinese (Simplified)" or "Chinese (Traditional)" ? "南巷" : "South Alley";

    internal static void Select(NativeReorder.Plan plan)
    {
        var index = BuildIndex(plan);
        Transform Need(string path, float x, float z, float tol = .04f)
        {
            var found = Find(index, path, x, z, tol);
            return found ? found : throw new InvalidOperationException($"Missing open-kitchen fixture {path} at ({x}, {z}).");
        }

        // 1. 中央备餐岛旋转 90° 移至 (-2.00, 1.12, -2.50)，连带桌面盘摞、下层碗摞、地面酒瓶、节日礼物与刷物点。
        var turn = Quaternion.Euler(0f, 90f, 0f);
        void TurnWithIsland(Transform item) =>
            plan.Move(item, IslandTarget + turn * (item.position - IslandPivot), turn);

        TurnWithIsland(Need("preptable (2)", -2.009f, -2.392f));
        TurnWithIsland(Need("plate_stack", -1.531f, -2.155f));
        TurnWithIsland(Need("plate_stack (1)", -1.975f, -2.473f));
        TurnWithIsland(Need("plate_stack (2)", -2.509f, -2.076f));
        TurnWithIsland(Need("plate_stack_2", -1.376f, -2.780f));
        TurnWithIsland(Need("PrepTableee/bowl_stack_4 (2)", -1.6791f, -2.386f));
        TurnWithIsland(Need("ItemSpawn (6)", -2.450f, -2.505f));
        TurnWithIsland(Need("beerbottle (12)", -1.796f, -2.664f));
        var islandGift = Find(index, "ActiveForHolidays/gift3", -2.951f, -2.1344f);
        if (islandGift)
            TurnWithIsland(islandGift);
        else
            Debug.LogWarning("[RatLab.Rooms] OpenKitchen: optional ActiveForHolidays/gift3 not found on preptable (2).");

        // 移开岛南端下方的纸箱叠，避免与旋转后的岛脚重叠。
        var box2 = Need("CardboardStack (1)/cardboardbox_with_hole (2)", -2.0144f, -3.8001f);
        var box1 = Need("box_1", -1.861f, -3.6981f);
        plan.Move(box2, box2.position + BoxDelta, Quaternion.identity);
        plan.Move(box1, box1.position + BoxDelta, Quaternion.identity);

        // 2. 北拱门挡路物件移至就近完整台面或墙墩，保留原生交互与网络对象。
        var bell = Need("BellInteractable", -1.429f, 2.898f);
        _bell = bell.GetComponent<BellInteractable>();
        plan.Move(bell, BellTarget, Quaternion.identity);

        var outlet4 = Need("Outlet (4)", -1.916f, 2.789f);
        plan.Move(outlet4, new Vector3(-4.18f, 0.311f, 2.789f), Quaternion.identity);

        var box4 = Need("CardboardStack (1)/cardboardbox_with_hole (4)", -0.8503f, 2.36f);
        plan.Move(box4, new Vector3(-3.95f, 0f, -5.65f), Quaternion.identity);

        var archGift = Find(index, "ActiveForHolidays/gift3 (1)", -0.736f, 3.0386f);
        if (archGift)
            plan.Move(archGift, new Vector3(-3.20f, 0.323f, -5.85f), Quaternion.identity);
        else
            Debug.LogWarning("[RatLab.Rooms] OpenKitchen: optional ActiveForHolidays/gift3 (1) not found.");

        // 3. 东拱门内开关移到新砌北墩西面，灭火器与木箱移到南墙空位，圆凳靠壁炉南沿消除死角。
        var lightSwitch = Need("LightSwitch", 1.796f, -2.9004f);
        plan.Move(lightSwitch, SwitchTarget, Quaternion.identity);

        var crate = Need("kratje (18)", 1.3477f, -2.774f);
        var extinguisher = Need("extinguisher", 1.345f, -2.662f);
        plan.Move(crate, crate.position + CrateDelta, Quaternion.identity);
        plan.Move(extinguisher, extinguisher.position + CrateDelta, Quaternion.identity);

        // 紧贴壁炉南沿，消除与 chair_v2 (66) 的 0.24m 夹角，让出 1.31m 吧台追逐通道并保留东拱门 2.16m 净宽。
        var stool8 = Need("kruk_round (8)", 3.197f, -2.212f);
        plan.Move(stool8, new Vector3(2.78f, 1.058f, -2.02f), Quaternion.identity);

        // 4. 南巷（忠实沿用 layout96/wash96.py 配方）：整组迁移 stellingkast (8) 十六件至 (4.00, 0.353, -16.00)。
        (string Path, float X, float Z, bool Optional)[] shelfCluster =
        {
            ("stellingkast (8)", 1.31f, -17.98f, false),
            ("FakeRat (3)", 1.12f, -18.652f, true),
            ("sunflower_oil", 1.154f, -17.853f, false),
            ("sunflower_oil (1)", 1.4068f, -18.215f, false),
            ("sunflower_oil (2)", 1.07f, -18.215f, false),
            ("sunflower_oil (3)", 1.152f, -18.586f, false),
            ("kratje (16)", 1.284f, -17.931f, false),
            ("mayo (2)", 1.207f, -17.675f, false),
            ("mayo (3)", 1.207f, -17.675f, false),
            ("penne", 1.055f, -18.383f, false),
            ("penne (1)", 1.1887f, -18.3826f, false),
            ("penne (2)", 1.3495f, -18.3835f, false),
            ("FoodSpawn (5)", 1.08f, -18.303f, false),
            ("SmallBottle1 (3)", 1.077f, -17.53f, false),
            ("SmallBottle1 (4)", 1.552f, -17.499f, false),
            ("ActiveForHolidays/gift1_open (1)", 1.256f, -18.2794f, true),
        };
        foreach (var (path, x, z, optional) in shelfCluster)
        {
            var item = Find(index, path, x, z);
            if (!item)
            {
                if (optional)
                {
                    Debug.LogWarning($"[RatLab.Rooms] OpenKitchen: optional shelf item {path} at ({x}, {z}) skipped.");
                    continue;
                }
                throw new InvalidOperationException($"Missing storage shelf item {path} at ({x}, {z}).");
            }
            plan.Move(item, item.position + ShelfDelta, Quaternion.identity);
        }

        // 洗手间前室腾挪与跳台调整。
        var paper = Need("paper dispenser", 6.299f, -13.187f);
        plan.Move(paper, paper.position + new Vector3(-3.968f, 0f, -0.26f), Quaternion.identity);

        var bin = Need("wc_bin", 6.512f, -13.324f);
        _bin = bin;
        plan.Move(bin, bin.position + new Vector3(-4f, 0f, -0.19f), Quaternion.identity);

        var sink = Need("bathroom_sink_2", 6.557f, -12.548f);
        _sink = sink.GetComponent<SinkOverflow>();
        if (_sink)
        {
            var home = WaterStart(_sink);
            if (home != Vector3.zero)
            {
                _waterHome = home;
                _hasWater = true;
            }
        }
        plan.Move(sink, sink.position + SinkDelta, Quaternion.identity);

        var stool2 = Need("kruk_round (2)", 7.395f, -10.416f);
        plan.Move(stool2, stool2.position + new Vector3(-0.045f, 0f, -1.804f), Quaternion.identity);
    }

    internal static void Build(NativeReorder.Plan plan)
    {
        if (_root)
            Reset();
        var roots = plan.Roots;
        Transform RootAt(string name, Vector3 at, float tol = .08f) =>
            roots.SingleOrDefault(go => go && go.name == name && (go.transform.position - at).sqrMagnitude < tol * tol)?.transform
            ?? throw new InvalidOperationException($"Missing open-kitchen root {name} at {at}.");

        _root = new GameObject(RootName);
        _root.SetActive(false);

        try
        {
            var wallPanel = RootAt("wall (23)", new(1f, 0f, 4f)).Find("Plane.021");
            var darkTrim = wallPanel.Find("Cube.332");
            var frame = RootAt("doorframe (1)", new(-1f, 0f, -13f));
            var door9 = RootAt("doorway (9)", new(-1f, 0f, -14f));
            var door2 = RootAt("doorway (2)", new(9f, 0f, -12f));
            var storageWall = RootAt("wall (60)", new(1f, 0f, -18f));
            var restroomWall = RootAt("wall (66)", new(7f, 0f, -14f));
            var storageFloor = RootAt("floor_new (1)", new(-2f, 0f, -18f));

            // 同步移动后的服务铃提示坐标与洗手间水槽水位零点。
            UpdateBellAlert();
            if (_sink && _hasWater)
                SetWater(_sink, _waterHome + SinkDelta);

            // 1. 区分即将拆掉的旧墙门与从南巷两端新门洞能看到的原生陈设。
            var doorway6 = RootAt("doorway (6)", new(-3f, 0f, 2f));
            var doorway3 = RootAt("doorway (3)", new(-3f, 0f, 4f));
            var orderWindow1 = RootAt("orderwindow (1)", new(-1f, 0f, 2f));
            var orderWindow0 = RootAt("orderwindow", new(-1f, 0f, 4f));
            var workingDoor6 = RootAt("WorkingDoor (6)", new(-3f, 0f, 0.983f));

            var doorway4 = RootAt("doorway (4)", new(1f, 0f, -4f));
            var doorway5 = RootAt("doorway (5)", new(3f, 0f, -4f));
            var wall29 = RootAt("wall (29)", new(1f, 0f, -2f));
            var wall21 = RootAt("wall (21)", new(3f, 0f, -2f));
            var workingDoor5 = RootAt("WorkingDoor (5)", new(-0.017f, 0f, -4.0002f));

            var wallVent = RootAt("wall_ventilation_hole", new(1f, 0f, -16f));
            var cornerVent = RootAt("corner_90_degrees_ventilation_hole", new(7f, 0f, -12f));
            var pipeStraight0 = RootAt("pipe_straight", new(5f, 0.37f, -16f));
            var pipeStraight1 = RootAt("pipe_straight (1)", new(5f, 0.37f, -14f));
            var pipeBend0 = RootAt("pipe_90_degrees", new(3f, 0.37f, -18f));
            var pipeBend1 = RootAt("pipe_90_degrees (1)", new(5f, 0.37f, -18f));
            var eastPipeRegion = RootAt("InPipeRegion", new(3.99f, 0.36f, -16.08f));
            var rooster0 = RootAt("RoosterInteractable", new(6.327f, 0.37f, -11.599f));
            var rooster1 = RootAt("RoosterInteractable (1)", new(1.7404f, 0.37f, -15.468f));
            var doorway11 = RootAt("doorway (11)", new(7f, 0f, -14f));

            var outlet16 = RootAt("Outlet (16)", new(2.21f, 0.2844f, -2.236f));
            var painting = RootAt("painting", new(2.192f, 2.888f, -1.563f));
            var painting3 = RootAt("painting3", new(2.211f, 2.314f, -2.675f));
            var strip3 = RootAt("Stekkerdoos (3)", new(2.375f, 0.031f, -1.848f));
            var cord5 = RootAt("PlugWithCord (5)", new(2.4004f, 0.0977f, -1.9634f));
            var cord6 = RootAt("PlugWithCord (6)", new(2.4004f, 0.0977f, -1.848f));

            var cullTargets = new HashSet<Renderer>();
            void Collect(Transform t)
            {
                if (t)
                    cullTargets.UnionWith(t.GetComponentsInChildren<Renderer>(true));
            }
            foreach (var t in new[]
            {
                doorway6.Find("Plane.036"), doorway6.Find("Cube.102"),
                doorway3.Find("Plane.036"), doorway3.Find("Cube.102"),
                orderWindow1.Find("Plane.144"), orderWindow1.Find("Cube.478"), orderWindow1.Find("Cube.480"),
                orderWindow0.Find("Plane.144"), orderWindow0.Find("Cube.478"), orderWindow0.Find("Cube.480"),
                workingDoor6.Find("doorframe"), workingDoor6.Find("door_inside"),
                doorway4.Find("Plane.036"), doorway4.Find("Cube.102"),
                doorway5.Find("Plane.036"), doorway5.Find("Cube.102"),
                wall29.Find("Plane.021"), wall21.Find("Plane.021"),
                workingDoor5.Find("doorframe"), workingDoor5.Find("door_inside"),
                outlet16, painting, painting3, strip3, cord5, cord6,
                storageWall.Find("Plane.021"), restroomWall.Find("Plane.021"),
                doorway11.Find("Plane.036/Plane.050"), doorway11.Find("Cube.102"),
                wallVent.Find("Plane.058"), cornerVent.Find("Plane.083"), cornerVent.Find("Plane.067"),
                pipeStraight0, pipeStraight1, pipeBend0, pipeBend1,
                rooster0, rooster1
            })
                Collect(t);
            PrepareCulling(plan, cullTargets);

            // 2. 先借用 WorkingDoor (6) 的平角直角原木门板 Cube.320（24 顶点无倒角，LightWood 世界三平面贴图），
            //    与 wall (23)/Plane.021/Cube.332（8 顶点直角 Plint 压顶），构建两座拱门及台面 L 形视线屏风。
            var flatWood = workingDoor6.Find("door_inside/Cube.320");
            BuildNorthArch(_root.transform, flatWood, wallPanel);
            BuildEastArch(_root.transform, flatWood, wallPanel);
            BuildIslandScreen(_root.transform, flatWood, darkTrim);

            // 开启厨房北拱门 x ∈ [-4.0, 0.0], z = 3.0。
            OpenAndTrim(doorway6, "Plane.036", "Plane.165", "Cube.102");
            OpenAndTrim(doorway3, "Plane.036", "Plane.165", "Cube.102");
            OpenOrderWindow(orderWindow1);
            OpenOrderWindow(orderWindow0);
            HideWorkingDoor(workingDoor6);

            // 3. 开启厨房东拱门 x = 2.0, z ∈ [-5.0, -1.55]，保留北侧 0.55m 实墩以保护壁炉与电话。
            OpenAndTrim(doorway4, "Plane.036", "Plane.165", "Cube.102");
            OpenAndTrim(doorway5, "Plane.036", "Plane.165", "Cube.102");
            NativeDoorways.OpenWall(wall29, "Plane.021", "Plane.087", _restoreWalls);
            NativeDoorways.OpenWall(wall21, "Plane.021", "Plane.087", _restoreWalls);
            HideWorkingDoor(workingDoor5);
            HideRenderersAndColliders(outlet16);
            HideRenderersAndColliders(painting);
            HideRenderersAndColliders(painting3);
            HideRenderersAndColliders(strip3);
            HideRenderersAndColliders(cord5);
            HideRenderersAndColliders(cord6);

            // 4. 在北/东拱门下各加一盏暖色无阴影 HDRP 点光源，营造开放厨房视觉焦点。
            var lightDonor = RootAt("OfficePoint", new(-12.203f, 2.145f, -4.595f));
            AddArchLight(_root.transform, lightDonor, new(-2f, 2.65f, 3f), new Color(1f, 0.80f, 0.56f), 8.5f, 2.0f, 14f);
            AddArchLight(_root.transform, lightDonor, new(2f, 2.65f, -3.275f), new Color(1f, 0.80f, 0.56f), 8.5f, 2.0f, 14f);

            // 5. 施工南巷（储藏室 ↔ 洗手间前室，x ∈ [2, 6], z ∈ [-19, -12.45]）。
            // 在关闭 wall (66)/Plane.021 前先补齐 doorway (11) 东侧露面瓷砖与踢脚线，并隐藏原 doorway (11) 瓷砖/踢脚线：
            // 原 TrimDoorway11Edge 绕 x=7 缩放会把 x=6.3 洞口推进 WorkingDoor (2) 门洞 (x=6.480/6.5125) 产生突出的白瓷砖条。
            var tileDonor = restroomWall.Find("Plane.021/Plane.042");
            var baseDonor = restroomWall.Find("Plane.021/Cube.332");
            if (tileDonor)
                Panel(_root.transform, tileDonor, Quaternion.Euler(0f, -90f, 0f) * tileDonor.rotation,
                    new Vector3(7.90f, 0.8963f, -14.795f), new Vector3(0.20f, 1.6074f, 0.01f));
            if (baseDonor)
                Panel(_root.transform, baseDonor, Quaternion.Euler(0f, -90f, 0f) * baseDonor.rotation,
                    new Vector3(7.90f, 0.0458f, -14.776f), new Vector3(0.20f, 0.0916f, 0.052f));
            HideStaticObject(doorway11.Find("Plane.036/Plane.050"));
            HideStaticObject(doorway11.Find("Cube.102"));

            NativeDoorways.OpenWall(storageWall, "Plane.021", "Plane.087", _restoreWalls);
            NativeDoorways.OpenWall(restroomWall, "Plane.021", "Plane.087", _restoreWalls);
            NativeDoorways.OpenWall(wallVent, "Plane.058", "Plane.169", _restoreWalls);
            NativeDoorways.OpenWall(cornerVent, "Plane.083", "Plane.171", _restoreWalls);
            HideStaticObject(cornerVent.Find("Plane.067"));
            HideStaticObject(pipeStraight0);
            HideStaticObject(pipeStraight1);
            HideStaticObject(pipeBend0);
            HideStaticObject(pipeBend1);
            DisableCollider(eastPipeRegion.GetComponent<BoxCollider>());
            HideGrille(rooster0);
            HideGrille(rooster1);

            BuildSouthAlley(_root.transform, storageFloor, storageWall.Find("Plane.021"),
                restroomWall.Find("Plane.021"), door9, door2, frame);

            // 垃圾桶盖绕底边世界 Z 轴外掀 22°，保留可藏身垃圾桶原生交互。
            if (_bin && _bin.Find("Cube.421") is Transform lid)
            {
                _binLid = lid;
                _binLidHome = new Pose(lid.localPosition, lid.localRotation);
                var pivot = new Vector3(2.352f, 1.033f, -13.515f);
                var rot = Quaternion.Euler(0f, 0f, 22f);
                lid.SetPositionAndRotation(pivot + rot * (lid.position - pivot), rot * lid.rotation);
            }

            // 克隆储藏室吊灯 Lamp (6) 静态灯罩与补光至南巷中央 (4.00, 3.776, -16.00)。
            var lamp6 = RootAt("Lamp (6)", new(-1.859f, 3.776f, -16.974f));
            AddAlleyPendant(_root.transform, lamp6, lightDonor, new Vector3(5.859f, 0f, 0.974f));

            _root.SetActive(true);
            Physics.SyncTransforms();
        }
        catch
        {
            Reset();
            throw;
        }
    }

    internal static void Draw(NativeFloorPlan plan)
    {
        // 裁开北拱门、东拱门与南巷两处门洞。
        plan.Cut(NorthArchCenter, 4.0f, 1.30f);
        plan.Cut(EastArchCenter, 1.30f, 3.45f);
        plan.Cut(WestGate, 1.30f, 1.20f);
        plan.Cut(EastGate, 1.30f, 1.20f);

        // 中央旋转备餐岛轮廓及台面 L 形视线屏风（东翼 + 北西翼）。
        plan.Outline(new Vector3(-2f, 0f, -2.5f), 1.54f, 2.32f);
        plan.Line(new Vector3(-1.28f, 0f, -3.30f), new Vector3(-1.28f, 0f, -1.34f), 0.16f);
        plan.Line(new Vector3(-2.76f, 0f, -1.37f), new Vector3(-1.96f, 0f, -1.37f), 0.16f);

        // 南巷外围墙与两侧 1.20m 门洞。
        float alleyTop = -13f + Slide;
        plan.Wall(new Vector3(2f, 0f, -19f), new Vector3(2f, 0f, alleyTop), WestGate, 1.20f);
        plan.Wall(new Vector3(6f, 0f, -19f), new Vector3(6f, 0f, alleyTop), EastGate, 1.20f);
        plan.Line(new Vector3(2f, 0f, -19f), new Vector3(6f, 0f, -19f));
        plan.Line(new Vector3(2f, 0f, alleyTop), new Vector3(6f, 0f, alleyTop));
        plan.Outline(new Vector3(4f, 0f, -16f), 0.78f, 1.80f);

        plan.Label(new Vector3(-2f, 0f, 1.2f), () => ArchLabel, 4.0f, 1.2f);
        plan.Label(new Vector3(4f, 0f, -14.0f), () => AlleyLabel, 3.6f, 1.2f);
    }

    internal static void Reset()
    {
        try
        {
            if (_binLid)
                _binLid.SetLocalPositionAndRotation(_binLidHome.position, _binLidHome.rotation);

            if (_sink && _hasWater)
                SetWater(_sink, _waterHome);

            if (_root)
            {
                _root.SetActive(false);
                Object.Destroy(_root);
            }

            foreach (var restore in _restoreWalls)
                restore();

            foreach (var (item, active) in _hiddenObjects)
                if (item)
                    item.SetActive(active);

            foreach (var (item, enabled) in _hiddenRenderers)
                if (item)
                    item.enabled = enabled;

            foreach (var (item, enabled) in _hiddenColliders)
                if (item)
                    item.enabled = enabled;

            foreach (var (item, enabled) in _hiddenBehaviours)
                if (item)
                    item.enabled = enabled;

            foreach (var (group, mesh) in _detached)
                if (mesh)
                    group.PushRuntimeRenderer(mesh);

            UpdateBellAlert();
        }
        finally
        {
            _binLid = null;
            _bin = null;
            _sink = null;
            _hasWater = false;
            _root = null;
            _restoreWalls.Clear();
            _hiddenObjects.Clear();
            _hiddenRenderers.Clear();
            _hiddenColliders.Clear();
            _hiddenBehaviours.Clear();
            _detached.Clear();
            _bell = null;
            Physics.SyncTransforms();
        }
    }

    private static void BuildNorthArch(Transform root, Transform flatWood, Transform wallPanel)
    {
        var beamRot = Quaternion.LookRotation(Vector3.up, Vector3.right);
        var northWallBack = Quaternion.LookRotation(Vector3.up, Vector3.left);

        // Cube.320 为 24 顶点纯直角原木盒（LightWood 世界三平面贴图），无倒角拼接缝，门柱止于 y=2.96 与横梁平齐对接。
        Panel(root, flatWood, Quaternion.identity, new Vector3(-3.96f, 1.48f, 3f), new Vector3(0.12f, 2.96f, 0.48f));
        Panel(root, flatWood, Quaternion.identity, new Vector3(-0.04f, 1.48f, 3f), new Vector3(0.12f, 2.96f, 0.48f));
        Panel(root, flatWood, Quaternion.identity, new Vector3(-2f, 3.03f, 3f), new Vector3(4.04f, 0.14f, 0.48f));

        // 上方过梁墙拆为 2×2.00m × 2 层 0.20m，1:1 保持 wall (23)/Plane.021 原始墙宽/墙厚/墙高 UV 比例（顶面隐于吊顶 4.4m 以上）。
        for (int i = 0; i < 2; i++)
        {
            float x = -3f + i * 2f;
            Panel(root, wallPanel, northWallBack, new Vector3(x, 5.28f, 2.90f), new Vector3(2f, 4.40f, 0.20f));
            Panel(root, wallPanel, beamRot, new Vector3(x, 5.28f, 3.10f), new Vector3(2f, 4.40f, 0.20f));
        }

        // 单条平直无接缝原木门槛（顶面 +5mm 避开 y=0.0 共面闪烁，世界三平面木纹不拉伸）。
        Panel(root, flatWood, Quaternion.identity, new Vector3(-2f, -0.015f, 3f), new Vector3(3.80f, 0.04f, 0.44f));
    }

    private static void BuildEastArch(Transform root, Transform flatWood, Transform wallPanel)
    {
        var beamRot = Quaternion.LookRotation(Vector3.up, Vector3.forward);
        var eastWallOut = Quaternion.LookRotation(Vector3.up, Vector3.back);

        // 北侧 0.55m 实墩 (z ∈ [-1.55, -1.00]) 分内外双层 0.20m 原墙，保护 Hearth (z >= -1.55) 与 PhoneInteractable。
        Panel(root, wallPanel, beamRot, new Vector3(1.90f, 2.20f, -1.275f), new Vector3(0.20f, 4.40f, 0.55f));
        Panel(root, wallPanel, eastWallOut, new Vector3(2.10f, 2.20f, -1.275f), new Vector3(0.20f, 4.40f, 0.55f));

        // 同样采用 Cube.320 纯直角无倒角原木盒，门柱止于 y=2.96 与横梁平齐对接。
        Panel(root, flatWood, Quaternion.identity, new Vector3(2f, 1.48f, -4.96f), new Vector3(0.48f, 2.96f, 0.12f));
        Panel(root, flatWood, Quaternion.identity, new Vector3(2f, 1.48f, -1.61f), new Vector3(0.48f, 2.96f, 0.12f));
        Panel(root, flatWood, Quaternion.identity, new Vector3(2f, 3.03f, -3.285f), new Vector3(0.48f, 0.14f, 3.47f));

        // 上方过梁墙沿原网格线 z=-3.0 拆为 2.00m (1.00×) + 1.45m (0.725×)，内外各 0.20m 原墙厚。
        Panel(root, wallPanel, beamRot, new Vector3(1.90f, 5.28f, -4.00f), new Vector3(0.20f, 4.40f, 2.00f));
        Panel(root, wallPanel, eastWallOut, new Vector3(2.10f, 5.28f, -4.00f), new Vector3(0.20f, 4.40f, 2.00f));
        Panel(root, wallPanel, beamRot, new Vector3(1.90f, 5.28f, -2.275f), new Vector3(0.20f, 4.40f, 1.45f));
        Panel(root, wallPanel, eastWallOut, new Vector3(2.10f, 5.28f, -2.275f), new Vector3(0.20f, 4.40f, 1.45f));

        // 单条平直无接缝原木门槛（顶面 +5mm 避开 y=0.0 共面闪烁，内嵌门柱之间）。
        Panel(root, flatWood, Quaternion.identity, new Vector3(2f, -0.015f, -3.285f), new Vector3(0.44f, 0.04f, 3.23f));
    }

    private static void BuildIslandScreen(Transform root, Transform flatWood, Transform darkTrim)
    {
        // 台面齐边 L 形传菜屏风（顶高 y=1.65m），全部采用直角世界三平面原件（Cube.320 LightWood + Cube.332 Plint 压顶），
        // 不增加地面占地、不挡鼠穿岛底，同时彻底阻断吧台/东拱/北拱对西侧服务铃的直线狙击视线；东北角留空便于辨认礼物与端菜。
        Panel(root, flatWood, Quaternion.identity, new Vector3(-1.28f, 1.381f, -2.32f), new Vector3(0.06f, 0.478f, 1.96f));
        Panel(root, darkTrim, Quaternion.identity, new Vector3(-1.28f, 1.635f, -2.32f), new Vector3(0.08f, 0.030f, 1.98f));

        Panel(root, flatWood, Quaternion.identity, new Vector3(-2.36f, 1.381f, -1.37f), new Vector3(0.80f, 0.478f, 0.06f));
        Panel(root, darkTrim, Quaternion.identity, new Vector3(-2.36f, 1.635f, -1.37f), new Vector3(0.82f, 0.030f, 0.08f));
    }

    private static void BuildSouthAlley(Transform root, Transform floorDonor, Transform storageWallPanel,
        Transform restroomWallPanel, Transform door9, Transform door2, Transform frame)
    {
        // 原版 floor_new (1) 尺寸 4×6m，同时包含地板与顶棚。沿局部 Y (世界 -Z) 拉伸至 6.55m。
        var deck = CloneStaticTree(floorDonor, root, new Vector3(4f, 0f, -15.725f), floorDonor.rotation);
        deck.localScale = Vector3.Scale(floorDonor.lossyScale, new Vector3(1f, 6.55f / 6f, 1f));

        // 两侧 1.20m 常开门套（浅木套沿局部 X 缩至 0.56，齐平盒顶面与地板平齐）。
        AlleyGate(root, WestGate, 90f, door9, door9, frame);
        AlleyGate(root, EastGate, 270f, door9, door2, frame);

        // 南巷内圈直墙（保留原生瓷砖护墙板与木踢脚线）。
        // wall (60)/Plane.021 原始中心 (1,0,-18)，外缘 x=2.0，内面朝 -X；旋转 yaw 后内面转向对应方向。
        AlleyWall(root, storageWallPanel, new Vector3(2f, 0f, -15.725f), 180f, 2.55f);
        AlleyWall(root, storageWallPanel, new Vector3(2f, 0f, -13.45f), 180f, 2f);
        AlleyWall(root, storageWallPanel, new Vector3(3f, 0f, -12.45f), 270f, 2f);
        AlleyWall(root, storageWallPanel, new Vector3(5f, 0f, -12.45f), 270f, 2f);
        AlleyWall(root, storageWallPanel, new Vector3(3f, 0f, -19f), 90f, 2f);
        AlleyWall(root, storageWallPanel, new Vector3(5f, 0f, -19f), 90f, 2f);
        AlleyWall(root, storageWallPanel, new Vector3(6f, 0f, -18f), 0f, 2f);
        AlleyWall(root, storageWallPanel, new Vector3(6f, 0f, -15.725f), 0f, 2.55f);

        // 封堵储藏室东墙旧通风口 (1, 0, -16)。
        AlleyWall(root, storageWallPanel, new Vector3(2f, 0f, -16f), 0f, 2f);

        // 封堵洗手间新门南侧缝隙 (z ∈ [-14.80, -14.45]) 及原东北转角旧通风口 (x ∈ [6, 8], z ∈ [-12.45, -11])。
        // wall (66)/Plane.021 外缘 x=6.0，内面朝 +X。
        AlleyWall(root, restroomWallPanel, new Vector3(6f, 0f, -14.625f), 0f, 0.35f, fromRestroom: true);
        AlleyWall(root, restroomWallPanel, new Vector3(6f, 0f, -11.725f), 0f, 1.45f, fromRestroom: true);
        AlleyWall(root, restroomWallPanel, new Vector3(7f, 0f, -11f), 90f, 2f, fromRestroom: true);
    }

    private static void AlleyWall(Transform parent, Transform donor, Vector3 outerCenter, float yaw, float span,
        bool fromRestroom = false)
    {
        var anchor = fromRestroom ? new Vector3(6f, 0f, -14f) : new Vector3(2f, 0f, -18f);
        var turn = Quaternion.Euler(0f, yaw, 0f);
        var pos = outerCenter + turn * (donor.position - anchor);
        var copy = CloneStaticTree(donor, parent, pos, turn * donor.rotation);
        copy.localScale = Vector3.Scale(donor.lossyScale, new Vector3(1f, span * 0.5f, 1f));
    }

    private static void AlleyGate(Transform parent, Vector3 center, float yaw, Transform innerDonor, Transform outerDonor,
        Transform frame)
    {
        var turn = Quaternion.Euler(0f, yaw, 0f);
        var outerAnchor = outerDonor.name == "doorway (2)" ? new Vector3(9f, 0f, -11f) : new Vector3(-1f, 0f, -13f);
        var innerAnchor = new Vector3(-1f, 0f, -13f);

        void TrimPair(Transform donor, Vector3 anchor, Quaternion rot)
        {
            foreach (var part in new[] { "Plane.036", "Cube.102" })
            {
                var source = donor.Find(part);
                if (!source)
                    throw new InvalidOperationException($"Missing gate trim {donor.name}/{part}.");
                CloneStaticTree(source, parent, center + rot * (source.position - anchor), rot * source.rotation);
            }
        }

        // 外面贴合邻房，内面贴合南巷，门套统一居中且沿局部 X 缩至 0.56。
        TrimPair(outerDonor, outerAnchor, turn);
        TrimPair(innerDonor, innerAnchor, turn * Quaternion.Euler(0f, 180f, 0f));

        var jamb = CloneStaticTree(frame, parent, center + turn * (frame.position - new Vector3(-1f, 0f, -13f)),
            turn * frame.rotation);
        // 沿局部 X (门洞进深) 取 0.56，半深 254.9mm，外沿同时压住瓷砖 (x=6.210/+44.9mm) 与踢脚线 Plint (x=6.2499/+5.0mm)，避免鼠视角下棕块外露。
        jamb.localScale = Vector3.Scale(frame.lossyScale, new Vector3(0.56f, 1f, 1f));
        var sill = jamb.Find("RatLab · Cube.330") ?? jamb.Find("Cube.330");
        if (!sill || !sill.TryGetComponent<MeshCollider>(out var sillCollider))
            throw new InvalidOperationException("Missing wooden threshold on alley gate.");
        sill.position -= Vector3.up * 0.029f;
        sillCollider.enabled = false;

        var bridge = new GameObject("Flush threshold");
        bridge.transform.SetParent(parent, false);
        bridge.transform.SetPositionAndRotation(center - Vector3.up * 0.05f, turn);
        bridge.AddComponent<BoxCollider>().size = new Vector3(1.2f, 0.1f, 0.18f);
    }

    private static Transform CloneStaticTree(Transform source, Transform parent, Vector3 position, Quaternion rotation)
    {
        var copy = new GameObject("RatLab · " + source.name).transform;
        copy.SetParent(parent, false);
        copy.SetPositionAndRotation(position, rotation);
        copy.localScale = source.lossyScale;
        CopyPart(source, copy);
        return copy;

        static void CopyPart(Transform from, Transform to)
        {
            if (from.TryGetComponent<MeshFilter>(out var filter) && filter.sharedMesh &&
                from.TryGetComponent<MeshRenderer>(out var renderer) && !renderer.isPartOfStaticBatch)
            {
                to.gameObject.AddComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
                var targetRenderer = to.gameObject.AddComponent<MeshRenderer>();
                targetRenderer.sharedMaterials = NativeRoomLights.Materials(renderer);
                targetRenderer.shadowCastingMode = renderer.shadowCastingMode;
                targetRenderer.receiveShadows = renderer.receiveShadows;
                targetRenderer.renderingLayerMask = renderer.renderingLayerMask;
                targetRenderer.allowOcclusionWhenDynamic = false;
            }
            if (from.TryGetComponent<MeshCollider>(out var meshCollider) && meshCollider.enabled &&
                !meshCollider.isTrigger && meshCollider.sharedMesh)
            {
                var copyCollider = to.gameObject.AddComponent<MeshCollider>();
                copyCollider.cookingOptions = meshCollider.cookingOptions;
                copyCollider.convex = meshCollider.convex;
                copyCollider.sharedMesh = meshCollider.sharedMesh;
                copyCollider.sharedMaterial = meshCollider.sharedMaterial;
            }
            foreach (Transform child in from)
            {
                if (!child.gameObject.activeSelf)
                    continue;
                var childCopy = new GameObject("RatLab · " + child.name).transform;
                childCopy.SetParent(to, false);
                childCopy.SetLocalPositionAndRotation(child.localPosition, child.localRotation);
                childCopy.localScale = child.localScale;
                CopyPart(child, childCopy);
            }
        }
    }

    private static void AddArchLight(Transform root, Transform donor, Vector3 position, Color color, float range,
        float intensityScale, float minIntensity)
    {
        if (!donor.TryGetComponent<Light>(out var source) || !donor.GetComponent<HDAdditionalLightData>() ||
            donor.childCount != 0 || donor.GetComponents<Component>().Length != 3)
            throw new InvalidOperationException("Unexpected arch light donor.");
        var copy = Object.Instantiate(source, position, Quaternion.identity, root);
        copy.name = "RatLab · Arch Light";
        copy.type = LightType.Point;
        copy.color = color;
        copy.range = range;
        copy.shadows = LightShadows.None;
        copy.intensity = Mathf.Max(source.intensity * intensityScale, minIntensity);
        var hd = copy.GetComponent<HDAdditionalLightData>();
        if (hd)
            hd.EnableShadows(false);
        copy.enabled = true;
        copy.gameObject.SetActive(true);
    }

    private static void AddAlleyPendant(Transform root, Transform lamp, Transform pointLightDonor, Vector3 offset)
    {
        var holder = new GameObject("RatLab · Alley Pendant").transform;
        holder.SetParent(root, false);
        holder.SetPositionAndRotation(lamp.position + offset, lamp.rotation);
        holder.localScale = lamp.lossyScale;
        var shade = lamp.Find("lampje");
        var bulb = lamp.Find("Sphere");
        if (shade)
            CloneStaticTree(shade, holder, shade.position + offset, shade.rotation);
        if (bulb)
            CloneStaticTree(bulb, holder, bulb.position + offset, bulb.rotation);

        // Lamp (6)/Light 原件为聚光灯；统一克隆 OfficePoint 点光源，避免 Spot/Point HDRP 参数混用并保证南巷亮度。
        AddArchLight(root, pointLightDonor, lamp.position + offset - Vector3.up * 0.15f,
            new Color(1f, 0.84f, 0.62f), 9.0f, 2.1f, 15f);
    }

    private static void OpenAndTrim(Transform wall, string panel, string edge, string baseboard)
    {
        NativeDoorways.OpenWall(wall, panel, edge, _restoreWalls);
        HideStaticObject(wall.Find(baseboard));
    }

    private static void OpenOrderWindow(Transform window)
    {
        NativeDoorways.OpenWall(window, "Plane.144", "Plane.170", _restoreWalls);
        HideStaticObject(window.Find("Cube.478"));
        HideStaticObject(window.Find("Cube.480"));
    }

    private static void HideWorkingDoor(Transform doorRoot)
    {
        if (doorRoot.TryGetComponent<DoorOccluder>(out var occluder))
        {
            _hiddenBehaviours.Add((occluder, occluder.enabled));
            occluder.enabled = false;
        }
        // 只关闭门框、门扇渲染器与碰撞体，保持 NetworkObject (Cube.320) 与门锁对象存活。
        HideRenderersAndColliders(doorRoot.Find("doorframe"));
        HideRenderersAndColliders(doorRoot.Find("door_inside"));
    }

    private static void HideGrille(Transform root)
    {
        var grille = root.GetComponent<RemoveRoosterInteractable>();
        if (!grille || !grille.NormalObject || !grille.FallenObject)
            throw new InvalidOperationException($"Unexpected ventilation grille: {root.name}.");
        HideRenderersAndColliders(grille.NormalObject.transform);
        HideRenderersAndColliders(grille.FallenObject.transform);
    }

    private static void HideStaticObject(Transform item)
    {
        if (!item)
            return;
        if (item.GetComponentInChildren<NetworkObject>(true))
            throw new InvalidOperationException($"Refusing to deactivate networked object {item.name}.");
        _hiddenObjects.Add((item.gameObject, item.gameObject.activeSelf));
        item.gameObject.SetActive(false);
    }

    private static void HideRenderersAndColliders(Transform root)
    {
        if (!root)
            return;
        foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
        {
            _hiddenRenderers.Add((renderer, renderer.enabled));
            renderer.enabled = false;
        }
        foreach (var collider in root.GetComponentsInChildren<Collider>(true))
            DisableCollider(collider);
    }

    private static void DisableCollider(Collider collider)
    {
        if (!collider)
            return;
        _hiddenColliders.Add((collider, collider.enabled));
        collider.enabled = false;
    }

    private static void PrepareCulling(NativeReorder.Plan plan, HashSet<Renderer> hidden)
    {
        // 原版把南巷烘成不通的管道。跨过 x=4 的格界会整排剔掉另一侧的货架、吊灯甚至后墙。
        // 用两个房间的内界（墙轴各内收 1 cm），按网格包围盒纳入地板、顶棚和朝内的墙饰。
        var storage = new Bounds(new(-2f, 2.2f, -18f), new(7.98f, 4.4f, 9.98f));
        var restroom = new Bounds(new(9f, 2.2f, -15f), new(5.98f, 4.4f, 7.98f));
        var visible = new HashSet<Renderer>();
        foreach (var area in Object.FindObjectsByType<PerfectCullingBakingBehaviour>(FindObjectsSortMode.None))
        {
            foreach (var group in area.bakeGroups)
            {
                foreach (var mesh in group.renderers)
                {
                    if (!mesh || mesh.gameObject.scene != plan.Scene)
                        continue;
                    if (hidden.Contains(mesh))
                    {
                        group.Init();
                        if (group.PopRuntimeRenderer(mesh))
                            _detached.Add((group, mesh));
                        continue;
                    }
                    if (mesh is not MeshRenderer || !mesh.enabled || !mesh.gameObject.activeInHierarchy)
                        continue;
                    var bounds = mesh.bounds;
                    if (!storage.Intersects(bounds) && !restroom.Intersects(bounds))
                        continue;
                    // Init 早于原版 Start 也安全。已由 Plan.Commit 接管的移位物件不能重复记录恢复值。
                    group.Init();
                    if (group.ContainsRuntimeRenderer(mesh))
                        visible.Add(mesh);
                }
            }
        }
        // 主题选定后只处理一次，退出布局由 Plan.Restore 连同移位物件交还原烘焙组。
        if (visible.Count != 0)
            RoomStations.Reveal(visible);
    }

    private static ref Vector3 WaterStart(SinkOverflow sink) =>
        ref AccessTools.FieldRefAccess<SinkOverflow, Vector3>(sink, "waterPlaneStart");

    private static void SetWater(SinkOverflow sink, Vector3 start)
    {
        WaterStart(sink) = start;
        if (sink.WaterPlane && sink.WaterPlaneTarget)
            sink.WaterPlane.position = Vector3.Lerp(start, sink.WaterPlaneTarget.position, sink.FillAmountVar.Value);
    }

    private static void UpdateBellAlert()
    {
        if (!_bell || !_bell.AlertTransform || !GameCanvas.instance)
            return;
        var screen = GameCanvas.instance.GetScreen<GameScreen>();
        var alert = screen ? screen.GetAlertWithId("bell") : null;
        if (alert)
            alert.WorldPos = _bell.AlertTransform.position;
    }

    private static Dictionary<string, List<Transform>> BuildIndex(NativeReorder.Plan plan)
    {
        var index = new Dictionary<string, List<Transform>>(StringComparer.Ordinal);
        void Add(string path, Transform item)
        {
            if (!index.TryGetValue(path, out var list))
                index.Add(path, list = new List<Transform>(1));
            list.Add(item);
        }

        foreach (var root in plan.Roots)
        {
            if (!root)
                continue;
            string name = root.name;
            if (name is "ActiveForHolidays" or "InactiveForHolidays" or "CardboardStack (1)" or "PrepTableee")
            {
                foreach (Transform child in root.transform)
                    Add(name + "/" + child.name, child);
            }
            else
                Add(name, root.transform);
        }
        return index;
    }

    private static Transform Find(Dictionary<string, List<Transform>> index, string path, float x, float z,
        float tol = .04f)
    {
        if (!index.TryGetValue(path, out var list))
            return null;
        Transform match = null;
        foreach (var item in list)
        {
            float dx = item.position.x - x;
            float dz = item.position.z - z;
            if (dx * dx + dz * dz > tol * tol)
                continue;
            if (match)
                throw new InvalidOperationException($"Ambiguous open-kitchen object {path} near ({x}, {z}).");
            match = item;
        }
        return match;
    }
}
