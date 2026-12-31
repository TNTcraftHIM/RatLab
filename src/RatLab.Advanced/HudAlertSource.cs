using System.Collections.Generic;
using RatLab.API;
using TMPro;
using UnityEngine;

namespace RatLab.Advanced;

internal static partial class NativeHud
{
    internal static RectTransform SkillPanel => _root;
}

internal static partial class PoisonAlarm
{
    // 原版空 ID 每次同步追加一个新锚点。只在毒饵私信调用返回时认领这一个。
    static partial void MarkSource(GameScreen screen, Vector3 point)
    {
        var parent = screen.AlertMessageParent;
        if (parent && parent.childCount > 0 &&
            parent.GetChild(parent.childCount - 1).TryGetComponent<AlertMessageElement>(out var marker) &&
            marker.Id == null && marker.WorldPos == point)
            HudAlertSource.Attach(marker, "poison");
    }
}

// 叹号、提示音、位置和退场都由原版管理。来源牌只随当前厨师看到的同一个锚点存活。
internal static class HudAlertSource
{
    internal const string Sentry = "sentry", Trap = "trap";
    internal const string Badge = "RatLab · Alert source";
    private static readonly TextTable Copy = new(typeof(HudAlertSource), "alerts");

    internal static void Attach(AlertMessageElement marker, string source)
    {
        if (!marker || !LocalView.InMatch || !GameCanvas.instance || GameCanvas.instance.ShowLoadingScreen ||
            GameCanvas.instance.CurrentScreen is not GameScreen screen || marker.transform.parent != screen.AlertMessageParent ||
            GameManager.instance.GetControlledPlayerController() is not ChefController chef ||
            !chef || !chef.IsOwner || !chef.IsControlled || chef.IsBotVar.Value)
            return;

        bool trap = source == Trap;
        string caption = trap ? NativeHud.Text["trap.source"] : Copy[source];
        float width = caption.Length > 12 ? 164 : 128;
        var tag = HudArt.Rect(marker.transform, trap ? TrapSource.Badge : Badge, HudArt.Mid, 0, -46, width, 30);
        HudArt.Paint(tag, null, HudArt.Ink);
        if (trap)
            Jaws(tag);
        var label = HudArt.SingleLine(HudArt.Rect(tag, "Source", HudArt.Mid, trap ? 17 : 0, 0, trap ? 90 : width - 6, 28),
            20, 13, HudArt.Milk, TextAlignmentOptions.Center);
        HudArt.Set(label, caption);
        var placement = tag.gameObject.AddComponent<TrapSourcePosition>();
        placement.Screen = screen;
        placement.Chef = chef;
        placement.Epoch = Session.Epoch;
    }

    private static void Jaws(RectTransform tag)
    {
        void Bar(string name, float x, float y, float w, float h, float angle = 0)
        {
            var part = HudArt.Rect(tag, name, HudArt.Mid, x, y, w, h);
            part.localRotation = Quaternion.Euler(0, 0, angle);
            HudArt.Paint(part, null, HudArt.Gold);
        }
        Bar("Base", -44, -9, 30, 3);
        Bar("Left jaw", -53, 0, 20, 3, -60);
        Bar("Right jaw", -35, 0, 20, 3, 60);
        Bar("Left tooth", -54, 7, 6, 3);
        Bar("Right tooth", -34, 7, 6, 3);
        Bar("Pressure plate", -44, 1, 8, 4);
    }
}

// 同屏牌子逐帧共用已占的画布矩形。原版边缘箭头转动时文字仍保持正向。
[DefaultExecutionOrder(500)]
internal sealed class TrapSourcePosition : MonoBehaviour
{
    private static readonly List<Rect> Occupied = new();
    private static readonly Vector3[] Corners = new Vector3[4];
    private static int _frame;
    internal GameScreen Screen;
    internal ChefController Chef;
    internal uint Epoch;

    private void LateUpdate()
    {
        if (!Chef || !Chef.IsControlled || !Chef.IsOwner || !LocalView.InMatch || Session.Epoch != Epoch)
        {
            gameObject.SetActive(false);
            return;
        }
        var anchor = transform.parent;
        if (!Screen || Screen.transform is not RectTransform view || !anchor || anchor.localScale.x < .01f)
            return;
        if (_frame != Time.frameCount)
        {
            _frame = Time.frameCount;
            Occupied.Clear();
            Reserve(view, Screen.RatStatusPanel);
            Reserve(view, Screen.RatingControl);
            // 技能栏会随鼠数挪到评分右边。提示和状态行有时还会超出技能根框。
            var skills = NativeHud.SkillPanel;
            if (skills && skills.gameObject.activeInHierarchy)
            {
                Reserve(view, skills);
                for (int i = 0; i < skills.childCount; i++)
                    if (skills.GetChild(i) is RectTransform row && row.gameObject.activeSelf &&
                        row.TryGetComponent<TextMeshProUGUI>(out var text) && !string.IsNullOrEmpty(text.text))
                        Reserve(view, row);
            }
        }

        var point = view.InverseTransformPoint(anchor.position);
        var area = view.rect;
        var size = ((RectTransform)transform).rect.size * Mathf.Max(1, anchor.localScale.x) + new Vector2(6, 4);
        point.x = Mathf.Clamp(point.x, area.xMin + size.x / 2, area.xMax - size.x / 2);
        // 保留原版叹号的方向。上下都被挡住时，试评分框右侧的同一行。
        var below = new Vector2(point.x, point.y - 46);
        var above = new Vector2(point.x, point.y + 46);
        var right = new Vector2(point.x + size.x / 2 + 32, Mathf.Clamp(point.y, area.yMin + size.y / 2, area.yMax - size.y / 2));
        for (int i = 0; i <= Occupied.Count; i++)
            if (Place(ref below, Vector2.down) || Place(ref above, Vector2.up) || Place(ref right, Vector2.right))
                return;
        transform.localScale = Vector3.zero;

        bool Place(ref Vector2 center, Vector2 direction)
        {
            var box = new Rect(center - size / 2, size);
            if (box.xMin < area.xMin || box.xMax > area.xMax || box.yMin < area.yMin || box.yMax > area.yMax)
                return false;
            foreach (var other in Occupied)
                if (box.Overlaps(other))
                {
                    if (direction.x > 0)
                        center.x = other.xMax + size.x / 2 + 1;
                    else
                        center.y = direction.y > 0 ? other.yMax + size.y / 2 + 1 : other.yMin - size.y / 2 - 1;
                    return false;
                }
            Occupied.Add(box);
            transform.localScale = Vector3.one;
            transform.SetPositionAndRotation(view.TransformPoint(new Vector3(center.x, center.y, point.z)), view.rotation);
            return true;
        }
    }

    private static void Reserve(RectTransform view, RectTransform panel)
    {
        if (!panel || !panel.gameObject.activeInHierarchy)
            return;
        panel.GetWorldCorners(Corners);
        Vector2 min = view.InverseTransformPoint(Corners[0]), max = min;
        for (int i = 1; i < Corners.Length; i++)
        {
            Vector2 point = view.InverseTransformPoint(Corners[i]);
            min = Vector2.Min(min, point);
            max = Vector2.Max(max, point);
        }
        Occupied.Add(new Rect(min, max - min));
    }
}
