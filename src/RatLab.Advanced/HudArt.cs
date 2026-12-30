using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using Object = UnityEngine.Object;

namespace RatLab.Advanced;

// All graphics live under the existing canvas. Refer to loaded sprites and fonts only.
internal static class HudArt
{
    public static readonly Color Gold = new Color32(255, 204, 74, 255);
    public static readonly Color Milk = new Color32(255, 242, 219, 255);
    public static readonly Color Ink = new Color32(25, 17, 15, 255);
    public static readonly Vector2 Top = new(.5f, 1f);
    public static readonly Vector2 Left = new(0f, 1f);
    public static readonly Vector2 Mid = new(.5f, .5f);
    // 判定提示共用准星上方的位置，避开左上任务清单和下方救援条。
    public static readonly Vector2 CheckPrompt = new(.5f, .7f);

    internal static GameMessageElement Notice(GameScreen screen, string text, float duration)
    {
        var notice = Object.Instantiate(screen.GameMessageElementPrefab, screen.GameMessageParent, false);
        notice.PlaySoundOnDestroy = false;
        notice.Timer = 10f - duration; // 原版计到 10 秒收起。
        notice.MessageText.text = text;
        return notice;
    }

    public static RectTransform Rect(Transform parent, string name, Vector2 anchor, float x, float y, float w, float h)
    {
        var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = rect.pivot = anchor;
        rect.sizeDelta = new Vector2(w, h);
        rect.anchoredPosition = new Vector2(x, y);
        return rect;
    }

    public static void Visible(Component target, bool show)
    {
        if (target && target.gameObject.activeSelf != show)
            target.gameObject.SetActive(show);
    }

    // 仅用于自己新建或克隆的独立对象。销毁延迟到帧末，重建前先隐藏旧控件。
    public static void DestroyOwned(Component target)
    {
        if (!target)
            return;
        Visible(target, false);
        Object.Destroy(target.gameObject);
    }

    public static Image Paint(RectTransform rect, Sprite sprite, Color color)
    {
        var image = rect.gameObject.AddComponent<Image>();
        image.raycastTarget = false;
        image.sprite = sprite;
        image.type = Image.Type.Sliced;
        image.color = color;
        return image;
    }

    public static TextMeshProUGUI Label(RectTransform rect, float size, Color color,
        TextAlignmentOptions align = TextAlignmentOptions.Left, bool outlined = false)
    {
        var label = rect.gameObject.AddComponent<TextMeshProUGUI>();
        var screen = GameCanvas.instance.GetScreen<GameScreen>();
        var source = screen.SprintBar.GetComponentInChildren<TextMeshProUGUI>(true);
        ApplyFont(label, source, outlined);
        label.fontSize = size;
        label.color = color;
        label.alignment = align;
        label.raycastTarget = false;
        label.richText = false;
        return label;
    }

    public static TextMeshProUGUI SingleLine(RectTransform rect, float size, float minimum, Color color,
        TextAlignmentOptions align = TextAlignmentOptions.Left, bool outlined = false)
    {
        var label = Label(rect, size, color, align, outlined);
        label.textWrappingMode = TextWrappingModes.NoWrap;
        label.fontSizeMax = size;
        label.fontSizeMin = minimum;
        label.enableAutoSizing = true;
        return label;
    }

    internal static void ApplyFont(TextMeshProUGUI label, TextMeshProUGUI source, bool outlined)
    {
        var font = FontManager.instance.GetFont(FontType.Regular);
        label.font = font;
        label.fontStyle = RatLab.API.TextTable.Language is "Chinese (Simplified)" or "Chinese (Traditional)"
            ? FontStyles.Bold : FontStyles.Bold | FontStyles.Italic;
        var material = source && source.font == font && source.fontSharedMaterial
            ? source.fontSharedMaterial : font ? font.material : null;
        if (material)
            label.fontSharedMaterial = material;
        if (outlined)
        {
            label.outlineColor = Color.black;
            label.outlineWidth = .24f;
        }
    }

    public static void Set(TextMeshProUGUI label, string text)
    {
        if (label.text != text)
            label.text = text;
    }

    // 右下角的原生行可同时显示两种设备。教程和小键帽只用当前输入方案。
    internal static string Binding(string action, bool pathOnly = false)
    {
        var input = InputController.instance;
        if (!input)
            return NativeHud.Unbound;
        var key = input.PlayerInput.actions[action];
        var bindings = key.bindings;
        for (int index = 0; index < bindings.Count; index++)
        {
            string path = bindings[index].effectivePath;
            if (string.IsNullOrEmpty(path) || bindings[index].isComposite || bindings[index].isPartOfComposite)
                continue;
            if (path.StartsWith("<Gamepad>", StringComparison.OrdinalIgnoreCase) != input.CurrentSchemeIsController)
                continue;
            if (pathOnly)
                return path;
            string display = key.GetBindingDisplayString(index);
            if (!string.IsNullOrWhiteSpace(display))
                return display;
        }
        return NativeHud.Unbound;
    }

    // 按短清单最后一行的实际字底排版。原版给文字留了固定高度和一个空行。
    internal static float TaskBottom(GameScreen screen)
    {
        var view = (RectTransform)screen.transform;
#if RATLAB_PRACTICE
        var lesson = RatLab.Practice.PracticeHud.LessonPanel;
        if (lesson && lesson.gameObject.activeInHierarchy && lesson.parent == view)
            return view.rect.yMax - view.InverseTransformPoint(lesson.TransformPoint(lesson.rect.min)).y;
#endif
        var list = screen.TodoText;
        if (!list || !list.isActiveAndEnabled)
            return 0;
        var lines = list.textInfo;
        for (int i = lines.lineCount - 1; i >= 0; i--)
        {
            var line = lines.lineInfo[i];
            if (line.visibleCharacterCount == 0)
                continue;
            var rect = list.rectTransform;
            var end = rect.TransformPoint(rect.rect.xMin, line.descender, 0);
            return view.rect.yMax - view.InverseTransformPoint(end).y;
        }
        return 0;
    }

    // 上方居中的短时牌面只避让有横向重叠的区域。原生通知、教学和任务仍由各自的所有者管理。
    internal static float TransientTop(GameScreen screen, float width)
    {
        var view = (RectTransform)screen.transform;
        var area = view.rect;
        float left = area.center.x - width * .5f;
        float top = 16;
        void Avoid(RectTransform rect)
        {
            if (!rect || !rect.gameObject.activeInHierarchy)
                return;
            var min = view.InverseTransformPoint(rect.TransformPoint(rect.rect.min));
            var max = view.InverseTransformPoint(rect.TransformPoint(rect.rect.max));
            if (min.x < left + width && max.x > left)
                top = Mathf.Max(top, area.yMax - min.y + 10);
        }

        Avoid(RoleIntro.Panel);
#if RATLAB_PRACTICE
        Avoid(RatLab.Practice.PracticeHud.LessonPanel);
        Avoid(RatLab.Practice.PracticeHud.RestaurantKeys);
#endif
        var list = screen.TodoText;
        if (list && list.isActiveAndEnabled &&
            view.InverseTransformPoint(list.rectTransform.TransformPoint(list.textBounds.max)).x > left)
            top = Mathf.Max(top, TaskBottom(screen) + 10);
        Avoid(NativeHud.LockPanel);
        var messages = screen.GameMessageParent;
        if (messages)
            for (int i = 0; i < messages.childCount; i++)
                Avoid(messages.GetChild(i) as RectTransform);
        return top;
    }

    public static Sprite Edge(GameScreen screen)
    {
        var image = screen.SprintBar.transform.parent.GetComponent<Image>();
        return image && image.sprite ? image.sprite : screen.SprintBar.sprite;
    }

    public static void Ribbon(GameScreen screen, RectTransform rect, Color fill)
    {
        Paint(rect, Edge(screen), Color.black);
        var inner = Rect(rect, "Paper", Mid, 0, 0, rect.sizeDelta.x - 10, rect.sizeDelta.y - 10);
        Paint(inner, screen.SprintBar.sprite, fill);
    }
}
