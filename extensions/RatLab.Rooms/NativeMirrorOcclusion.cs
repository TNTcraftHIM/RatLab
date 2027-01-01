using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace RatLab.Rooms;

// 镜厅净高 4.30 米，两个连帽 2.86 米的厨师会交叠。只裁倒影，保留真人和原材质的深度遮挡。
internal sealed class NativeMirrorOcclusion
{
    private readonly Transform _head, _mirrorHead;
    private readonly Part _face, _hat;
    private readonly List<Part> _parts = new();

    // 一个厨师共用一套裁切缓冲。每个跨界三角面至多增加两个顶点，分成两个三角面。
    private readonly List<Vector3> _points, _normals;
    private readonly List<Vector4> _tangents;
    private readonly List<Vector2> _uv;
    private readonly List<int> _visible;
    private readonly float[] _distance;

    internal NativeMirrorOcclusion(Transform head, Transform mirrorHead, List<(Renderer Source, Renderer Copy)> parts)
    {
        _head = head;
        _mirrorHead = mirrorHead;
        int vertices = 0, indices = 0;
        foreach (var (source, copy) in parts)
        {
            // 头颈和五官在第 8 层。原版两只手都叫 hand1，和衣袖、手臂一起裁，免得手悬在截面下方。
            if ((source.gameObject.layer != 8 && source.name is not ("body" or "hands" or "hand1")) ||
                copy is not SkinnedMeshRenderer skin || !skin.sharedMesh || skin.sharedMesh.subMeshCount != 1)
                continue;
            vertices = Mathf.Max(vertices, skin.sharedMesh.vertexCount);
            indices = Mathf.Max(indices, (int)skin.sharedMesh.GetIndexCount(0));
            var part = new Part(skin, source.name is "hat" or "nose" or "eyes" or "eyebrows" ? mirrorHead : null);
            _parts.Add(part);
            if (source.name == "head")
                _face = part;
            if (source.name == "hat")
                _hat = part;
        }
        int count = vertices + indices / 3 * 2;
        _points = new(count);
        _normals = new(count);
        _tangents = new(count);
        _uv = new(count);
        _visible = new(indices * 2);
        _distance = new float[vertices];
    }

    private sealed class Part
    {
        internal readonly SkinnedMeshRenderer Skin;
        internal readonly MeshRenderer Surface;
        internal readonly Mesh Pose = new(), Cut = new();
        internal readonly List<int> Faces;
        private readonly Transform _rigid;

        internal Part(SkinnedMeshRenderer skin, Transform rigid)
        {
            Skin = skin;
            _rigid = rigid;
            Faces = new List<int>((int)skin.sharedMesh.GetIndexCount(0));
            var node = new GameObject("RatLab · Cut " + skin.name);
            node.transform.SetParent(skin.transform, false);
            node.AddComponent<MeshFilter>().sharedMesh = Cut;
            Surface = node.AddComponent<MeshRenderer>();
            Surface.enabled = false;
            Surface.shadowCastingMode = ShadowCastingMode.Off;
            Surface.allowOcclusionWhenDynamic = false;
            Surface.renderingLayerMask = skin.renderingLayerMask;
            Cut.MarkDynamic();
        }

        internal void Sample()
        {
            // 原网格不可读。帽、鼻、眼、眉的全部顶点只受头骨控制，取一次姿势后跟着倒影头骨转。
            if (_rigid && Faces.Count != 0)
                return;
            Skin.BakeMesh(Pose, useScale: true);
            if (Faces.Count != 0)
                return;
            Pose.GetTriangles(Faces, 0);
            if (_rigid)
                Surface.transform.SetParent(_rigid, true);
        }
    }

    internal void Follow()
    {
        // 两副骨架已在本帧对齐。把倒影头帽的顶点映回真人，完整矩阵保留头骨的负缩放。
        // 沿真人最高点水平切断，避免从鼠的低视角透过倒影再次看到一张脸。
        var toReal = _head.localToWorldMatrix * _mirrorHead.worldToLocalMatrix;
        float top = Mathf.Max(Top(_face, toReal), Top(_hat, toReal));
        foreach (var part in _parts)
        {
            part.Surface.enabled = false;
            if (!part.Skin.enabled)
                continue;
            if (part != _face && part != _hat)
            {
                var bounds = part.Skin.bounds;
                if (bounds.min.y >= top)
                    continue;
                if (bounds.max.y <= top)
                {
                    part.Skin.enabled = false;
                    continue;
                }
                part.Sample();
            }
            part.Surface.enabled = Trim(part, top);
        }
    }

    private static float Height(Vector4 row, Vector3 p) => row.x * p.x + row.y * p.y + row.z * p.z + row.w;

    private float Top(Part part, Matrix4x4 toReal)
    {
        part.Sample();
        var row = (toReal * part.Surface.transform.localToWorldMatrix).GetRow(1);
        part.Pose.GetVertices(_points);
        float top = float.NegativeInfinity;
        foreach (var point in _points)
            top = Mathf.Max(top, Height(row, point));
        return top;
    }

    private bool Trim(Part part, float top)
    {
        var row = part.Surface.transform.localToWorldMatrix.GetRow(1);
        part.Pose.GetVertices(_points);
        int hidden = 0;
        for (int i = 0; i < _points.Count; i++)
        {
            _distance[i] = Height(row, _points[i]) - top;
            if (_distance[i] < 0)
                hidden++;
        }
        if (hidden == 0)
            return false;
        part.Skin.enabled = false;
        if (hidden == _points.Count)
            return false;

        part.Pose.GetNormals(_normals);
        part.Pose.GetTangents(_tangents);
        part.Pose.GetUVs(0, _uv);
        _visible.Clear();
        var faces = part.Faces;
        for (int i = 0; i < faces.Count; i += 3)
            Clip(faces[i], faces[i + 1], faces[i + 2]);
        var mesh = part.Cut;
        mesh.Clear();
        mesh.SetVertices(_points);
        mesh.SetNormals(_normals);
        mesh.SetTangents(_tangents);
        mesh.SetUVs(0, _uv);
        mesh.SetTriangles(_visible, 0);
        part.Surface.sharedMaterial = part.Skin.sharedMaterial;
        return true;
    }

    // 跨界时把单独一侧的点轮换到 a，顶点绕序不变。留下一角或一个四边形。
    private void Clip(int a, int b, int c)
    {
        bool x = _distance[a] < 0, y = _distance[b] < 0, z = _distance[c] < 0;
        if (x == y && x == z)
        {
            if (!x)
                Triangle(a, b, c);
            return;
        }
        if (x == y)
            (a, b, c) = (c, a, b);
        else if (x == z)
            (a, b, c) = (b, c, a);
        int ab = Edge(a, b), ac = Edge(a, c);
        if (_distance[a] >= 0)
            Triangle(a, ab, ac);
        else
        {
            Triangle(ab, b, c);
            Triangle(ab, c, ac);
        }
    }

    private int Edge(int a, int b)
    {
        float t = _distance[a] / (_distance[a] - _distance[b]);
        _points.Add(Vector3.LerpUnclamped(_points[a], _points[b], t));
        if (_normals.Count != 0)
            _normals.Add(Vector3.LerpUnclamped(_normals[a], _normals[b], t).normalized);
        if (_tangents.Count != 0)
            _tangents.Add(Vector4.LerpUnclamped(_tangents[a], _tangents[b], t));
        if (_uv.Count != 0)
            _uv.Add(Vector2.LerpUnclamped(_uv[a], _uv[b], t));
        return _points.Count - 1;
    }

    private void Triangle(int a, int b, int c)
    {
        _visible.Add(a);
        _visible.Add(b);
        _visible.Add(c);
    }

    internal void Hide()
    {
        foreach (var part in _parts)
            part.Surface.enabled = false;
    }

    internal void Release()
    {
        foreach (var part in _parts)
        {
            Object.Destroy(part.Pose);
            Object.Destroy(part.Cut);
        }
    }
}
