using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace RatLab.Practice;

// 两头共用一张无碰撞的洞口网格和原版手电外壳材质。颜色只写在各自渲染器上。
internal static class PortalTrim
{
    // 踢脚线比洞口墙面突出 5 厘米。
    private const float TrimDepth = .055f;
    private static GameObject _root;
    private static Mesh _mesh;

    internal static void Show(Material finish)
    {
        _root = new GameObject("RatLab · Portals");
        _mesh = Arch();
        var aqua = new Color32(77, 239, 212, 255);
        var honey = new Color32(255, 187, 79, 255);
        for (int i = 0; i < 2; ++i)
        {
            var mouth = PortalMouth.Pair[i];
            var gate = new GameObject(i == 0 ? "Office" : "Fireplace");
            gate.transform.SetParent(_root.transform, false);
            gate.transform.SetPositionAndRotation(mouth.Wall - mouth.Forward * TrimDepth,
                Quaternion.LookRotation(mouth.Forward));
            gate.AddComponent<MeshFilter>().sharedMesh = _mesh;
            var renderer = gate.AddComponent<MeshRenderer>();
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.sharedMaterials = new[] { finish, finish, finish };
            var paint = new MaterialPropertyBlock();
            Tint(0, new Color32(22, 36, 50, 255), .14f);
            Tint(1, i == 0 ? aqua : honey, 1.7f);
            Tint(2, i == 0 ? honey : aqua, .65f);

            void Tint(int index, Color color, float glow)
            {
                paint.SetColor("_BaseColor", color);
                paint.SetColor("_EmissiveColor", color.linear * glow);
                renderer.SetPropertyBlock(paint, index);
            }
        }
    }

    private static Mesh Arch()
    {
        var vertices = new List<Vector3>();
        var faces = new[] { new List<int>(), new List<int>(), new List<int>() };

        // 依照原洞垂边与圆拱的比例，外缘标本端、内缘标对端。两道地面箭头沿洞轴指向过线处。
        Band(0, 0, .143f, 0);
        Band(1, .114f, .133f, -.002f);
        Band(2, .087f, .094f, -.003f);
        for (int i = 0; i < 2; ++i)
        {
            var tip = new Vector3(0, .006f, TrimDepth - PortalMouth.Depth - i * .108f);
            var tail = Vector3.back * .021f;
            var left = tip + new Vector3(-.078f, 0, -.047f);
            var right = tip + new Vector3(.078f, 0, -.047f);
            Quad(1 + i, left, tip, tip + tail, left + tail);
            Quad(1 + i, tip, right, right + tail, tip + tail);
        }

        var mesh = new Mesh { name = "RatLab · Lit arch" };
        mesh.SetVertices(vertices);
        mesh.subMeshCount = faces.Length;
        for (int i = 0; i < faces.Length; ++i)
            mesh.SetTriangles(faces[i], i);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;

        void Band(int layer, float inner, float outer, float z)
        {
            var inside = new Vector3(-inner, 0, z);
            var outside = new Vector3(-outer, 0, z);
            for (int n = 0; n <= 16; ++n)
            {
                float angle = Mathf.PI * (1 - n / 16f);
                var axis = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle) * .88f, 0);
                var center = new Vector3(0, .142f, z);
                var nextInside = center + axis * inner;
                var nextOutside = center + axis * outer;
                Quad(layer, inside, outside, nextOutside, nextInside);
                inside = nextInside;
                outside = nextOutside;
            }
            Quad(layer, inside, outside, new Vector3(outer, 0, z), new Vector3(inner, 0, z));
        }

        void Quad(int layer, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            int n = vertices.Count;
            vertices.Add(a);
            vertices.Add(b);
            vertices.Add(c);
            faces[layer].Add(n);
            faces[layer].Add(n + 1);
            faces[layer].Add(n + 2);
            if (a == d)
                return;
            vertices.Add(d);
            faces[layer].Add(n);
            faces[layer].Add(n + 2);
            faces[layer].Add(n + 3);
        }
    }

    internal static void Clear()
    {
        if (_root)
        {
            _root.SetActive(false);
            Object.Destroy(_root);
        }
        if (_mesh)
            Object.Destroy(_mesh);
        _root = null;
        _mesh = null;
    }
}
