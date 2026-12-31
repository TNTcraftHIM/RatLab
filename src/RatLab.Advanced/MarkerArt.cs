using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace RatLab.Advanced;

// 沿用原版锚点的投影、贴边和回收。路标指向目的地，爪印只显示采样当时的位置。
internal static partial class NativeHud
{
    private static void Signpost(AlertMessageElement marker, TextMeshProUGUI label) =>
        Symbol<Destination>(marker, "Signpost", 40, HudArt.Gold, label).Caption = label;

    internal static readonly Color32 PawTint = new(HudCueRules.PawColor.R, HudCueRules.PawColor.G, HudCueRules.PawColor.B, 255);

    private static void LastPosition(AlertMessageElement marker)
    {
        // 同名警报可以续时，但不可叠画，也不能借续时把旧报点画成新位置。
        if (!marker || marker.GetComponentInChildren<PawPrint>(true))
            return;
        var icon = Symbol<PawPrint>(marker, "Last position", 44, PawTint);
        // 内鬼端每帧重置原生锚点的计时。图案只按收到时的剩余时长淡出，不随之刷新。
        icon.CrossFadeAlpha(.32f, marker.MaxTime, false);
    }

    private static T Symbol<T>(AlertMessageElement marker, string name, int size, Color color,
        TextMeshProUGUI label = null) where T : Graphic
    {
        marker.SetAngle = false;
        marker.ShakeTime = float.MaxValue;
        // 黑圈和叹号分属两层。导航短名仍在原位，内鬼的姓名已移到独立图层。
        foreach (var layer in marker.GetComponentsInChildren<Graphic>(true))
            if (layer is Image || layer is TMP_Text text && text != label && text.text?.Trim() is "!" or "！")
                layer.enabled = false;
        var rect = HudArt.Rect(marker.transform, name, HudArt.Mid, 0, 0, size, size);
        var icon = rect.gameObject.AddComponent<T>();
        icon.color = color;
        icon.raycastTarget = false;
        return icon;
    }

    // 和地面的鼠迹一样，四趾向外张。深色轮廓与掌垫共边，半透明时也不会透出底色。
    private sealed class PawPrint : Graphic
    {
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var edge = new Color32(14, 32, 72, 255);
            Pad(new Vector2(0, -10), 11, 8.5f, 0);
            for (int side = -1; side <= 1; side += 2)
            {
                Pad(new Vector2(side * 5.75f, 12), 3, 6, side * .15f);
                Pad(new Vector2(side * 15, 5), 3, 4.5f, side * .45f);
            }

            void Pad(Vector2 center, float width, float height, float lean)
            {
                const int sides = 20;
                int start = mesh.currentVertCount;
                mesh.AddVert(center, color, Vector2.zero);
                for (int i = 0; i < sides; i++)
                {
                    float angle = i * (2 * Mathf.PI / sides);
                    float x = Mathf.Sin(angle), y = Mathf.Cos(angle);
                    if (lean == 0)
                        x *= 1 - .3f * y; // 掌根宽，趾尖窄。
                    var rim = center + new Vector2(width * x + lean * height * y, height * y);
                    mesh.AddVert(rim, color, Vector2.zero);
                    mesh.AddVert(rim, edge, Vector2.zero);
                    mesh.AddVert(rim + new Vector2(x, y) * 2, edge, Vector2.zero);
                }
                for (int i = 0; i < sides; i++)
                {
                    int a = start + 1 + i * 3, b = start + 1 + (i + 1) % sides * 3;
                    mesh.AddTriangle(start, a, b);
                    mesh.AddTriangle(a + 1, a + 2, b + 2);
                    mesh.AddTriangle(a + 1, b + 2, b + 1);
                }
            }
        }
    }

    [DefaultExecutionOrder(500)]
    private sealed class Destination : Graphic
    {
        internal TextMeshProUGUI Caption;

        // 原版在 LateUpdate 投影路标。只移动同一锚点下的短名，靠底时改放上方。
        private void LateUpdate()
        {
            if (!Caption || !_screen || _screen.transform is not RectTransform view || transform.parent.localScale.x < .01f)
                return;
            var area = view.rect;
            var label = Caption.rectTransform;
            var size = label.rect.size;
            size.x = Mathf.Min(size.x, Caption.preferredWidth + 12);
            float scale = Mathf.Max(1, transform.parent.localScale.x);
            float fit = HudArt.FitWidthScale(area, size.x * scale);
            label.localScale = Vector3.one * fit;
            var margin = size * (.5f * scale * fit) + new Vector2(12, 12);
            var point = view.InverseTransformPoint(rectTransform.position);
            point.x = Mathf.Clamp(point.x, area.xMin + margin.x, area.xMax - margin.x);
            float offset = 42 * scale;
            point.y += point.y - offset < area.yMin + margin.y ? offset : -offset;
            point.y = Mathf.Clamp(point.y, area.yMin + margin.y, area.yMax - margin.y);
            label.position = view.TransformPoint(point);
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            Draw(1.5f, new Color32(32, 56, 58, 255));
            Draw(0, color);

            void Draw(float edge, Color32 fill)
            {
                Panel(-2, 15, 2, -17);
                Panel(-6, -15, 6, -18);
                Panel(-15, 11, 11, -1);
                int end = mesh.currentVertCount;
                mesh.AddVert(new Vector2(18 + edge, 5), fill, Vector2.zero);
                mesh.AddTriangle(end - 3, end, end - 2);

                void Panel(float left, float top, float right, float bottom)
                {
                    int i = mesh.currentVertCount;
                    mesh.AddVert(new Vector2(left - edge, top + edge), fill, Vector2.zero);
                    mesh.AddVert(new Vector2(right + edge, top + edge), fill, Vector2.zero);
                    mesh.AddVert(new Vector2(right + edge, bottom - edge), fill, Vector2.zero);
                    mesh.AddVert(new Vector2(left - edge, bottom - edge), fill, Vector2.zero);
                    mesh.AddTriangle(i, i + 1, i + 2);
                    mesh.AddTriangle(i, i + 2, i + 3);
                }
            }
        }
    }
}
