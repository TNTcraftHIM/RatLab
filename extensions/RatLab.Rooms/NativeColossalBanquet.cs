using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using Object = UnityEngine.Object;

namespace RatLab.Rooms;

/// <summary>巨人宴厅。沿用前厅家具和刷物点，新增的巨桌、巨椅和两级跳台由各端按相同位置搭建。</summary>
internal static class NativeColossalBanquet
{
    internal const int Layout = 21;
    internal const string RootName = "RatLab · Colossal banquet";
    internal const string TablesGroupName = "RatLab · Colossal tables";
    internal const string ChairsGroupName = "RatLab · Colossal chairs";
    internal const string TablewareGroupName = "RatLab · Colossal tableware";
    internal const string CatwalkGroupName = "RatLab · Giant catwalk";
    internal const string PortalsGroupName = "RatLab · Portal drapes";
    internal const string LightsGroupName = "RatLab · Banquet lights";

    internal const float FloorFlushY = 0.004f;
    internal const float AntiClimbTopY = 4.02f; // 低于 4.25m 吊顶，确保自 y=4.10m 向下射线命中防攀顶盖。

    // 西墙的 buis2 是老鼠能钻的低管，最东侧到 x=5.074。西桌左沿留到 x=5.42，西椅放在管口南侧。
    // 两桌间最窄处由东侧内椅和西桌边界决定，净宽 1.45 米。东桌距 5 号法阵中心 1.25 米。
    internal static readonly Vector3 TableWestCenter = new(6.12f, 0f, 1.66f);
    internal static readonly Vector3 TableEastCenter = new(9.85f, 0f, 1.94f);
    internal const float TableWidthX = 1.40f;
    internal const float TableLengthZ = 2.00f;
    internal const float TargetTableTopY = 2.04f;
    internal const float MinTableTopY = 1.85f;
    internal const float MaxTableTopY = 2.25f;

    // 迁走高脚桌 table_high (1) 至西北宽敞空位，避开法阵 6 号点 (6.85, -3.65) 与 CageSpawn (2)。
    internal static readonly Vector2 MovedTableHigh1 = new(5.25f, 5.58f);

    internal const float ChairFootprintXZ = 0.84f;
    internal const float TargetChairHeight = 2.18f;
    internal const float MinChairHeight = 1.92f;
    internal const float MaxChairHeight = 2.38f;

    // 2 阶鼠道脚踏与备餐木台（贴齐东巨桌南沿 z=0.94m，距法阵 5 号点 >=1.92m，距 zuil(10,-1) >=1.35m，均低于 2.00m 摔晕阈值）：
    internal static readonly Vector3 CatwalkTier1Center = new(9.45f, 0f, 0.62f);
    internal static readonly Vector3 CatwalkTier1Size = new(0.56f, 0.68f, 0.54f);
    internal const float CatwalkTier1TopY = 0.68f;

    internal static readonly Vector3 CatwalkTier2Center = new(10.19f, 0f, 0.62f);
    internal static readonly Vector3 CatwalkTier2Size = new(0.82f, 1.36f, 0.54f);
    internal const float CatwalkTier2TopY = 1.36f;

    private const float GiantPlateDiameter = 0.72f;
    private const float GiantPlateEndOffsetZ = 0.60f;
    private const float GiantCandleTargetHeight = 1.42f;
    private const float GiantCandleMinHeight = 1.12f;
    private const float GiantCandleMaxHeight = 1.56f;
    private const float GiantCandleCeilingMarginY = 3.85f;

    private const float SwitchTolerance = 0.35f;

    private readonly struct ChairSpec
    {
        internal readonly string Id;
        internal readonly Vector3 Center;
        internal readonly Vector3 Facing;

        internal ChairSpec(string id, Vector3 center, Vector3 facing)
        {
            Id = id;
            Center = center;
            Facing = facing;
        }
    }

    private readonly struct DrapeSpec
    {
        internal readonly string Id;
        internal readonly Vector3 CenterXZ;
        internal readonly Vector3 Normal;
        internal readonly float MinY;
        internal readonly float Height;
        internal readonly float Width;
        internal readonly float Depth;

        internal DrapeSpec(string id, Vector3 centerXZ, Vector3 normal, float minY, float height, float width, float depth)
        {
            Id = id;
            CenterXZ = centerXZ;
            Normal = normal;
            MinY = minY;
            Height = height;
            Width = width;
            Depth = depth;
        }
    }

    private readonly struct LightSpec
    {
        internal readonly string Name;
        internal readonly Vector3 Position;
        internal readonly Color Color;
        internal readonly float IntensityMul;
        internal readonly float Range;

        internal LightSpec(string name, Vector3 position, Color color, float intensityMul, float range)
        {
            Name = name;
            Position = position;
            Color = color;
            IntensityMul = intensityMul;
            Range = range;
        }
    }

    private sealed class PropRecord
    {
        internal string Id;
        internal Vector3 Center;
        internal Transform VisualHolder;
        internal Bounds VisualBounds;
        internal Bounds ColliderBounds;
        internal float TopY;
        internal readonly List<Transform> AttachedProps = new();
    }

    private sealed class ChandelierSnapshot
    {
        internal Lamp Lamp;
        internal string Name;
        internal bool InitialLightEnabled;
        internal Material InitialMaterial;
        internal readonly List<(GameObject Obj, bool ActiveSelf)> ActiveStates = new();
    }

    private static readonly ChairSpec[] ChairSpecs =
    {
        new("ChairWN", new Vector3(5.98f, 0f, 3.12f), Vector3.back),
        new("ChairEN", new Vector3(10.12f, 0f, 3.40f), Vector3.back),
        new("ChairWS", new Vector3(4.96f, 0f, 1.27f), Vector3.right),
        new("ChairES", new Vector3(8.69f, 0f, 1.76f), Vector3.right)
    };

    // 6 幅纯视觉丝绒门帘（无碰撞、关阴影、不挡门洞）：吧台南拱门、厨房西门与北侧大窗主轴。
    private static readonly DrapeSpec[] DrapeSpecs =
    {
        new("BarArchWest", new Vector3(7.72f, 0f, -9.65f), Vector3.forward, 0.06f, 3.72f, 0.78f, 0.22f),
        new("BarArchEast", new Vector3(10.28f, 0f, -9.65f), Vector3.forward, 0.06f, 3.72f, 0.78f, 0.22f),
        new("KitchenDoorSouth", new Vector3(3.26f, 0f, -5.22f), Vector3.right, 0.06f, 3.72f, 0.76f, 0.22f),
        new("KitchenDoorNorth", new Vector3(3.26f, 0f, -2.82f), Vector3.right, 0.06f, 3.72f, 0.76f, 0.22f),
        new("NorthWindowWest", new Vector3(6.48f, 0f, 8.15f), Vector3.back, 1.96f, 2.16f, 0.85f, 0.22f),
        new("NorthWindowEast", new Vector3(9.62f, 0f, 8.15f), Vector3.back, 1.96f, 2.16f, 0.85f, 0.22f)
    };

    private static readonly (string Name, Vector3 Position)[] DormantChandelierSpecs =
    {
        ("Lamp (3)", new Vector3(9.253f, 4.628f, -3.010f)),
        ("Lamp (20)", new Vector3(5.504f, 3.277f, -0.846f))
    };

    private static readonly LightSpec[] LightSpecs =
    {
        new("RatLab · Banquet west pool", TableWestCenter + Vector3.up * 3.85f, new Color(1.00f, 0.72f, 0.34f), 1.55f, 8.5f),
        new("RatLab · Banquet east pool", TableEastCenter + Vector3.up * 3.85f, new Color(1.00f, 0.72f, 0.34f), 1.55f, 8.5f),
        new("RatLab · Banquet canyon hero", new Vector3(7.55f, 3.45f, 2.15f), new Color(1.00f, 0.64f, 0.24f), 1.35f, 9.5f),
        new("RatLab · Bar portal glow", new Vector3(9.00f, 3.25f, -8.85f), new Color(1.00f, 0.56f, 0.26f), 1.15f, 7.5f),
        new("RatLab · Kitchen portal glow", new Vector3(3.85f, 3.10f, -4.00f), new Color(1.00f, 0.62f, 0.28f), 1.05f, 6.5f),
        new("RatLab · Catwalk accent", new Vector3(9.82f, 1.95f, 0.35f), new Color(1.00f, 0.76f, 0.36f), 0.70f, 5.0f)
    };

    private static readonly string[] TableDonorPaths =
    {
        "ReadyTable (6)/table_rectangular (3)",
        "ReadyTable (4)/table_rectangular (3)",
        "BigTable/ReadyTable (12)/table_rectangular (3)"
    };

    private static readonly string[] ChairDonorCandidates =
    {
        "stoel_thick (7)", "stoel_thick (8)", "stoel_thick (10)", "stoel_thick (11)",
        "stoel_thick (18)", "stoel_thick (3)", "stoel_thick (2)"
    };

    private static readonly string[] PlateDonorPaths =
    {
        "plate_new",
        "plate_new (1)",
        "ReadyTable_2p (2)/PlacematWithCutlery (3)/plate_new",
        "ReadyTable_2p (3)/PlacematWithCutlery (3)/plate_new",
        "ReadyTable (6)/PlacematWithCutlery (1)/plate_new"
    };

    private static readonly string[] CandleRootPaths =
    {
        "ReadyTable_2p (2)/Candle",
        "ReadyTable_2p (3)/Candle",
        "ReadyTable_2p (4)/Candle",
        "ReadyTable_2p/Candle"
    };

    private static readonly string[] CrateCandidates =
    {
        "kratje (16)", "kratje (17)", "kratje (18)", "kratje (4)", "kratje (5)", "kratje (7)", "kratje (8)"
    };

    private static readonly string[] DeckDonorPaths =
    {
        "WorkingDoor (6)/door_inside/Cube.320",
        "wall (23)/Plane.021"
    };

    private static readonly string[] StoolFallbackCandidates =
    {
        "kruk_round (3)", "kruk_round (4)", "kruk_round (5)", "kruk_round (6)", "kruk_round (7)"
    };

    private static readonly List<PropRecord> _tables = new();
    private static readonly List<PropRecord> _chairs = new();
    private static readonly List<ChandelierSnapshot> _chandeliers = new();
    private static GameObject _root;
    private static ColossalDriver _driver;

    internal static bool Active => _root && _root.activeSelf;
    internal static int ColossalTableCount => _tables.Count;
    internal static int ColossalChairCount => _chairs.Count;
    internal static int FeastPropCount { get; private set; }
    internal static int PortalDrapeCount { get; private set; }
    internal static int BanquetLightCount { get; private set; }
    internal static int AwakenedChandelierCount => _chandeliers.Count;
    internal static string TableDonorName { get; private set; }
    internal static string ChairDonorName { get; private set; }
    internal static string CurtainDonorName { get; private set; }
    internal static bool UsedCurtainFallback { get; private set; }
    internal static Bounds TableWestBounds { get; private set; }
    internal static Bounds TableEastBounds { get; private set; }
    internal static Bounds CatwalkTier1Bounds { get; private set; }
    internal static Bounds CatwalkTier2Bounds { get; private set; }

    internal static string RoomLabel =>
        SokLoc.instance != null &&
        SokLoc.instance.CurrentLanguage is "Chinese (Simplified)" or "Chinese (Traditional)"
            ? "巨人宴厅"
            : "Giant Feast";

    internal static Bounds GetTableVisualBounds(int index) => _tables[index].VisualBounds;
    internal static Bounds GetTableColliderBounds(int index) => _tables[index].ColliderBounds;
    internal static Vector3 GetTableCenter(int index) => _tables[index].Center;
    internal static float GetTableTopY(int index) => _tables[index].TopY;
    internal static Bounds GetChairVisualBounds(int index) => _chairs[index].VisualBounds;
    internal static Bounds GetChairColliderBounds(int index) => _chairs[index].ColliderBounds;
    internal static Vector3 GetChairCenter(int index) => _chairs[index].Center;

    internal static bool TryGetChandelierInitial(string name, out bool initialRootActive, out bool initialLightEnabled, out Material initialMaterial)
    {
        foreach (var snap in _chandeliers)
        {
            if (snap.Name == name)
            {
                initialRootActive = snap.ActiveStates.Count > 0 && snap.ActiveStates[0].ActiveSelf;
                initialLightEnabled = snap.InitialLightEnabled;
                initialMaterial = snap.InitialMaterial;
                return true;
            }
        }
        initialRootActive = false;
        initialLightEnabled = false;
        initialMaterial = null;
        return false;
    }

    internal static void Select(NativeReorder.Plan plan)
    {
        if (plan == null)
            throw new ArgumentNullException(nameof(plan));

        // 沿用经过双主题验证的前厅外缘迁桌配方，仅将高脚桌 table_high (1) 迁至西北 (5.25, 5.58)，
        // 避免占据壁炉法阵 6 号点 (6.85, 0.003, -3.65)，同时为法阵 5 号点 (11.80, 0.003, 2.40) 留出完整净空。
        Transform Find(string path, float x, float z)
        {
            var t = FindPath(plan.Roots, path);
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

        var moved2p2 = NativeGravityAnomaly.MovedTable2p2;
        var moved2p3 = NativeGravityAnomaly.MovedTable2p3;
        var moved2p4 = NativeGravityAnomaly.MovedTable2p4;
        var moved6 = NativeGravityAnomaly.MovedTable6;

        Set(4.45f, 4.137f, moved2p2.x, moved2p2.y, 180f,
            ("ReadyTable_2p (2)", 4.45f, 4.137f),
            ("Bar/ItemSpawn (13)", 4.243f, 4.704f),
            ("MenuTable/Pepermolen (4)", 4.518f, 4.4733f));
        var salt4 = Find("MenuTable/Zoutmolen (4)", 4.624f, 3.6143f);
        plan.Move(salt4, new Vector3(moved2p2.x + 0.13f, salt4.position.y, moved2p2.y - 0.28f), Quaternion.Euler(0f, 180f, 0f));
        var chair2East = Find("stoel_thick (7)", 3.523f, 4.216f);
        var chair2West = Find("stoel_thick (8)", 5.297f, 4.101f);
        var turn2p2 = Quaternion.Euler(0f, 180f, 0f);
        plan.Move(chair2East, new Vector3(moved2p2.x + 0.62f, chair2East.position.y, moved2p2.y - 0.08f), turn2p2);
        plan.Move(chair2West, new Vector3(moved2p2.x - 0.60f, chair2West.position.y, moved2p2.y + 0.04f), turn2p2);

        Set(10.735f, 4.940f, moved2p3.x, moved2p3.y, 45f,
            ("ReadyTable_2p (3)", 10.735f, 4.940f),
            ("stoel_thick", 11.321f, 5.429f),
            ("Bar/ItemSpawn (14)", 10.302f, 5.220f));
        var turn2p3 = Quaternion.Euler(0f, 45f, 0f);
        var westChair = Find("stoel_thick (1)", 9.746f, 4.076f);
        plan.Move(westChair, new Vector3(moved2p3.x - 0.74f, westChair.position.y, moved2p3.y + 0.04f), turn2p3);
        var menu9 = Find("menu (9)", 10.694f, 5.819f);
        plan.Move(menu9, new Vector3(8.62f, menu9.position.y, 6.92f), turn2p3);

        Set(10.035f, 1.040f, moved2p4.x, moved2p4.y, -30f,
            ("ReadyTable_2p (4)", 10.035f, 1.040f),
            ("stoel_thick (15)", 9.136f, 1.407f),
            ("stoel_thick (16)", 10.890f, .501f),
            ("ReservedSignSpawn (4)", 10.226f, 1.561f));

        Set(7.805f, 7.400f, moved6.x, moved6.y, 0f,
            ("ReadyTable (6)", 7.805f, 7.400f),
            ("stoel_thick (10)", 7.098f, 6.904f),
            ("stoel_thick (11)", 7.181f, 7.942f),
            ("menu (7)", 7.500f, 6.275f),
            ("FoodSpawn (24)", 8.241f, 7.760f),
            ("ActiveForHolidays/gift1 (4)", 8.008f, 8.316f));
        var eastWindowOffset = new Vector3(moved6.x - 7.805f, 0f, moved6.y - 7.400f);
        var eastChairN = Find("stoel_thick (2)", 8.880f, 7.800f);
        var eastChairS = Find("stoel_thick (9)", 8.816f, 6.803f);
        plan.Move(eastChairN, eastChairN.position + eastWindowOffset + Vector3.left * 0.26f, Quaternion.identity);
        plan.Move(eastChairS, eastChairS.position + eastWindowOffset + Vector3.left * 0.21f, Quaternion.identity);

        Set(6.26f, .39f, 6.05f, -1.25f, 45f,
            ("chair_v2 (67)", 6.26f, .39f));

        plan.Move(Find("kruk_round (5)", 14.511f, 6.206f), new Vector3(14.55f, 1.058f, -5.80f), Quaternion.identity);
        plan.Move(Find("kruk_round (6)", 13.550f, 4.024f), new Vector3(14.55f, 1.058f, -6.65f), Quaternion.identity);
        plan.Move(Find("kruk_round (7)", 13.265f, 5.571f), new Vector3(14.55f, 1.058f, -7.50f), Quaternion.identity);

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
        if (plan == null)
            throw new ArgumentNullException(nameof(plan));
        if (_root || _tables.Count > 0 || _chairs.Count > 0 || _chandeliers.Count > 0)
            Reset();

        _root = new GameObject(RootName);
        _root.SetActive(false);
        try
        {
            var roots = plan.Roots;
            var tableDonor = FindFirstSafe(roots, TableDonorPaths)
                ?? throw new InvalidOperationException("Missing static-safe table_rectangular (3) donor for colossal banquet.");
            var chairDonor = FindFirstSafeRoot(roots, ChairDonorCandidates, "stoel_thick")
                ?? throw new InvalidOperationException("Missing static-safe stoel_thick donor for colossal banquet.");
            var crateDonor = FindFirstSafeRoot(roots, CrateCandidates, "kratje")
                ?? throw new InvalidOperationException("Missing static-safe kratje donor for colossal banquet.");
            var deckDonor = FindFirstMeshDonor(roots, DeckDonorPaths);
            var stoolFallback = FindFirstSafeRoot(roots, StoolFallbackCandidates, "kruk_round");
            var plateDonor = FindFirstSafe(roots, PlateDonorPaths);
            var candleRoot = FindCandleDonorRoot(roots);
            var lightDonor = FindPath(roots, "OfficePoint");

            TableDonorName = tableDonor.name;
            ChairDonorName = chairDonor.name;

            _driver = _root.AddComponent<ColossalDriver>();

            BuildTables(tableDonor);
            BuildChairs(roots, chairDonor);
            FeastPropCount = BuildTableware(plateDonor, candleRoot);
            BuildCatwalk(crateDonor, deckDonor, stoolFallback);
            PortalDrapeCount = BuildPortalDrapes(roots);
            WakeChandeliers(roots);
            BanquetLightCount = BuildBanquetLights(roots, lightDonor);

            _root.SetActive(true);
            Physics.SyncTransforms();

            // 激活后用真实 Renderer.bounds 校准视觉体贴地与水平居中，杜绝未激活态包围盒偏移。
            CalibrateRecords(_tables);
            CalibrateRecords(_chairs);
            Physics.SyncTransforms();

            if (_tables.Count == 2)
            {
                TableWestBounds = _tables[0].ColliderBounds;
                TableEastBounds = _tables[1].ColliderBounds;
            }

            Debug.Log($"[RatLab.Rooms] Colossal banquet {Layout} ready: " +
                $"tables={_tables.Count} (topW={_tables[0].TopY:F3}m, topE={_tables[1].TopY:F3}m, donor={TableDonorName}), " +
                $"chairs={_chairs.Count} (donor={ChairDonorName}), tableware={FeastPropCount}, " +
                $"drapes={PortalDrapeCount} (donor={CurtainDonorName}, fallback={UsedCurtainFallback}), " +
                $"chandeliers={_chandeliers.Count}, lights={BanquetLightCount}.");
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

        // 双巨型宴桌粗实线外框与斜交叉线，突出巨人尺度。
        DrawTableMark(plan, TableWestBounds);
        DrawTableMark(plan, TableEastBounds);

        // 2 阶鼠道脚踏与备餐木台虚线框。
        DrawDashedBounds(plan, CatwalkTier1Bounds, 0.06f, 3);
        DrawDashedBounds(plan, CatwalkTier2Bounds, 0.06f, 3);

        // 吧台南拱门与厨房西门帘幕标记。
        plan.Line(new Vector3(7.72f, 0f, -9.65f), new Vector3(8.15f, 0f, -9.65f), 0.14f);
        plan.Line(new Vector3(9.85f, 0f, -9.65f), new Vector3(10.28f, 0f, -9.65f), 0.14f);
        plan.Line(new Vector3(3.26f, 0f, -5.22f), new Vector3(3.26f, 0f, -4.82f), 0.14f);
        plan.Line(new Vector3(3.26f, 0f, -3.22f), new Vector3(3.26f, 0f, -2.82f), 0.14f);

        plan.Label(new Vector3(7.55f, 0f, 2.05f), () => RoomLabel, 4.4f, 1.2f);
    }

    internal static void Reset()
    {
        try
        {
            RestoreChandeliers();
        }
        finally
        {
            if (_root)
            {
                _root.SetActive(false);
                Object.Destroy(_root);
            }
            ClearState();
            Physics.SyncTransforms();
        }
    }

    private static void ClearState()
    {
        _root = null;
        _driver = null;
        _tables.Clear();
        _chairs.Clear();
        FeastPropCount = 0;
        PortalDrapeCount = 0;
        BanquetLightCount = 0;
        TableDonorName = null;
        ChairDonorName = null;
        CurtainDonorName = null;
        UsedCurtainFallback = false;
        TableWestBounds = default;
        TableEastBounds = default;
        CatwalkTier1Bounds = default;
        CatwalkTier2Bounds = default;
    }

    private static void BuildTables(Transform donor)
    {
        var group = new GameObject(TablesGroupName).transform;
        group.SetParent(_root.transform, false);

        var (rawSize, alignRot) = MeasureDonorForAxisZ(donor);
        if (rawSize.x <= 0.1f || rawSize.y <= 0.1f || rawSize.z <= 0.1f)
            throw new InvalidOperationException($"Degenerate table donor bounds: {donor.name} {rawSize:F3}.");

        float targetTopY = Mathf.Clamp(TargetTableTopY, MinTableTopY, MaxTableTopY);
        var scale = new Vector3(
            TableWidthX / rawSize.x,
            targetTopY / rawSize.y,
            TableLengthZ / rawSize.z);

        Debug.Log($"[RatLab.Rooms] ColossalBanquet table donor={donor.name} raw={rawSize:F3} scale={scale:F3} targetTopY={targetTopY:F3}m.");

        _tables.Add(BuildSingleTable(group, "West", donor, alignRot, scale, TableWestCenter, targetTopY));
        _tables.Add(BuildSingleTable(group, "East", donor, alignRot, scale, TableEastCenter, targetTopY));
    }

    private static PropRecord BuildSingleTable(Transform parent, string id, Transform donor,
        Quaternion alignRot, Vector3 scale, Vector3 center, float topY)
    {
        var itemRoot = new GameObject($"RatLab · Colossal table {id}").transform;
        itemRoot.SetParent(parent, false);
        itemRoot.SetPositionAndRotation(Vector3.zero, Quaternion.identity);

        // 先在原点无偏移局部坐标系把底面 min.y 归零、XZ 居中，再施加缩放并定位至 center。
        var holder = new GameObject($"RatLab · Colossal table {id} visual").transform;
        holder.SetParent(itemRoot, false);
        var visual = CloneVisualOnly(donor, holder, ShadowCastingMode.On);
        visual.localScale = donor.lossyScale;
        visual.SetLocalPositionAndRotation(Vector3.zero, alignRot);

        var aligned = MeasureMeshBounds(holder);
        visual.localPosition -= holder.InverseTransformPoint(new Vector3(aligned.center.x, aligned.min.y, aligned.center.z));

        holder.localScale = scale;
        holder.localPosition = new Vector3(center.x, FloorFlushY, center.z);

        var visBounds = MeasureMeshBounds(holder);
        if (visBounds.size.y > 0.001f)
        {
            holder.position += new Vector3(
                center.x - visBounds.center.x,
                FloorFlushY - visBounds.min.y,
                center.z - visBounds.center.z);
            visBounds = MeasureMeshBounds(holder);
        }

        // 复合静态木质碰撞体：桌身实心块（0..topY）避免 2.36m 厨师撞头或鼠钻底卡死，防攀顶盖（topY..4.02m）杜绝站上 >=1.95m 桌面。
        var colRoot = new GameObject($"RatLab · Colossal table {id} collider").transform;
        colRoot.SetParent(itemRoot, false);
        colRoot.SetPositionAndRotation(Vector3.zero, Quaternion.identity);

        var body = new GameObject("Table body", typeof(BoxCollider));
        body.transform.SetParent(colRoot, false);
        body.transform.position = new Vector3(center.x, topY * 0.5f, center.z);
        body.GetComponent<BoxCollider>().size = new Vector3(TableWidthX, topY, TableLengthZ);
        body.AddComponent<SurfaceData>().MySurfaceType = SurfaceType.Wood;

        float capH = AntiClimbTopY - topY;
        var cap = new GameObject("Anti-climb cap", typeof(BoxCollider));
        cap.transform.SetParent(colRoot, false);
        cap.transform.position = new Vector3(center.x, topY + capH * 0.5f, center.z);
        cap.GetComponent<BoxCollider>().size = new Vector3(TableWidthX, capH, TableLengthZ);
        cap.AddComponent<SurfaceData>().MySurfaceType = SurfaceType.Wood;

        var colBounds = new Bounds(
            new Vector3(center.x, AntiClimbTopY * 0.5f, center.z),
            new Vector3(TableWidthX, AntiClimbTopY, TableLengthZ));

        return new PropRecord
        {
            Id = id,
            Center = center,
            VisualHolder = holder,
            VisualBounds = visBounds,
            ColliderBounds = colBounds,
            TopY = topY
        };
    }

    private static void BuildChairs(IReadOnlyList<GameObject> roots, Transform donor)
    {
        var group = new GameObject(ChairsGroupName).transform;
        group.SetParent(_root.transform, false);

        Vector3 baseFacing = ResolveChairBaseFacing(roots, donor);
        var temp = new GameObject("RatLab · Chair measure");
        temp.SetActive(false);
        Vector3 rawSize;
        try
        {
            var copy = CloneVisualOnly(donor, temp.transform, ShadowCastingMode.Off);
            copy.localScale = donor.lossyScale;
            copy.SetLocalPositionAndRotation(Vector3.zero, donor.rotation);
            rawSize = MeasureMeshBounds(temp.transform).size;
        }
        finally
        {
            Object.DestroyImmediate(temp);
        }

        if (rawSize.x <= 0.1f || rawSize.y <= 0.1f || rawSize.z <= 0.1f)
            throw new InvalidOperationException($"Degenerate chair donor bounds: {donor.name} {rawSize:F3}.");

        float rawMaxXZ = Mathf.Max(rawSize.x, rawSize.z);
        float scaleXZ = Mathf.Clamp(ChairFootprintXZ / rawMaxXZ, 1.15f, 2.35f);
        float targetH = Mathf.Clamp(TargetChairHeight, MinChairHeight, MaxChairHeight);
        float scaleY = Mathf.Clamp(targetH / rawSize.y, 1.45f, 2.40f);
        var chairScale = new Vector3(scaleXZ, scaleY, scaleXZ);

        foreach (var spec in ChairSpecs)
        {
            var turn = YawRotation(baseFacing, spec.Facing);
            var itemRoot = new GameObject($"RatLab · {spec.Id}").transform;
            itemRoot.SetParent(group, false);

            var holder = new GameObject($"RatLab · {spec.Id} visual").transform;
            holder.SetParent(itemRoot, false);
            var visual = CloneVisualOnly(donor, holder, ShadowCastingMode.On);
            visual.localScale = donor.lossyScale;
            visual.SetLocalPositionAndRotation(Vector3.zero, turn * donor.rotation);

            var aligned = MeasureMeshBounds(holder);
            visual.localPosition -= holder.InverseTransformPoint(new Vector3(aligned.center.x, aligned.min.y, aligned.center.z));

            holder.localScale = chairScale;
            holder.localPosition = new Vector3(spec.Center.x, FloorFlushY, spec.Center.z);

            var visBounds = MeasureMeshBounds(holder);
            if (visBounds.size.y > 0.001f)
            {
                holder.position += new Vector3(
                    spec.Center.x - visBounds.center.x,
                    FloorFlushY - visBounds.min.y,
                    spec.Center.z - visBounds.center.z);
                visBounds = MeasureMeshBounds(holder);
            }

            // 椅体实心木质碰撞柱（0..4.02m），避免鼠卡在椅背内侧或跳上 >=1.95m 椅面。
            var col = new GameObject($"RatLab · {spec.Id} collider", typeof(BoxCollider));
            col.transform.SetParent(itemRoot, false);
            col.transform.position = new Vector3(spec.Center.x, AntiClimbTopY * 0.5f, spec.Center.z);
            col.GetComponent<BoxCollider>().size = new Vector3(ChairFootprintXZ, AntiClimbTopY, ChairFootprintXZ);
            col.AddComponent<SurfaceData>().MySurfaceType = SurfaceType.Wood;

            _chairs.Add(new PropRecord
            {
                Id = spec.Id,
                Center = spec.Center,
                VisualHolder = holder,
                VisualBounds = visBounds,
                ColliderBounds = new Bounds(col.transform.position, new Vector3(ChairFootprintXZ, AntiClimbTopY, ChairFootprintXZ)),
                TopY = visBounds.max.y
            });
        }
    }

    private static int BuildTableware(Transform plateDonor, Transform candleRoot)
    {
        var group = new GameObject(TablewareGroupName).transform;
        group.SetParent(_root.transform, false);
        int built = 0;

        foreach (var table in _tables)
        {
            float baseY = table.TopY + 0.004f;
            if (plateDonor)
            {
                foreach (float dz in new[] { -GiantPlateEndOffsetZ, GiantPlateEndOffsetZ })
                {
                    var plate = PlaceGiantPlate(group, plateDonor, $"Plate {table.Id} {(dz < 0f ? "S" : "N")}",
                            new Vector3(table.Center.x, baseY, table.Center.z + dz));
                    if (plate)
                    {
                        table.AttachedProps.Add(plate);
                        built++;
                    }
                }
            }
            if (candleRoot)
            {
                var candle = PlaceGiantCandle(group, candleRoot, $"Candle {table.Id}",
                        new Vector3(table.Center.x, baseY, table.Center.z));
                if (candle)
                {
                    table.AttachedProps.Add(candle);
                    built++;
                }
            }
        }
        return built;
    }

    private static Transform PlaceGiantPlate(Transform parent, Transform donor, string label, Vector3 targetBase)
    {
        var holder = new GameObject($"RatLab · {label} ({donor.name})").transform;
        holder.SetParent(parent, false);
        var copy = CloneVisualOnly(donor, holder, ShadowCastingMode.Off);
        copy.localScale = donor.lossyScale;
        copy.SetLocalPositionAndRotation(Vector3.zero, donor.rotation);

        var raw = MeasureMeshBounds(holder);
        float maxXZ = Mathf.Max(raw.size.x, raw.size.z);
        if (maxXZ <= 0.01f)
        {
            Object.Destroy(holder.gameObject);
            return null;
        }
        copy.localPosition -= holder.InverseTransformPoint(new Vector3(raw.center.x, raw.min.y, raw.center.z));
        float scale = Mathf.Clamp(GiantPlateDiameter / maxXZ, 2.0f, 3.6f);
        holder.localScale = Vector3.one * scale;
        holder.position = targetBase;
        var scaled = MeasureMeshBounds(holder);
        holder.position += new Vector3(
            targetBase.x - scaled.center.x,
            targetBase.y - scaled.min.y,
            targetBase.z - scaled.center.z);
        return holder;
    }

    private static Transform PlaceGiantCandle(Transform parent, Transform candleRoot, string label, Vector3 targetBase)
    {
        // 严格仅克隆 Candle 下的静态网格子件（candleholder / Cylinder.053 / candle），跳过火焰闪烁、光源、交互与网络/物理分支。
        var parts = new List<Transform>();
        var holderPart = candleRoot.Find("candleholder");
        var waxPart = candleRoot.Find("candle");
        if (IsCandleStaticBranch(holderPart) && HasSafeMesh(holderPart, staticCandleOnly: true))
            parts.Add(holderPart);
        if (IsCandleStaticBranch(waxPart) && HasSafeMesh(waxPart, staticCandleOnly: true))
            parts.Add(waxPart);
        if (parts.Count == 0)
            return null;

        var holder = new GameObject($"RatLab · {label} ({candleRoot.name})").transform;
        holder.SetParent(parent, false);
        foreach (var part in parts)
        {
            var copy = CloneVisualOnly(part, holder, ShadowCastingMode.Off, IsCandleStaticBranch);
            if (!copy)
                continue;
            copy.localPosition = candleRoot.InverseTransformPoint(part.position);
            copy.localRotation = Quaternion.Inverse(candleRoot.rotation) * part.rotation;
            copy.localScale = new Vector3(
                part.lossyScale.x / Mathf.Max(0.0001f, candleRoot.lossyScale.x),
                part.lossyScale.y / Mathf.Max(0.0001f, candleRoot.lossyScale.y),
                part.lossyScale.z / Mathf.Max(0.0001f, candleRoot.lossyScale.z));
        }

        var raw = MeasureMeshBounds(holder);
        if (raw.size.y <= 0.01f)
        {
            Object.Destroy(holder.gameObject);
            return null;
        }
        foreach (Transform child in holder)
            child.localPosition -= new Vector3(raw.center.x, raw.min.y, raw.center.z);

        float maxAllowedH = Mathf.Min(GiantCandleMaxHeight, GiantCandleCeilingMarginY - targetBase.y);
        float desiredH = Mathf.Clamp(GiantCandleTargetHeight, GiantCandleMinHeight, maxAllowedH);
        float scale = Mathf.Clamp(desiredH / raw.size.y, 1.8f, 3.2f);
        holder.localScale = Vector3.one * scale;
        holder.position = targetBase;

        var scaled = MeasureMeshBounds(holder);
        holder.position += new Vector3(
            targetBase.x - scaled.center.x,
            targetBase.y - scaled.min.y,
            targetBase.z - scaled.center.z);
        return holder;
    }

    private static void BuildCatwalk(Transform crateDonor, Transform deckDonor, Transform stoolFallback)
    {
        var group = new GameObject(CatwalkGroupName).transform;
        group.SetParent(_root.transform, false);

        // 第一阶：缩放原版 kratje (16) 形成 0.68m 实心木箱踏步。
        var tier1Holder = new GameObject("RatLab · Catwalk tier 1 crate").transform;
        tier1Holder.SetParent(group, false);
        var tier1Vis = CloneVisualOnly(crateDonor, tier1Holder, ShadowCastingMode.On);
        tier1Vis.localScale = crateDonor.lossyScale;
        tier1Vis.SetLocalPositionAndRotation(Vector3.zero, crateDonor.rotation);
        var raw1 = MeasureMeshBounds(tier1Holder);
        tier1Vis.localPosition -= tier1Holder.InverseTransformPoint(new Vector3(raw1.center.x, raw1.min.y, raw1.center.z));
        tier1Holder.localScale = new Vector3(
            CatwalkTier1Size.x / Mathf.Max(0.01f, raw1.size.x),
            (CatwalkTier1TopY - FloorFlushY) / Mathf.Max(0.01f, raw1.size.y),
            CatwalkTier1Size.z / Mathf.Max(0.01f, raw1.size.z));
        tier1Holder.position = new Vector3(CatwalkTier1Center.x, FloorFlushY, CatwalkTier1Center.z);
        var t1Bounds = MeasureMeshBounds(tier1Holder);
        tier1Holder.position += new Vector3(
            CatwalkTier1Center.x - t1Bounds.center.x,
            FloorFlushY - t1Bounds.min.y,
            CatwalkTier1Center.z - t1Bounds.center.z);

        var tier1Col = new GameObject("RatLab · Catwalk tier 1 deck", typeof(BoxCollider));
        tier1Col.transform.SetParent(group, false);
        tier1Col.transform.position = new Vector3(CatwalkTier1Center.x, CatwalkTier1TopY * 0.5f, CatwalkTier1Center.z);
        tier1Col.GetComponent<BoxCollider>().size = CatwalkTier1Size;
        tier1Col.AddComponent<SurfaceData>().MySurfaceType = SurfaceType.Wood;
        CatwalkTier1Bounds = new Bounds(tier1Col.transform.position, CatwalkTier1Size);

        // 第二阶：顶板优先选用 WorkingDoor (6)/door_inside/Cube.320 实木面（若被静态合批则退回 kruk_round / kratje），下方配实心木箱底座防钻底卡死。
        const float slabThickness = 0.14f;
        float baseH = CatwalkTier2TopY - slabThickness - FloorFlushY;

        var baseHolder = new GameObject("RatLab · Catwalk tier 2 pedestal").transform;
        baseHolder.SetParent(group, false);
        var baseDonor = crateDonor;
        var baseVis = CloneVisualOnly(baseDonor, baseHolder, ShadowCastingMode.On);
        baseVis.localScale = baseDonor.lossyScale;
        baseVis.SetLocalPositionAndRotation(Vector3.zero, baseDonor.rotation);
        var rawBase = MeasureMeshBounds(baseHolder);
        baseVis.localPosition -= baseHolder.InverseTransformPoint(new Vector3(rawBase.center.x, rawBase.min.y, rawBase.center.z));
        baseHolder.localScale = new Vector3(
            (CatwalkTier2Size.x - 0.08f) / Mathf.Max(0.01f, rawBase.size.x),
            baseH / Mathf.Max(0.01f, rawBase.size.y),
            (CatwalkTier2Size.z - 0.06f) / Mathf.Max(0.01f, rawBase.size.z));
        baseHolder.position = new Vector3(CatwalkTier2Center.x, FloorFlushY, CatwalkTier2Center.z);
        var scaledBase = MeasureMeshBounds(baseHolder);
        baseHolder.position += new Vector3(
            CatwalkTier2Center.x - scaledBase.center.x,
            FloorFlushY - scaledBase.min.y,
            CatwalkTier2Center.z - scaledBase.center.z);

        var deckCenter = new Vector3(CatwalkTier2Center.x, CatwalkTier2TopY - slabThickness * 0.5f, CatwalkTier2Center.z);
        if (deckDonor)
        {
            AlignedVisualSlab(group, deckDonor, "Catwalk tier 2 wood slab",
                deckCenter, Quaternion.identity, CatwalkTier2Size.x, slabThickness, CatwalkTier2Size.z);
        }
        else if (stoolFallback)
        {
            var slabHolder = new GameObject("RatLab · Catwalk tier 2 stool slab").transform;
            slabHolder.SetParent(group, false);
            var slabVis = CloneVisualOnly(stoolFallback, slabHolder, ShadowCastingMode.On);
            slabVis.localScale = stoolFallback.lossyScale;
            slabVis.SetLocalPositionAndRotation(Vector3.zero, stoolFallback.rotation);
            var rawSlab = MeasureMeshBounds(slabHolder);
            slabVis.localPosition -= slabHolder.InverseTransformPoint(rawSlab.center);
            slabHolder.localScale = new Vector3(
                CatwalkTier2Size.x / Mathf.Max(0.01f, rawSlab.size.x),
                slabThickness / Mathf.Max(0.01f, rawSlab.size.y),
                CatwalkTier2Size.z / Mathf.Max(0.01f, rawSlab.size.z));
            slabHolder.position = deckCenter;
        }
        else
        {
            throw new InvalidOperationException("Missing wood serving deck donor for colossal catwalk tier 2.");
        }

        var tier2Col = new GameObject("RatLab · Catwalk tier 2 deck", typeof(BoxCollider));
        tier2Col.transform.SetParent(group, false);
        tier2Col.transform.position = new Vector3(CatwalkTier2Center.x, CatwalkTier2TopY * 0.5f, CatwalkTier2Center.z);
        tier2Col.GetComponent<BoxCollider>().size = CatwalkTier2Size;
        tier2Col.AddComponent<SurfaceData>().MySurfaceType = SurfaceType.Wood;
        CatwalkTier2Bounds = new Bounds(tier2Col.transform.position, CatwalkTier2Size);
    }

    private static int BuildPortalDrapes(IReadOnlyList<GameObject> roots)
    {
        var group = new GameObject(PortalsGroupName).transform;
        group.SetParent(_root.transform, false);

        var curtainDonor = FindCurtainDonor(roots);
        Transform bannerDonor = null;
        Transform railDonor = null;

        if (curtainDonor)
        {
            CurtainDonorName = curtainDonor.transform.parent
                ? $"{curtainDonor.transform.parent.name}/{curtainDonor.name}"
                : curtainDonor.name;
            UsedCurtainFallback = false;
        }
        else
        {
            // 若全部 BigWindow 窗帘被静态合批，安全回退为原版 painting2 丝绒挂幅 + Cube.320 木横梁。
            bannerDonor = FindFirstSafe(roots, new[] { "painting2", "painting" });
            railDonor = FindFirstMeshDonor(roots, DeckDonorPaths);
            if (!bannerDonor)
                throw new InvalidOperationException("No non-batched curtain or painting banner donor available for portal drapes.");
            CurtainDonorName = bannerDonor.name;
            UsedCurtainFallback = true;
            Debug.LogWarning($"[RatLab.Rooms] ColossalBanquet: curtains static-batched/unavailable; falling back to framed banner donor={bannerDonor.name}.");
        }

        int built = 0;
        foreach (var spec in DrapeSpecs)
        {
            var holder = new GameObject($"RatLab · Drape {spec.Id}").transform;
            holder.SetParent(group, false);

            var panelDonor = curtainDonor ? curtainDonor : bannerDonor;
            var vis = CloneVisualOnly(panelDonor, holder, ShadowCastingMode.Off);
            vis.localScale = panelDonor.lossyScale;
            vis.SetLocalPositionAndRotation(Vector3.zero, panelDonor.rotation);

            var raw = MeasureMeshBounds(holder);
            if (raw.size.x <= 0.001f || raw.size.y <= 0.001f || raw.size.z <= 0.001f)
            {
                Object.Destroy(holder.gameObject);
                continue;
            }

            // 将薄轴对齐至门洞法线，宽轴对齐门框切线，严格绕 Y 轴旋转避免 180° 反平行翻转。
            bool thinAlongX = raw.size.x <= raw.size.z;
            var donorThin = thinAlongX ? Vector3.right : Vector3.forward;
            var targetNormal = spec.Normal.normalized;
            var orient = YawRotation(donorThin, targetNormal);
            vis.localRotation = orient * vis.localRotation;

            var oriented = MeasureMeshBounds(holder);
            vis.localPosition -= holder.InverseTransformPoint(new Vector3(oriented.center.x, oriented.min.y, oriented.center.z));

            bool normalAlongX = Mathf.Abs(targetNormal.x) >= Mathf.Abs(targetNormal.z);
            float wantX = normalAlongX ? spec.Depth : spec.Width;
            float wantZ = normalAlongX ? spec.Width : spec.Depth;
            holder.localScale = new Vector3(
                wantX / Mathf.Max(0.01f, oriented.size.x),
                spec.Height / Mathf.Max(0.01f, oriented.size.y),
                wantZ / Mathf.Max(0.01f, oriented.size.z));
            holder.position = new Vector3(spec.CenterXZ.x, spec.MinY, spec.CenterXZ.z);

            var scaled = MeasureMeshBounds(holder);
            holder.position += new Vector3(
                spec.CenterXZ.x - scaled.center.x,
                spec.MinY - scaled.min.y,
                spec.CenterXZ.z - scaled.center.z);

            if (UsedCurtainFallback && railDonor)
            {
                var railCenter = new Vector3(spec.CenterXZ.x, spec.MinY + spec.Height - 0.07f, spec.CenterXZ.z);
                AlignedVisualSlab(group, railDonor, $"Drape rail {spec.Id}",
                    railCenter, Quaternion.identity, wantX + (normalAlongX ? 0.04f : 0.14f), 0.10f, wantZ + (normalAlongX ? 0.14f : 0.04f));
            }
            built++;
        }
        return built;
    }

    private static void WakeChandeliers(IReadOnlyList<GameObject> roots)
    {
        _chandeliers.Clear();
        var lamps = roots.SelectMany(go => go ? go.GetComponentsInChildren<Lamp>(true) : Array.Empty<Lamp>()).ToArray();
        float tolSqr = SwitchTolerance * SwitchTolerance;

        foreach (var (name, pos) in DormantChandelierSpecs)
        {
            Lamp match = null;
            float bestSqr = float.MaxValue;
            foreach (var lamp in lamps)
            {
                if (!lamp || lamp.name != name || !lamp.MyLight)
                    continue;
                if (lamp.transform.parent && !lamp.transform.parent.gameObject.activeInHierarchy)
                    continue;
                float sqr = (lamp.transform.position - pos).sqrMagnitude;
                if (sqr < bestSqr)
                {
                    bestSqr = sqr;
                    match = lamp;
                }
            }
            if (!match || bestSqr > tolSqr)
            {
                Debug.LogWarning($"[RatLab.Rooms] ColossalBanquet: chandelier {name} near {pos:F2} not found (bestSqr={bestSqr:F3}).");
                continue;
            }

            var snap = new ChandelierSnapshot
            {
                Lamp = match,
                Name = name,
                InitialLightEnabled = match.MyLight.enabled,
                InitialMaterial = match.BulbRenderer ? match.BulbRenderer.sharedMaterial : null
            };
            var seen = new HashSet<GameObject>();
            void RecordAndWake(Transform node)
            {
                for (var t = node; t; t = t.parent)
                {
                    if (seen.Add(t.gameObject))
                        snap.ActiveStates.Add((t.gameObject, t.gameObject.activeSelf));
                    if (t == match.transform)
                        break;
                }
            }

            RecordAndWake(match.transform);
            RecordAndWake(match.MyLight.transform);
            if (match.BulbRenderer)
                RecordAndWake(match.BulbRenderer.transform);

            // 记录原开关状态，只唤醒灯体和灯罩，不主动开启灯声节点。
            for (int i = snap.ActiveStates.Count - 1; i >= 0; i--)
            {
                var obj = snap.ActiveStates[i].Obj;
                if (obj && !obj.activeSelf)
                    obj.SetActive(true);
            }
            match.MyLight.enabled = true;
            if (match.BulbRenderer && match.OnMaterial)
                match.BulbRenderer.sharedMaterial = match.OnMaterial;

            _chandeliers.Add(snap);
        }
    }

    private static void RestoreChandeliers()
    {
        foreach (var snap in _chandeliers)
        {
            if (snap.Lamp)
            {
                if (snap.Lamp.MyLight)
                    snap.Lamp.MyLight.enabled = snap.InitialLightEnabled;
                if (snap.Lamp.BulbRenderer && snap.Lamp.BulbRenderer.sharedMaterial != snap.InitialMaterial)
                    snap.Lamp.BulbRenderer.sharedMaterial = snap.InitialMaterial;
            }
            foreach (var (obj, activeSelf) in snap.ActiveStates)
            {
                if (obj && obj.activeSelf != activeSelf)
                    obj.SetActive(activeSelf);
            }
        }
        _chandeliers.Clear();
    }

    private static int BuildBanquetLights(IReadOnlyList<GameObject> roots, Transform donor)
    {
        Light source = null;
        if (donor && donor.TryGetComponent<Light>(out var direct) && IsSafePointLightDonor(direct))
            source = direct;
        if (!source)
        {
            foreach (var go in roots)
            {
                if (!go || !go.TryGetComponent<Light>(out var candidate) || !IsSafePointLightDonor(candidate))
                    continue;
                source = candidate;
                break;
            }
        }
        if (!source)
            throw new InvalidOperationException("Unexpected or missing OfficePoint light donor for colossal banquet.");

        var group = new GameObject(LightsGroupName).transform;
        group.SetParent(_root.transform, false);
        float baseIntensity = Mathf.Max(0.5f, source.intensity);
        int built = 0;

        foreach (var spec in LightSpecs)
        {
            var copy = Object.Instantiate(source, spec.Position, Quaternion.identity, group);
            copy.name = spec.Name;
            copy.useColorTemperature = false;
            copy.color = spec.Color;
            copy.intensity = baseIntensity * spec.IntensityMul;
            copy.range = spec.Range;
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
        return built;
    }

    private static bool IsSafePointLightDonor(Light light) =>
        light && light.type == LightType.Point && light.transform.childCount == 0 &&
        light.GetComponent<HDAdditionalLightData>() && light.GetComponents<Component>().Length == 3;

    private static void CalibrateRecords(List<PropRecord> records)
    {
        foreach (var record in records)
        {
            if (!record.VisualHolder)
                continue;
            var live = MeasureRendererBounds(record.VisualHolder);
            if (live.size.y > 0.001f)
            {
                var delta = new Vector3(
                    record.Center.x - live.center.x,
                    FloorFlushY - live.min.y,
                    record.Center.z - live.center.z);
                if (delta.sqrMagnitude > 0.0005f * 0.0005f)
                {
                    record.VisualHolder.position += delta;
                    foreach (var prop in record.AttachedProps)
                    {
                        if (prop)
                            prop.position += delta;
                    }
                }
                record.VisualBounds = MeasureRendererBounds(record.VisualHolder);
            }
        }
    }

    private static (Vector3 Size, Quaternion AlignRot) MeasureDonorForAxisZ(Transform donor)
    {
        var temp = new GameObject("RatLab · Table measure");
        temp.SetActive(false);
        try
        {
            var copy = CloneVisualOnly(donor, temp.transform, ShadowCastingMode.Off);
            copy.localScale = donor.lossyScale;
            copy.SetLocalPositionAndRotation(Vector3.zero, donor.rotation);
            var raw = MeasureMeshBounds(temp.transform);
            var rot = donor.rotation;
            if (raw.size.x > raw.size.z + 0.05f)
            {
                rot = Quaternion.AngleAxis(90f, Vector3.up) * rot;
                copy.SetLocalPositionAndRotation(Vector3.zero, rot);
                raw = MeasureMeshBounds(temp.transform);
            }
            return (raw.size, rot);
        }
        finally
        {
            Object.DestroyImmediate(temp);
        }
    }

    private static Vector3 ResolveChairBaseFacing(IReadOnlyList<GameObject> roots, Transform chairDonor)
    {
        // 在 Build 阶段参考原版椅与它所属餐桌的相对方位，避免因家具迁移旋转导致巨椅背对巨桌。
        string tablePath = chairDonor.name switch
        {
            "stoel_thick (7)" or "stoel_thick (8)" => "ReadyTable_2p (2)",
            "stoel_thick (10)" or "stoel_thick (11)" or "stoel_thick (2)" or "stoel_thick (9)" => "ReadyTable (6)",
            "stoel_thick (18)" => "ReadyTable (4)",
            "stoel_thick (3)" => "ReadyTable (8)",
            _ => null
        };
        var ownerTable = tablePath != null ? FindPath(roots, tablePath) : null;
        if (ownerTable)
        {
            var flat = ownerTable.position - chairDonor.position;
            flat.y = 0f;
            if (flat.sqrMagnitude > 0.01f)
            {
                if (Mathf.Abs(flat.x) >= Mathf.Abs(flat.z))
                    return flat.x >= 0f ? Vector3.right : Vector3.left;
                return flat.z >= 0f ? Vector3.forward : Vector3.back;
            }
        }
        return Vector3.right;
    }

    private static void AlignedVisualSlab(Transform parent, Transform donor, string label,
        Vector3 center, Quaternion worldRot, float wantX, float wantY, float wantZ)
    {
        if (!donor || !donor.TryGetComponent<MeshFilter>(out var filter) || !filter.sharedMesh ||
            !donor.TryGetComponent<MeshRenderer>(out var renderer) || renderer.isPartOfStaticBatch)
            throw new InvalidOperationException($"Missing safe wood slab mesh for {label}.");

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

        var holder = new GameObject($"RatLab · {label} ({donor.name})").transform;
        holder.SetParent(parent, false);
        holder.SetPositionAndRotation(center, worldRot);

        var slab = new GameObject("Wood", typeof(MeshFilter), typeof(MeshRenderer));
        slab.transform.SetParent(holder, false);
        slab.transform.localScale = scale;
        slab.transform.localRotation = align;
        slab.transform.localPosition = -(align * Vector3.Scale(meshBounds.center, scale));
        slab.GetComponent<MeshFilter>().sharedMesh = filter.sharedMesh;

        var copyRenderer = slab.GetComponent<MeshRenderer>();
        copyRenderer.sharedMaterials = NativeRoomLights.Materials(renderer);
        copyRenderer.renderingLayerMask = renderer.renderingLayerMask;
        copyRenderer.shadowCastingMode = ShadowCastingMode.Off;
        copyRenderer.receiveShadows = true;
        copyRenderer.forceRenderingOff = false;
        copyRenderer.allowOcclusionWhenDynamic = false;
    }

    private static Transform FindPath(IReadOnlyList<GameObject> roots, string path)
    {
        int split = path.IndexOf('/');
        string rootName = split < 0 ? path : path.Substring(0, split);
        var origin = roots.FirstOrDefault(go => go && go.name == rootName)?.transform;
        if (!origin)
            return null;
        return split < 0 ? origin : origin.Find(path.Substring(split + 1));
    }

    private static Transform FindFirstSafe(IReadOnlyList<GameObject> roots, string[] paths)
    {
        foreach (var path in paths)
        {
            var t = FindPath(roots, path);
            if (t && t.gameObject.activeInHierarchy && IsStaticCloneSafe(t))
                return t;
        }
        return null;
    }

    private static Transform FindFirstSafeRoot(IReadOnlyList<GameObject> roots, string[] names, string prefix)
    {
        foreach (var name in names)
        {
            var t = roots.FirstOrDefault(go => go && go.name == name)?.transform;
            if (t && t.gameObject.activeInHierarchy && IsStaticCloneSafe(t))
                return t;
        }
        foreach (var go in roots)
        {
            if (!go || !go.name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                continue;
            if (go.activeInHierarchy && IsStaticCloneSafe(go.transform))
                return go.transform;
        }
        return null;
    }

    private static Transform FindFirstMeshDonor(IReadOnlyList<GameObject> roots, string[] paths)
    {
        foreach (var path in paths)
        {
            var t = FindPath(roots, path);
            if (t && t.TryGetComponent<MeshFilter>(out var mf) && mf.sharedMesh &&
                t.TryGetComponent<MeshRenderer>(out var mr) && mr.enabled && !mr.isPartOfStaticBatch &&
                mr.sharedMaterials != null && mr.sharedMaterials.Length > 0 && mr.sharedMaterials.All(m => m))
                return t;
        }
        return null;
    }

    private static Transform FindCandleDonorRoot(IReadOnlyList<GameObject> roots)
    {
        bool Valid(Transform candleRoot) =>
            candleRoot && candleRoot.gameObject.activeInHierarchy &&
            ((candleRoot.Find("candleholder") is Transform h && HasSafeMesh(h)) ||
             (candleRoot.Find("candle") is Transform c && HasSafeMesh(c)));

        foreach (var path in CandleRootPaths)
        {
            var found = FindPath(roots, path);
            if (Valid(found))
                return found;
        }
        return null;
    }

    private static Transform FindCurtainDonor(IReadOnlyList<GameObject> roots)
    {
        // 优先 BigWindow (3)/curtain_test_2 (1)，再扫描全部 BigWindow* 下未静态合批的窗帘子件。
        var preferred = FindPath(roots, "BigWindow (3)/curtain_test_2 (1)");
        if (preferred && preferred.gameObject.activeInHierarchy && IsStaticCloneSafe(preferred))
            return preferred;

        string[] childNames = { "curtain_test_2 (1)", "curtain_test_2", "curtain_test_3" };
        foreach (var childName in childNames)
        {
            foreach (var go in roots)
            {
                if (!go || !go.name.StartsWith("BigWindow", StringComparison.Ordinal))
                    continue;
                var candidate = go.transform.Find(childName);
                if (candidate && candidate.gameObject.activeInHierarchy && IsStaticCloneSafe(candidate))
                    return candidate;
            }
        }
        return null;
    }

    private static Quaternion YawRotation(Vector3 from, Vector3 to)
    {
        var fromFlat = new Vector3(from.x, 0f, from.z);
        var toFlat = new Vector3(to.x, 0f, to.z);
        if (fromFlat.sqrMagnitude <= 1e-6f || toFlat.sqrMagnitude <= 1e-6f)
            return Quaternion.identity;
        return Quaternion.AngleAxis(Vector3.SignedAngle(fromFlat, toFlat, Vector3.up), Vector3.up);
    }

    private static bool IsCandleStaticBranch(Transform t) =>
        t && t.gameObject.activeSelf &&
        !t.GetComponent<CandleFlicker>() &&
        !t.GetComponent<Light>() &&
        !t.GetComponent<CandleInteractable>() &&
        !t.GetComponent<NetworkObject>() &&
        !t.GetComponent<Rigidbody>();

    private static bool HasSafeMesh(Transform node, bool staticCandleOnly = false)
    {
        if (!node)
            return false;
        foreach (var mf in node.GetComponentsInChildren<MeshFilter>(true))
        {
            if (!mf || !mf.sharedMesh)
                continue;
            if (staticCandleOnly && !IsCandleStaticAncestorChain(mf.transform, node))
                continue;
            if (mf.TryGetComponent<MeshRenderer>(out var mr) && mr.enabled &&
                !mr.isPartOfStaticBatch && mr.sharedMaterials != null &&
                mr.sharedMaterials.Length > 0 && mr.sharedMaterials.All(m => m))
                return true;
        }
        return false;
    }

    private static bool IsCandleStaticAncestorChain(Transform leaf, Transform stopAt)
    {
        for (var t = leaf; t; t = t.parent)
        {
            if (!IsCandleStaticBranch(t))
                return false;
            if (t == stopAt)
                break;
        }
        return true;
    }

    private static bool IsStaticCloneSafe(Transform donor)
    {
        if (!donor || donor.GetComponentInChildren<NetworkObject>(true) != null ||
            donor.GetComponentInChildren<Rigidbody>(true) != null)
            return false;
        foreach (var script in donor.GetComponentsInChildren<MonoBehaviour>(true))
            if (script && script is not SurfaceData)
                return false;
        return HasSafeMesh(donor);
    }

    private static Transform CloneVisualOnly(Transform source, Transform parent, ShadowCastingMode shadowMode,
        Func<Transform, bool> filter = null)
    {
        if (filter != null && !filter(source))
            return null;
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
            dst.shadowCastingMode = shadowMode;
            dst.receiveShadows = mr.receiveShadows;
            dst.forceRenderingOff = false;
            dst.allowOcclusionWhenDynamic = false;
        }
        foreach (Transform child in source)
            if (child.gameObject.activeSelf)
                CloneVisualOnly(child, copy, shadowMode, filter);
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

    private static Bounds MeasureRendererBounds(Transform root)
    {
        bool initialized = false;
        var result = default(Bounds);
        foreach (var mr in root.GetComponentsInChildren<MeshRenderer>(false))
        {
            if (!mr || !mr.enabled)
                continue;
            if (!initialized)
            {
                result = mr.bounds;
                initialized = true;
            }
            else
                result.Encapsulate(mr.bounds);
        }
        return result;
    }

    private static void DrawTableMark(NativeFloorPlan plan, Bounds bounds)
    {
        if (bounds.size.x <= 0f || bounds.size.z <= 0f)
            return;
        plan.Outline(bounds.center, bounds.size.x, bounds.size.z, stroke: 0.14f);
        var sw = new Vector3(bounds.min.x, 0f, bounds.min.z);
        var se = new Vector3(bounds.max.x, 0f, bounds.min.z);
        var ne = new Vector3(bounds.max.x, 0f, bounds.max.z);
        var nw = new Vector3(bounds.min.x, 0f, bounds.max.z);
        plan.Line(sw, ne, 0.06f);
        plan.Line(nw, se, 0.06f);
    }

    private static void DrawDashedBounds(NativeFloorPlan plan, Bounds bounds, float stroke, int segments)
    {
        if (bounds.size.x <= 0f || bounds.size.z <= 0f)
            return;
        var c = bounds.center;
        var hx = Vector3.right * bounds.extents.x;
        var hz = Vector3.forward * bounds.extents.z;
        DrawDashedLine(plan, c - hx - hz, c + hx - hz, stroke, segments);
        DrawDashedLine(plan, c + hx - hz, c + hx + hz, stroke, segments);
        DrawDashedLine(plan, c + hx + hz, c - hx + hz, stroke, segments);
        DrawDashedLine(plan, c - hx + hz, c - hx - hz, stroke, segments);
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

    private sealed class ColossalDriver : MonoBehaviour
    {
        private void OnDestroy()
        {
            if (_driver != this)
                return;
            try
            {
                RestoreChandeliers();
            }
            finally
            {
                ClearState();
            }
        }
    }
}
