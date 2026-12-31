using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RatLab.Rooms;

/// <summary>在原版平面图的专用层补画本局通路。坐标沿用场景的 X、Z，仍由原相机拍给任务书和鼠窝。</summary>
internal sealed class NativeFloorPlan
{
    private readonly MinimapCamera _view;
    private readonly List<Vector3> _vertices = new();
    private readonly List<(TextMeshPro Label, Func<string> Text)> _labels = new();
    private readonly List<Rect> _paper = new() { new Rect(-.5f, -.5f, 1, 1) };
    private readonly Stack<Action> _restore = new();
    private Mesh _ink, _cut;

    internal Transform Root { get; }
    internal Transform Map { get; }
    private Transform Quad { get; }
    internal Camera Camera { get; }

    private NativeFloorPlan()
    {
        _view = MinimapCamera.instance;
        if (!_view || !_view.transform.parent)
            throw new InvalidOperationException("Missing restaurant minimap camera.");
        Map = _view.transform.parent;
        Quad = Map.Find("Quad");
        Camera = _view.GetComponent<Camera>();
        if (!Camera || !Quad || Quad.gameObject.layer != LayerMask.NameToLayer("Minimap") ||
            !Quad.GetComponent<MeshRenderer>() || !Quad.GetComponent<MeshFilter>())
            throw new InvalidOperationException("Missing restaurant floor plan.");
        Root = new GameObject("RatLab · Floor plan").transform;
        Root.gameObject.layer = Quad.gameObject.layer;
        Root.SetParent(Map, true);
    }

    // 显示层独立于建图确认。原版界面若有变化，撤销本次图层，仍保留已建好的通路。
    internal static NativeFloorPlan Draw(Action<NativeFloorPlan> draw)
    {
        NativeFloorPlan plan = null;
        try
        {
            plan = new NativeFloorPlan();
            draw(plan);
            plan.Show();
            return plan;
        }
        catch (Exception error)
        {
            plan?.Clear();
            Debug.LogWarning($"[RatLab.Rooms] Floor plan unavailable: {error}");
            return null;
        }
    }

    internal void Move(Transform item, Vector3 delta)
    {
        var home = item.localPosition;
        _restore.Push(() =>
        {
            if (item)
                item.localPosition = home;
        });
        item.position += delta;
    }

    internal void View(Vector3 center, float size)
    {
        float home = Camera.orthographicSize;
        _restore.Push(() =>
        {
            if (Camera)
                Camera.orthographicSize = home;
        });
        Move(Camera.transform, center - Camera.transform.position);
        Camera.orthographicSize = size;
    }

    internal void Hide(Transform item)
    {
        if (!item.gameObject.activeSelf)
            return;
        _restore.Push(() =>
        {
            if (item)
                item.gameObject.SetActive(true);
        });
        item.gameObject.SetActive(false);
    }

    internal void Line(Vector3 a, Vector3 b, float width = .24f)
    {
        a.y = b.y = Quad.position.y + .02f;
        var side = Vector3.Cross(b - a, Vector3.up).normalized * (width * .5f);
        _vertices.Add(a - side);
        _vertices.Add(a + side);
        _vertices.Add(b + side);
        _vertices.Add(b - side);
    }

    internal void Outline(Vector3 center, float width, float depth, float stroke = .12f) =>
        Outline(center, Vector3.right * (width * .5f), Vector3.forward * (depth * .5f), stroke);

    internal void Outline(Vector3 center, Vector3 halfWidth, Vector3 halfDepth, float stroke = .12f)
    {
        for (int i = -1; i <= 1; i += 2)
        {
            Line(center + i * halfDepth - halfWidth, center + i * halfDepth + halfWidth, stroke);
            Line(center + i * halfWidth - halfDepth, center + i * halfWidth + halfDepth, stroke);
        }
    }

    internal void Wall(Vector3 a, Vector3 b, Vector3 opening, float gap, bool ratOnly = false)
    {
        a.y = b.y = opening.y = 0;
        var along = (b - a).normalized;
        Line(a, opening - along * (gap * .5f));
        Line(opening + along * (gap * .5f), b);
        if (ratOnly)
            RatHole(opening, along, gap);
    }

    // Cube.240 的原点在拱孔正中。原件底部净宽 0.2348 米，整块宽两米，副本随墙宽等比缩放。
    internal static float HoleWidth(Transform arch)
    {
        var size = arch.GetComponent<MeshRenderer>().bounds.size;
        return Mathf.Max(size.x, size.z) * (.2348f / 2);
    }

    // 门洞留白，贴地鼠洞在两侧各加一个朝内的尖角，不占用鼠窝和鼠笼的圆形图例。
    internal void RatHole(Vector3 opening, Vector3 along, float gap)
    {
        var across = Vector3.Cross(along, Vector3.up) * .24f;
        for (int i = -1; i <= 1; i += 2)
        {
            var tip = opening + i * along * (gap * .5f);
            var end = tip + i * along * .27f;
            Line(tip, end - across, .13f);
            Line(tip, end + across, .13f);
        }
    }

    // 原版墙线烘在不可读的透明贴图上。仅在门洞裁短 Quad 的三角面，保留其余笔迹及材质上的 UV 变换。
    internal void Cut(Vector3 center, float width, float depth)
    {
        var half = new Vector3(width, 0, depth) * .5f;
        var lo = Quad.InverseTransformPoint(center - half);
        var hi = Quad.InverseTransformPoint(center + half);
        var slot = Rect.MinMaxRect(lo.x, lo.y, hi.x, hi.y);
        for (int i = _paper.Count - 1; i >= 0; i--)
        {
            var r = _paper[i];
            if (!r.Overlaps(slot))
                continue;
            _paper.RemoveAt(i);
            float bottom = Mathf.Max(r.yMin, slot.yMin), top = Mathf.Min(r.yMax, slot.yMax);
            Add(r.xMin, r.yMin, r.xMax, bottom);
            Add(r.xMin, top, r.xMax, r.yMax);
            Add(r.xMin, bottom, slot.xMin, top);
            Add(slot.xMax, bottom, r.xMax, top);
        }

        void Add(float left, float bottom, float right, float top)
        {
            if (right > left && top > bottom)
                _paper.Add(Rect.MinMaxRect(left, bottom, right, top));
        }
    }

    private static Mesh Panels(List<Vector3> vertices)
    {
        var triangles = new int[vertices.Count / 4 * 6];
        for (int i = 0, k = 0; i < vertices.Count; i += 4)
        {
            triangles[k++] = i;
            triangles[k++] = i + 1;
            triangles[k++] = i + 2;
            triangles[k++] = i;
            triangles[k++] = i + 2;
            triangles[k++] = i + 3;
        }
        var mesh = new Mesh { name = "RatLab · Floor plan" };
        mesh.SetVertices(vertices);
        mesh.triangles = triangles;
        mesh.RecalculateNormals();
        return mesh;
    }

    internal void Label(Vector3 center, Transform original, float width = 6f, float height = 1f)
    {
        var copy = Object.Instantiate(original.gameObject, Root, false);
        Align(copy.GetComponent<TextMeshPro>(), center, width, height);
        copy.SetActive(true);
    }

    internal void Label(Vector3 center, Func<string> text, float width = 6f, float height = 1f)
    {
        var item = new GameObject("RatLab · Map label", typeof(RectTransform));
        item.layer = Root.gameObject.layer;
        item.transform.SetParent(Root, false);
        var label = item.AddComponent<TextMeshPro>();
        Align(label, center, width, height);
        _labels.Add((label, text));
    }

    private void Align(TextMeshPro label, Vector3 center, float width, float height)
    {
        var sample = Map.Find("Text (TMP)").GetComponent<TextMeshPro>();
        var rect = label.rectTransform;
        rect.localScale = sample.transform.localScale;
        rect.sizeDelta = new Vector2(width / rect.localScale.x, height / rect.localScale.y);
        center.y = sample.transform.position.y;
        rect.SetPositionAndRotation(center, sample.transform.rotation);
        label.alignment = TextAlignmentOptions.Center;
        label.fontStyle = sample.fontStyle;
        label.textWrappingMode = TextWrappingModes.NoWrap;
        label.enableAutoSizing = true;
        label.fontSizeMin = 6;
        label.fontSizeMax = sample.fontSizeMax;
    }

    private void Translate()
    {
        foreach (var (label, text) in _labels)
        {
            if (!label)
                continue;
            label.font = FontManager.instance.GetFont(FontType.WorldOverlay);
            label.fontSharedMaterial = FontManager.instance.WorldOverlayFontMaterial;
            label.text = text();
        }
    }

    private void Show()
    {
        if (_paper.Count > 1)
        {
            var points = new List<Vector3>();
            foreach (var r in _paper)
            {
                points.Add(new Vector3(r.xMin, r.yMin));
                points.Add(new Vector3(r.xMin, r.yMax));
                points.Add(new Vector3(r.xMax, r.yMax));
                points.Add(new Vector3(r.xMax, r.yMin));
            }
            _cut = Panels(points);
            _cut.uv = points.ConvertAll(p => new Vector2(p.x + .5f, p.y + .5f)).ToArray();
            var filter = Quad.GetComponent<MeshFilter>();
            var original = filter.sharedMesh;
            _restore.Push(() =>
            {
                if (filter && filter.sharedMesh == _cut)
                    filter.sharedMesh = original;
            });
            filter.sharedMesh = _cut;
        }
        if (_vertices.Count != 0)
        {
            _ink = Panels(_vertices);
            Root.gameObject.AddComponent<MeshFilter>().sharedMesh = _ink;
            var renderer = Root.gameObject.AddComponent<MeshRenderer>();
            var source = Quad.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = source.sharedMaterial;
            renderer.renderingLayerMask = source.renderingLayerMask;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.allowOcclusionWhenDynamic = false;
            var white = new MaterialPropertyBlock();
            white.SetTexture("_UnlitColorMap", Texture2D.whiteTexture);
            white.SetTexture("_MainTex", Texture2D.whiteTexture);
            renderer.SetPropertyBlock(white);
        }
        if (_labels.Count != 0)
        {
            Translate();
            var language = SokLoc.instance;
            if (language != null)
            {
                language.LanguageChanged += Translate;
                _restore.Push(() => language.LanguageChanged -= Translate);
            }
        }
        _view.ScheduleMinimapUpdate();
    }

    internal void Clear()
    {
        try
        {
            while (_restore.Count > 0)
            {
                try
                {
                    _restore.Pop()();
                }
                catch (Exception error)
                {
                    Debug.LogWarning($"[RatLab.Rooms] Floor plan restore failed: {error}");
                }
            }
            if (Root)
            {
                Root.gameObject.SetActive(false);
                Object.Destroy(Root.gameObject);
            }
        }
        finally
        {
            if (_ink)
                Object.Destroy(_ink);
            if (_cut)
                Object.Destroy(_cut);
            _ink = null;
            _cut = null;
        }
        if (_view && _view.isActiveAndEnabled && _view == MinimapCamera.instance)
            _view.ScheduleMinimapUpdate();
    }
}
