using System;
using System.Collections.Generic;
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
    // 量自原版：右下按键行、左上任务清单和右上消息都是 26 号白字。长句最多缩到它的八成。
    internal const float RowSize = 26, SmallestRow = 21, RowHeight = 34;
    // 右下按键行的键帽是 22 号，不加粗。
    internal const float KeySize = 22;
    // 原版饥饿条的红橙，只用来写危险。
    internal static readonly Color Danger = new Color32(255, 97, 76, 255);
    private static readonly Dictionary<(TMP_FontAsset Font, Material Base), Material> OutlinedMaterials = new();
    private static readonly Dictionary<string, (string Path, int Device, string Label)> BindingCache = new();

    internal static float FitWidthScale(Rect area, float baseWidth, float margin = 24f)
    {
        if (baseWidth <= 0f)
            return 1f;
        return area.width > margin ? Mathf.Clamp01((area.width - margin) / baseWidth) : .5f;
    }

    internal static GameMessageElement Notice(GameScreen screen, string text, float duration)
    {
        var notice = Object.Instantiate(screen.GameMessageElementPrefab, screen.GameMessageParent, false);
        notice.PlaySoundOnDestroy = false;
        notice.Timer = 10f - duration; // 原版计到 10 秒收起。
        notice.MessageText.richText = false;
        notice.MessageText.parseCtrlCharacters = false;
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
        label.overflowMode = TextOverflowModes.Ellipsis;
        label.parseCtrlCharacters = false;
        label.fontSizeMax = size;
        label.fontSizeMin = minimum;
        label.enableAutoSizing = true;
        return label;
    }

    // 对局里压在场景上的一行字，和原版右下按键行同样大小、同样粗细。
    public static TextMeshProUGUI Row(RectTransform rect, TextAlignmentOptions align = TextAlignmentOptions.Left) =>
        SingleLine(rect, RowSize, SmallestRow, Color.white, align, outlined: true);

    // 描边会往字里吃，笔画比原版细一圈。改在字底下垫一层放大的黑影，字面和原版一样粗，压在亮处也看得清。
    private static Material OutlinedMaterial(TMP_FontAsset font, Material baseMaterial)
    {
        PruneOutlinedMaterials();
        var key = (font, baseMaterial);
        if (OutlinedMaterials.TryGetValue(key, out var cached) && cached)
        {
            if (cached.mainTexture != baseMaterial.mainTexture)
                cached.mainTexture = baseMaterial.mainTexture;
            return cached;
        }
        ShaderUtilities.GetShaderPropertyIDs();
        var outlined = new Material(baseMaterial)
        {
            name = baseMaterial.name + " (RatLab Outlined)",
            hideFlags = HideFlags.DontSave
        };
        outlined.EnableKeyword(ShaderUtilities.Keyword_Underlay);
        outlined.SetColor(ShaderUtilities.ID_UnderlayColor, new Color(0, 0, 0, .85f));
        outlined.SetFloat(ShaderUtilities.ID_UnderlayOffsetX, 0);
        outlined.SetFloat(ShaderUtilities.ID_UnderlayOffsetY, 0);
        outlined.SetFloat(ShaderUtilities.ID_UnderlayDilate, .7f);
        outlined.SetFloat(ShaderUtilities.ID_UnderlaySoftness, .3f);
        ShaderUtilities.UpdateShaderRatios(outlined);
        OutlinedMaterials[key] = outlined;
        return outlined;
    }

    private static void PruneOutlinedMaterials()
    {
        if (OutlinedMaterials.Count == 0)
            return;
        List<(TMP_FontAsset Font, Material Base)> stale = null;
        foreach (var pair in OutlinedMaterials)
        {
            if (pair.Key.Font && pair.Key.Base && pair.Value)
                continue;
            if (pair.Value)
                Object.Destroy(pair.Value);
            stale ??= new();
            stale.Add(pair.Key);
        }
        if (stale == null)
            return;
        foreach (var key in stale)
            OutlinedMaterials.Remove(key);
    }

    internal static void ClearOutlinedMaterials()
    {
        foreach (var material in OutlinedMaterials.Values)
            if (material)
                Object.Destroy(material);
        OutlinedMaterials.Clear();
    }

    internal static void ApplyFont(TextMeshProUGUI label, TextMeshProUGUI source, bool outlined)
    {
        var font = FontManager.instance ? FontManager.instance.GetFont(FontType.Regular) : null;
        label.font = font;
        // 原版的西文只有条里的字是斜的，右下按键行是正的。压在场景上的字照按键行写。
        label.fontStyle = outlined || RatLab.API.TextTable.Language is "Chinese (Simplified)" or "Chinese (Traditional)"
            ? FontStyles.Bold : FontStyles.Bold | FontStyles.Italic;
        var baseMaterial = source && source.font == font && source.fontSharedMaterial
            ? source.fontSharedMaterial : font ? font.material : null;
        if (!baseMaterial)
            return;
        label.fontSharedMaterial = outlined ? OutlinedMaterial(font, baseMaterial) : baseMaterial;
    }

    public static void Set(TextMeshProUGUI label, string text)
    {
        if (label.text != text)
            label.text = text;
    }

    internal static void ClearBindings() => BindingCache.Clear();

    // 右下角原生行可同时显示两种设备。小键帽按当前设备取词，每个动作只保留最近一次显示值。
    internal static string Binding(string action, bool pathOnly = false)
    {
        var input = InputController.instance;
        if (!input || !input.PlayerInput || !input.PlayerInput.actions || string.IsNullOrEmpty(action))
            return NativeHud.Unbound;
        var key = input.PlayerInput.actions[action];
        var bindings = key.bindings;
        bool controller = input.CurrentSchemeIsController;
        for (int i = 0; i < bindings.Count; i++)
        {
            var binding = bindings[i];
            string path = binding.effectivePath;
            if (string.IsNullOrEmpty(path) || binding.isComposite || binding.isPartOfComposite ||
                path.StartsWith("<Gamepad>", StringComparison.OrdinalIgnoreCase) != controller)
                continue;
            if (pathOnly)
                return path;
            int device = controller && Gamepad.current != null ? Gamepad.current.deviceId : 0;
            if (BindingCache.TryGetValue(action, out var cached) && cached.Path == path && cached.Device == device)
                return cached.Label;
            string display = key.GetBindingDisplayString(i);
            if (string.IsNullOrWhiteSpace(display))
                continue;
            BindingCache[action] = (path, device, display);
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

    // 开场说明和厨师选项一起避让消息列。即使已有多条通知，也要把准星留给玩家。
    internal static void PlaceOpening(GameScreen screen, RectTransform panel, float width, float top, float margin)
    {
        var area = ((RectTransform)screen.transform).rect;
        float scale = FitWidthScale(area, width, margin);
        panel.localScale = Vector3.one * scale;
        float y = TransientTop(screen, width * scale, panel);
        float limit = Mathf.Max(top, area.height * .5f - panel.sizeDelta.y * scale - 8);
        panel.anchoredPosition = new Vector2(0, -Mathf.Clamp(y, top, limit));
    }

    // 上方居中的短时牌面只避让有横向重叠的区域。原生通知、教学和任务仍由各自的所有者管理。
    internal static float TransientTop(GameScreen screen, float width, RectTransform self = null)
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

        if (RoleIntro.Panel != self)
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
