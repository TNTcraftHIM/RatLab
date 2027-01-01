using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;
using static RatLab.Rooms.NativeGravityAnomaly;

namespace RatLab.Rooms;

/// <summary>盗梦镜厅按原件坐标重排餐桌，天花板只倒挂静态网格，不复制碰撞和交互。人影见 <see cref="NativeMirrorFigures"/>。</summary>
internal static class NativeMirrorHall
{
    internal const int Layout = 22;
    internal const string RootName = "RatLab · Mirror hall";
    internal const string CeilingGroupName = "RatLab · Mirrored ceiling";
    internal const string LightsGroupName = "RatLab · Mirror lights";
    internal const string MoonlightGroupName = "RatLab · Moonlight";
    internal const string VolumeObjectName = "RatLab · Mirror volume";

    internal const float DefaultCeilingY = 4.38f;
    internal const float MinHeadroomY = 2.75f;
    private const float ChandelierMinY = 2.85f;
    private const float PaintingMinY = 4.20f;
    private const float CeilingFlushGap = 0.008f;
    private const float SurfaceAttachGap = 0.003f;
    private const float LampAvoidRadius = 0.70f;
    private const float TubeAvoidRadius = 0.65f;
    private const float MaxStoolHeight = 1.15f;
    private const float CandleHeightScale = 0.70f;
    internal const float MirrorVolumePriority = 100f;

    // 围绕 CageSpawn (2) (8.03, 0, 4.154) 的对称十字锚点。
    internal static readonly Vector2 MovedTable6 = new(8.03f, 7.25f);
    internal static readonly Vector2 MovedTable2p2 = new(5.35f, 4.15f);
    internal static readonly Vector2 MovedTable2p3 = new(10.71f, 4.15f);
    internal static readonly Vector2 MovedTable2p4 = new(8.03f, 0.65f);
    internal static readonly Vector2 MovedMenu9 = new(8.35f, 5.75f);

    private static readonly Vector2 FallbackLamp7XZ = new(11.61f, 5.28f);
    private static readonly Vector2 FallbackLamp9XZ = new(4.40f, -7.70f);
    private static readonly Vector2 FallbackLamp19XZ = new(12.64f, -7.41f);
    private static readonly Vector2 FallbackTube10XZ = new(2.56f, -5.16f);

    private static readonly Vector2 ChandelierSouthXZ = new(8.03f, 2.35f);
    private static readonly Vector2 ChandelierNorthXZ = new(8.03f, 5.95f);

    private static readonly HashSet<string> AllowedMenus = new(StringComparer.Ordinal)
    {
        "menu (2)", "menu (5)", "menu (6)", "menu (7)", "menu (9)"
    };

    private static readonly HashSet<string> ChandelierMeshNames = new(StringComparer.Ordinal)
    {
        "lampje", "Circle.010", "Sphere.019", "Sphere"
    };

    private static readonly (string Name, Vector2 XZ)[] PaintingTargets =
    {
        ("painting", new Vector2(6.45f, 2.35f)),
        ("painting2", new Vector2(9.61f, 2.35f)),
        ("painting3", new Vector2(6.45f, 5.95f))
    };

    private static readonly Color CoolSteelBlue = new(0.34f, 0.60f, 1.00f);
    // 冷灯贴着天花板，只照到倒挂的那间。地上这间靠三盏暖灯，抬头一眼分得清哪间是倒影。都待试玩。
    private const float CoolStrength = 3f, CoolRange = 4.2f, WarmStrength = .5f, WarmRange = 8.5f;
    // 梦里的月光，蓝里带紫，从东北的窗户斜照进来。都待试玩。
    private static readonly Quaternion MoonFrom = Quaternion.Euler(24f, 224f, 0f);
    private static readonly Color MoonColor = new(.52f, .48f, 1f);
    private const float MoonStrength = 60f, MoonHaze = .7f, SillStrength = .05f, SillRange = 5f;
    private static readonly Color WarmAmber = new(1.00f, 0.64f, 0.28f);
    // 冷暖对照交给厅里的七盏灯，滤镜只留一点冷色，整屏发蓝看久了累。待试玩。
    private static readonly Color MirrorColorFilter = new(0.96f, 0.98f, 1.00f);
    private static readonly Color MirrorVignetteColor = new(0.06f, 0.12f, 0.22f);

    private static readonly Vector3[] CoolLightPositions =
    {
        new(5.35f, 3.65f, 4.15f),
        new(10.71f, 3.65f, 4.15f),
        new(8.03f, 3.65f, 1.00f),
        new(12.80f, 3.65f, -7.20f)
    };

    private static readonly Vector3[] SillSpots = { new(14.8f, 2.1f, -5f), new(14.8f, 2.1f, 2.5f), new(8f, 2.1f, 7.7f), new(1f, 2.1f, 7.7f) };

    private static readonly Vector3[] WarmLightPositions =
    {
        new(8.03f, 1.35f, 4.15f),
        new(8.03f, 1.35f, 7.05f),
        new(8.03f, 1.35f, 0.85f)
    };

    private readonly struct MirroredTableRecord
    {
        internal readonly Bounds LiveBounds;
        internal readonly float MirroredMinY;

        internal MirroredTableRecord(Bounds liveBounds, float mirroredMinY)
        {
            LiveBounds = liveBounds;
            MirroredMinY = mirroredMinY;
        }
    }

    private readonly struct ExclusionZone
    {
        internal readonly Vector2 CenterXZ;
        internal readonly float Radius;

        internal ExclusionZone(Vector2 centerXZ, float radius)
        {
            CenterXZ = centerXZ;
            Radius = radius;
        }
    }

    private static Bounds _canopy;
    private static GameObject _root;
    private static MirrorDriver _driver;
    private static Volume _volume;
    private static VolumeProfile _runtimeProfile;
    private static ColorAdjustments _colorAdjust;
    private static Vignette _vignette;
    private static HDShadowSettings _shadows;

    internal static bool Active => _root && _root.activeSelf;
    internal static float CeilingY { get; private set; }
    internal static float MinCeilingPropY { get; private set; }
    internal static int MirroredPropCount { get; private set; }
    internal static int SplitLightCount { get; private set; }
    internal static bool HasMirrorVolume => _volume && _volume.isActiveAndEnabled && _runtimeProfile;
    internal static float VolumePriority => _volume ? _volume.priority : 0f;


    internal static void Select(NativeReorder.Plan plan)
    {
        if (plan == null || !plan.Scene.isLoaded)
            throw new InvalidOperationException("A loaded restaurant plan is required for mirror hall.");

        Transform Find(string path, float x, float z)
        {
            int split = path.IndexOf('/');
            string root = split < 0 ? path : path.Substring(0, split);
            var origin = plan.Roots.SingleOrDefault(obj => obj && obj.name == root);
            var t = origin ? origin.transform : null;
            if (t && split >= 0)
                t = t.Find(path.Substring(split + 1));
            if (!t || Mathf.Abs(t.position.x - x) > .025f || Mathf.Abs(t.position.z - z) > .025f)
                throw new InvalidOperationException($"Missing dining furniture at ({x}, {z}) for {path}.");
            return t;
        }

        void Set(float fromX, float fromZ, float toX, float toZ, float turn,
            params (string Path, float X, float Z)[] pieces)
        {
            var delta = Quaternion.Euler(0f, turn, 0f);
            var offset = new Vector3(toX, 0f, toZ) - delta * new Vector3(fromX, 0f, fromZ);
            foreach (var piece in pieces)
            {
                var t = Find(piece.Path, piece.X, piece.Z);
                plan.Move(t, offset + delta * t.position, delta);
            }
        }

        // 北锚：ReadyTable (6) 整组微移至十字北端 (8.03, 7.25)，保留西侧两椅、菜单、FoodSpawn (24) 与礼盒相对支撑；
        // 东侧两椅（stoel_thick (2)/(9)）微幅西收南让，使 floor_hole (8) (9.00, 8.00) 净距 0.610m >= 0.58m 且不悬垂洞口 (9.50, 7.50)。
        Set(7.805f, 7.400f, MovedTable6.x, MovedTable6.y, 0f,
            ("ReadyTable (6)", 7.805f, 7.400f),
            ("stoel_thick (10)", 7.098f, 6.904f),
            ("stoel_thick (11)", 7.181f, 7.942f),
            ("menu (7)", 7.500f, 6.275f),
            ("FoodSpawn (24)", 8.241f, 7.760f),
            ("ActiveForHolidays/gift1 (4)", 8.008f, 8.316f));
        var table6Offset = new Vector3(MovedTable6.x - 7.805f, 0f, MovedTable6.y - 7.400f);
        var northEastChair = Find("stoel_thick (2)", 8.880f, 7.800f);
        var southEastChair = Find("stoel_thick (9)", 8.816f, 6.803f);
        plan.Move(northEastChair, northEastChair.position + table6Offset + new Vector3(-0.26f, 0f, -0.24f), Quaternion.identity);
        plan.Move(southEastChair, southEastChair.position + table6Offset + new Vector3(-0.21f, 0f, -0.04f), Quaternion.identity);

        // 西翼：ReadyTable_2p (2) 与附属双椅、调味瓶、ItemSpawn (13) 整组平移至 (5.35, 4.15)。
        Set(4.450f, 4.137f, MovedTable2p2.x, MovedTable2p2.y, 0f,
            ("ReadyTable_2p (2)", 4.450f, 4.137f),
            ("Bar/ItemSpawn (13)", 4.243f, 4.704f),
            ("MenuTable/Pepermolen (4)", 4.518f, 4.4733f),
            ("MenuTable/Zoutmolen (4)", 4.624f, 3.6143f),
            ("stoel_thick (7)", 3.523f, 4.216f),
            ("stoel_thick (8)", 5.297f, 4.101f));

        // 东翼：ReadyTable_2p (3) 转 180° 与西翼镜像对齐于 (10.71, 4.15)；落地菜单 menu (9) 移至 (8.35, 5.75) 彻底避开 ReadyTable (6) 东南桌腿与 stoel_thick (9)。
        Set(10.735f, 4.940f, MovedTable2p3.x, MovedTable2p3.y, 180f,
            ("ReadyTable_2p (3)", 10.735f, 4.940f),
            ("stoel_thick", 11.321f, 5.429f),
            ("stoel_thick (1)", 9.746f, 4.076f),
            ("Bar/ItemSpawn (14)", 10.302f, 5.220f));
        var menu9 = Find("menu (9)", 10.694f, 5.819f);
        plan.Move(menu9, new Vector3(MovedMenu9.x, menu9.position.y, MovedMenu9.y), Quaternion.Euler(0f, 180f, 0f));

        // 南锚：ReadyTable_2p (4) 与双椅、ReservedSignSpawn (4) 整组移至 (8.03, 0.65)；ReadyTable_2p (5) 原位保留。
        Set(10.035f, 1.040f, MovedTable2p4.x, MovedTable2p4.y, 0f,
            ("ReadyTable_2p (4)", 10.035f, 1.040f),
            ("stoel_thick (15)", 9.136f, 1.407f),
            ("stoel_thick (16)", 10.890f, 0.501f),
            ("ReservedSignSpawn (4)", 10.226f, 1.561f));

        // 东窗散落的三只高凳退至东窗下缘，留出东翼对称过道。
        plan.Move(Find("kruk_round (5)", 14.511f, 6.206f), new Vector3(14.55f, 1.058f, -5.80f), Quaternion.identity);
        plan.Move(Find("kruk_round (6)", 13.550f, 4.024f), new Vector3(14.55f, 1.058f, -6.65f), Quaternion.identity);
        plan.Move(Find("kruk_round (7)", 13.265f, 5.571f), new Vector3(14.55f, 1.058f, -7.50f), Quaternion.identity);
    }

    internal static void Build(NativeReorder.Plan plan)
    {
        if (plan == null || !plan.Scene.isLoaded)
            throw new InvalidOperationException("A loaded restaurant plan is required for mirror hall.");

        if (_root || _runtimeProfile || _volume)
            Reset();

        _root = new GameObject(RootName);
        _root.SetActive(false);
        _driver = _root.AddComponent<MirrorDriver>();

        try
        {
            var scene = plan.Scene;
            var roots = scene.GetRootGameObjects();
            CeilingY = MeasureCeilingY();
            _canopy = Array.Find(roots, go => go.name == "new_bar").GetComponentsInChildren<MeshRenderer>()
                .Single(mesh => mesh.name == "Plane.014").bounds;

            MirroredPropCount = BuildMirroredCeiling(roots, _root.transform);
            BuildMirrorVolume(_root.transform);
            SplitLightCount = BuildSplitLights(roots, _root.transform);
            BuildMoonlight(roots, _root.transform);

            _root.SetActive(true);
            Physics.SyncTransforms();
            Debug.Log($"[RatLab.Rooms] Mirror hall {Layout} ready: ceilingY={CeilingY:F3}m, " +
                $"mirroredProps={MirroredPropCount}, minCeilingPropY={MinCeilingPropY:F3}m, " +
                $"lights={SplitLightCount}, volume={HasMirrorVolume}(prio={VolumePriority:F0}).");
        }
        catch
        {
            Reset();
            throw;
        }
    }

    internal static void Draw(NativeFloorPlan plan)
    {
        if (!Active || plan == null)
            return;

        var scene = SceneManager.GetActiveScene();
        var roots = scene.isLoaded ? scene.GetRootGameObjects() : Array.Empty<GameObject>();
        Transform FindRoot(string name)
        {
            var obj = Array.Find(roots, go => go && go.name == name);
            return obj ? obj.transform : null;
        }

        var rt6 = FindRoot("ReadyTable (6)")?.Find("table_rectangular (3)");
        if (rt6 && rt6.TryGetComponent<MeshRenderer>(out var rt6Mr))
            plan.Furniture(rt6Mr.bounds.center, rt6Mr.bounds.size.x, rt6Mr.bounds.size.z);
        else
            plan.Furniture(new Vector3(MovedTable6.x, 0f, MovedTable6.y), 1.80f, 1.05f);

        DrawTableCircle(plan, FindRoot("ReadyTable_2p (2)")?.Find("table_round"), MovedTable2p2);
        DrawTableCircle(plan, FindRoot("ReadyTable_2p (3)")?.Find("table_round"), MovedTable2p3);
        DrawTableCircle(plan, FindRoot("ReadyTable_2p (4)")?.Find("table_round"), MovedTable2p4);
    }

    private static void DrawTableCircle(NativeFloorPlan plan, Transform table, Vector2 fallbackXZ)
    {
        Vector3 center;
        float radius;
        if (table && table.TryGetComponent<MeshFilter>(out var mf) && mf.sharedMesh)
        {
            var bounds = mf.sharedMesh.bounds;
            center = table.TransformPoint(bounds.center);
            radius = table.TransformVector(Vector3.right * bounds.extents.x).magnitude;
        }
        else
        {
            center = new Vector3(fallbackXZ.x, 0f, fallbackXZ.y);
            radius = 0.62f;
        }

        plan.Furniture(center, radius);
    }

    internal static void Reset()
    {
        try
        {
            NativeMirrorFigures.Reset();
            CleanupMirrorVolume();
        }
        finally
        {
            if (_root)
            {
                _root.SetActive(false);
                Object.Destroy(_root);
            }
            _root = null;
            _driver = null;
            CeilingY = 0f;
            MinCeilingPropY = 0f;
            MirroredPropCount = 0;
            SplitLightCount = 0;
            Physics.SyncTransforms();
        }
    }

    private static float MeasureCeilingY()
    {
        var samples = new[]
        {
            new Vector3(8.03f, 1.2f, 4.15f),
            new Vector3(5.35f, 1.2f, 4.15f),
            new Vector3(10.71f, 1.2f, 4.15f),
            new Vector3(8.03f, 1.2f, 0.85f),
            new Vector3(11.50f, 1.2f, -3.50f)
        };
        var hitsY = new List<float>(samples.Length);
        foreach (var origin in samples)
        {
            foreach (var hit in Physics.RaycastAll(origin, Vector3.up, 4.5f,
                         Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                         .OrderBy(h => h.distance))
            {
                if (!hit.collider || hit.collider.isTrigger || hit.collider.attachedRigidbody ||
                    hit.collider.GetComponentInParent<PlayerController>() ||
                    hit.collider.GetComponentInParent<Lamp>() ||
                    hit.normal.y > -0.7f ||
                    hit.point.y is < 3.80f or > 5.00f)
                    continue;
                hitsY.Add(hit.point.y);
                break;
            }
        }
        if (hitsY.Count == 0)
            return DefaultCeilingY;
        return Mathf.Clamp(hitsY.Min(), 4.25f, 4.90f);
    }

    private static int BuildMirroredCeiling(GameObject[] roots, Transform parent)
    {
        var group = new GameObject(CeilingGroupName).transform;
        group.SetParent(parent, false);

        var exclusions = CollectExclusions(roots, out var lamp19XZ);
        var mirroredTables = new List<MirroredTableRecord>(12);
        var seenDonors = new HashSet<Transform>();
        int count = 0;
        float minY = float.MaxValue;

        var allTransforms = roots
            .Where(go => go)
            .SelectMany(go => go.GetComponentsInChildren<Transform>(false))
            .Where(t => t && t.gameObject.activeInHierarchy)
            .ToArray();

        float? TryRegister(Transform copy, float requiredMinY)
        {
            var bounds = MeasureMeshBounds(copy);
            if (bounds.size.y <= 0.001f || bounds.min.y < requiredMinY)
            {
                copy.gameObject.SetActive(false);
                Object.Destroy(copy.gameObject);
                return null;
            }
            minY = Mathf.Min(minY, bounds.min.y);
            count++;
            return bounds.min.y;
        }

        // 1. 先镜像全部餐厅活跃餐桌（圆桌与长桌），建立桌面反照锚点表供餐盘、烛台、菜单倒挂贴合。
        Transform FindRoot(string name)
        {
            var obj = Array.Find(roots, go => go && go.name == name);
            return obj ? obj.transform : null;
        }

        void MirrorTable(Transform tableTop, bool nudgeIfLamp19)
        {
            if (!tableTop || !tableTop.gameObject.activeInHierarchy || !seenDonors.Add(tableTop))
                return;
            var liveBounds = MeasureMeshBounds(tableTop);
            if (liveBounds.size.y <= 0.001f || !IsInDiningHall(liveBounds.center))
                return;

            var targetXZ = new Vector2(liveBounds.center.x, liveBounds.center.z);
            if (nudgeIfLamp19 && Vector2.Distance(targetXZ, lamp19XZ) < LampAvoidRadius)
                targetXZ += Vector2.up * 0.55f;
            if (HitsExclusion(targetXZ, exclusions))
                return;

            var copy = MirrorFlippedProp(tableTop, group, targetXZ, CeilingY - CeilingFlushGap - Mathf.Max(0f, liveBounds.min.y),
                layFlat: false, yScaleMul: 1f, allowMaxY: float.MaxValue);
            if (!copy)
                return;
            if (TryRegister(copy, MinHeadroomY) is float bottom)
                mirroredTables.Add(new MirroredTableRecord(liveBounds, bottom));
        }

        foreach (var t in allTransforms)
        {
            if (t.name == "table_round" && t.parent && t.parent.name.StartsWith("ReadyTable_2p", StringComparison.Ordinal))
                MirrorTable(t, nudgeIfLamp19: false);
        }

        foreach (string rectName in new[] { "ReadyTable (4)", "ReadyTable (5)", "ReadyTable (6)" })
        {
            var tableTop = FindRoot(rectName)?.Find("table_rectangular (3)");
            MirrorTable(tableTop, nudgeIfLamp19: false);
        }

        var bigTable = FindRoot("BigTable");
        if (bigTable)
        {
            MirrorTable(bigTable.Find("ReadyTable (12)")?.Find("table_rectangular (3)"), nudgeIfLamp19: true);
            MirrorTable(bigTable.Find("ReadyTable (13)")?.Find("table_rectangular (3)"), nudgeIfLamp19: false);
        }

        // 2. 座椅与高凳（排除过高 kruk_round (1)），按各自真实地面支撑高度 1:1 倒悬。
        foreach (var t in allTransforms)
        {
            bool isChair = t.name.StartsWith("stoel_thick", StringComparison.Ordinal) ||
                           t.name.StartsWith("chair_v2", StringComparison.Ordinal);
            bool isStool = t.name.StartsWith("kruk_round", StringComparison.Ordinal);
            if (!isChair && !isStool)
                continue;
            if (!seenDonors.Add(t))
                continue;
            var liveBounds = MeasureMeshBounds(t);
            if (liveBounds.size.y <= 0.001f || !IsInDiningHall(liveBounds.center))
                continue;
            if (t.name == "kruk_round (1)" && liveBounds.size.y > MaxStoolHeight)
                continue;
            var targetXZ = new Vector2(liveBounds.center.x, liveBounds.center.z);
            if (HitsExclusion(targetXZ, exclusions))
                continue;

            var copy = MirrorFlippedProp(t, group, targetXZ,
                CeilingY - CeilingFlushGap - Mathf.Max(0f, liveBounds.min.y),
                layFlat: false, yScaleMul: 1f, allowMaxY: float.MaxValue);
            if (copy)
                TryRegister(copy, MinHeadroomY);
        }

        // 3. 餐盘：严格挂靠在已镜像桌面正下方，避免无桌悬浮孤盘。
        foreach (var t in allTransforms)
        {
            if (!t.name.StartsWith("plate_new", StringComparison.OrdinalIgnoreCase) || !seenDonors.Add(t))
                continue;
            var liveBounds = MeasureMeshBounds(t);
            if (liveBounds.size.y <= 0.001f || !IsInDiningHall(liveBounds.center))
                continue;
            var targetXZ = new Vector2(liveBounds.center.x, liveBounds.center.z);
            if (HitsExclusion(targetXZ, exclusions))
                continue;
            if (!TryFindMirroredTable(mirroredTables, liveBounds.center, out var tableRec))
                continue;

            var copy = MirrorFlippedProp(t, group, targetXZ,
                tableRec.MirroredMinY - SurfaceAttachGap,
                layFlat: false, yScaleMul: 1f, allowMaxY: CeilingY - CeilingFlushGap);
            if (copy)
                TryRegister(copy, MinHeadroomY);
        }

        // 4. 菜单：仅允许 menu (2)/(5)/(6)/(7)/(9)，平贴天花板或对应镜像桌面。
        foreach (var t in allTransforms)
        {
            if (!AllowedMenus.Contains(t.name) || !seenDonors.Add(t))
                continue;
            var liveBounds = MeasureMeshBounds(t);
            if (liveBounds.size.y <= 0.001f || !IsInDiningHall(liveBounds.center))
                continue;
            var targetXZ = new Vector2(liveBounds.center.x, liveBounds.center.z);
            if (HitsExclusion(targetXZ, exclusions))
                continue;

            float targetMaxY = CeilingY - CeilingFlushGap;
            if (liveBounds.min.y >= 0.45f && TryFindMirroredTable(mirroredTables, liveBounds.center, out var tableRec))
                targetMaxY = tableRec.MirroredMinY - SurfaceAttachGap;

            var copy = MirrorFlippedProp(t, group, targetXZ, targetMaxY,
                layFlat: true, yScaleMul: 1f, allowMaxY: CeilingY - CeilingFlushGap);
            if (copy)
                TryRegister(copy, MinHeadroomY);
        }

        // 5. 蜡烛：仅克隆 candleholder / Cylinder.053 / candle 静态子网格，略过 Candle 根、Point Light 与指定排除件，高度 ×0.70。
        foreach (var t in allTransforms)
        {
            bool isCandle = t.name == "Candle" || t.name.StartsWith("Candle (", StringComparison.Ordinal);
            if (!isCandle || !seenDonors.Add(t))
                continue;
            if (IsOmittedCandle(t) || IsInsideTree(t))
                continue;
            var liveBounds = MeasureCandleStaticBounds(t);
            if (liveBounds.size.y <= 0.001f || !IsInDiningHall(liveBounds.center))
                continue;
            var targetXZ = new Vector2(liveBounds.center.x, liveBounds.center.z);
            if (HitsExclusion(targetXZ, exclusions))
                continue;

            float targetMaxY;
            if (TryFindMirroredTable(mirroredTables, liveBounds.center, out var tableRec))
                targetMaxY = tableRec.MirroredMinY - SurfaceAttachGap;
            else if (liveBounds.min.y < 0.35f)
                targetMaxY = CeilingY - CeilingFlushGap - Mathf.Max(0f, liveBounds.min.y);
            else
                continue;

            var copy = MirrorCandleVisualOnly(t, group, targetXZ, targetMaxY);
            if (copy)
                TryRegister(copy, MinHeadroomY);
        }

        // 6. 挂画：平贴天花板分列南北十字主轴两侧，最低点 >= 4.20m。
        foreach (var (name, xz) in PaintingTargets)
        {
            var donor = FindRoot(name);
            if (!donor || !donor.gameObject.activeInHierarchy || HitsExclusion(xz, exclusions))
                continue;
            var copy = MirrorFlippedProp(donor, group, xz, CeilingY - CeilingFlushGap,
                layFlat: true, yScaleMul: 1f, allowMaxY: CeilingY - CeilingFlushGap);
            if (copy)
                TryRegister(copy, PaintingMinY);
        }

        // 7. 2 盏倒悬无光源吊灯剪影：仅克隆 lampje / Circle.010 / Sphere.019 / Sphere 静态子网格。
        var lamp7 = FindRoot("Lamp (7)");
        var lamp19 = FindRoot("Lamp (19)");
        bool has7 = HasChandelierMeshes(lamp7), has19 = HasChandelierMeshes(lamp19);
        var chandelierDonorA = has7 ? lamp7 : has19 ? lamp19 : null;
        var chandelierDonorB = has19 ? lamp19 : has7 ? lamp7 : null;

        if (chandelierDonorA && !HitsExclusion(ChandelierSouthXZ, exclusions))
        {
            var copy = MirrorChandelierSilhouette(chandelierDonorA, group, ChandelierSouthXZ, "RatLab · Mirror chandelier S");
            if (copy)
                TryRegister(copy, ChandelierMinY);
        }
        if (chandelierDonorB && !HitsExclusion(ChandelierNorthXZ, exclusions))
        {
            var copy = MirrorChandelierSilhouette(chandelierDonorB, group, ChandelierNorthXZ, "RatLab · Mirror chandelier N");
            if (copy)
                TryRegister(copy, ChandelierMinY);
        }

        MinCeilingPropY = count > 0 ? minY : CeilingY;
        return count;
    }

    private static List<ExclusionZone> CollectExclusions(GameObject[] roots, out Vector2 lamp19XZ)
    {
        Vector2 LiveXZ(string name, Vector2 fallback)
        {
            var obj = Array.Find(roots, go => go && go.name == name && go.activeInHierarchy);
            return obj ? new Vector2(obj.transform.position.x, obj.transform.position.z) : fallback;
        }

        var lamp7XZ = LiveXZ("Lamp (7)", FallbackLamp7XZ);
        var lamp9XZ = LiveXZ("Lamp (9)", FallbackLamp9XZ);
        lamp19XZ = LiveXZ("Lamp (19)", FallbackLamp19XZ);
        var tube10XZ = LiveXZ("TeleportTube_Short (10)", FallbackTube10XZ);

        return new List<ExclusionZone>(4)
        {
            new(lamp7XZ, LampAvoidRadius),
            new(lamp9XZ, LampAvoidRadius),
            new(lamp19XZ, LampAvoidRadius),
            new(tube10XZ, TubeAvoidRadius)
        };
    }

    private static bool HitsExclusion(Vector2 xz, List<ExclusionZone> exclusions)
    {
        for (int i = 0; i < exclusions.Count; i++)
        {
            var e = exclusions[i];
            if ((xz - e.CenterXZ).sqrMagnitude < e.Radius * e.Radius)
                return true;
        }
        return false;
    }

    // 吧台上方有一圈 2.98 米的低吊顶，挂在上面大厅天花板的人影会被它挡住。挂得下的就改挂在它下面。
    internal static float CeilingOver(Vector3 at, float height) =>
        at.x >= _canopy.min.x && at.x <= _canopy.max.x && at.z >= _canopy.min.z && at.z <= _canopy.max.z &&
        height <= _canopy.min.y - MinHeadroomY ? _canopy.min.y : CeilingY;

    internal static bool IsInDiningHall(Vector3 pos) =>
        pos.x is >= 2.6f and <= 16.0f && pos.z is >= -9.6f and <= 8.9f;

    private static bool TryFindMirroredTable(List<MirroredTableRecord> tables, Vector3 livePoint, out MirroredTableRecord match)
    {
        match = default;
        float bestDistSqr = float.MaxValue;
        bool found = false;
        for (int i = 0; i < tables.Count; i++)
        {
            var b = tables[i].LiveBounds;
            if (livePoint.x < b.min.x - 0.08f || livePoint.x > b.max.x + 0.08f ||
                livePoint.z < b.min.z - 0.08f || livePoint.z > b.max.z + 0.08f)
                continue;
            float dx = livePoint.x - b.center.x;
            float dz = livePoint.z - b.center.z;
            float d2 = dx * dx + dz * dz;
            if (d2 < bestDistSqr)
            {
                bestDistSqr = d2;
                match = tables[i];
                found = true;
            }
        }
        return found;
    }

    private static bool IsOmittedCandle(Transform t)
    {
        if (!t || !t.parent)
            return false;
        return (t.name == "Candle (1)" && t.parent.name == "GameObject (4)") ||
               (t.name == "Candle" && t.parent.name == "ReadyTable (12)");
    }

    private static bool IsInsideTree(Transform t)
    {
        for (var cur = t; cur; cur = cur.parent)
            if (string.Equals(cur.name, "tree", StringComparison.OrdinalIgnoreCase))
                return true;
        return false;
    }

    private static Transform MirrorFlippedProp(Transform donor, Transform parent, Vector2 targetXZ,
        float targetMaxY, bool layFlat, float yScaleMul, float allowMaxY)
    {
        var holder = new GameObject($"RatLab · Mirror {donor.name}").transform;
        holder.SetParent(parent, false);
        holder.SetPositionAndRotation(Vector3.zero, Quaternion.identity);

        int meshCount = 0;
        var copy = CloneVisualOnlyRecursive(donor, holder, ref meshCount);
        if (!copy || meshCount == 0)
        {
            holder.gameObject.SetActive(false);
            Object.Destroy(holder.gameObject);
            return null;
        }

        copy.localScale = donor.lossyScale;
        Quaternion rot;
        if (layFlat)
        {
            copy.SetPositionAndRotation(Vector3.zero, donor.rotation);
            var raw = MeasureMeshBounds(copy);
            var thin = raw.size.x <= raw.size.y && raw.size.x <= raw.size.z ? Vector3.right
                : raw.size.y <= raw.size.z ? Vector3.up
                : Vector3.forward;
            rot = thin == Vector3.up
                ? Quaternion.AngleAxis(180f, Vector3.right) * donor.rotation
                : Quaternion.FromToRotation(thin, Vector3.down) * donor.rotation;
        }
        else
        {
            rot = Quaternion.AngleAxis(180f, Vector3.right) * donor.rotation;
        }

        copy.SetPositionAndRotation(Vector3.zero, rot);
        if (Mathf.Abs(yScaleMul - 1f) > 0.001f)
            holder.localScale = new Vector3(1f, yScaleMul, 1f);

        var bounds = MeasureMeshBounds(holder);
        if (bounds.size.y <= 0.001f)
        {
            holder.gameObject.SetActive(false);
            Object.Destroy(holder.gameObject);
            return null;
        }

        float clampedMaxY = Mathf.Min(targetMaxY, allowMaxY);
        holder.position += new Vector3(
            targetXZ.x - bounds.center.x,
            clampedMaxY - bounds.max.y,
            targetXZ.y - bounds.center.z);
        return holder;
    }

    private static Transform MirrorCandleVisualOnly(Transform candleRoot, Transform parent, Vector2 targetXZ, float targetMaxY)
    {
        var scaleWrapper = new GameObject($"RatLab · Mirror {candleRoot.name}").transform;
        scaleWrapper.SetParent(parent, false);
        var holder = new GameObject("Flipped").transform;
        holder.SetParent(scaleWrapper, false);

        int meshCount = 0;
        foreach (Transform child in candleRoot)
            CloneCandleSubtree(child, candleRoot, holder, parentAllowed: false, ref meshCount);

        if (meshCount == 0)
        {
            scaleWrapper.gameObject.SetActive(false);
            Object.Destroy(scaleWrapper.gameObject);
            return null;
        }

        holder.rotation = Quaternion.AngleAxis(180f, Vector3.right) * candleRoot.rotation;
        holder.localScale = candleRoot.lossyScale;
        scaleWrapper.localScale = new Vector3(1f, CandleHeightScale, 1f);

        var bounds = MeasureMeshBounds(scaleWrapper);
        if (bounds.size.y <= 0.001f)
        {
            scaleWrapper.gameObject.SetActive(false);
            Object.Destroy(scaleWrapper.gameObject);
            return null;
        }

        float clampedMaxY = Mathf.Min(targetMaxY, CeilingY - CeilingFlushGap);
        scaleWrapper.position += new Vector3(
            targetXZ.x - bounds.center.x,
            clampedMaxY - bounds.max.y,
            targetXZ.y - bounds.center.z);
        return scaleWrapper;
    }

    private static void CloneCandleSubtree(Transform source, Transform candleRoot, Transform holder,
        bool parentAllowed, ref int meshCount)
    {
        if (!IsSafeVisualNode(source))
            return;

        bool nameMatches = IsCandleMeshName(source.name);
        bool allowThis = parentAllowed || nameMatches;
        if (allowThis && TryGetStaticRenderData(source, out var mesh, out var mr, out var mats))
        {
            var node = new GameObject($"RatLab · {source.name}").transform;
            node.SetParent(holder, false);
            node.localPosition = candleRoot.InverseTransformPoint(source.position);
            node.localRotation = Quaternion.Inverse(candleRoot.rotation) * source.rotation;
            node.localScale = RelativeScale(candleRoot.lossyScale, source.lossyScale);
            AddVisualMesh(node.gameObject, mesh, mr, mats, mr.receiveShadows);
            meshCount++;
        }

        foreach (Transform child in source)
            CloneCandleSubtree(child, candleRoot, holder, allowThis, ref meshCount);
    }

    private static Bounds MeasureCandleStaticBounds(Transform candleRoot)
    {
        bool initialized = false;
        var result = default(Bounds);
        void Visit(Transform source, bool parentAllowed)
        {
            if (!IsSafeVisualNode(source))
                return;
            bool allowThis = parentAllowed || IsCandleMeshName(source.name);
            if (allowThis && TryGetStaticRenderData(source, out var mesh, out _, out _))
                EncapsulateMesh(source, mesh, ref initialized, ref result);
            foreach (Transform child in source)
                Visit(child, allowThis);
        }
        foreach (Transform child in candleRoot)
            Visit(child, parentAllowed: false);
        return result;
    }

    private static bool IsCandleMeshName(string name) =>
        name.IndexOf("candleholder", StringComparison.OrdinalIgnoreCase) >= 0 ||
        string.Equals(name, "Cylinder.053", StringComparison.OrdinalIgnoreCase) ||
        name.IndexOf("candle", StringComparison.OrdinalIgnoreCase) >= 0;

    private static bool HasChandelierMeshes(Transform lampRoot)
    {
        if (!lampRoot || !lampRoot.gameObject.activeInHierarchy)
            return false;
        foreach (var child in lampRoot.GetComponentsInChildren<Transform>(false))
        {
            if (!child || child == lampRoot || !ChandelierMeshNames.Contains(child.name))
                continue;
            if (IsSafeVisualNode(child) && TryGetStaticRenderData(child, out _, out _, out _))
                return true;
        }
        return false;
    }

    private static Transform MirrorChandelierSilhouette(Transform lampRoot, Transform parent, Vector2 xz, string label)
    {
        var anchor = new GameObject(label).transform;
        anchor.SetParent(parent, false);

        int meshCount = 0;
        foreach (var child in lampRoot.GetComponentsInChildren<Transform>(false))
        {
            if (!child || child == lampRoot || !ChandelierMeshNames.Contains(child.name))
                continue;
            if (!IsSafeVisualNode(child) || !TryGetStaticRenderData(child, out var mesh, out var mr, out var mats))
                continue;

            var node = new GameObject($"RatLab · {child.name}").transform;
            node.SetParent(anchor, false);
            node.localPosition = lampRoot.InverseTransformPoint(child.position);
            node.localRotation = Quaternion.Inverse(lampRoot.rotation) * child.rotation;
            node.localScale = RelativeScale(lampRoot.lossyScale, child.lossyScale);
            AddVisualMesh(node.gameObject, mesh, mr, mats, receiveShadows: false);
            meshCount++;
        }

        if (meshCount == 0)
        {
            anchor.gameObject.SetActive(false);
            Object.Destroy(anchor.gameObject);
            return null;
        }

        anchor.rotation = Quaternion.AngleAxis(180f, Vector3.right) * lampRoot.rotation;
        anchor.localScale = lampRoot.lossyScale;
        var bounds = MeasureMeshBounds(anchor);
        float maxDrop = CeilingY - CeilingFlushGap - ChandelierMinY;
        if (bounds.size.y > maxDrop && bounds.size.y > 0.001f)
        {
            anchor.localScale *= maxDrop / bounds.size.y;
            bounds = MeasureMeshBounds(anchor);
        }

        anchor.position += new Vector3(
            xz.x - bounds.center.x,
            CeilingY - CeilingFlushGap - bounds.max.y,
            xz.y - bounds.center.z);
        return anchor;
    }

    private static bool IsSafeVisualNode(Transform t) =>
        t && t.gameObject.activeSelf &&
        !t.GetComponent<NetworkObject>() &&
        !t.GetComponent<Rigidbody>() &&
        !t.GetComponent<Light>() &&
        !t.GetComponent<HDAdditionalLightData>() &&
        !t.GetComponent<CandleFlicker>() &&
        !t.GetComponent<CandleInteractable>() &&
        !t.GetComponent<Lamp>() &&
        !t.GetComponent<FMODUnity.StudioEventEmitter>();

    private static bool TryGetStaticRenderData(Transform t, out Mesh mesh, out MeshRenderer mr, out Material[] mats)
    {
        mesh = null;
        mr = null;
        mats = null;
        if (!t || !t.TryGetComponent<MeshFilter>(out var mf) || !mf.sharedMesh)
            return false;
        if (!t.TryGetComponent(out mr) || !mr.enabled || mr.isPartOfStaticBatch)
            return false;
        mats = NativeRoomLights.Materials(mr);
        if (mats == null || mats.Length == 0)
            return false;
        for (int i = 0; i < mats.Length; i++)
        {
            if (!mats[i])
                return false;
        }
        mesh = mf.sharedMesh;
        return true;
    }

    private static void AddVisualMesh(GameObject target, Mesh mesh, MeshRenderer source, Material[] mats, bool receiveShadows)
    {
        target.AddComponent<MeshFilter>().sharedMesh = mesh;
        var dst = target.AddComponent<MeshRenderer>();
        dst.sharedMaterials = mats;
        dst.renderingLayerMask = source.renderingLayerMask;
        dst.shadowCastingMode = ShadowCastingMode.Off;
        dst.receiveShadows = receiveShadows;
        dst.forceRenderingOff = false;
        dst.allowOcclusionWhenDynamic = false;
    }

    private static Transform CloneVisualOnlyRecursive(Transform source, Transform parent, ref int meshCount)
    {
        if (!IsSafeVisualNode(source))
            return null;

        var copy = new GameObject($"RatLab · {source.name}").transform;
        copy.SetParent(parent, false);
        copy.localPosition = source.localPosition;
        copy.localRotation = source.localRotation;
        copy.localScale = source.localScale;

        if (TryGetStaticRenderData(source, out var mesh, out var mr, out var mats))
        {
            AddVisualMesh(copy.gameObject, mesh, mr, mats, mr.receiveShadows);
            meshCount++;
        }

        foreach (Transform child in source)
            CloneVisualOnlyRecursive(child, copy, ref meshCount);
        return copy;
    }

    private static Vector3 RelativeScale(Vector3 parentLossy, Vector3 childLossy) => new(
        Mathf.Abs(parentLossy.x) > 1e-4f ? childLossy.x / parentLossy.x : childLossy.x,
        Mathf.Abs(parentLossy.y) > 1e-4f ? childLossy.y / parentLossy.y : childLossy.y,
        Mathf.Abs(parentLossy.z) > 1e-4f ? childLossy.z / parentLossy.z : childLossy.z);

    private static void EncapsulateMesh(Transform t, Mesh mesh, ref bool initialized, ref Bounds result)
    {
        var b = mesh.bounds;
        for (int ix = -1; ix <= 1; ix += 2)
            for (int iy = -1; iy <= 1; iy += 2)
                for (int iz = -1; iz <= 1; iz += 2)
                {
                    var corner = t.TransformPoint(b.center + Vector3.Scale(b.extents, new Vector3(ix, iy, iz)));
                    if (!initialized)
                    {
                        result = new Bounds(corner, Vector3.zero);
                        initialized = true;
                    }
                    else
                    {
                        result.Encapsulate(corner);
                    }
                }
    }

    private static void BuildMirrorVolume(Transform parent)
    {
        CleanupMirrorVolume();
        var volumeGo = new GameObject(VolumeObjectName);
        volumeGo.hideFlags = HideFlags.DontSave;
        volumeGo.transform.SetParent(parent, false);

        _runtimeProfile = ScriptableObject.CreateInstance<VolumeProfile>();
        _runtimeProfile.name = "RatLab · Mirror hall profile";
        _runtimeProfile.hideFlags = HideFlags.DontSave;

        _colorAdjust = _runtimeProfile.Add<ColorAdjustments>(overrides: false);
        _colorAdjust.hideFlags = HideFlags.DontSave;
        _colorAdjust.active = true;
        _colorAdjust.colorFilter.overrideState = true;
        _colorAdjust.colorFilter.value = MirrorColorFilter;
        _colorAdjust.contrast.overrideState = true;
        _colorAdjust.contrast.value = 4f;

        _vignette = _runtimeProfile.Add<Vignette>(overrides: false);
        _vignette.hideFlags = HideFlags.DontSave;
        _vignette.active = true;
        _vignette.color.overrideState = true;
        _vignette.color.value = MirrorVignetteColor;
        _vignette.intensity.overrideState = true;
        _vignette.intensity.value = 0.14f;
        _vignette.smoothness.overrideState = true;
        _vignette.smoothness.value = 0.50f;

        _shadows = NativeMoonlight.Shadows(_runtimeProfile);

        _volume = volumeGo.AddComponent<Volume>();
        _volume.hideFlags = HideFlags.DontSave;
        _volume.isGlobal = true;
        _volume.priority = MirrorVolumePriority;
        _volume.weight = 1f;
        _volume.sharedProfile = _runtimeProfile;
    }

    private static void CleanupMirrorVolume()
    {
        if (_volume)
            _volume.sharedProfile = null;
        if (_colorAdjust)
            Object.Destroy(_colorAdjust);
        if (_vignette)
            Object.Destroy(_vignette);
        if (_shadows)
            Object.Destroy(_shadows);
        if (_runtimeProfile)
            Object.Destroy(_runtimeProfile);
        _volume = null;
        _colorAdjust = null;
        _vignette = null;
        _shadows = null;
        _runtimeProfile = null;
    }

    private static void BuildMoonlight(GameObject[] roots, Transform parent)
    {
        var group = new GameObject(MoonlightGroupName).transform;
        group.SetParent(parent, false);
        NativeMoonlight.Shine(roots, group, "RatLab · Dream moon", MoonFrom, MoonColor, MoonStrength, MoonHaze);
        foreach (var at in SillSpots)
            NativeMoonlight.Lamp(roots, group, "RatLab · Dream window", at, MoonColor, SillStrength, SillRange);
    }

    private static int BuildSplitLights(GameObject[] roots, Transform parent)
    {
        Transform donor = null;
        foreach (var go in roots)
        {
            if (go && go.name == "OfficePoint")
            {
                donor = go.transform;
                break;
            }
        }
        if (!donor || !donor.TryGetComponent<Light>(out var source) ||
            source.type is not (LightType.Point or LightType.Spot) ||
            donor.childCount != 0 || !donor.GetComponent<HDAdditionalLightData>() ||
            donor.GetComponents<Component>().Length != 3)
            throw new InvalidOperationException("Unexpected OfficePoint light donor for mirror hall.");

        var group = new GameObject(LightsGroupName).transform;
        group.SetParent(parent, false);
        float baseIntensity = Mathf.Max(0.5f, source.intensity);

        int built = 0;
        void Spawn(Vector3 pos, Color color, float intensity, float range, string name)
        {
            var copy = Object.Instantiate(source, pos, Quaternion.identity, group);
            copy.name = name;
            copy.type = LightType.Point;
            copy.useColorTemperature = false;
            copy.color = color;
            copy.intensity = intensity;
            copy.range = range;
            copy.shadows = LightShadows.None;
            if (copy.TryGetComponent<HDAdditionalLightData>(out var hd))
            {
                hd.EnableShadows(false);
                hd.affectsVolumetric = false;
            }
            copy.enabled = true;
            copy.gameObject.SetActive(true);
            built++;
        }

        for (int i = 0; i < CoolLightPositions.Length; i++)
            Spawn(CoolLightPositions[i], CoolSteelBlue, baseIntensity * CoolStrength, CoolRange, $"RatLab · Mirror cool light {i + 1}");
        for (int i = 0; i < WarmLightPositions.Length; i++)
            Spawn(WarmLightPositions[i], WarmAmber, baseIntensity * WarmStrength, WarmRange, $"RatLab · Mirror warm light {i + 1}");

        return built;
    }

    // 本体的骨骼和手在 LateUpdate 里还要经过两轮反向动力学，人影最后抄。
    [DefaultExecutionOrder(20000)]
    private sealed class MirrorDriver : MonoBehaviour
    {
        private void LateUpdate() => NativeMirrorFigures.Follow(transform);

        private void OnDestroy()
        {
            if (_driver != this)
                return;
            NativeMirrorFigures.Reset();
            CleanupMirrorVolume();
            _root = null;
            _driver = null;
            CeilingY = 0f;
            MinCeilingPropY = 0f;
            MirroredPropCount = 0;
            SplitLightCount = 0;
        }
    }
}
