using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using Object = UnityEngine.Object;
using static RatLab.Rooms.RoomPlan;

namespace RatLab.Rooms;

/// <summary>只拥有练习场的结构、网格、材质和灯。坐标以地面中心为原点，所有单位与原版控制器一致。</summary>
internal sealed partial class RoomsGeometry
{
    private static RoomsGeometry _active;
    private GameObject _root;
    private readonly List<Object> _assets = new();
    internal static GameObject Root => _active?._root;

    internal static void Build(RoomPlan plan)
    {
        if (plan == null)
            throw new ArgumentNullException(nameof(plan));
        Clear();
        _active = new RoomsGeometry();
        try
        {
            _active.Assemble(plan);
        }
        catch
        {
            Clear();
            throw;
        }
    }

    internal static void Clear()
    {
        var scene = _active;
        _active = null;
        if (scene == null)
            return;
        if (scene._root)
        {
            // Destroy 推迟到帧末。练习房同帧重置时，旧墙和旧灯必须立即失效。
            scene._root.SetActive(false);
            Object.Destroy(scene._root);
        }
        foreach (var asset in scene._assets)
            if (asset)
                Object.Destroy(asset);
    }

    private T Own<T>(T asset) where T : Object
    {
        _assets.Add(asset);
        return asset;
    }

    private GameObject Child(string name)
    {
        var child = new GameObject(name);
        child.transform.SetParent(_root.transform, false);
        return child;
    }

    private const float Half = Step * .5f, FaceZ = WallDepth * .5f, Span = Step - WallDepth;
    private static Vector3 Cell(int cell) => new(X(cell) - CenterX, 0, Z(cell) - CenterZ);

    private void Assemble(RoomPlan plan)
    {
        _root = new GameObject($"RatLab · Rooms {plan.Seed}");
        _root.SetActive(false);
        _root.transform.position = new Vector3(CenterX, FloorY, CenterZ);
        var atlas = Finishes();

        // 一整块承重地板消除接缝，0 高度为唯一的可走面。顶板封住抛物线和墙顶捷径。
        Frame(Vector3.zero, Vector3.forward);
        var floor = Child("Tile floor");
        floor.AddComponent<SurfaceData>().MySurfaceType = SurfaceType.Tile;
        float width = Width * Step + WallDepth, depth = Height * Step + WallDepth;
        Collider(floor, 0, -.105f, 0, width, .21f, depth);
        Box(Ink, 0, -.105f, 0, width, .20f, depth);
        var ceiling = Child("Ceiling");
        Collider(ceiling, 0, WallHeight + .06f, 0, width, .12f, depth);
        // 顶面朝下，俯视巡检时仍能从上方看清分区。
        Plane(Plaster, new Vector3(0, WallHeight, 0), Vector3.right * width, Vector3.forward * depth);

        // 所有内角都有至少一条墙，四格不可能同属一个三格房。墙段在立柱边缘交接。
        var posts = Child("Posts");
        for (int col = 0; col <= Width; col++)
            for (int row = 0; row <= Height; row++)
                Block(posts, Ink, (col - Width * .5f) * Step, WallHeight * .5f,
                    (row - Height * .5f) * Step, WallDepth, WallHeight, WallDepth);
        Flush("Structure");

        foreach (var edge in plan.Edges)
        {
            if (edge.Kind == RoomKind.Open)
                continue;
            var center = new Vector3(edge.X - CenterX, 0f, edge.Z - CenterZ);
            Wall(center, edge.AlongX ? Vector3.left : Vector3.forward, edge.Kind,
                plan.Rooms[edge.A], plan.Rooms[edge.B]);
        }
        Flush("Partitions");
        for (int i = 0; i < Count; i++)
        {
            if (i % Width == 0)
                Outside(i, Vector3.right);
            if (i % Width == Width - 1)
                Outside(i, Vector3.left);
            if (i < Width)
                Outside(i, Vector3.back);
            if (i >= Count - Width)
                Outside(i, Vector3.forward);
        }
        Flush("Perimeter");

        for (int room = 0; room < Themes.Length; room++)
        {
            for (int i = 0; i < Count; i++)
            {
                if (plan.Rooms[i] != room)
                    continue;
                Frame(Cell(i), Vector3.forward);
                Tiles(room);
                Pendant(room);
            }
            Furnish(plan, room);
            Flush(((char)('A' + room)) + " · " + Themes[room].Name);
        }
        RoomFurnishings.Place(plan, _root.transform);
        atlas.SetPixels32(_swatches);
        atlas.Apply(false, true);
        _root.SetActive(true);
        Physics.SyncTransforms();

        void Outside(int cell, Vector3 inward) =>
            Wall(Cell(cell) - inward * Half, inward, RoomKind.Wall, plan.Rooms[cell], -1);
    }

    private void Wall(Vector3 center, Vector3 inward, RoomKind kind, int near, int far)
    {
        Frame(center, inward);
        var wall = Child(kind.ToString());
        float width = kind == RoomKind.Door ? DoorWidth : kind == RoomKind.Hole ? HoleWidth : 0;
        float height = kind == RoomKind.Door ? DoorHeight : kind == RoomKind.Hole ? HoleHeight : 0;
        if (width > 0)
        {
            float side = (Span - width) * .5f;
            for (int s = -1; s <= 1; s += 2)
                Block(wall, Ink, s * (side + width) * .5f, WallHeight * .5f, 0, side, WallHeight, WallDepth);
            Block(wall, Ink, 0, (WallHeight + height) * .5f, 0, width, WallHeight - height, WallDepth);
        }
        else
            Block(wall, Ink, 0, WallHeight * .5f, 0, Span, WallHeight, WallDepth);
        Panel(near, far, width, height);
        if (far >= 0)
        {
            Frame(center, -inward);
            Panel(far, near, width, height);
        }
    }

    // 所有模块只有四种朝向。+Z 指向房间内侧，渲染和盒碰撞都经过相同的坐标变换。
    private Vector3 _origin, _right, _front;

    private void Frame(Vector3 origin, Vector3 front)
    {
        _origin = origin;
        _front = front;
        _right = Vector3.Cross(Vector3.up, front);
    }

    private Vector3 At(float x, float y, float z) => _origin + _right * x + Vector3.up * y + _front * z;

    private void Collider(GameObject parent, float x, float y, float z, float width, float height, float depth)
    {
        var collider = parent.AddComponent<BoxCollider>();
        collider.center = At(x, y, z);
        collider.size = _front.x == 0 ? new Vector3(width, height, depth) : new Vector3(depth, height, width);
    }

    private void Block(GameObject parent, int color, float x, float y, float z, float width, float height, float depth)
    {
        Collider(parent, x, y, z, width, height, depth);
        Box(color, x, y, z, width, height, depth);
    }

    // 全场共享一张小色板。直接构造平面法线，按区合批，避免给每块地砖和金属饰边创建物体。
    private const int AtlasSize = 32, Glow = -1;
    private readonly Color32[] _swatches = new Color32[AtlasSize * AtlasSize];
    private readonly Dictionary<int, Vector2> _uv = new();
    private readonly List<Vector3> _vertices = new(), _normals = new();
    private readonly List<Vector4> _tangents = new();
    private readonly List<Vector2> _colors = new();
    private readonly List<int> _triangles = new(), _lit = new();
    private Material _finish, _lamp;

    private Texture2D Finishes()
    {
        var shader = Shader.Find("HDRP/Lit");
        if (!shader || !shader.isSupported)
            shader = Shader.Find("HDRP/Unlit");
        if (!shader || !shader.isSupported)
            throw new InvalidOperationException("Rooms requires HDRP/Lit or HDRP/Unlit.");
        var atlas = Own(new Texture2D(AtlasSize, AtlasSize, TextureFormat.RGBA32, false));
        atlas.name = "Rooms · swatches";
        atlas.filterMode = FilterMode.Point;
        atlas.wrapMode = TextureWrapMode.Clamp;
        _finish = Own(new Material(shader));
        _finish.name = "Rooms · enamel";
        bool lit = _finish.HasProperty("_BaseColorMap");
        string property = lit ? "_BaseColorMap" : "_UnlitColorMap";
        if (!_finish.HasProperty(property))
            throw new InvalidOperationException("Rooms shader lacks a color map.");
        _finish.SetTexture(property, atlas);
        _finish.SetColor(lit ? "_BaseColor" : "_UnlitColor", Color.white);
        if (_finish.HasProperty("_Smoothness"))
            _finish.SetFloat("_Smoothness", .23f);
        _lamp = Own(new Material(_finish));
        _lamp.name = "Rooms · opal";
        if (_lamp.HasProperty("_EmissiveColor"))
            _lamp.SetColor("_EmissiveColor", new Color(2.3f, 1.7f, .84f));
        return atlas;
    }

    private Vector2 Swatch(int rgb)
    {
        if (_uv.TryGetValue(rgb, out var uv))
            return uv;
        int i = _uv.Count;
        _swatches[i] = new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);
        uv = new Vector2((i % AtlasSize + .5f) / AtlasSize, (i / AtlasSize + .5f) / AtlasSize);
        _uv.Add(rgb, uv);
        return uv;
    }

    private void Plane(int color, Vector3 center, Vector3 width, Vector3 height)
    {
        var start = center - (width + height) * .5f;
        Face(color, start, start + width, start + width + height, start + height);
    }

    private void Face(int color, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
    {
        int first = _vertices.Count;
        var normal = Vector3.Cross(b - a, c - a).normalized;
        var edge = (b - a).normalized;
        var tangent = new Vector4(edge.x, edge.y, edge.z, 1f);
        var uv = Swatch(color == Glow ? Cream : color);
        var indices = color == Glow ? _lit : _triangles;
        _vertices.Add(a);
        _vertices.Add(b);
        _vertices.Add(c);
        _vertices.Add(d);
        for (int i = 0; i < 4; i++)
        {
            _normals.Add(normal);
            _tangents.Add(tangent);
            _colors.Add(uv);
        }
        indices.Add(first);
        indices.Add(first + 1);
        indices.Add(first + 2);
        indices.Add(first);
        indices.Add(first + 2);
        indices.Add(first + 3);
    }

    private void Box(int color, float x, float y, float z, float width, float height, float depth)
    {
        var center = At(x, y, z);
        var w = _right * width;
        var h = Vector3.up * height;
        var d = _front * depth;
        Plane(color, center + w * .5f, h, d);
        Plane(color, center - w * .5f, d, h);
        Plane(color, center + h * .5f, d, w);
        Plane(color, center - h * .5f, w, d);
        Plane(color, center + d * .5f, w, h);
        Plane(color, center - d * .5f, h, w);
    }

    private void Flush(string name)
    {
        var mesh = Own(new Mesh());
        mesh.name = name;
        if (_vertices.Count > ushort.MaxValue)
            mesh.indexFormat = IndexFormat.UInt32;
        mesh.SetVertices(_vertices);
        mesh.SetNormals(_normals);
        mesh.SetTangents(_tangents);
        mesh.SetUVs(0, _colors);
        mesh.subMeshCount = _lit.Count > 0 ? 2 : 1;
        mesh.SetTriangles(_triangles, 0);
        if (_lit.Count > 0)
            mesh.SetTriangles(_lit, 1);
        mesh.UploadMeshData(true);
        var part = Child(name);
        part.AddComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = part.AddComponent<MeshRenderer>();
        renderer.sharedMaterials = _lit.Count > 0 ? new[] { _finish, _lamp } : new[] { _finish };
        // 新场景在原餐厅的剔除烘焙体积之外，由视锥和深度缓冲处理可见性。
        renderer.allowOcclusionWhenDynamic = false;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        _vertices.Clear();
        _normals.Clear();
        _tangents.Clear();
        _colors.Clear();
        _triangles.Clear();
        _lit.Clear();
    }

    private void LightAt(Vector3 position, Color color)
    {
        var node = Child("Pendant");
        node.transform.localPosition = position;
        var light = node.AddComponent<Light>();
        light.type = LightType.Point;
        light.shadows = LightShadows.None;
        light.renderingLayerMask = 3;
        light.color = color;
        light.range = 4.3f;
        light.intensity = 12f;
        var extra = node.AddComponent<HDAdditionalLightData>();
        extra.affectsVolumetric = false;
    }
}
