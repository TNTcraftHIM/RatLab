using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace RatLab.Rooms;

/// <summary>
/// 盗梦镜厅的天花板是镜面。收起顶板的画面，照着下面翻出一整间餐厅，接在原来的天花板上方。
/// 顶板的碰撞和影子都留着，东西扔上去照样弹回来，月光也不会漏下来。
/// </summary>
internal static class NativeMirrorRoom
{
    internal const string GroupName = "RatLab · Mirrored room";

    // 照得到的地方：大厅，加上西北角通往入口的过道。下到地板，上到烟囱口。
    private static readonly Bounds[] Reach =
    {
        Box(new Vector3(1.95f, -.3f, -11.1f), new Vector3(16.3f, 6.1f, 9.3f)),
        Box(new Vector3(-4.1f, -.3f, 2.9f), new Vector3(2.05f, 6.1f, 9.3f))
    };
    // 吧台和壁炉上方有原版鼠道，地板高 4.40 米，顶高 4.90 米。这条线以西的顶板都留着，鼠道里看到的和原来一样。
    private const float OpenFrom = 6f, DuctRoof = 4.90f;
    // 两米以上的墙和地板才挡月光，小件不投影。
    private const float ShellHeight = 3.5f;
    // 隔着一层楼看不清更小的东西。烛火小，但是亮。
    private const float SmallestSize = .2f;
    private const int MapLayer = 16;
    private static readonly string[] Passes = { "GBuffer", "DepthOnly", "DepthForwardOnly", "Forward", "ForwardOnly", "MotionVectors" };

    private static readonly List<(MeshRenderer Source, MeshRenderer Copy)> Live = new();
    private static readonly List<(GameObject Source, GameObject Copy)> Themes = new();
    private static readonly List<(MeshRenderer Tile, Material[] Looks)> Opened = new();
    private static readonly List<(MeshRenderer Roof, ShadowCastingMode Cast)> Hidden = new();
    private static readonly List<Object> Owned = new();
    private static readonly List<Material> Worn = new();
    private static Transform _group;
    private static Material _open;

    internal static bool Shows(Vector3 at) => Inside(at) && at.y < NativeReorder.CeilingY;

    internal static int Build(IReadOnlyList<GameObject> roots, Transform parent)
    {
        var meshes = roots.SelectMany(root => root.GetComponentsInChildren<MeshRenderer>()).Where(Drawn).ToArray();
        _open = new Material(meshes.SelectMany(mesh => mesh.sharedMaterials).First(IsCeiling)) { name = "RatLab · Open ceiling", hideFlags = HideFlags.DontSave };
        // 只关画面，影子照投。
        foreach (string pass in Passes)
            _open.SetShaderPassEnabled(pass, false);
        Owned.Add(_open);

        foreach (var mesh in meshes)
        {
            var box = mesh.bounds;
            var looks = mesh.sharedMaterials;
            int top = Array.FindIndex(looks, IsCeiling);
            if (top >= 0 && box.center.x > OpenFrom && Reach[0].Contains(box.center))
            {
                // 北边那块大地砖有一截在线以西，补一片同样的顶。
                if (box.min.x < OpenFrom - .1f)
                    Sheet(parent, mesh, looks[top], NativeReorder.CeilingY, Rect.MinMaxRect(box.min.x, box.min.z, OpenFrom, box.max.z));
                Opened.Add((mesh, mesh.sharedMaterials));
                looks[top] = _open;
                mesh.sharedMaterials = looks;
            }
            else if (mesh.name == "Ceiling")
            {
                // 整间餐厅共用一张屋顶，西边的鼠道还要靠它封顶。
                Sheet(parent, mesh, looks[0], DuctRoof, Rect.MinMaxRect(box.min.x, box.min.z, OpenFrom, box.max.z));
                Hide(mesh);
            }
            else if (looks[0].name == "CeilingWall" && box.max.x > OpenFrom + .05f)
                Hide(mesh);
        }
        return Fill(roots, parent);
    }

    /// <summary>
    /// 照现在的餐厅抄一遍。铃铛、法阵和便利贴这些任务物件，房主和客机收到位置的时刻不同，
    /// 所以建图时抄一遍，加载遮罩撤下时再抄一遍。
    /// </summary>
    internal static int Fill(IReadOnlyList<GameObject> roots, Transform parent)
    {
        if (_group)
            Object.Destroy(_group.gameObject);
        Live.Clear();
        Themes.Clear();
        _group = new GameObject(GroupName).transform;
        _group.SetParent(parent, false);
        _group.localPosition = 2f * NativeReorder.CeilingY * Vector3.up;
        _group.localScale = new Vector3(1f, -1f, 1f);

        foreach (var root in roots.Where(root => root.transform != parent && (root.activeSelf || IsTheme(root))))
        {
            var group = _group;
            bool shown = root.activeSelf;
            if (IsTheme(root))
            {
                // 节日和平日各有一套摆设，开局时才定用哪套。两套都抄，跟着本体亮灭。
                group = new GameObject(root.name).transform;
                group.SetParent(_group, false);
                Themes.Add((root, group.gameObject));
                root.SetActive(true);
            }
            foreach (var mesh in root.GetComponentsInChildren<MeshRenderer>(true).Where(Drawn))
                if (Reflects(mesh))
                    Reflect(mesh, group);
            root.SetActive(shown);
        }
        return _group.childCount;
    }

    // 联网的机关开局时可能还没亮出来，比如没点着的烛火，一样先抄下。
    private static bool Drawn(MeshRenderer mesh) => mesh.sharedMaterial && mesh.gameObject.layer != MapLayer &&
        mesh.TryGetComponent<MeshFilter>(out var shape) && shape.sharedMesh &&
        (mesh.enabled && mesh.gameObject.activeInHierarchy || mesh.GetComponentInParent<NetworkObject>(true) is { } owner && owner.gameObject.activeInHierarchy);

    // 没亮出来的网格没有现成的世界边界，从网格自己的边界换算。
    private static Bounds Area(MeshRenderer mesh)
    {
        var box = mesh.GetComponent<MeshFilter>().sharedMesh.bounds;
        var world = mesh.transform.localToWorldMatrix;
        Vector3 Spread(int axis)
        {
            Vector3 side = world.GetColumn(axis) * box.extents[axis];
            return new Vector3(Mathf.Abs(side.x), Mathf.Abs(side.y), Mathf.Abs(side.z));
        }
        return new Bounds(world.MultiplyPoint3x4(box.center), 2f * (Spread(0) + Spread(1) + Spread(2)));
    }

    private static bool IsTheme(GameObject root) => root.name is "ActiveForHolidays" or "InactiveForHolidays";

    private static bool IsCeiling(Material look) => look && look.name == "Ceiling";

    private static bool Reflects(MeshRenderer mesh)
    {
        // 地板上的鼠洞不补，月光会从倒过来的洞里漏进来。笼子可能从后厨搬进大厅。
        if (mesh.name == "BottomFloor" || mesh.transform.root.name == "RatCage")
            return true;
        var box = Area(mesh);
        if (!Inside(box.center) || box.min.y < -.3f || mesh.GetComponentInParent<Rigidbody>(true) ||
            box.size.magnitude < SmallestSize && mesh.sharedMaterial.name != "CandleLight" ||
            mesh.sharedMaterial.name is "CeilingWall" or "CeilingBalk")
            return false;
        // 吧台上方的低吊顶不翻，翻了就看不见躲在吧台后面的鼠。
        if (mesh.name == "Plane.014")
            return false;
        // 贴着天花板的灯串翻上去会落进鼠道里。
        return box.size.y > ShellHeight || box.center.x > OpenFrom || box.max.y < 2f * NativeReorder.CeilingY - DuctRoof;
    }

    private static bool Inside(Vector3 at) => Reach[0].Contains(at) || Reach[1].Contains(at);

    private static void Reflect(MeshRenderer mesh, Transform group)
    {
        var source = mesh.transform;
        var copy = new GameObject($"RatLab · {mesh.name}").transform;
        copy.SetParent(group, false);
        copy.SetLocalPositionAndRotation(source.position, source.rotation);
        copy.localScale = source.lossyScale;
        var looks = NativeRoomLights.Materials(mesh).Select(look => IsCeiling(look) ? _open : look).ToArray();
        NativeMirrorHall.AddVisualMesh(copy.gameObject, mesh.GetComponent<MeshFilter>().sharedMesh, mesh, looks, receiveShadows: true);
        var drawn = copy.GetComponent<MeshRenderer>();
        if (mesh.bounds.size.y > ShellHeight || mesh.name == "BottomFloor")
            drawn.shadowCastingMode = ShadowCastingMode.TwoSided;
        // 门、蜡烛、酒龙头和厨师搬的笼子一局里会变，每帧跟着本体。
        if (mesh.GetComponentInParent<NetworkObject>() || source.root.name == "RatCage")
            Live.Add((mesh, drawn));
    }

    internal static void Follow()
    {
        foreach (var (source, copy) in Themes)
            copy.SetActive(source && source.activeSelf);
        foreach (var (source, copy) in Live)
        {
            copy.enabled = source && source.enabled && source.gameObject.activeInHierarchy && Inside(source.bounds.center);
            if (!copy.enabled)
                continue;
            source.transform.GetPositionAndRotation(out var position, out var rotation);
            copy.transform.SetLocalPositionAndRotation(position, rotation);
            copy.transform.localScale = source.transform.lossyScale;
            source.GetSharedMaterials(Worn);
            copy.SetSharedMaterials(Worn);
        }
    }

    private static void Hide(MeshRenderer roof)
    {
        Hidden.Add((roof, roof.shadowCastingMode));
        roof.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
    }

    // 朝下的一片顶。原版的天花板材质按世界坐标贴图，接缝对得上。
    private static void Sheet(Transform parent, MeshRenderer source, Material look, float y, Rect at)
    {
        var mesh = new Mesh { name = "RatLab · Ceiling sheet", hideFlags = HideFlags.DontSave };
        mesh.SetVertices(new[] { new Vector3(at.xMin, y, at.yMin), new Vector3(at.xMax, y, at.yMin), new Vector3(at.xMax, y, at.yMax), new Vector3(at.xMin, y, at.yMax) });
        mesh.SetUVs(0, new[] { Vector2.zero, new Vector2(at.width, 0), at.size, new Vector2(0, at.height) });
        mesh.SetTriangles(new[] { 0, 1, 2, 0, 2, 3 }, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateTangents();
        Owned.Add(mesh);
        var sheet = new GameObject(mesh.name);
        sheet.transform.SetParent(parent, false);
        NativeMirrorHall.AddVisualMesh(sheet, mesh, source, new[] { look }, receiveShadows: true);
    }

    private static Bounds Box(Vector3 min, Vector3 max)
    {
        var box = new Bounds();
        box.SetMinMax(min, max);
        return box;
    }

    internal static void Reset()
    {
        foreach (var (tile, looks) in Opened)
            if (tile)
                tile.sharedMaterials = looks;
        foreach (var (roof, cast) in Hidden)
            if (roof)
                roof.shadowCastingMode = cast;
        foreach (var item in Owned)
            Object.Destroy(item);
        Live.Clear();
        Themes.Clear();
        Opened.Clear();
        Hidden.Clear();
        Owned.Clear();
        _group = null;
        _open = null;
    }
}
