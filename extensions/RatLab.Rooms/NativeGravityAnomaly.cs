using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using Object = UnityEngine.Object;

namespace RatLab.Rooms;

/// <summary>失重异变 · 天翻地覆（隔离练习 Layout 15）：镜面倒悬宴会顶棚、两处翻倒餐桌掩体与无摔晕倾侧长桌斜坡。</summary>
internal static class NativeGravityAnomaly
{
    internal const int Layout = 15;
    internal const string RootName = "RatLab · Gravity anomaly";
    internal const string CeilingGroupName = "RatLab · Ceiling banquet";
    internal const string BunkerGroupName = "RatLab · Upturned bunkers";
    internal const string RampGroupName = "RatLab · Tilted ramp";
    internal const string FloatGroupName = "RatLab · Floating platforms";
    internal const string LightGroupName = "RatLab · Anomaly lights";

    internal const float DefaultCeilingY = 4.38f;
    internal const float MinHeadroomY = 2.90f;
    private const float CeilingClearFloorY = 2.94f;
    private const float FloorFlushY = 0.006f;
    private const float CeilingFlushGap = 0.008f;

    internal static readonly Vector3 Bunker1Center = new(5.12f, 0f, 4.75f);
    internal static readonly Vector3 Bunker2Center = new(8.12f, 0f, 1.16f);
    internal static readonly Vector3 RampCenter = new(11.01f, 0f, 2.75f);
    internal const float RampWidth = 1.10f;
    internal const float RampHeight = 1.00f;
    internal const float RampSlopeRun = 2.95f;
    internal const float RampLandingDepth = 0.75f;
    internal const float RampThickness = 0.08f;

    // 失重厅 v2 半空跳板链：均低于 FallDamageHeight 2.00m，双向可跳，2.36m 厨师仍可直接反制抓鼠。
    internal static readonly Vector3 Float1Center = new(10.90f, 0f, 5.46f);
    internal const float Float1TopY = 1.48f;
    internal const float Float1Diameter = 1.08f;
    internal const float Float1DeckThickness = 0.10f;
    internal static readonly Vector3 Float2Center = new(9.62f, 0f, 5.80f);
    internal const float Float2TopY = 1.10f;
    internal const float Float2SpanXZ = 0.72f;
    internal const float Float2DeckThickness = 0.25f;
    internal const float Float2Yaw = 14f;

    // 迁走中央拥挤圆桌与窗边四人桌的实测新落点（全部在原餐厅外缘，随 Plan 提交和复位）。
    internal static readonly Vector2 MovedTable6 = new(14.40f, 5.00f);
    internal static readonly Vector2 MovedTableHigh1 = new(6.85f, -2.85f);
    internal static readonly Vector2 MovedTable2p2 = new(6.05f, 7.90f);
    internal static readonly Vector2 MovedTable2p3 = new(8.10f, 7.70f);
    internal static readonly Vector2 MovedTable2p4 = new(12.65f, 6.85f);

    private static GameObject _root;
    private static readonly Stack<Action> RestoreActions = new();

    internal static bool Active => _root && _root.activeSelf;
    internal static float CeilingY { get; private set; }
    internal static float MinCeilingPropY { get; private set; }
    internal static Bounds Bunker1Bounds { get; private set; }
    internal static Bounds Bunker2Bounds { get; private set; }
    internal static Bounds RampBounds { get; private set; }
    internal static Bounds Float1Bounds { get; private set; }
    internal static Bounds Float2Bounds { get; private set; }

    internal static string RoomLabel =>
        SokLoc.instance != null &&
        SokLoc.instance.CurrentLanguage is "Chinese (Simplified)" or "Chinese (Traditional)"
            ? "失重厅"
            : "Gravity Hall";

    internal static void Select(NativeReorder.Plan plan)
    {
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

        // 转 180° 让 Bar/ItemSpawn (13) 与调味瓶避开北柱 zuil (6) (6.00, 8.50)，同时保持 z=7.90 不侵占 Bunker 1 北侧净宽。
        Set(4.45f, 4.137f, MovedTable2p2.x, MovedTable2p2.y, 180f,
            ("ReadyTable_2p (2)", 4.45f, 4.137f),
            ("Bar/ItemSpawn (13)", 4.243f, 4.704f),
            ("MenuTable/Pepermolen (4)", 4.518f, 4.4733f));
        var salt4 = Find("MenuTable/Zoutmolen (4)", 4.624f, 3.6143f);
        plan.Move(salt4, new Vector3(MovedTable2p2.x + 0.13f, salt4.position.y, MovedTable2p2.y - 0.28f), Quaternion.Euler(0f, 180f, 0f));
        var chair2East = Find("stoel_thick (7)", 3.523f, 4.216f);
        var chair2West = Find("stoel_thick (8)", 5.297f, 4.101f);
        var turn2p2 = Quaternion.Euler(0f, 180f, 0f);
        // 微微内收，留足与两侧邻椅（stoel_thick (3) / stoel_thick (1)）的净距。
        plan.Move(chair2East, new Vector3(MovedTable2p2.x + 0.62f, chair2East.position.y, MovedTable2p2.y - 0.08f), turn2p2);
        plan.Move(chair2West, new Vector3(MovedTable2p2.x - 0.60f, chair2West.position.y, MovedTable2p2.y + 0.04f), turn2p2);

        // 微收西椅并把落地菜单 menu (9) 移到桌南侧空地，彻底避开北窗短管 TeleportTube_Short (2) (9.32, 8.56)。
        Set(10.735f, 4.940f, MovedTable2p3.x, MovedTable2p3.y, 45f,
            ("ReadyTable_2p (3)", 10.735f, 4.940f),
            ("stoel_thick", 11.321f, 5.429f),
            ("Bar/ItemSpawn (14)", 10.302f, 5.220f));
        var turn2p3 = Quaternion.Euler(0f, 45f, 0f);
        var westChair = Find("stoel_thick (1)", 9.746f, 4.076f);
        plan.Move(westChair, new Vector3(MovedTable2p3.x - 0.74f, westChair.position.y, MovedTable2p3.y + 0.04f), turn2p3);
        var menu9 = Find("menu (9)", 10.694f, 5.819f);
        plan.Move(menu9, new Vector3(8.62f, menu9.position.y, 6.92f), turn2p3);

        Set(10.035f, 1.040f, MovedTable2p4.x, MovedTable2p4.y, -30f,
            ("ReadyTable_2p (4)", 10.035f, 1.040f),
            ("stoel_thick (15)", 9.136f, 1.407f),
            ("stoel_thick (16)", 10.890f, .501f),
            ("ReservedSignSpawn (4)", 10.226f, 1.561f));

        // 与 ReadyTable (4)/(5) 沿东窗对齐，保持长轴平行窗户。东侧两把椅单独西收，避开 BigWindow (9) 窗框与窗帘（X=15.8）。
        Set(7.805f, 7.400f, MovedTable6.x, MovedTable6.y, 0f,
            ("ReadyTable (6)", 7.805f, 7.400f),
            ("stoel_thick (10)", 7.098f, 6.904f),
            ("stoel_thick (11)", 7.181f, 7.942f),
            ("menu (7)", 7.500f, 6.275f),
            ("FoodSpawn (24)", 8.241f, 7.760f),
            ("ActiveForHolidays/gift1 (4)", 8.008f, 8.316f));
        // 统一交由 Plan.Move 记录与复位原局部坐标；西收后仍比原西侧椅（距桌心 0.62–0.71m）更靠外，不穿桌面与桌腿。
        var eastWindowOffset = new Vector3(MovedTable6.x - 7.805f, 0f, MovedTable6.y - 7.400f);
        var eastChairN = Find("stoel_thick (2)", 8.880f, 7.800f);
        var eastChairS = Find("stoel_thick (9)", 8.816f, 6.803f);
        plan.Move(eastChairN, eastChairN.position + eastWindowOffset + Vector3.left * 0.26f, Quaternion.identity);
        plan.Move(eastChairS, eastChairS.position + eastWindowOffset + Vector3.left * 0.21f, Quaternion.identity);

        // 壁炉桌自身挂有吧台上方的食物点，原地保留，只收进东北椅给中场掩体让出过道。
        Set(6.26f, .39f, 6.05f, -1.25f, 45f,
            ("chair_v2 (67)", 6.26f, .39f));

        // 东窗散落的三只高凳退到大桌后方东窗下，清空斜坡东侧广场。
        plan.Move(Find("kruk_round (5)", 14.511f, 6.206f), new Vector3(14.55f, 1.058f, -5.80f), Quaternion.identity);
        plan.Move(Find("kruk_round (6)", 13.550f, 4.024f), new Vector3(14.55f, 1.058f, -6.65f), Quaternion.identity);
        plan.Move(Find("kruk_round (7)", 13.265f, 5.571f), new Vector3(14.55f, 1.058f, -7.50f), Quaternion.identity);

        // GameObject (4) 根节点在场外 (37.6, 38.8)，但子件高脚桌正好在 (14.32, 5.03)。
        // 连同桌上蜡烛、酒杯、杯垫与 ItemSpawn (15) 整组迁到 (6.85, -2.85)，留出 new_bar 北侧 >=1.30m 与圣诞树西侧 >=1.36m 宽通道。
        Set(14.317f, 5.033f, MovedTableHigh1.x, MovedTableHigh1.y, 0f,
            ("GameObject (4)/table_high (1)", 14.317f, 5.033f),
            ("GameObject (4)/Candle (1)", 14.356f, 4.992f),
            ("GameObject (4)/bierglas (3)", 13.850f, 5.043f),
            ("GameObject (4)/bierglas (4)", 14.657f, 5.321f),
            ("GameObject (4)/viltje (2)", 13.847f, 5.044f),
            ("GameObject (4)/viltje (3)", 14.652f, 5.312f),
            ("GameObject (4)/viltje (4)", 14.418f, 4.681f),
            ("Bar/ItemSpawn (15)", 14.059f, 5.470f));
    }

    internal static void Build(NativeReorder.Plan plan)
    {
        if (_root)
            Reset();

        _root = new GameObject(RootName);
        _root.SetActive(false);
        try
        {
            var roots = plan.Scene.GetRootGameObjects();
            Transform FindRoot(string name)
            {
                var found = Array.Find(roots, go => go && go.name == name);
                return found ? found.transform : null;
            }

            Transform FindPath(string path)
            {
                int split = path.IndexOf('/');
                var origin = FindRoot(split < 0 ? path : path.Substring(0, split));
                if (!origin)
                    return null;
                return split < 0 ? origin : origin.Find(path.Substring(split + 1));
            }

            CeilingY = MeasureCeilingY();
            var rectTable = FindPath("ReadyTable (6)/table_rectangular (3)");
            var roundTable = FindPath("ReadyTable_2p (2)/table_round") ?? FindPath("ReadyTable_2p/table_round");
            var chair = FindPath("stoel_thick (7)") ?? FindPath("stoel_thick (2)");
            var stool = FindPath("kruk_round (3)") ?? FindPath("kruk_round (4)");
            var crate = FindPath("kratje (16)") ?? FindPath("kratje (17)") ?? FindPath("kratje (18)");
            var menu = FindPath("menu (7)") ?? FindPath("menu (9)");
            var painting = FindPath("painting2") ?? FindPath("painting");
            var woodDonor = FindPath("WorkingDoor (6)/door_inside/Cube.320") ?? FindPath("wall (23)/Plane.021");
            var lightDonor = FindRoot("OfficePoint");

            if (!roundTable || !chair || !woodDonor)
                throw new InvalidOperationException("Missing stock dining donors for gravity anomaly.");

            var bunkerDonor = rectTable ? rectTable : roundTable;
            int ceilingProps = BuildCeilingBanquet(roundTable, rectTable, chair, stool, crate, menu, painting);
            BuildBunkers(bunkerDonor, crate);
            BuildTiltedRamp(woodDonor);
            BuildFloatingPlatforms(roundTable, crate);
            int lightCount = BuildAnomalyLights(lightDonor);

            _root.SetActive(true);
            Physics.SyncTransforms();
            Debug.Log($"[RatLab.Rooms] Gravity anomaly {Layout} ready: ceilingY={CeilingY:F3}m, " +
                $"ceilingProps={ceilingProps}, minCeilingPropY={MinCeilingPropY:F3}m, " +
                $"float1Top={Float1Bounds.max.y:F3}m, float2Top={Float2Bounds.max.y:F3}m, lights={lightCount}.");
        }
        catch
        {
            Reset();
            throw;
        }
    }

    internal static void Draw(NativeFloorPlan plan)
    {
        if (!Active)
            return;

        if (Bunker1Bounds.size.x > 0f)
            plan.Outline(Bunker1Bounds.center, Bunker1Bounds.size.x, Bunker1Bounds.size.z, stroke: .14f);
        if (Bunker2Bounds.size.x > 0f)
            plan.Outline(Bunker2Bounds.center, Bunker2Bounds.size.x, Bunker2Bounds.size.z, stroke: .14f);
        if (RampBounds.size.x > 0f)
        {
            plan.Outline(RampBounds.center, RampBounds.size.x, RampBounds.size.z, stroke: .14f);
            float zStart = RampBounds.min.z;
            float zCrest = zStart + RampSlopeRun;
            float halfW = RampBounds.extents.x * 0.65f;
            float tipZ = zCrest - 0.35f;
            // 三条上行踏纹 + 箭头，明确坡面从南升至北端平台。
            for (int i = 1; i <= 3; i++)
            {
                float z = zStart + RampSlopeRun * (i * 0.25f);
                plan.Line(new Vector3(RampCenter.x - halfW, 0f, z), new Vector3(RampCenter.x + halfW, 0f, z), .09f);
            }
            plan.Line(new Vector3(RampCenter.x, 0f, zCrest), new Vector3(RampCenter.x - 0.34f, 0f, tipZ), .10f);
            plan.Line(new Vector3(RampCenter.x, 0f, zCrest), new Vector3(RampCenter.x + 0.34f, 0f, tipZ), .10f);
        }
        // 半空跳板以虚线轮廓标出（浮空木箱按真实 Float2Yaw 旋转绘制），并加短跳点提示连跳顺序。
        DrawDashedOutline(plan, Float1Bounds, .07f, 3);
        DrawDashedRect(plan, Float2Center, Float2SpanXZ, Float2SpanXZ, Float2Yaw, .07f, 3);
        if (RampBounds.size.x > 0f && Float1Bounds.size.x > 0f)
            DrawDashedLine(plan, new Vector3(RampCenter.x, 0f, RampBounds.max.z + 0.04f),
                new Vector3(Float1Center.x, 0f, Float1Bounds.min.z - 0.04f), .06f, 2);
        if (Float1Bounds.size.x > 0f && Float2Bounds.size.x > 0f)
        {
            var float2EastEdge = Float2Center + Quaternion.Euler(0f, Float2Yaw, 0f) * new Vector3(Float2SpanXZ * 0.5f + 0.04f, 0f, 0f);
            DrawDashedLine(plan, new Vector3(Float1Bounds.min.x - 0.04f, 0f, Float1Center.z + 0.15f),
                float2EastEdge, .06f, 2);
        }
        plan.Label(new Vector3(8.50f, 0f, 2.55f), () => RoomLabel, 4.8f, 1.3f);
    }

    private static void DrawDashedOutline(NativeFloorPlan plan, Bounds bounds, float stroke, int segments)
    {
        if (bounds.size.x <= 0f || bounds.size.z <= 0f)
            return;
        DrawDashedRect(plan, bounds.center, bounds.size.x, bounds.size.z, 0f, stroke, segments);
    }

    private static void DrawDashedRect(NativeFloorPlan plan, Vector3 center, float width, float depth, float yawDeg, float stroke, int segments)
    {
        if (width <= 0f || depth <= 0f)
            return;
        var rot = Quaternion.Euler(0f, yawDeg, 0f);
        var hx = rot * (Vector3.right * (width * 0.5f));
        var hz = rot * (Vector3.forward * (depth * 0.5f));
        DrawDashedLine(plan, center - hx - hz, center + hx - hz, stroke, segments);
        DrawDashedLine(plan, center + hx - hz, center + hx + hz, stroke, segments);
        DrawDashedLine(plan, center + hx + hz, center - hx + hz, stroke, segments);
        DrawDashedLine(plan, center - hx + hz, center - hx - hz, stroke, segments);
    }

    private static void DrawDashedLine(NativeFloorPlan plan, Vector3 a, Vector3 b, float stroke, int segments)
    {
        if (segments <= 0)
            return;
        float step = 1f / segments;
        for (int i = 0; i < segments; i++)
        {
            float t0 = i * step + step * 0.12f;
            float t1 = (i + 1) * step - step * 0.12f;
            plan.Line(Vector3.Lerp(a, b, t0), Vector3.Lerp(a, b, t1), stroke);
        }
    }

    internal static void Reset()
    {
        try
        {
            while (RestoreActions.Count > 0)
            {
                try
                {
                    RestoreActions.Pop()();
                }
                catch (Exception error)
                {
                    Debug.LogWarning($"[RatLab.Rooms] Gravity anomaly restore step failed: {error}");
                }
            }
        }
        finally
        {
            if (_root)
            {
                _root.SetActive(false);
                Object.Destroy(_root);
            }
            _root = null;
            CeilingY = 0f;
            MinCeilingPropY = 0f;
            Bunker1Bounds = default;
            Bunker2Bounds = default;
            RampBounds = default;
            Float1Bounds = default;
            Float2Bounds = default;
            Physics.SyncTransforms();
        }
    }

    private static float MeasureCeilingY()
    {
        var samples = new[]
        {
            new Vector3(5.5f, 1.2f, 5.0f),
            new Vector3(8.5f, 1.2f, 1.0f),
            new Vector3(11.0f, 1.2f, 3.0f),
            new Vector3(11.5f, 1.2f, -3.5f)
        };
        var hitsY = new List<float>(4);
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

    private static int BuildCeilingBanquet(Transform roundTable, Transform rectTable, Transform chair,
        Transform stool, Transform crate, Transform menu, Transform painting)
    {
        var group = new GameObject(CeilingGroupName).transform;
        group.SetParent(_root.transform, false);
        float maxDrop = CeilingY - CeilingClearFloorY;
        float minY = float.MaxValue;
        int count = 0;

        void Hang(Transform donor, Vector3 xz, float yaw, float scaleMul = 1f, bool layFlat = false)
        {
            if (!IsStaticCloneSafe(donor))
                return;
            var copy = CloneVisualOnly(donor, group);
            if (!copy)
                return;
            copy.localScale = donor.lossyScale * scaleMul;
            Quaternion flip;
            if (layFlat)
            {
                copy.SetPositionAndRotation(new Vector3(xz.x, CeilingY, xz.z), donor.rotation);
                var raw = MeasureMeshBounds(copy);
                var thin = raw.size.x <= raw.size.y && raw.size.x <= raw.size.z ? Vector3.right
                    : raw.size.y <= raw.size.z ? Vector3.up
                    : Vector3.forward;
                flip = Quaternion.AngleAxis(yaw, Vector3.up) * Quaternion.FromToRotation(thin, Vector3.down) * donor.rotation;
            }
            else
                flip = Quaternion.AngleAxis(yaw, Vector3.up) * Quaternion.AngleAxis(180f, Vector3.right) * donor.rotation;
            copy.SetPositionAndRotation(new Vector3(xz.x, CeilingY, xz.z), flip);

            var bounds = MeasureMeshBounds(copy);
            if (bounds.size.y <= 0.001f)
            {
                copy.gameObject.SetActive(false);
                Object.Destroy(copy.gameObject);
                return;
            }
            if (bounds.size.y > maxDrop)
            {
                float shrink = maxDrop / bounds.size.y;
                copy.localScale *= shrink;
                bounds = MeasureMeshBounds(copy);
            }
            // 顶部贴齐天花板下沿并留 8mm 间隙，避免与顶面 Z-fighting。
            copy.position += Vector3.up * (CeilingY - CeilingFlushGap - bounds.max.y);
            bounds = MeasureMeshBounds(copy);
            if (bounds.min.y < MinHeadroomY)
            {
                Object.Destroy(copy.gameObject);
                return;
            }
            minY = Mathf.Min(minY, bounds.min.y);
            count++;
        }

        // 避开 Lamp (7) (11.61, 5.28)、Lamp (19) (12.64, -7.41) 与墙管 TeleportTube_Short (10)。
        Hang(rectTable ? rectTable : roundTable, new Vector3(8.55f, 0f, 1.85f), 90f, 0.92f);
        Hang(roundTable, new Vector3(5.35f, 0f, 4.95f), 18f);
        Hang(roundTable, new Vector3(7.75f, 0f, -3.20f), 112f);
        Hang(roundTable, new Vector3(11.35f, 0f, -2.45f), 42f);
        Hang(roundTable, new Vector3(12.25f, 0f, 2.95f), 156f);

        Hang(chair, new Vector3(7.85f, 0f, 2.90f), 10f);
        Hang(chair, new Vector3(9.35f, 0f, 0.85f), 185f);
        Hang(chair, new Vector3(4.55f, 0f, 5.45f), 68f);
        Hang(chair, new Vector3(6.90f, 0f, -2.75f), 140f);
        Hang(chair, new Vector3(10.55f, 0f, -1.95f), 255f);
        Hang(chair, new Vector3(13.05f, 0f, 2.25f), 315f);

        if (stool)
        {
            Hang(stool, new Vector3(5.25f, 0f, -4.40f), 25f);
            Hang(stool, new Vector3(6.45f, 0f, -2.15f), 200f);
        }
        if (crate)
        {
            Hang(crate, new Vector3(9.85f, 0f, 3.65f), 33f);
            Hang(crate, new Vector3(6.30f, 0f, 1.15f), -28f);
        }
        if (menu)
        {
            Hang(menu, new Vector3(8.05f, 0f, 2.40f), 12f);
            Hang(menu, new Vector3(9.20f, 0f, 1.25f), 192f);
        }
        if (painting)
            Hang(painting, new Vector3(7.20f, 0f, 3.90f), 0f, layFlat: true);

        MinCeilingPropY = count > 0 ? minY : CeilingY;
        return count;
    }

    private static void BuildBunkers(Transform tableDonor, Transform crateDonor)
    {
        var group = new GameObject(BunkerGroupName).transform;
        group.SetParent(_root.transform, false);

        Bunker1Bounds = PlaceUpturnedTable(group, tableDonor, Bunker1Center, 18f, 1.10f, 0.80f);
        Bunker2Bounds = PlaceUpturnedTable(group, tableDonor, Bunker2Center, -16f, 1.10f, 0.80f);

        if (crateDonor && IsStaticCloneSafe(crateDonor))
        {
            PlaceFloorCrate(group, crateDonor, Bunker1Bounds, Vector3.left, -24f);
            PlaceFloorCrate(group, crateDonor, Bunker2Bounds, Vector3.back, 22f);
        }
    }

    private static Bounds PlaceUpturnedTable(Transform parent, Transform donor, Vector3 target,
        float yaw, float maxSpanXZ, float targetHeight)
    {
        if (!IsStaticCloneSafe(donor))
            throw new InvalidOperationException($"Unsafe floor bunker donor: {donor?.name}.");
        // 先绕世界竖直轴转到目标角度再按外接框等比缩 XZ 与高 Y，避免斜摆角突出占用通道。
        var holder = new GameObject("RatLab · Upturned table").transform;
        holder.SetParent(parent, false);
        var copy = CloneStaticTree(donor, holder);
        copy.localScale = donor.lossyScale;
        copy.SetPositionAndRotation(Vector3.zero,
            Quaternion.AngleAxis(yaw, Vector3.up) * Quaternion.AngleAxis(180f, Vector3.right) * donor.rotation);

        var raw = MeasureMeshBounds(copy);
        copy.position -= raw.center;
        float longestXZ = Mathf.Max(raw.size.x, raw.size.z);
        float xzScale = longestXZ > maxSpanXZ ? maxSpanXZ / longestXZ : 1f;
        float yScale = raw.size.y > 0.001f ? targetHeight / raw.size.y : 1f;
        holder.localScale = new Vector3(xzScale, yScale, xzScale);
        holder.position = target;

        var scaled = MeasureMeshBounds(holder);
        holder.position += new Vector3(
            target.x - scaled.center.x,
            FloorFlushY - scaled.min.y,
            target.z - scaled.center.z);
        return MeasureMeshBounds(holder);
    }

    private static void PlaceFloorCrate(Transform parent, Transform donor, Bounds tableBounds, Vector3 side, float yaw)
    {
        var copy = CloneStaticTree(donor, parent);
        copy.localScale = donor.lossyScale;
        copy.SetPositionAndRotation(tableBounds.center, Quaternion.AngleAxis(yaw, Vector3.up) * donor.rotation);

        var raw = MeasureMeshBounds(copy);
        float maxXZ = Mathf.Max(raw.size.x, raw.size.z);
        float factor = Mathf.Min(
            maxXZ > 0.50f ? 0.50f / maxXZ : 1f,
            raw.size.y > 0.44f ? 0.44f / raw.size.y : 1f);
        if (factor < 1f)
            copy.localScale *= factor;

        var scaled = MeasureMeshBounds(copy);
        float offset = Mathf.Abs(Vector3.Dot(tableBounds.extents, side)) +
            Mathf.Abs(Vector3.Dot(scaled.extents, side)) + 0.02f;
        var target = tableBounds.center + side * offset;
        copy.position += new Vector3(
            target.x - scaled.center.x,
            FloorFlushY - scaled.min.y,
            target.z - scaled.center.z);
    }

    private static void BuildTiltedRamp(Transform woodDonor)
    {
        var group = new GameObject(RampGroupName).transform;
        group.SetParent(_root.transform, false);

        float zStart = RampCenter.z - (RampSlopeRun + RampLandingDepth) * 0.5f;
        float zCrest = zStart + RampSlopeRun;
        float zEnd = zCrest + RampLandingDepth;
        float slopeRad = Mathf.Atan2(RampHeight, RampSlopeRun);
        float slopeLength = Mathf.Sqrt(RampSlopeRun * RampSlopeRun + RampHeight * RampHeight);
        var along = new Vector3(0f, Mathf.Sin(slopeRad), Mathf.Cos(slopeRad));
        var normal = new Vector3(0f, Mathf.Cos(slopeRad), -Mathf.Sin(slopeRad));

        // 下端沿斜面延伸 18cm 埋入地板下方，保证 z=0.90 处无凸起门槛。
        const float toeEmbed = 0.18f;
        var crestTop = new Vector3(RampCenter.x, RampHeight, zCrest);
        var toeTop = crestTop - along * (slopeLength + toeEmbed);
        var slopeCenter = (crestTop + toeTop) * 0.5f - normal * (RampThickness * 0.5f);
        AlignedWoodSlab(group, woodDonor, "Ramp slope", slopeCenter,
            Quaternion.LookRotation(along, normal), RampWidth, RampThickness, slopeLength + toeEmbed);

        // 顶部平台略向南叠入 5mm 防止裂缝，顶面严格等于 1.00m（小于 FallDamageHeight 2.0m）。
        const float seamTuck = 0.005f;
        float landingDepth = RampLandingDepth + seamTuck;
        var landingCenter = new Vector3(RampCenter.x, RampHeight - RampThickness * 0.5f,
            zCrest - seamTuck + landingDepth * 0.5f);
        AlignedWoodSlab(group, woodDonor, "Ramp landing", landingCenter,
            Quaternion.identity, RampWidth, RampThickness, landingDepth);

        // 四角支撑腿与中段托撑，留出高台下方供老鼠绕行避视线。
        float legHeight = RampHeight - RampThickness;
        float legOffsetX = RampWidth * 0.5f - 0.12f;
        foreach (float sx in new[] { -legOffsetX, legOffsetX })
        {
            foreach (float sz in new[] { zCrest + 0.12f, zEnd - 0.12f })
                AlignedWoodSlab(group, woodDonor, "Ramp leg",
                    new Vector3(RampCenter.x + sx, legHeight * 0.5f, sz),
                    Quaternion.identity, 0.10f, legHeight, 0.10f);

            float midZ = zStart + RampSlopeRun * 0.56f;
            float midTopY = (midZ - zStart) / RampSlopeRun * RampHeight - RampThickness / Mathf.Cos(slopeRad);
            if (midTopY > 0.08f)
                AlignedWoodSlab(group, woodDonor, "Ramp mid leg",
                    new Vector3(RampCenter.x + sx, midTopY * 0.5f, midZ),
                    Quaternion.identity, 0.10f, midTopY, 0.10f);
        }
        AlignedWoodSlab(group, woodDonor, "Ramp rear brace",
            new Vector3(RampCenter.x, legHeight - 0.05f, zEnd - 0.12f),
            Quaternion.identity, RampWidth - 0.34f, 0.10f, 0.08f);

        RampBounds = new Bounds(
            new Vector3(RampCenter.x, RampHeight * 0.5f, (zStart + zEnd) * 0.5f),
            new Vector3(RampWidth, RampHeight, zEnd - zStart));
    }

    private static void BuildFloatingPlatforms(Transform roundTableDonor, Transform crateDonor)
    {
        if (!IsStaticCloneSafe(roundTableDonor))
            throw new InvalidOperationException("Missing safe stock round table donor for floating platform 1.");

        var group = new GameObject(FloatGroupName).transform;
        group.SetParent(_root.transform, false);

        // 浮空圆桌：原版桌面朝上位于 y = 1.48m，底柱悬空视觉无碰撞，薄圆桌板仅用平顺 BoxCollider。
        var tableHolder = new GameObject("RatLab · Floating round table").transform;
        tableHolder.SetParent(group, false);
        var tableVisual = CloneVisualOnly(roundTableDonor, tableHolder);
        tableVisual.localScale = roundTableDonor.lossyScale;
        tableVisual.SetPositionAndRotation(Vector3.zero, roundTableDonor.rotation);
        var rawTable = MeasureMeshBounds(tableVisual);
        tableVisual.position -= rawTable.center;
        float rawDia = Mathf.Max(rawTable.size.x, rawTable.size.z);
        float xzScale = rawDia > 0.001f ? Float1Diameter / rawDia : 1f;
        // 压短桌柱使悬空底部保持约 0.80m 以上，清晰呈现失重浮空感。
        float yScale = rawTable.size.y > 0.68f ? 0.68f / rawTable.size.y : 1f;
        tableHolder.localScale = new Vector3(xzScale, yScale, xzScale);
        tableHolder.position = Float1Center;
        var scaledTable = MeasureMeshBounds(tableHolder);
        tableHolder.position += new Vector3(
            Float1Center.x - scaledTable.center.x,
            Float1TopY - scaledTable.max.y,
            Float1Center.z - scaledTable.center.z);

        float deckSize1 = Float1Diameter * 0.90f;
        var deck1 = new GameObject("RatLab · Floating table deck", typeof(BoxCollider));
        deck1.transform.SetParent(group, false);
        deck1.transform.position = new Vector3(Float1Center.x, Float1TopY - Float1DeckThickness * 0.5f, Float1Center.z);
        deck1.GetComponent<BoxCollider>().size = new Vector3(deckSize1, Float1DeckThickness, deckSize1);
        deck1.AddComponent<SurfaceData>().MySurfaceType = SurfaceType.Wood;
        Float1Bounds = new Bounds(deck1.transform.position, new Vector3(deckSize1, Float1DeckThickness, deckSize1));

        // 浮空木箱踏板：轻旋 14° 呈现漂浮感，碰撞盒与顶面 y = 1.10m 严格对齐。
        var crateHolder = new GameObject("RatLab · Floating crate step").transform;
        crateHolder.SetParent(group, false);
        if (crateDonor && IsStaticCloneSafe(crateDonor))
        {
            var crateVisual = CloneVisualOnly(crateDonor, crateHolder);
            crateVisual.localScale = crateDonor.lossyScale;
            crateVisual.SetPositionAndRotation(Vector3.zero, crateDonor.rotation);
            var rawCrate = MeasureMeshBounds(crateVisual);
            crateVisual.position -= rawCrate.center;
            float cx = rawCrate.size.x > 0.001f ? Float2SpanXZ / rawCrate.size.x : 1f;
            float cz = rawCrate.size.z > 0.001f ? Float2SpanXZ / rawCrate.size.z : 1f;
            float cy = rawCrate.size.y > 0.001f ? Float2DeckThickness / rawCrate.size.y : 1f;
            crateHolder.localScale = new Vector3(cx, cy, cz);
            crateHolder.SetPositionAndRotation(
                new Vector3(Float2Center.x, Float2TopY - Float2DeckThickness * 0.5f, Float2Center.z),
                Quaternion.Euler(0f, Float2Yaw, 0f));
            var scaledCrate = MeasureMeshBounds(crateHolder);
            crateHolder.position += Vector3.up * (Float2TopY - scaledCrate.max.y);
        }
        else
            throw new InvalidOperationException("Missing safe stock crate donor for floating platform 2.");

        var deck2 = new GameObject("RatLab · Floating crate deck", typeof(BoxCollider));
        deck2.transform.SetParent(group, false);
        deck2.transform.SetPositionAndRotation(
            new Vector3(Float2Center.x, Float2TopY - Float2DeckThickness * 0.5f, Float2Center.z),
            Quaternion.Euler(0f, Float2Yaw, 0f));
        deck2.GetComponent<BoxCollider>().size = new Vector3(Float2SpanXZ, Float2DeckThickness, Float2SpanXZ);
        deck2.AddComponent<SurfaceData>().MySurfaceType = SurfaceType.Wood;
        Float2Bounds = new Bounds(
            new Vector3(Float2Center.x, Float2TopY - Float2DeckThickness * 0.5f, Float2Center.z),
            new Vector3(Float2SpanXZ, Float2DeckThickness, Float2SpanXZ));
    }

    private static void AlignedWoodSlab(Transform parent, Transform donor, string label,
        Vector3 center, Quaternion worldRot, float wantX, float wantY, float wantZ)
    {
        if (!donor || !donor.TryGetComponent<MeshFilter>(out var filter) || !filter.sharedMesh ||
            !donor.TryGetComponent<MeshRenderer>(out var renderer) || renderer.isPartOfStaticBatch)
            throw new InvalidOperationException($"Missing stock wood donor mesh for {label}.");

        var meshBounds = filter.sharedMesh.bounds;
        var dims = new[] { meshBounds.size.x, meshBounds.size.y, meshBounds.size.z };
        var axes = new[] { Vector3.right, Vector3.up, Vector3.forward };
        int[] order = { 0, 1, 2 };
        Array.Sort(order, (a, b) => dims[a].CompareTo(dims[b]));
        int iThin = order[0];
        int iWidth = order[1];
        int iLen = order[2];

        var uRight = axes[iWidth];
        var uUp = axes[iThin];
        var uForward = Vector3.Cross(uRight, uUp);
        var align = Quaternion.Inverse(Quaternion.LookRotation(uForward, uUp));

        var scale = Vector3.one;
        scale[iThin] = wantY / Mathf.Max(0.0001f, dims[iThin]);
        scale[iWidth] = wantX / Mathf.Max(0.0001f, dims[iWidth]);
        scale[iLen] = wantZ / Mathf.Max(0.0001f, dims[iLen]);

        var holder = new GameObject($"RatLab · {label}").transform;
        holder.SetParent(parent, false);
        holder.SetPositionAndRotation(center, worldRot);

        var slab = new GameObject("Wood", typeof(MeshFilter), typeof(MeshRenderer), typeof(BoxCollider));
        slab.transform.SetParent(holder, false);
        slab.transform.localScale = scale;
        slab.transform.localRotation = align;
        slab.transform.localPosition = -(align * Vector3.Scale(meshBounds.center, scale));
        slab.GetComponent<MeshFilter>().sharedMesh = filter.sharedMesh;

        var copyRenderer = slab.GetComponent<MeshRenderer>();
        copyRenderer.sharedMaterials = NativeRoomLights.Materials(renderer);
        copyRenderer.renderingLayerMask = renderer.renderingLayerMask;
        copyRenderer.shadowCastingMode = ShadowCastingMode.On;
        copyRenderer.receiveShadows = true;
        copyRenderer.allowOcclusionWhenDynamic = false;

        var box = slab.GetComponent<BoxCollider>();
        box.center = meshBounds.center;
        box.size = meshBounds.size;
        slab.AddComponent<SurfaceData>().MySurfaceType = SurfaceType.Wood;
    }

    private static int BuildAnomalyLights(Transform donor)
    {
        if (!donor || !donor.TryGetComponent<Light>(out var source) || source.type != LightType.Point ||
            donor.childCount != 0 || !donor.GetComponent<HDAdditionalLightData>() ||
            donor.GetComponents<Component>().Length != 3)
            throw new InvalidOperationException("Unexpected OfficePoint light donor.");

        var group = new GameObject(LightGroupName).transform;
        group.SetParent(_root.transform, false);
        float baseIntensity = Mathf.Max(0.5f, source.intensity);
        var coolColor = new Color(0.32f, 0.72f, 1.00f);
        var warmColor = new Color(1.00f, 0.58f, 0.22f);

        var coolPoints = new[]
        {
            new Vector3(5.50f, 3.70f, 4.50f),
            new Vector3(9.00f, 3.70f, 1.50f),
            new Vector3(11.30f, 3.70f, 3.00f)
        };
        var warmPoints = new[]
        {
            new Vector3(Bunker1Center.x, 1.40f, Bunker1Center.z),
            new Vector3(Bunker2Center.x, 1.40f, Bunker2Center.z),
            new Vector3(RampCenter.x, 1.40f, RampCenter.z)
        };

        int built = 0;
        void Spawn(Vector3 pos, Color color, float intensity, float range, string name)
        {
            var copy = Object.Instantiate(source, pos, Quaternion.identity, group);
            copy.name = name;
            copy.useColorTemperature = false;
            copy.color = color;
            copy.intensity = intensity;
            copy.range = range;
            copy.shadows = LightShadows.None;
            if (copy.TryGetComponent<HDAdditionalLightData>(out var hd))
                hd.EnableShadows(false);
            copy.enabled = true;
            copy.gameObject.SetActive(true);
            built++;
        }

        foreach (var p in coolPoints)
            Spawn(p, coolColor, baseIntensity * 1.40f, 10.5f, "RatLab · Cool moon light");
        foreach (var p in warmPoints)
            Spawn(p, warmColor, baseIntensity * 1.15f, 8.5f, "RatLab · Warm floor light");

        // 浮空跳板底部冷暖提示光，让鼠和厨师一眼看清可起跳的半空落点。
        Spawn(new Vector3(Float1Center.x, 0.92f, Float1Center.z),
            new Color(0.28f, 0.85f, 1.00f), baseIntensity * 0.45f, 3.2f, "RatLab · Float pad 1 glow");
        Spawn(new Vector3(Float2Center.x, 0.62f, Float2Center.z),
            new Color(1.00f, 0.64f, 0.24f), baseIntensity * 0.40f, 2.8f, "RatLab · Float pad 2 glow");

        return built;
    }

    private static bool IsStaticCloneSafe(Transform donor)
    {
        if (!donor || donor.GetComponentInChildren<Unity.Netcode.NetworkObject>(true) != null ||
            donor.GetComponentInChildren<Rigidbody>(true) != null)
            return false;
        foreach (var script in donor.GetComponentsInChildren<MonoBehaviour>(true))
            if (script && script is not SurfaceData)
                return false;
        return donor.GetComponentsInChildren<MeshFilter>(true).Any(mf => mf && mf.sharedMesh);
    }

    private static Transform CloneVisualOnly(Transform source, Transform parent)
    {
        var copy = new GameObject($"RatLab · {source.name}").transform;
        copy.SetParent(parent, false);
        copy.localPosition = source.localPosition;
        copy.localRotation = source.localRotation;
        copy.localScale = source.localScale;
        if (source.TryGetComponent<MeshFilter>(out var mf) && mf.sharedMesh &&
            source.TryGetComponent<MeshRenderer>(out var mr) && mr.enabled && !mr.isPartOfStaticBatch)
        {
            copy.gameObject.AddComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
            var dst = copy.gameObject.AddComponent<MeshRenderer>();
            dst.sharedMaterials = NativeRoomLights.Materials(mr);
            dst.renderingLayerMask = mr.renderingLayerMask;
            dst.shadowCastingMode = ShadowCastingMode.Off;
            dst.receiveShadows = mr.receiveShadows;
            dst.forceRenderingOff = false;
            dst.allowOcclusionWhenDynamic = false;
        }
        foreach (Transform child in source)
            if (child.gameObject.activeSelf)
                CloneVisualOnly(child, copy);
        return copy;
    }

    private static Transform CloneStaticTree(Transform source, Transform parent)
    {
        var copy = new GameObject($"RatLab · {source.name}").transform;
        copy.SetParent(parent, false);
        copy.localPosition = source.localPosition;
        copy.localRotation = source.localRotation;
        copy.localScale = source.localScale;
        if (source.TryGetComponent<MeshFilter>(out var mf) && mf.sharedMesh &&
            source.TryGetComponent<MeshRenderer>(out var mr) && mr.enabled)
        {
            if (mr.isPartOfStaticBatch)
                throw new InvalidOperationException($"Static-batched donor cannot be cloned: {source.name}.");
            copy.gameObject.AddComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
            var dst = copy.gameObject.AddComponent<MeshRenderer>();
            dst.sharedMaterials = NativeRoomLights.Materials(mr);
            dst.renderingLayerMask = mr.renderingLayerMask;
            dst.shadowCastingMode = mr.shadowCastingMode;
            dst.receiveShadows = mr.receiveShadows;
            dst.forceRenderingOff = false;
            dst.allowOcclusionWhenDynamic = false;
        }
        if (source.TryGetComponent<SurfaceData>(out var surf))
        {
            var dstSurf = copy.gameObject.AddComponent<SurfaceData>();
            dstSurf.MySurfaceType = surf.MySurfaceType;
            dstSurf.DisplacementType = surf.DisplacementType;
        }
        if (source.TryGetComponent<Collider>(out var col) && col.enabled && !col.isTrigger)
        {
            if (col is MeshCollider mc && mc.sharedMesh)
            {
                var dstCol = copy.gameObject.AddComponent<MeshCollider>();
                dstCol.cookingOptions = mc.cookingOptions;
                dstCol.convex = mc.convex;
                dstCol.sharedMesh = mc.sharedMesh;
                dstCol.sharedMaterial = mc.sharedMaterial;
                dstCol.contactOffset = mc.contactOffset;
            }
            else if (col is BoxCollider bc)
            {
                var dstCol = copy.gameObject.AddComponent<BoxCollider>();
                dstCol.center = bc.center;
                dstCol.size = bc.size;
                dstCol.sharedMaterial = bc.sharedMaterial;
                dstCol.contactOffset = bc.contactOffset;
            }
        }
        foreach (Transform child in source)
            if (child.gameObject.activeSelf)
                CloneStaticTree(child, copy);
        return copy;
    }

    private static Bounds MeasureMeshBounds(Transform root)
    {
        bool initialized = false;
        var result = default(Bounds);
        foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
        {
            if (!mf || !mf.sharedMesh)
                continue;
            var b = mf.sharedMesh.bounds;
            var t = mf.transform;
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
                            result.Encapsulate(corner);
                    }
        }
        return result;
    }
}
