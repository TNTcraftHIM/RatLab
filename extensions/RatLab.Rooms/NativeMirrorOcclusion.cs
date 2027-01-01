using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace RatLab.Rooms;

// 镜厅净高 4.30 米，两个连帽 2.86 米的厨师会交叠。只裁倒影，保留真人和原材质的深度遮挡。
internal sealed class NativeMirrorOcclusion
{
    private readonly Transform _head;
    private readonly List<Part> _parts = new();

    // 原版模型在 head.x 局部坐标中的头和帽。沿轮廓内收一点，低头、转身时五官仍能露在外面。
    private static readonly Vector3 Face = new(0, .55f, .075f), Hat = new(-.023f, 1.29f, .07f);
    private static readonly Vector3 FaceScale = new(1f / .56f, 1f / .70f, 1f / .50f);
    private static readonly Vector3 HatScale = new(1f / .735f, 1f / .47f, 1f / .73f);

    // 一个厨师共用一套裁切缓冲。每个跨界三角面至多增加两个顶点，分成两个三角面。
    private readonly List<Vector3> _points, _normals;
    private readonly List<Vector4> _tangents;
    private readonly List<Vector2> _uv;
    private readonly List<int> _visible;
    private readonly float[] _squaredDistance;

    internal NativeMirrorOcclusion(Transform head, Transform mirrorHead, List<(Renderer Source, Renderer Copy)> parts)
    {
        _head = head;
        int vertices = 0, indices = 0;
        foreach (var (source, copy) in parts)
        {
            // 原版头、颈和五官在第 8 层。衣服的肩膀也可能擦到帽边。
            if ((source.gameObject.layer != 8 && source.name != "body") ||
                copy is not SkinnedMeshRenderer skin || !skin.sharedMesh || skin.sharedMesh.subMeshCount != 1)
                continue;
            vertices = Mathf.Max(vertices, skin.sharedMesh.vertexCount);
            indices = Mathf.Max(indices, (int)skin.sharedMesh.GetIndexCount(0));
            _parts.Add(new Part(skin, source.name is "hat" or "nose" or "eyes" or "eyebrows" ? mirrorHead : null));
        }
        int count = vertices + indices / 3 * 2;
        _points = new(count);
        _normals = new(count);
        _tangents = new(count);
        _uv = new(count);
        _visible = new(indices * 2);
        _squaredDistance = new float[vertices];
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
        var center = _head.TransformPoint(new Vector3(0, .8f, .07f));
        float radius = _head.lossyScale.y * 1.2f;
        var camera = GameCamera.instance ? GameCamera.instance.Cam : null;
        var eye = camera ? camera.transform.position : default;
        // 厨师本人看不到真头，但看得见倒影，给近裁面也留出空间。
        float near = camera ? Mathf.Max(.22f, camera.nearClipPlane * 2f) : 0;
        var toHead = _head.worldToLocalMatrix;
        foreach (var part in _parts)
        {
            if (!part.Skin.enabled)
            {
                part.Surface.enabled = false;
                continue;
            }
            var bounds = part.Skin.bounds;
            if (bounds.SqrDistance(center) > radius * radius && bounds.SqrDistance(eye) > near * near)
            {
                part.Surface.enabled = false;
                continue;
            }
            part.Sample();
            var transform = part.Surface.transform;
            part.Surface.enabled = Trim(part, toHead * transform.localToWorldMatrix, transform.InverseTransformPoint(eye), near);
        }
    }

    private bool Trim(Part part, Matrix4x4 toHead, Vector3 eye, float near)
    {
        part.Pose.GetVertices(_points);
        int hidden = 0;
        for (int i = 0; i < _points.Count; i++)
        {
            var p = toHead.MultiplyPoint3x4(_points[i]);
            float squared = Mathf.Min(Vector3.Scale(p - Face, FaceScale).sqrMagnitude,
                Vector3.Scale(p - Hat, HatScale).sqrMagnitude);
            if (near > 0)
                squared = Mathf.Min(squared, (_points[i] - eye).sqrMagnitude / (near * near));
            _squaredDistance[i] = squared;
            if (squared < 1)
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
        bool x = _squaredDistance[a] < 1, y = _squaredDistance[b] < 1, z = _squaredDistance[c] < 1;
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
        if (_squaredDistance[a] >= 1)
            Triangle(a, ab, ac);
        else
        {
            Triangle(ab, b, c);
            Triangle(ab, c, ac);
        }
    }

    private int Edge(int a, int b)
    {
        // 只在跨界边上开方。直接插值距离平方会让切点陷进头帽，沿半径切也会偏。
        float da = Mathf.Sqrt(_squaredDistance[a]) - 1f;
        float db = Mathf.Sqrt(_squaredDistance[b]) - 1f;
        float t = da / (da - db);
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
