using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace RatLab.Advanced;

// 绳子、轨道和熔岩共用餐厅木板的材质。按颜色合批，装饰不参与角色或镜头碰撞。
internal sealed class RopeVisual
{
    private readonly List<Vector3> _points = new();
    private readonly Dictionary<int, List<int>> _faces = new();
    private readonly List<Mesh> _meshes = new();
    private readonly Transform _parent;
    private readonly Material _finish;

    internal RopeVisual(Transform parent, Material finish)
    {
        _parent = parent;
        _finish = finish;
    }

    internal void Clear()
    {
        foreach (var mesh in _meshes)
            Object.Destroy(mesh);
    }

    // 两边界共享网格和材质，逐槽沿用渲染器的实例色。清场时只销毁一次网格。
    internal static Transform Copy(Transform source, string name, Transform parent)
    {
        var copy = Object.Instantiate(source, parent, false);
        copy.name = name;
        var from = source.GetComponent<MeshRenderer>();
        var to = copy.GetComponent<MeshRenderer>();
        var paint = new MaterialPropertyBlock();
        int count = source.GetComponent<MeshFilter>().sharedMesh.subMeshCount;
        for (int i = 0; i < count; i++)
        {
            from.GetPropertyBlock(paint, i);
            to.SetPropertyBlock(paint, i);
        }
        return copy;
    }

    internal Transform Bake(string name)
    {
        var mesh = new Mesh { name = name };
        _meshes.Add(mesh);
        mesh.SetVertices(_points);
        mesh.subMeshCount = _faces.Count;
        var node = new GameObject(name);
        node.transform.SetParent(_parent, false);
        node.AddComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = node.AddComponent<MeshRenderer>();
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.allowOcclusionWhenDynamic = false;
        var materials = new Material[_faces.Count];
        System.Array.Fill(materials, _finish);
        renderer.sharedMaterials = materials;
        var paint = new MaterialPropertyBlock();
        int index = 0;
        foreach (var (rgb, faces) in _faces)
        {
            mesh.SetTriangles(faces, index);
            Color ink = new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);
            paint.SetColor("_BaseColor", ink);
            paint.SetVector("_EmissiveColor", ink.linear * .78f);
            renderer.SetPropertyBlock(paint, index++);
        }
        mesh.RecalculateNormals();
        mesh.UploadMeshData(true);
        _points.Clear();
        _faces.Clear();
        return node.transform;
    }

    // Bake 之间复用顶点数组。整间房搭好后，退场只需保留已生成的网格。
    internal void FinishBuild() => _points.TrimExcess();

    private void Face(int color, Vector3 a, Vector3 b, Vector3 c, Vector3 d, int indexCapacity = 0)
    {
        if (!_faces.TryGetValue(color, out var indices))
            _faces.Add(color, indices = new List<int>(indexCapacity));
        int n = _points.Count;
        _points.Add(a);
        _points.Add(b);
        _points.Add(c);
        indices.Add(n);
        indices.Add(n + 1);
        indices.Add(n + 2);
        if (a == d)
            return;
        _points.Add(d);
        indices.Add(n);
        indices.Add(n + 2);
        indices.Add(n + 3);
    }

    internal void Panel(int color, Vector3 center, Vector3 along, Vector3 up)
    {
        var corner = center - (along + up) * .5f;
        Face(color, corner, corner + along, corner + along + up, corner + up);
    }

    internal void Box(int color, float x, float y, float z, float width, float height, float depth)
    {
        var center = new Vector3(x, y, z);
        var w = Vector3.right * width;
        var h = Vector3.up * height;
        var d = Vector3.forward * depth;
        Panel(color, center + w * .5f, h, d);
        Panel(color, center - w * .5f, d, h);
        Panel(color, center + h * .5f, d, w);
        Panel(color, center - h * .5f, w, d);
        Panel(color, center + d * .5f, w, h);
        Panel(color, center - d * .5f, h, w);
    }

    private static Vector3 Rim(int step, float radius)
    {
        float angle = step * (Mathf.PI / 6f);
        return new Vector3(0, Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
    }

    internal void Reel(int color, float x, float length, float radius)
    {
        var left = Vector3.right * (x - length * .5f);
        var right = Vector3.right * (x + length * .5f);
        for (int i = 0; i < 12; i++)
        {
            var a = Rim(i, radius);
            var b = Rim(i + 1, radius);
            Face(color, left + a, left + b, right + b, right + a);
            Face(color, left, left + b, left + a, left);
            Face(color, right, right + a, right + b, right);
        }
    }

    // 直绳顶点随轴向旋转，两股间的槽略向里收。绳顶和判定面共用同一半径。
    internal void Braid(float half, int tint)
    {
        const int slices = 12 * 12;
        Vector3 Strand(int i, int j) => Vector3.right * ((2f * i / slices - 1f) * half) +
            Rim(i + j, RopeRound.Radius * (j % 6 == 0 ? .8f : 1f));

        for (int i = 0; i < slices; i++)
            for (int j = 0; j < 12; j++)
            {
                int color = j switch { 0 or 6 => 0x422d42, < 6 => 0xfff9de, _ => tint };
                Face(color, Strand(i, j), Strand(i, j + 1), Strand(i + 1, j + 1), Strand(i + 1, j));
            }
    }

    // 相邻三块浮壳共用一个角。向内分出黄亮熔缝、橙红边缘和深色冷壳，不动游戏随机数。
    internal void Lava(float y)
    {
        // 外圈只供取角。每块浮壳六条边，每边三道四边形和一个三角形。
        const int width = 21, depth = 25, edges = (width - 2) * (depth - 2) * 6;
        _points.Capacity = edges * (3 * 4 + 3);
        var random = new System.Random(31);
        float Noise() => (float)random.NextDouble();
        var cells = new Vector3[width, depth];
        for (int x = 0; x < width; x++)
            for (int z = 0; z < depth; z++)
                cells[x, z] = new Vector3((x - 10 + (z % 2) * .5f) * .52f + Noise() * .24f - .12f,
                    y, (z - 12) * .48f + Noise() * .2f - .70f);
        for (int x = 1; x < width - 1; x++)
            for (int z = 1; z < depth - 1; z++)
            {
                int right = x + z % 2;
                var center = cells[x, z];
                var last = cells[x + 1, z];
                float crust = .35f + Noise() * .45f;
                int coal = Noise() > .48f ? 0x772427 : 0x521c25;
                Vector3 Corner(Vector3 next) => (last + next - center * 2f) / 3f;
                var a = Corner(cells[right, z + 1]);
                last = cells[right, z + 1];
                Edge(cells[right - 1, z + 1]);
                Edge(cells[x - 1, z]);
                Edge(cells[right - 1, z - 1]);
                Edge(cells[right, z - 1]);
                Edge(cells[x + 1, z]);
                Edge(cells[right, z + 1]);

                void Edge(Vector3 next)
                {
                    var b = Corner(next);
                    Band(0xffaf42, 1, .965f);
                    Band(0xf65c1e, .965f, .865f);
                    Band(0xc03117, .865f, crust);
                    Face(coal, center, center + b * crust, center + a * crust, center, edges * 3);
                    last = next;
                    a = b;

                    void Band(int color, float outer, float inner) =>
                        Face(color, center + a * outer, center + a * inner, center + b * inner, center + b * outer, edges * 6);
                }
            }
    }
}
