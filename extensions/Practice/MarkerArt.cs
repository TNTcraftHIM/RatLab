using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace RatLab.Advanced;

// 只随练习房编译。原版锚点负责投影、贴边和回收，报点的世界坐标只在创建时取一次。
internal static partial class NativeHud
{
    private const bool HuntSound = false;

    private static AlertMessageElement ReportPoint(GameScreen screen, Vector3 point, string id, float seconds, bool sound)
    {
        if (sound)
        {
            // 原版到 Start 才登记新锚点。只查旧点，新建时直接保留克隆引用。
            var existing = screen.GetAlertWithId(id);
            if (existing)
            {
                existing.ResetTime();
                return existing;
            }
            screen.AlertSound.Play(point);
        }
        var marker = NewPoint(screen, point, id, seconds);
        LastPosition(marker);
        return marker;
    }

    static partial void LastPosition(AlertMessageElement marker) =>
        Symbol<Sighting>(marker, "Last position", 44, new Color32(255, 183, 74, 255));

    static partial void Signpost(AlertMessageElement marker, TextMeshProUGUI label) =>
        Symbol<Destination>(marker, "Signpost", 40, HudArt.Gold, label);

    private static void Symbol<T>(AlertMessageElement marker, string name, int size, Color color,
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
    }

    private sealed class Sighting : Graphic
    {
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var edge = new Color32(56, 41, 24, 255);
            var axis = Vector2.up;
            for (int side = 0; side < 4; side++)
            {
                mesh.AddVert(axis * 22, edge, Vector2.zero);
                mesh.AddVert(axis * 19.5f, color, Vector2.zero);
                mesh.AddVert(axis * 15, color, Vector2.zero);
                mesh.AddVert(axis * 12.5f, edge, Vector2.zero);
                axis = new Vector2(axis.y, -axis.x);
            }
            for (int side = 0; side < 4; side++)
                for (int band = 0; band < 3; band++)
                {
                    int a = side * 4 + band;
                    int b = (a + 4) % 16;
                    mesh.AddTriangle(a, b, b + 1);
                    mesh.AddTriangle(a, b + 1, a + 1);
                }
        }
    }

    private sealed class Destination : Graphic
    {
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
