using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RatLab.Rooms;

/// <summary>在原版平面图的专用层补画本局通路。坐标沿用场景的 X、Z，仍由原相机拍给任务书和鼠窝。</summary>
internal sealed class NativeFloorPlan
{
    // 原版 SelectionFullscreenMinimap 给家具向外描 3.17 像素，2048 方图的正交半高为 18.2289 米。
    private const float Rim = .0564f;
    private readonly MinimapCamera _view;
    private readonly List<Vector3> _vertices = new();
    private readonly List<Vector2> _uv = new();
    private readonly List<int> _lines = new(), _furniture = new(), _ramp = new();
    private readonly Vector2 _solid, _along, _across;
    private readonly float _lineY, _rampY, _furnitureY;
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

        // 沿俯视相机的视线依次排开补线、原墙、箭头和家具。原墙的透明处不写深度，仍能看见桌面。
        float step = Camera.transform.forward.y * .02f;
        _lineY = Quad.position.y - step;
        _rampY = Quad.position.y + step;
        _furnitureY = Quad.position.y + 2 * step;

        // 原图东墙连续一笔，中心是实色。取 Quad 自身的 UV，缩放和偏移仍由原材质处理。
        _solid = (Vector2)Quad.InverseTransformPoint(new Vector3(6.165f, Quad.position.y, -14.465f)) + Vector2.one * .5f;
        _along = Quad.InverseTransformVector(Vector3.forward);
        _across = Quad.InverseTransformVector(Vector3.left);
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

    // 这里避开储藏室笼位和东南角的鼠窝，换图时仍由 Move 还原原版标签。
    internal Transform MoveStorageLabel()
    {
        var label = Map.Find("Text (TMP) (2)");
        Move(label, new Vector3(-2.9f, label.position.y, -19.75f) - label.position);
        return label;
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

    // 东墙取样范围长 6.72 米、宽 .60 米，含两边透明余量，实线约 .30 米。端点停在门框处。
    internal void Line(Vector3 a, Vector3 b) => Stroke(a, b, .60f, _lines, _lineY, wall: true);

    internal void Line(Vector3 a, Vector3 b, float width) => Stroke(a, b, width, _lines, _lineY);

    internal void FurnitureLine(Vector3 a, Vector3 b, float width) => Stroke(a, b, width, _furniture, _furnitureY);

    internal void RampLine(Vector3 a, Vector3 b, float width) => Stroke(a, b, width, _ramp, _rampY);

    private void Stroke(Vector3 a, Vector3 b, float width, List<int> indices, float y, bool wall = false)
    {
        a.y = b.y = y;
        var side = Vector3.Cross(b - a, Vector3.up).normalized * (width * .5f);
        var u = wall ? _along * Mathf.Min((b - a).magnitude * .5f, 3.36f) : Vector2.zero;
        var v = wall ? _across * (width * .5f) : Vector2.zero;
        Fan(indices, _vertices.Count);
        Vertex(a - side, _solid - u - v);
        Vertex(a + side, _solid - u + v);
        Vertex(b + side, _solid + u + v);
        Vertex(b - side, _solid + u - v);
    }

    internal void Outline(Vector3 center, float width, float depth) => Border(center, width, depth, Line);

    internal void FurnitureOutline(Vector3 center, float width, float depth, float stroke) =>
        Border(center, width, depth, (a, b) => FurnitureLine(a, b, stroke));

    private static void Border(Vector3 center, float width, float depth, Action<Vector3, Vector3> draw)
    {
        var halfWidth = Vector3.right * (width * .5f);
        var halfDepth = Vector3.forward * (depth * .5f);
        for (int i = -1; i <= 1; i += 2)
        {
            draw(center + i * halfDepth - halfWidth, center + i * halfDepth + halfWidth);
            draw(center + i * halfWidth - halfDepth, center + i * halfWidth + halfDepth);
        }
    }

    internal void Furniture(Vector3 center, float width, float depth) =>
        Furniture(center, Vector3.right * (width * .5f), Vector3.forward * (depth * .5f));

    internal void Furniture(Vector3 center, Vector3 halfWidth, Vector3 halfDepth)
    {
        // 桌面有横放、斜放和翻面。投影后按朝上的绕序填实，保留长边和窄边各自的方向。
        center.y = _furnitureY;
        halfWidth.y = halfDepth.y = 0;
        halfWidth += halfWidth.normalized * Rim;
        halfDepth += halfDepth.normalized * Rim;
        if (Vector3.Cross(halfWidth, halfDepth).y > 0)
            halfDepth = -halfDepth;
        Fan(_furniture, _vertices.Count);
        Vertex(center - halfWidth - halfDepth, _solid);
        Vertex(center - halfWidth + halfDepth, _solid);
        Vertex(center + halfWidth + halfDepth, _solid);
        Vertex(center + halfWidth - halfDepth, _solid);
    }

    internal void Furniture(Vector3 center, float radius)
    {
        const int sides = 20;
        center.y = _furnitureY;
        Fan(_furniture, _vertices.Count, sides);
        for (int i = 0; i < sides; i++)
        {
            float angle = i * (2 * Mathf.PI / sides);
            Vertex(center + new Vector3(Mathf.Cos(angle), 0, -Mathf.Sin(angle)) * (radius + Rim), _solid);
        }
    }

    private void Vertex(Vector3 point, Vector2 uv)
    {
        _vertices.Add(point);
        _uv.Add(uv);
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

    private static void Fan(List<int> indices, int first, int count = 4)
    {
        for (int i = first + 2; i < first + count; i++)
        {
            indices.Add(first);
            indices.Add(i - 1);
            indices.Add(i);
        }
    }

    private static void Build(Mesh mesh, List<Vector3> vertices, List<Vector2> uv, params List<int>[] layers)
    {
        mesh.SetVertices(vertices);
        mesh.SetUVs(0, uv);
        int count = 0;
        foreach (var layer in layers)
            if (layer.Count > 0)
                count++;
        mesh.subMeshCount = count;
        int slot = 0;
        foreach (var layer in layers)
            if (layer.Count > 0)
                mesh.SetTriangles(layer, slot++);
        mesh.RecalculateNormals();
    }

    internal void Label(Vector3 center, Transform original, float width = 6f, float height = 1f)
    {
        var copy = Object.Instantiate(original.gameObject, Root, false);
        Align(copy.GetComponent<TextMeshPro>(), center, width, height);
        copy.SetActive(true);
    }

    internal void Label(Vector3 center, Func<string> text, float width = 6f, float height = 1f, bool wrap = false)
    {
        var item = new GameObject("RatLab · Map label", typeof(RectTransform));
        item.layer = Root.gameObject.layer;
        item.transform.SetParent(Root, false);
        var label = item.AddComponent<TextMeshPro>();
        Align(label, center, width, height, wrap);
        _labels.Add((label, text));
    }

    // 原版房名的框高 2 米（5 × 0.4）。框再矮字会跟着缩小，和旁边的房名不一样大。窄房间改成折行。
    // 折行的框更高，名字短到只有一行时会放大，所以字号以旁边原版房名自动缩放后的实际大小封顶。
    private void Align(TextMeshPro label, Vector3 center, float width, float height, bool wrap = false)
    {
        var sample = Map.Find("Text (TMP)").GetComponent<TextMeshPro>();
        var rect = label.rectTransform;
        rect.localScale = sample.transform.localScale;
        rect.sizeDelta = new Vector2(width / rect.localScale.x, Mathf.Max(height, 2f) / rect.localScale.y);
        center.y = sample.transform.position.y;
        rect.SetPositionAndRotation(center, sample.transform.rotation);
        label.alignment = TextAlignmentOptions.Center;
        label.fontStyle = sample.fontStyle;
        label.textWrappingMode = wrap ? TextWrappingModes.Normal : TextWrappingModes.NoWrap;
        label.enableAutoSizing = true;
        label.fontSizeMin = 6;
        sample.ForceMeshUpdate(ignoreActiveState: true);
        label.fontSizeMax = sample.fontSize;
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
            var indices = new List<int>();
            foreach (var r in _paper)
            {
                Fan(indices, points.Count);
                points.Add(new Vector3(r.xMin, r.yMin));
                points.Add(new Vector3(r.xMin, r.yMax));
                points.Add(new Vector3(r.xMax, r.yMax));
                points.Add(new Vector3(r.xMax, r.yMin));
            }
            _cut = new Mesh { name = "RatLab · Floor plan" };
            Build(_cut, points, points.ConvertAll(p => new Vector2(p.x + .5f, p.y + .5f)), indices);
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
            _ink = new Mesh { name = "RatLab · Floor plan" };
            Build(_ink, _vertices, _uv, _lines, _furniture, _ramp);
            Root.gameObject.AddComponent<MeshFilter>().sharedMesh = _ink;
            var renderer = Root.gameObject.AddComponent<MeshRenderer>();
            var source = Quad.GetComponent<MeshRenderer>();
            var materials = new Material[_ink.subMeshCount];
            Array.Fill(materials, source.sharedMaterial);
            renderer.sharedMaterials = materials;
            renderer.renderingLayerMask = source.renderingLayerMask;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.allowOcclusionWhenDynamic = false;
            // 家具沿用原版 SelectionFullscreenMinimap 的 _InnerColor。坡面本身已有这个灰度，
            // 箭头与踏纹取它和墙色的中间值，只在有坡道的图上多用一个材质槽。
            int slot = _lines.Count > 0 ? 1 : 0;
            if (_furniture.Count > 0)
                Tint(.554717f);
            if (_ramp.Count > 0)
                Tint(.70f);

            void Tint(float grey)
            {
                var paint = new MaterialPropertyBlock();
                paint.SetColor("_UnlitColor", new Color(grey, grey, grey));
                renderer.SetPropertyBlock(paint, slot++);
            }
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
