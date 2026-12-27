using UnityEngine;
using UnityEngine.UI;

namespace RatLab.Advanced;

/// <summary>有场景深度的世界画布。纸面不创建碰撞器、交互组件或网络对象。</summary>
internal sealed class TicketPaper : MonoBehaviour
{
    private double _until;

    public static GameObject Show(Vector3 center, Quaternion rotation, double until)
    {
        var paper = new GameObject("RatLab · 小票封条", typeof(RectTransform), typeof(Canvas));
        paper.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
        var rect = (RectTransform)paper.transform;
        float w = TicketRules.HalfWidth * 2000f;
        float h = TicketRules.HalfDepth * 2000f;
        rect.sizeDelta = new Vector2(w, h);
        rect.localScale = Vector3.one * .001f;
        rect.SetPositionAndRotation(center + Vector3.up * .01f, rotation * Quaternion.Euler(90, 0, 0));

        void Bar(float x, float y, float width, float height, Color color)
        {
            var mark = HudArt.Rect(rect, "票纹", HudArt.Mid, x, y, width, height).gameObject.AddComponent<Image>();
            mark.raycastTarget = false;
            mark.color = color;
        }

        Color red = new Color32(216, 51, 23, 255);
        Bar(0, 0, w, h, red);
        Bar(0, 0, w - 24, h - 26, HudArt.Milk);
        for (int side = -1; side <= 1; side += 2)
        {
            Bar(side * (w / 2 - 65), 0, 56, h - 55, red);
            for (int i = -2; i <= 2; i++)
                Bar(side * (w / 2 - 128), i * 29, 12, 15, HudArt.Ink);
            for (int i = 0; i < 10; i++)
                Bar(side * (100 + i * 56), 0, i % 3 == 0 ? 24 : 14, i % 2 == 0 ? 100 : 64, HudArt.Ink);
        }
        Bar(0, 18, 32, 74, red);
        Bar(0, -42, 32, 28, red);
        paper.AddComponent<TicketPaper>()._until = until;
        return paper;
    }

    private void LateUpdate()
    {
        var game = GameManager.instance;
        if (!game || !game.NetworkManager || game.NetworkManager.ServerTime.Time >= _until)
            Destroy(gameObject);
    }
}
