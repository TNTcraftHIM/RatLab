using System;
using System.Collections.Generic;
using System.Linq;
using RatLab.API;
using Unity.Netcode;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RatLab.Rooms;

/// <summary>没画完的餐厅。一道裂缝把前厅劈成东西两半：白的那半老鼠能穿过家具，厨师照样被挡，但手伸得进去。每 24 秒两半对调。</summary>
internal static class NativeUnfinishedDiner
{
    internal const int Layout = 24;
    internal const string RootName = "RatLab · Unfinished diner";
    internal const string CrackName = "RatLab · Crack";
    internal const string TwinName = "RatLab · Ghost twin";
    internal const string FrameName = "RatLab · Crooked frame";

    // 24 秒一换、提前 2 秒预告，都还没有试玩依据，待试玩。血月亮场 22 秒，取同一个量级。
    internal const float HalfCycle = 24f, Warning = 2f;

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
    // 整个都在这个高度以上的零件算高架，不变白。老鼠站得上去的家具最高是高脚桌 1.54 米，掉下来不到原版 2 米的摔晕线。
    private const float ShelfY = 1.9f;
    // 原版 Ignore Raycast 层。厨师伸手的射线不带层遮罩，默认不打这一层；厨师和老鼠的身体都和它碰撞（练习副本里读过碰撞矩阵）。
    private const int TwinLayer = 2;
    private const float StripWidth = .10f, StripY = .006f;
    private static readonly Color White = new(1f, 1f, 1f, .38f);
    private static readonly Color Glow = new(1f, .78f, .30f);
    private static readonly int Emissive = Shader.PropertyToID("_EmissiveColor");
    private static readonly int BaseMap = Shader.PropertyToID("_BaseColorMap");

    private sealed class Piece
    {
        internal bool East, White;
        internal Collider[] Solid, Twins;
        internal (MeshRenderer Paint, Material[] Painted, Material[] Blank)[] Looks;
    }

    private static readonly List<Piece> Pieces = new();
    private static readonly Dictionary<Material, Material> Blanks = new();
    private static readonly List<(Transform Item, Vector3 Position, Vector3 Scale)> Stretched = new();
    private static GameObject _root;
    private static Driver _driver;
    private static Material _glow;
    private static Mesh _strips;
    private static MeshRenderer _frame;
    private static int _half = -1;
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
    internal static string RoomLabel => AnnexNames.Words["rooms.unfinished-layout"];
    // 偶数个半周期东半边白，奇数个西半边白。
    internal static bool EastWhite => (_half & 1) == 0;
    internal static int Half => _half;
    internal static bool Warned => _warned;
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
        plan.Label(new Vector3(12.3f, 0f, -.6f), () => RoomLabel, 4.4f, 1.1f);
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
        foreach (var blank in Blanks.Values)
            Object.Destroy(blank);
        Blanks.Clear();
        Object.Destroy(_glow);
        Object.Destroy(_strips);
        _glow = null;
        _strips = null;
        for (int i = Stretched.Count - 1; i >= 0; i--)
        {
            var (item, position, scale) = Stretched[i];
            if (!item)
                continue;
            item.localScale = scale;
            item.position = position;
        }
        Stretched.Clear();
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
        static bool Scenery(Component part) => !part.GetComponentInParent<NetworkObject>() &&
            !part.GetComponentInParent<Interactable>() && !part.GetComponentInParent<Rigidbody>();
        // 压扁成一张纸的贴片（菜单上的字）缩放有一轴是 0，挂不了替身，也挡不住谁。
        static bool Ghostable(Collider part) => part.enabled && !part.isTrigger && part.gameObject.layer == 0 &&
            part is MeshCollider or BoxCollider && part.bounds.min.y <= ShelfY && Scenery(part) &&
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
                var solid = item.GetComponentsInChildren<Collider>().Where(Ghostable).ToArray();
                if (solid.Length == 0)
                    continue;
                var box = solid[0].bounds;
                foreach (var part in solid)
                    box.Encapsulate(part.bounds);
                if (!InRoom(box.center))
                    continue;
                Pieces.Add(new Piece
                {
                    // 压在缝上的桌子整张算一边，看它的中心。
                    East = box.center.x > CrackX(box.center.z),
                    Solid = solid,
                    Twins = solid.Select(Twin).ToArray(),
                    Looks = item.GetComponentsInChildren<MeshRenderer>()
                        .Where(paint => paint.enabled && paint.bounds.min.y <= ShelfY && Scenery(paint) &&
                            paint.sharedMaterials.All(m => m && m.shader.name == "HDRP/Lit"))
                        .Select(paint => (paint, paint.sharedMaterials, paint.sharedMaterials.Select(Blank).ToArray())).ToArray()
                });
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

    // 各端都从房主的时钟算是第几个半周期，迟到或卡了一下，下一帧直接对上，不发消息。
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
        int half = (int)Math.Floor(now / HalfCycle);
        float into = (float)(now - half * (double)HalfCycle);
        if (half != _half)
        {
            _half = half;
            _warned = false;
            _scan = 0;
            Shine(1f);
        }
        Repaint();
        if (into >= HalfCycle - Warning)
        {
            if (!_warned && !initial)
                Ring();
            _warned = true;
            // 关了闪光设置的人只听铃，缝不闪。
            var settings = SettingsScreen.instance ? SettingsScreen.instance.SharedGameSettings : null;
            if (settings != null && settings.ThunderEnabled)
                Shine(2.5f + 1.5f * Mathf.Sin(2f * Mathf.PI * 1.5f * (into - (HalfCycle - Warning))));
        }
        Pair();
    }

    private static void Ring()
    {
        var bell = Object.FindAnyObjectByType<BellInteractable>();
        if (bell && GameCamera.instance && GameCamera.instance.Cam)
            bell.BellSound.Play(GameCamera.instance.Cam.transform.position);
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
                if (piece.Twins.Any(twin => twin && rats.Any(rat => twin.bounds.Intersects(rat.bounds))))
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

    private static CharacterController[] Rats() => Object.FindObjectsByType<RatController>(FindObjectsSortMode.None)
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
                        if (twin)
                            Physics.IgnoreCollision(rat, twin, true);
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
        }

        // 中途返厅时场景直接卸掉，不经过 NativeReorder.Reset。
        private void OnDestroy()
        {
            if (_driver == this)
                Reset();
        }
    }
}
