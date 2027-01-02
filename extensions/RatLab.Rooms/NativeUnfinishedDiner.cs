using System;
using System.Collections.Generic;
using System.Linq;
using RatLab.API;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;
using DecalLayers = UnityEngine.Rendering.HighDefinition.RenderingLayerMask;
using Object = UnityEngine.Object;

namespace RatLab.Rooms;

/// <summary>没画完的餐厅。一道裂缝把前厅劈成东西两半：白的那半老鼠能从侧面和底下穿过家具、从上面站上去，厨师照样被挡，但手伸得进去。两半隔 18～32 秒对调一次。</summary>
internal static class NativeUnfinishedDiner
{
    internal const int Layout = ShortcutRoute.UnfinishedLayout;
    internal const string RootName = "RatLab · Unfinished diner";
    internal const string CrackName = "RatLab · Crack";
    internal const string TwinName = "RatLab · Ghost twin";
    internal const string FrameName = "RatLab · Crooked frame";
    internal const string ClayName = "RatLab · Clay";

    // 两半隔 18～32 秒对调一次，每次都不一样，平均 25 秒。提前 2 秒预告。都待试玩。
    internal const double MinHalf = 18, MaxHalf = 32;
    internal const float Warning = 2f;
    private const double Cycle = (MinHalf + MaxHalf) / 2, Spread = (MaxHalf - MinHalf) / 2;

    // 裂缝从南门口裂到北窗，折点 (x, z)，南 → 北。大堂笼位 (8.03, 4.15) 在缝西，北窗下的鼠窝口 (9.32, 8.56) 在缝东，
    // 两根柱子 (10, −1)、(10, −5) 和 4 号法阵在缝东，6 号法阵在缝西。家具位置是练习副本里量的碰撞盒。
    internal static readonly Vector2[] Crack =
    {
        new(9.00f, -10.9f), new(8.45f, -9.9f), new(8.75f, -8.9f), new(8.35f, -7.9f), new(8.70f, -6.9f), new(8.40f, -5.9f),
        new(9.05f, -5.0f), new(8.45f, -4.0f), new(8.60f, -3.0f), new(8.40f, -2.0f), new(9.15f, -1.0f), new(9.30f, -0.2f),
        new(9.75f, 1.0f), new(9.35f, 2.2f), new(9.20f, 3.0f), new(9.00f, 4.0f), new(9.25f, 5.0f), new(8.60f, 5.8f),
        new(8.20f, 6.6f), new(8.55f, 7.4f), new(8.10f, 8.1f), new(8.40f, 8.7f)
    };

    // 立在地上的家具才变白。墙上的搁板、吧台顶上的高架、灯、纸箱垛、能钻进去躲的箱子都不在这里。
    private static readonly string[] Furniture =
    {
        "ReadyTable", "BigTable", "stoel_thick", "chair_v2", "kruk_round", "GameObject (3)", "GameObject (4)", "MenuTable",
        "new_bar", "Fust", "beercrate", "tree", "ChefBlocker", "gift1", "gift2"
    };
    // 整个都在这个高度以上的零件算高架，不变白。老鼠站得上去的家具最高是高脚桌 1.54 米。
    private const float ShelfY = 1.9f;
    // 原版 Ignore Raycast 层。厨师伸手的射线不带层遮罩，默认不打这一层；厨师和老鼠的身体都和它碰撞（练习副本里读过碰撞矩阵）。
    private const int TwinLayer = 2;
    private const float StripWidth = .10f, StripY = .006f;
    private static readonly Color White = new(1f, 1f, 1f, .38f);
    private static readonly Color Glow = new(1f, .78f, .30f);
    private static readonly int Emissive = Shader.PropertyToID("_EmissiveColor");
    private static readonly int BaseMap = Shader.PropertyToID("_BaseColorMap");
    private const string NoDecals = "_DISABLE_DECALS";
    // HDRP 里不透明、收贴花的材质用的队列号。
    private const int DecalQueue = 2225;

    // 白模：一层灰白的贴花盖住白的那半，地板、墙、柱子、窗帘、灯和摆件的贴图颜色都没了，光影还在。
    // 原版的贴花和所有渲染器只用第 1 个渲染层。这里另用第 7 层，只有点名的布景收得到，玩家、物品、任务机关不沾。
    internal const int ClayLayer = 6;
    // 会走动、能拿起的东西改用的空层。白模不收它，毒液和弹孔也照旧印不上去。
    internal const int LooseLayer = 7;
    private const int MaskSize = 1024;
    private static readonly Rect MaskArea = Rect.MinMaxRect(-6.2f, -11.2f, 16.2f, 9.2f);
    // 白模盖到墙心：墙朝里的那面盖得到，墙另一面的房间不沾。北厅比大堂往西多出一块。
    private const float ClaySouth = -11f, ClayNorth = 8.9f, ClayEast = 15.9f, AnnexSouth = 3.1f;
    private static float ClayWest(float z) => z > AnnexSouth ? -5.9f : 2.05f;
    // 从地板面下 6 厘米盖到天花板上面（天花板 4.4 米）。地板下的夹层不盖。
    private const float ClayMiddle = 2.32f, ClayDepth = 4.76f;
    private static readonly Color Clay = new(.74f, .74f, .72f, 1f);
    // 灯照不到的地方原本近乎全黑，白模自己再发一点光把它垫成中灰。待试玩。
    private const float ClayLift = .06f;
    // 联网物件里只有壁炉算大件：烟囱高 5.98 米，其次是酒头 1.05 米、保险柜和电话 0.52 米（练习副本里量的）。
    private const float BigBody = 2f;
    // 发光的边沿着裂缝一格一格走，每格横移不超过 4 厘米，离裂缝线最多差 2 厘米，和遮罩一个像素差不多。
    private const float LiftStep = .04f;

    private sealed class Piece
    {
        internal bool East, White;
        internal Collider[] Solid, Twins;
        // 压在台面上的薄餐具：餐垫、盘子、刀叉。一直是实的，只让从这张白桌底下跳上来的老鼠连桌面一起穿。
        internal Collider[] Ware;
        internal (MeshRenderer Paint, Material[] Painted, Material[] Blank)[] Looks;
    }

    private static readonly List<Piece> Pieces = new();
    private static readonly Dictionary<Collider, Piece> Owners = new();
    // 本机这只鼠此刻能穿的薄餐具。
    private static readonly List<Collider> Passing = new();
    private static CharacterController _passer;
    // 餐垫连盘子刀叉高 4 厘米（练习副本里量的）。比这高的杯子、调味瓶从哪都不能穿。
    private const float ThinWare = .08f;
    private static readonly Dictionary<Material, Material> Blanks = new();
    private static readonly List<(Transform Item, Vector3 Position, Vector3 Scale)> Stretched = new();
    private static readonly Dictionary<RatController, PickUpInteractable> Mouths = new();
    private static readonly Vector3[] Sides = { Vector3.left, Vector3.right, Vector3.forward, Vector3.back };
    private static readonly List<(Renderer Paint, uint Layers, Material[] Looks)> Clayed = new();
    private static readonly List<Object> ClayParts = new();
    private static readonly List<(Renderer Paint, uint Layers)> Loose = new();
    private static readonly Dictionary<Material, int> Marked = new();
    // 0 是东半边白时用的那套投影，1 是西半边白时用的。
    private static readonly GameObject[] ClayHalves = new GameObject[2];
    private static GameObject _root;
    private static Driver _driver;
    private static Material _glow;
    private static Mesh _strips;
    private static MeshRenderer _frame;
    private static int _half = -1;
    // 本机控制的那只鼠和它脚下踩着的替身。
    private static Collider _perch;
    private static CharacterController _percher;
    private static FMOD.Studio.EventInstance _rumble;
    private static bool _warned;
    private static float _scan;
#if RATLAB_PRACTICE
    private static double _clock;
    private static bool _held;
    // 练习房自己走表。自检把表拨到指定时刻，hold 为真时表停住，只听它的。
    internal static void Seek(double time, bool hold)
    {
        _clock = time;
        _held = hold;
    }
#endif

    internal static bool Active => _root && _root.activeSelf;
    // 对调过偶数次东半边白，奇数次西半边白。
    internal static bool EastWhite => (_half & 1) == 0;
    internal static int Half => _half;
    internal static bool Warned => _warned;
    internal static bool Rumbling => _rumble.isValid();
    internal static int Count(bool east) => Pieces.Count(piece => piece.East == east);
    internal static float CrackX(float z)
    {
        for (int i = 1; i < Crack.Length; i++)
            if (z <= Crack[i].y)
                return Mathf.Lerp(Crack[i - 1].x, Crack[i].x, Mathf.InverseLerp(Crack[i - 1].y, Crack[i].y, z));
        return Crack[^1].x;
    }

    // 大堂连北厅，加菜单柜那一角。厨房、办公室、储藏室、厕所不参加。
    private static bool InRoom(Vector3 p) => p.z > -10.9f && p.z < 8.7f && p.x < 15.7f && (p.x > 2.15f || p.x > -5.8f && p.z > 3.15f);

    internal static void Select(NativeReorder.Plan plan)
    {
        // 不挪原件。拉高的三张凳子和一把椅子等原版按主题布好场再动，见 Build。
    }

    internal static void Build(NativeReorder.Plan plan)
    {
        Reset();
        _root = new GameObject(RootName);
        try
        {
            Stretch(plan);
            Physics.SyncTransforms();
            // 白模先铺，家具后收：家具记下的「上色」材质就是铺过之后的那份，还原时家具先退、白模后退，退回原版。
            BuildClay(plan);
            MarkLoose();
            Collect(plan);
            if (Count(true) == 0 || Count(false) == 0)
                throw new InvalidOperationException("The unfinished diner needs furniture on both sides of the crack.");
            BuildCrack(plan);
            _driver = _root.AddComponent<Driver>();
            Tick(true);
            Debug.Log($"[RatLab.Rooms] Unfinished Diner ready. West={Count(false)}, east={Count(true)}, half={_half}.");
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
        for (int i = 1; i < Crack.Length; i++)
            plan.Line(new Vector3(Crack[i - 1].x, 0, Crack[i - 1].y), new Vector3(Crack[i].x, 0, Crack[i].y), .14f);
    }

    internal static void Reset()
    {
        _driver = null;
        foreach (var piece in Pieces)
        {
            for (int i = 0; i < piece.Solid.Length; i++)
            {
                if (piece.Solid[i])
                    piece.Solid[i].enabled = true;
                if (piece.Twins[i])
                    Object.Destroy(piece.Twins[i].gameObject);
            }
            foreach (var look in piece.Looks)
                if (look.Paint)
                    look.Paint.sharedMaterials = look.Painted;
        }
        Pieces.Clear();
        Owners.Clear();
        foreach (var ware in Passing)
            if (ware && _passer)
                Physics.IgnoreCollision(_passer, ware, false);
        Passing.Clear();
        _passer = null;
        foreach (var blank in Blanks.Values)
            Object.Destroy(blank);
        Blanks.Clear();
        Object.Destroy(_glow);
        Object.Destroy(_strips);
        _glow = null;
        _strips = null;
        foreach (var (paint, layers, looks) in Clayed)
        {
            if (!paint)
                continue;
            paint.renderingLayerMask = layers;
            paint.sharedMaterials = looks;
        }
        Clayed.Clear();
        foreach (var (paint, layers) in Loose)
            if (paint)
                paint.renderingLayerMask = layers;
        Loose.Clear();
        foreach (var (look, queue) in Marked)
        {
            look.EnableKeyword(NoDecals);
            look.renderQueue = queue;
        }
        Marked.Clear();
        foreach (var part in ClayParts)
            Object.Destroy(part);
        ClayParts.Clear();
        ClayHalves[0] = ClayHalves[1] = null;
        for (int i = Stretched.Count - 1; i >= 0; i--)
        {
            var (item, position, scale) = Stretched[i];
            if (!item)
                continue;
            item.localScale = scale;
            item.position = position;
        }
        Stretched.Clear();
        Mouths.Clear();
        Hush();
        _perch = null;
        _percher = null;
        if (_frame)
            _frame.enabled = true;
        _frame = null;
        if (_root)
        {
            _root.SetActive(false);
            Object.Destroy(_root);
        }
        _root = null;
        _half = -1;
        _warned = false;
        _scan = 0;
#if RATLAB_PRACTICE
        _clock = 0;
        _held = false;
#endif
    }

    // 《你好邻居》式的歪：只拉高度，占地和过道不变。最高的落脚点 1.80 米，低于原版 2 米的摔晕线。
    private static void Stretch(NativeReorder.Plan plan)
    {
        // 原件按名字加位置找。根物体的原点不一定在家具上，位置看它的第一个渲染器。
        Transform Find(string name, float x, float z)
        {
            var found = plan.Roots.FirstOrDefault(o => o && o.name == name && o.activeInHierarchy &&
                o.GetComponentInChildren<MeshRenderer>() is { } paint &&
                Mathf.Abs(paint.bounds.center.x - x) < .4f && Mathf.Abs(paint.bounds.center.z - z) < .4f);
            return found ? found.transform : throw new InvalidOperationException($"Missing {name} for the unfinished diner.");
        }
        // 吧台前三张高凳拉成阶梯。原版凳面 1.11 米。每级 0.6 米左右：练习房实跳过 0.706 米的一级。
        Raise(Find("kruk_round (4)", 6.96f, -5.32f), new Vector2(6.96f, -5.32f), .60f);
        Raise(Find("kruk_round (3)", 6.96f, -6.59f), new Vector2(6.96f, -6.22f), 1.20f);
        Raise(Find("kruk_round", 6.89f, -9.21f), new Vector2(6.96f, -7.12f), 1.78f);
        // 东南四人桌南边那把椅子当瞭望台。上法：旁边的普通椅子 → 桌面 1.13 → 座面 1.80。
        // 选这把是因为它的靠背和座面是同一个网格。靠背单独歪着装的那种椅子，拉高后碰撞体会被原版拒绝。
        var chair = Find("stoel_thick (14)", 14.80f, -3.75f);
        var legs = chair.Find("Cube.591");
        if (!legs || !chair.TryGetComponent<MeshCollider>(out var seat) ||
            !seat.Raycast(new Ray(legs.GetComponent<Renderer>().bounds.center + Vector3.up * 2f, Vector3.down), out var sit, 3f))
            throw new InvalidOperationException("Missing the lookout chair's seat.");
        Raise(chair, new Vector2(chair.position.x, chair.position.z), 1.80f, sit.point.y);

        // 南门门框歪 4 度。只换外观：原门框关掉渲染器，碰撞不动，门照常开关。
        // 不用 forceRenderingOff，原版的遮挡剔除每帧都会改写它。
        var door = Find("WorkingDoor", 9f, -10.983f).Find("doorframe");
        if (!door || !door.TryGetComponent<MeshFilter>(out var shape) || !door.TryGetComponent(out _frame))
            throw new InvalidOperationException("Missing the south door frame.");
        var crooked = new GameObject(FrameName);
        crooked.transform.SetParent(_root.transform, false);
        crooked.transform.SetPositionAndRotation(door.position, door.rotation);
        crooked.transform.localScale = door.lossyScale;
        crooked.AddComponent<MeshFilter>().sharedMesh = shape.sharedMesh;
        crooked.AddComponent<MeshRenderer>().sharedMaterials = _frame.sharedMaterials;
        crooked.transform.RotateAround(new Vector3(door.position.x, 0, door.position.z), Vector3.forward, 4f);
        _frame.enabled = false;
    }

    // 沿物件自己朝上的那根轴拉伸，再把底面放回原来的高度。foothold 是老鼠落脚处现在的高度，拉完正好在 top；不给就取物件的最高处。
    private static void Raise(Transform item, Vector2 spot, float top, float? foothold = null)
    {
        static Bounds Box(Transform part)
        {
            var parts = part.GetComponentsInChildren<Collider>();
            var box = parts[0].bounds;
            foreach (var one in parts)
                box.Encapsulate(one.bounds);
            return box;
        }
        Stretched.Add((item, item.position, item.localScale));
        float floor = Box(item).min.y;
        float factor = (top - floor) / ((foothold ?? Box(item).max.y) - floor);
        var up = item.InverseTransformDirection(Vector3.up);
        int axis = Mathf.Abs(up.x) > Mathf.Abs(up.y) ? (Mathf.Abs(up.x) > Mathf.Abs(up.z) ? 0 : 2) :
            Mathf.Abs(up.y) > Mathf.Abs(up.z) ? 1 : 2;
        var scale = item.localScale;
        scale[axis] *= factor;
        item.localScale = scale;
        Physics.SyncTransforms();
        item.position = new Vector3(spot.x, item.position.y + floor - Box(item).min.y, spot.y);
        Physics.SyncTransforms();
    }

    private static void Collect(NativeReorder.Plan plan)
    {
        // 高桌的杯子、餐桌的盘子刀叉和菜单柜的调味瓶都挂在家具组下。保留原碰撞和布景材质，
        // 否则从侧面穿进杯里时，Perch 会把杯底当成桌面，重新启用整圈杯壁的碰撞。
        static bool Scenery(Component part) => !part.GetComponentInParent<NetworkObject>() &&
            !part.GetComponentInParent<Interactable>() && !part.GetComponentInParent<Rigidbody>();
        static bool Tableware(Component part)
        {
            for (var t = part.transform; t; t = t.parent)
                if (t.name.StartsWith("bierglas", StringComparison.Ordinal) ||
                    t.name.StartsWith("PlacematWithCutlery", StringComparison.Ordinal) || t.name == "pepermolen_new")
                    return true;
            return false;
        }
        static bool FurniturePart(Component part) => Scenery(part) && !Tableware(part);

        // 压扁成一张纸的贴片（菜单上的字）缩放有一轴是 0，挂不了替身，也挡不住谁。
        static bool Ghostable(Collider part) => part.enabled && !part.isTrigger && part.gameObject.layer == 0 &&
            part is MeshCollider or BoxCollider && part.bounds.min.y <= ShelfY && FurniturePart(part) &&
            part.transform.lossyScale is { x: not 0, y: not 0, z: not 0 };
        foreach (var root in plan.Roots)
        {
            if (!root || !root.activeInHierarchy)
                continue;
            // 两个主题各有一组只在自己主题里出现的家具，挂在主题组下面。
            var items = root.name is "ActiveForHolidays" or "InactiveForHolidays"
                ? root.transform.Cast<Transform>().Where(child => child.gameObject.activeInHierarchy)
                : new[] { root.transform };
            foreach (var item in items)
            {
                if (!Furniture.Any(prefix => item.name.StartsWith(prefix, StringComparison.Ordinal)))
                    continue;
                // 吧台背柜底座和通往厨房的鼠洞共用网格。保留原碰撞和不透明材质，和墙面一样用贴花变灰白。
                var tunnel = item.name == "new_bar" ? item.Find("Plane.154/Plane.155") : null;
                var solid = item.GetComponentsInChildren<Collider>()
                    .Where(part => part.transform != tunnel && Ghostable(part)).ToArray();
                if (solid.Length == 0)
                    continue;
                var box = solid[0].bounds;
                foreach (var part in solid)
                    box.Encapsulate(part.bounds);
                if (!InRoom(box.center))
                    continue;
                var piece = new Piece
                {
                    // 压在缝上的桌子整张算一边，看它的中心。
                    East = box.center.x > CrackX(box.center.z),
                    Ware = item.GetComponentsInChildren<Collider>().Where(part => part.enabled && !part.isTrigger &&
                        Scenery(part) && Tableware(part) && part.bounds.size.y <= ThinWare).ToArray(),
                    Solid = solid,
                    Twins = solid.Select(Twin).ToArray(),
                    Looks = item.GetComponentsInChildren<MeshRenderer>()
                        .Where(paint => paint.transform != tunnel && paint.enabled && paint.bounds.min.y <= ShelfY &&
                            FurniturePart(paint) && paint.sharedMaterials.All(m => m && m.shader.name == "HDRP/Lit"))
                        .Select(paint => (paint, paint.sharedMaterials, paint.sharedMaterials.Select(Blank).ToArray())).ToArray()
                };
                Pieces.Add(piece);
                foreach (var twin in piece.Twins)
                    Owners[twin] = piece;
            }
        }
    }

    // 替身和原碰撞体同形同位，放在不挡射线的层，平时关着。变白时开替身、关原件，原件的层不改。
    private static Collider Twin(Collider source)
    {
        var twin = new GameObject(TwinName) { layer = TwinLayer };
        twin.transform.SetParent(source.transform, false);
        Collider copy;
        if (source is MeshCollider mesh)
        {
            var same = twin.AddComponent<MeshCollider>();
            same.cookingOptions = mesh.cookingOptions;
            same.convex = mesh.convex;
            same.sharedMesh = mesh.sharedMesh;
            copy = same;
        }
        else
        {
            var box = (BoxCollider)source;
            var same = twin.AddComponent<BoxCollider>();
            same.center = box.center;
            same.size = box.size;
            copy = same;
        }
        copy.sharedMaterial = source.sharedMaterial;
        twin.SetActive(false);
        return copy;
    }

    // 白模：原材质的半透明副本，去掉贴图，刷成白色，带一点自发光，暗处也认得出。
    private static Material Blank(Material painted)
    {
        if (Blanks.TryGetValue(painted, out var blank))
            return blank;
        blank = FadedLit.Copy(painted);
        blank.name = "RatLab · " + painted.name;
        blank.SetTexture(BaseMap, null);
        blank.SetColor(FadedLit.Tint, White);
        blank.SetColor(Emissive, new Color(.22f, .22f, .22f));
        return Blanks[painted] = blank;
    }

    // 地上的缝是一串贴地的发光窄条，没有碰撞。压着缝的桌子，桌面上也顺着画一道。
    private static void BuildCrack(NativeReorder.Plan plan)
    {
        var points = new List<Vector3>();
        var corners = new List<int>();
        void Strip(Vector3 a, Vector3 b)
        {
            var along = (b - a).normalized;
            var side = new Vector3(along.z, 0, -along.x) * (StripWidth * .5f);
            int first = points.Count;
            points.AddRange(new[] { a - side, b - side, b + side, a + side });
            corners.AddRange(new[] { first, first + 1, first + 2, first, first + 2, first + 3 });
        }
        var tops = Pieces.SelectMany(piece => piece.Solid)
            .Where(part => part.name is "table_rectangular (3)" or "table_round").ToArray();
        for (int i = 1; i < Crack.Length; i++)
        {
            Vector3 a = new(Crack[i - 1].x, StripY, Crack[i - 1].y), b = new(Crack[i].x, StripY, Crack[i].y);
            Strip(a, b);
            int steps = Mathf.CeilToInt(Vector3.Distance(a, b) / .08f);
            Vector3? last = null;
            for (int step = 0; step <= steps; step++)
            {
                var over = Vector3.Lerp(a, b, step / (float)steps) + Vector3.up * 3f;
                Vector3? here = null;
                foreach (var top in tops)
                    if (top.Raycast(new Ray(over, Vector3.down), out var hit, 3f))
                        here = hit.point + Vector3.up * StripY;
                if (last.HasValue && here.HasValue)
                    Strip(last.Value, here.Value);
                last = here;
            }
        }
        _strips = new Mesh { name = CrackName, hideFlags = HideFlags.DontSave };
        _strips.SetVertices(points);
        _strips.SetNormals(points.Select(_ => Vector3.up).ToArray());
        _strips.SetTriangles(corners, 0);
        _strips.RecalculateBounds();
        var source = Pieces.SelectMany(piece => piece.Looks).First().Painted[0];
        _glow = new Material(source) { name = CrackName };
        _glow.SetTexture(BaseMap, null);
        _glow.SetColor(FadedLit.Tint, Glow);
        var crack = new GameObject(CrackName);
        crack.transform.SetParent(_root.transform, false);
        crack.AddComponent<MeshFilter>().sharedMesh = _strips;
        var paint = crack.AddComponent<MeshRenderer>();
        paint.sharedMaterial = _glow;
        paint.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        Shine(1f);
    }

    private static void Shine(float level) => _glow.SetColor(Emissive, Glow * level);

    private static void BuildClay(NativeReorder.Plan plan)
    {
        // 原版毒液、弹孔用的贴花着色器，不带新着色器。
        var decal = Shader.Find("HDRP/Decal");
        var lift = Dress(new Material(decal), null);
        float bandWest = Crack.Min(point => point.x) - .05f, bandEast = Crack.Max(point => point.x) + .05f;
        var cuts = new List<float> { ClaySouth };
        for (int i = 1; i < Crack.Length; i++)
        {
            int steps = Mathf.CeilToInt(Mathf.Abs(Crack[i].x - Crack[i - 1].x) / LiftStep);
            for (int step = 1; step <= steps; step++)
                cuts.Add(Mathf.Lerp(Crack[i - 1].y, Crack[i].y, (float)step / steps));
        }
        cuts[^1] = ClayNorth;
        for (int half = 0; half < 2; half++)
        {
            bool east = half == 0;
            var holder = new GameObject(ClayName);
            holder.SetActive(false);
            holder.transform.SetParent(_root.transform, false);
            Project(holder.transform, Dress(new Material(decal), Mask(east)), MaskArea.xMin, MaskArea.xMax, MaskArea.yMin, MaskArea.yMax);
            // 游戏里的贴花自发光不认贴图，只认投影盒。离裂缝远的地方用大盒子，裂缝来回摆的那一带切成横条，每条一头顶在裂缝上。
            if (east)
                Project(holder.transform, lift, bandEast, ClayEast, ClaySouth, ClayNorth);
            else
            {
                Project(holder.transform, lift, ClayWest(ClaySouth), bandWest, ClaySouth, AnnexSouth);
                Project(holder.transform, lift, ClayWest(ClayNorth), bandWest, AnnexSouth, ClayNorth);
            }
            for (int i = 1; i < cuts.Count; i++)
            {
                float crack = CrackX((cuts[i - 1] + cuts[i]) * .5f);
                Project(holder.transform, lift, east ? crack : bandWest, east ? bandEast : crack, cuts[i - 1], cuts[i]);
            }
            ClayHalves[half] = holder;
        }

        // 只有布景收白模这一层：墙、地、天花、柱子、窗帘、灯、摆件。能躲的箱子和纸箱垛也算摆件。玩家、物品、任务机关、门、鼠窝口保持原色，在灰白里一眼找得到。
        var room = new Bounds(new Vector3(MaskArea.center.x, ClayMiddle, MaskArea.center.y), new Vector3(MaskArea.width, ClayDepth, MaskArea.height));
        var open = new Dictionary<Material, Material>();
        // 壁炉这样的大件是例外：炉身和烟囱照样变灰，手碰的柴火归 Interactable 管，还是原色。
        var big = new Dictionary<NetworkObject, bool>();
        bool Small(NetworkObject item)
        {
            if (!big.TryGetValue(item, out bool large))
                big[item] = large = item.GetComponentsInChildren<MeshRenderer>().Any(part => part.bounds.size.y > BigBody);
            return !large;
        }
        foreach (var paint in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
        {
            // 能躲的箱子自己是个联网的机关，单独放行。
            bool hideout = paint.GetComponentInParent<RatEnterable>() || paint.GetComponentInParent<HideInObject>();
            if (paint is not (MeshRenderer or SkinnedMeshRenderer) || paint.gameObject.scene != plan.Scene ||
                paint.gameObject.layer != 0 || !paint.bounds.Intersects(room) ||
                !hideout && (paint.GetComponentInParent<NetworkObject>() is { } item && Small(item) || paint.GetComponentInParent<Interactable>()) ||
                paint.GetComponentInParent<Rigidbody>() || paint.GetComponentInParent<PlayerController>() ||
                paint.transform.root.name.StartsWith("TeleportTube", StringComparison.Ordinal))
                continue;
            var looks = paint.sharedMaterials;
            Clayed.Add((paint, paint.renderingLayerMask, looks));
            paint.renderingLayerMask |= 1u << ClayLayer;
            // 原版天花板和房梁的材质关了贴花。换一份打开的，别的不动。
            if (!looks.Any(Shut))
                continue;
            paint.sharedMaterials = looks.Select(look =>
            {
                if (!Shut(look))
                    return look;
                if (!open.TryGetValue(look, out var copy))
                {
                    open[look] = copy = new Material(look) { name = "RatLab · " + look.name };
                    copy.SetFloat("_SupportDecals", 1f);
                    HDMaterial.ValidateMaterial(copy);
                    ClayParts.Add(copy);
                }
                return copy;
            }).ToArray();
        }
    }

    private static bool Shut(Material look) => look && look.shader.name == "HDRP/Lit" && look.IsKeywordEnabled(NoDecals);

    // 垫光照不照一个点，认的是那里留下的渲染层记号。关了贴花的材质不留记号，读到的是它身后地板的，
    // 暗处就和地板垫得一样亮：老鼠只剩眼睛，鼠夹和平底锅整个不见。这里让它们也留记号。
    // 材质和预制体都是共用的，改一次，复活的、附身的和后来刷出的都管到。玻璃是半透明的，不受影响。
    private static void MarkLoose()
    {
        static bool Blank(Material look) => look && look.renderQueue < (int)UnityEngine.Rendering.RenderQueue.GeometryLast && look.IsKeywordEnabled(NoDecals);
        foreach (var paint in Resources.FindObjectsOfTypeAll<Renderer>())
        {
            bool prefab = !paint.gameObject.scene.IsValid();
            if ((paint.renderingLayerMask & 1u << ClayLayer) != 0 || !prefab && !paint.GetComponentInParent<NetworkObject>(true) ||
                !paint.sharedMaterials.Any(Blank))
                continue;
            Loose.Add((paint, paint.renderingLayerMask));
            paint.renderingLayerMask = 1u << LooseLayer;
            foreach (var look in paint.sharedMaterials.Where(Blank))
                Marked[look] = look.renderQueue;
        }
        foreach (var fur in PrefabManager.instance.RatObject.GetComponentInChildren<RatAnimation>(true).RatMaterials)
            Marked[fur] = fur.renderQueue;
        foreach (var (look, queue) in Marked)
        {
            look.DisableKeyword(NoDecals);
            // 收贴花的材质另排一队，先画一遍只留记号。毛皮要镂空，本来就排在更后的队里，也会先画。
            look.renderQueue = Mathf.Max(queue, DecalQueue);
        }
    }

    // 有遮罩的那份盖颜色：只改底色、金属度和光滑度，不动法线，木纹砖缝的凹凸还看得出形状。没遮罩的那份只发光。
    // 排在毒液、弹孔之前画，它们照样盖在上面。
    private static Material Dress(Material clay, Texture2D mask)
    {
        clay.name = ClayName;
        ClayParts.Add(clay);
        if (mask)
            ClayParts.Add(mask);
        clay.SetTexture(BaseMap, mask);
        clay.SetColor(FadedLit.Tint, Clay);
        float colour = mask ? 1f : 0f;
        foreach (var (name, value) in new[]
                 {
                     ("_AffectAlbedo", colour), ("_AffectMetal", colour), ("_AffectSmoothness", colour), ("_AffectNormal", 0f),
                     ("_AffectAO", 0f), ("_AffectEmission", 1f - colour), ("_Smoothness", .12f), ("_Metallic", 0f), ("_DecalBlend", 1f),
                     ("_MaskBlendSrc", 0f), ("_NormalBlendSrc", 0f), ("_DrawOrder", -50f), ("_UseEmissiveIntensity", 0f)
                 })
            clay.SetFloat(name, value);
        HDMaterial.ValidateMaterial(clay);
        clay.SetColor(Emissive, Clay * ClayLift);
        return clay;
    }

    // 朝下投的一个盒子。贴花是按体积盖的，盒子里朝哪边的面都盖得到，天花板也算。
    private static void Project(Transform holder, Material look, float west, float east, float south, float north)
    {
        var one = new GameObject(ClayName);
        one.transform.SetParent(holder, false);
        one.transform.SetPositionAndRotation(new Vector3((west + east) * .5f, ClayMiddle, (south + north) * .5f), Quaternion.Euler(90f, 0f, 0f));
        var decal = one.AddComponent<DecalProjector>();
        decal.material = look;
        decal.pivot = Vector3.zero;
        decal.size = new Vector3(east - west, north - south, ClayDepth);
        // 不按朝向淡出，墙和天花板跟地板一样盖满。
        decal.startAngleFade = 180f;
        decal.endAngleFade = 180f;
        decal.decalLayerMask = (DecalLayers)(1u << ClayLayer);
    }

    // 遮罩按裂缝画：白的那半不透明，另一半透明。
    private static Texture2D Mask(bool east)
    {
        var mask = new Texture2D(MaskSize, MaskSize, TextureFormat.RGBA32, false)
        {
            name = ClayName,
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear
        };
        var pixels = new Color32[MaskSize * MaskSize];
        for (int row = 0; row < MaskSize; row++)
        {
            float z = MaskArea.yMin + (row + .5f) / MaskSize * MaskArea.height;
            float crack = CrackX(z), west = ClayWest(z);
            for (int column = 0; column < MaskSize; column++)
            {
                float x = MaskArea.xMin + (column + .5f) / MaskSize * MaskArea.width;
                bool white = z > ClaySouth && z < ClayNorth && x < ClayEast && x > west && x > crack == east;
                pixels[row * MaskSize + column] = new Color32(255, 255, 255, white ? (byte)255 : (byte)0);
            }
        }
        mask.SetPixels32(pixels);
        mask.Apply(false, true);
        return mask;
    }

    // 各端都从房主的时钟算对调过几次，迟到或卡了一下，下一帧直接对上，不发消息。
    private static void Tick(bool initial)
    {
#if RATLAB_PRACTICE
        if (!initial && !_held)
            _clock += Time.deltaTime;
        double now = _clock;
#else
        var net = NetworkManager.Singleton;
        if (!net || !net.IsListening || net.ShutdownInProgress)
            return;
        double now = net.ServerTime.Time;
#endif
        int half = HalfAt(now);
        float left = (float)(Swap(half) - now);
        if (half != _half)
        {
            _half = half;
            _warned = false;
            _scan = 0;
            Shine(1f);
            Hush();
            ClayHalves[0].SetActive(EastWhite);
            ClayHalves[1].SetActive(!EastWhite);
        }
        Repaint();
        if (left <= Warning)
        {
            if (!_warned && !initial)
                Rumble();
            _warned = true;
            // 关了闪光设置的人只听声，缝不闪。
            var settings = SettingsScreen.instance ? SettingsScreen.instance.SharedGameSettings : null;
            if (settings != null && settings.ThunderEnabled)
                Shine(2.5f + 1.5f * Mathf.Sin(2f * Mathf.PI * 1.5f * (Warning - left)));
        }
        Pair();
    }

    // 第 n 次对调的时刻。每 25 秒一段，段内的时刻由段号打乱，相邻两次隔 18～32 秒。
    // 只由房主时钟算出，和血月打雷共用同一个打乱办法，各端自己算，结果一样。
    internal static double Swap(long n) => n * Cycle + MinHalf + Spread * StormClock.Unit(n);

    // 到这一刻为止对调过几次。
    internal static int HalfAt(double time)
    {
        long slot = (long)Math.Floor((time - MinHalf) / Cycle);
        return slot < 0 ? 0 : (int)slot + (time >= Swap(slot) ? 1 : 0);
    }

    // 预告用原版书柜挪动的声音，意思正好是家具要动了。在裂缝中段放三维声，前厅都听得到，隔着墙的后厨只听个响。对调那一刻停。
    private static void Rumble()
    {
        var shelf = Object.FindAnyObjectByType<BookInteractable>(FindObjectsInactive.Include);
        if (!shelf || !shelf.BookcaseMovingSound)
            return;
        var middle = Crack[Crack.Length / 2];
        var at = new Vector3(middle.x, 1f, middle.y);
        _rumble = FMODUnity.RuntimeManager.CreateInstance(shelf.BookcaseMovingSound.EventReference);
        _rumble.set3DAttributes(FMODUnity.RuntimeUtils.To3DAttributes(at));
        _rumble.setParameterByName("Occlusion", SoundOcclusionManager.GetOcclusion(at).Occlusion);
        _rumble.start();
    }

    private static void Hush()
    {
        if (!_rumble.isValid())
            return;
        _rumble.stop(FMOD.Studio.STOP_MODE.ALLOWFADEOUT);
        _rumble.release();
        _rumble.clearHandle();
    }

    // 该变白的马上变白。该变实的，里面还有老鼠就先留着白，等它走出来再变：
    // 不推人、不卡人，躲在里面也不会因为家具变实就让厨师够不着。
    private static void Repaint()
    {
        CharacterController[] rats = null;
        foreach (var piece in Pieces)
        {
            bool white = piece.East == EastWhite;
            if (piece.White == white)
                continue;
            if (!white)
            {
                rats ??= Rats();
                if (rats.Any(rat => Inside(piece, rat)))
                    continue;
            }
            for (int i = 0; i < piece.Solid.Length; i++)
            {
                if (!piece.Solid[i] || !piece.Twins[i])
                    continue;
                piece.Twins[i].gameObject.SetActive(white);
                piece.Solid[i].enabled = !white;
            }
            foreach (var look in piece.Looks)
                if (look.Paint)
                    look.Paint.sharedMaterials = white ? look.Blank : look.Painted;
            piece.White = white;
            _scan = 0;
        }
    }

    // 活着的鼠才算。鼠尸的碰撞体还开着（练习副本里量的），躺在白家具里不该拦着它变实。
    private static CharacterController[] Rats() => Object.FindObjectsByType<RatController>(FindObjectsSortMode.None)
        .Where(rat => rat.RatStateVar.Value != RatController.RatState.Dead)
        .Select(rat => rat.CharacterController).Where(body => body).ToArray();

    // 老鼠对白家具的替身不碰撞。替身一关一开、老鼠进笼出笼都可能丢掉这层关系，所以有家具变色时马上补，平时每秒补一遍。
    private static void Pair()
    {
        _scan -= Time.deltaTime;
        if (_scan > 0)
            return;
        _scan = 1f;
        foreach (var rat in Rats())
            foreach (var piece in Pieces)
                if (piece.White)
                    foreach (var twin in piece.Twins)
                        if (twin && !(twin == _perch && rat == _percher))
                            Physics.IgnoreCollision(rat, twin, true);
    }

    // 白家具从侧面和底下能穿，从上面能站。脚下是哪个替身，就恢复本机这只鼠和它的碰撞，离开了再忽略。
    // 原版落地只看 CharacterController.Move 的结果，不另打射线，所以替身留在 Ignore Raycast 层，厨师伸手的射线照样穿得进去。
    private static void Perch()
    {
        var rat = GameManager.instance.GetControlledPlayerController() as RatController;
        var body = rat ? rat.CharacterController : null;
        Pass(body && body.enabled ? body : null);
        Collider under = null;
        if (body && body.enabled)
        {
            // 踩着真地面走进来的是从侧面来的，不算：高脚桌贴地的底盘只有几毫米高，踩上去就会被桌腿挡住。
            // 往上跳和踩着别的东西时，脚底要高过台面才算，人还在板里不被顶住。
            // 落下来和已经站在上面时往上让 5 厘米，脚底陷进去一点也接得住。
            bool walking = body.isGrounded && !(_perch && body == _percher);
            var feet = new Vector3(body.bounds.center.x, body.bounds.min.y + Toe, body.bounds.center.z);
            if (!walking || !Physics.Raycast(feet, Vector3.down, Toe + Sink, 1, QueryTriggerInteraction.Ignore))
                under = Under(body, body.velocity.y > .1f || walking ? Toe : Sink);
        }
        if (under == _perch && body == _percher)
            return;
        if (_perch && _percher)
            Physics.IgnoreCollision(_percher, _perch, true);
        if (under)
            Physics.IgnoreCollision(body, under, false);
        (_perch, _percher) = (under, under ? body : null);
    }

    // 餐垫、盘子和刀叉压在桌面上，一直是实的。老鼠在一张白桌底下时，本机这只鼠连它们一起穿，
    // 跳上来才不会被盘子顶回去；钻出来以后，等身子离开它们再恢复碰撞，不会被夹住。
    // 从桌面上或侧面过来的照旧被挡。杯子、调味瓶这些高的不在这里，从哪都钻不进去。
    private static void Pass(CharacterController body)
    {
        Piece above = null;
        if (body)
        {
            // 从脚底往上找头顶的台面：头已经进了板里、脚还在板下的那几步也算在桌底下。
            var box = body.bounds;
            var feet = new Vector3(box.center.x, box.min.y + Toe, box.center.z);
            if (Physics.Raycast(feet, Vector3.up, out var top, 3f, 1 << TwinLayer, QueryTriggerInteraction.Ignore))
                Owners.TryGetValue(top.collider, out above);
        }
        if (body != _passer)
        {
            foreach (var ware in Passing)
                if (ware && _passer)
                    Physics.IgnoreCollision(_passer, ware, false);
            Passing.Clear();
            _passer = body;
        }
        if (!body)
            return;
        for (int i = Passing.Count - 1; i >= 0; i--)
        {
            var ware = Passing[i];
            if (ware && (above != null && Array.IndexOf(above.Ware, ware) >= 0 || ware.bounds.Intersects(body.bounds)))
                continue;
            if (ware)
                Physics.IgnoreCollision(body, ware, false);
            Passing.RemoveAt(i);
        }
        if (above == null)
            return;
        foreach (var ware in above.Ware)
            if (ware && !Passing.Contains(ware))
            {
                Physics.IgnoreCollision(body, ware, true);
                Passing.Add(ware);
            }
    }

    // 原版老鼠站着时脚底离台面 0.01 米（练习副本里量的）。
    private const float Toe = .005f, Sink = .05f;

    // 从脚底往上 lift 处往下打一小段，只打替身那层。往下看 0.3 米，落得快也来得及。
    private static Collider Under(CharacterController body, float lift)
    {
        var box = body.bounds;
        var from = new Vector3(box.center.x, box.min.y + lift, box.center.z);
        return Physics.Raycast(from, Vector3.down, out var hit, lift + .3f, 1 << TwinLayer, QueryTriggerInteraction.Ignore) ? hit.collider : null;
    }

    // 「里面」是碰撞盒和这件家具的替身相交。站在它顶上的不算，不然有人站着它就一直变不回去。
    // 站在顶上：脚下是它，脚底 5 厘米以上的身子没碰着它别的零件（椅背），头顶也没有它的零件（柜台里的隔板上）。
    private static bool Inside(Piece piece, CharacterController rat)
    {
        var box = rat.bounds;
        if (!piece.Twins.Any(twin => twin && twin.bounds.Intersects(box)))
            return false;
        if (Array.IndexOf(piece.Twins, Under(rat, Sink)) < 0)
            return true;
        var upper = new Vector3(box.extents.x, box.extents.y - Sink / 2, box.extents.z);
        if (Physics.OverlapBox(box.center + Vector3.up * (Sink / 2), upper, Quaternion.identity, 1 << TwinLayer, QueryTriggerInteraction.Ignore)
            .Any(part => Array.IndexOf(piece.Twins, part) >= 0))
            return true;
        var head = new Vector3(box.center.x, box.max.y, box.center.z);
        return Physics.Raycast(head, Vector3.up, out var above, 3f, 1 << TwinLayer, QueryTriggerInteraction.Ignore) &&
            Array.IndexOf(piece.Twins, above.collider) >= 0;
    }

    // 叼着的东西跟着老鼠穿白家具。原版每帧在 LateUpdate 里把叼着的东西重设成只不碰老鼠和幽灵，
    // 所以每个物理步之前补上替身那一层；松口后原版自己把它清回去，东西照常落在台面或地上。
    private static void Carry()
    {
        foreach (var rat in GameManager.instance.RatControllers)
            if (rat && rat.HeldObject && rat.HeldObject.TryGetComponent<Rigidbody>(out var body))
                body.excludeLayers |= 1 << TwinLayer;
    }

    // 松口那一帧由房主看一眼东西落在哪。
    private static void Mouth()
    {
        foreach (var rat in GameManager.instance.RatControllers)
        {
            if (!rat)
                continue;
            Mouths.TryGetValue(rat, out var before);
            var now = rat.HeldObject;
            if (before == now)
                continue;
            Mouths[rat] = now;
            if (before && !before.HeldBy && before.IsServer)
                SetDown(before);
        }
    }

    // 东西要是落在一件白家具的肚子里（东南西北都被这件家具挡着），等家具变实就谁也够不着了。
    // 原版里东西只会落在台面或地上，所以把它搬到这件家具顶上。桌椅底下四面透风，不算，照常掉在地上。
    private static void SetDown(PickUpInteractable item)
    {
        if (!item.TryGetComponent<Rigidbody>(out var body))
            return;
        var at = body.worldCenterOfMass;
        foreach (var piece in Pieces)
        {
            var twins = piece.Twins.Where(twin => twin && twin.gameObject.activeInHierarchy).ToArray();
            if (!twins.Any(twin => twin.bounds.Contains(at)))
                continue;
            var box = twins[0].bounds;
            foreach (var twin in twins)
                box.Encapsulate(twin.bounds);
            float reach = box.size.x + box.size.z;
            if (!Sides.All(side => twins.Any(twin => twin.Raycast(new Ray(at + side * reach, -side), out _, reach - .02f))))
                continue;
            float top = float.MinValue;
            var down = new Ray(new Vector3(at.x, box.max.y + .2f, at.z), Vector3.down);
            foreach (var twin in twins)
                if (twin.Raycast(down, out var hit, box.size.y + .2f))
                    top = Mathf.Max(top, hit.point.y);
            if (top <= at.y)
                continue;
            float low = item.GetComponentsInChildren<Collider>().Where(part => !part.isTrigger).Min(part => part.bounds.min.y);
            body.position += Vector3.up * (top + .02f - low);
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            return;
        }
    }

    private sealed class Driver : MonoBehaviour
    {
        private void Update()
        {
            if (_driver != this || !Active)
                return;
            var game = GameManager.instance;
            if (!game || game.CurrentGameState == null || game.CurrentGameState.Value != GameState.InGame)
                return;
            Tick(false);
            Perch();
            Mouth();
        }

        private void FixedUpdate()
        {
            if (_driver != this || !Active || !GameManager.instance)
                return;
            Carry();
            Perch();
        }

        // 中途返厅时场景直接卸掉，不经过 NativeReorder.Reset。
        private void OnDestroy()
        {
            if (_driver == this)
                Reset();
        }
    }
}
