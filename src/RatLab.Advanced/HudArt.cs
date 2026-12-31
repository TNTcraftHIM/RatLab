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
    private const float DefaultOutlineWidth = .24f;
    private static readonly Dictionary<(TMP_FontAsset Font, Material Base, int Width), Material> OutlinedMaterials = new();
    private static readonly Dictionary<(string Action, bool PathOnly, bool Controller, int Device), string> BindingCache = new();
    private static InputActionAsset _bindingActions;
    private static int _bindingVersion, _cachedBindingVersion;
    private static bool _bindingSubscribed;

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

    private static Material OutlinedMaterial(TMP_FontAsset font, Material baseMaterial, float outlineWidth)
    {
        if (!font || !baseMaterial)
            return baseMaterial;
        PruneOutlinedMaterials();
        int widthKey = Mathf.RoundToInt(outlineWidth * 1000f);
        var key = (font, baseMaterial, widthKey);
        if (OutlinedMaterials.TryGetValue(key, out var cached))
        {
            if (cached)
            {
                if (cached.mainTexture != baseMaterial.mainTexture)
                    cached.mainTexture = baseMaterial.mainTexture;
                return cached;
            }
            OutlinedMaterials.Remove(key);
        }
        ShaderUtilities.GetShaderPropertyIDs();
        var outlined = new Material(baseMaterial)
        {
            name = baseMaterial.name + " (RatLab Outlined)",
            hideFlags = HideFlags.DontSave
        };
        outlined.EnableKeyword(ShaderUtilities.Keyword_Outline);
        if (outlined.HasProperty(ShaderUtilities.ID_OutlineColor))
            outlined.SetColor(ShaderUtilities.ID_OutlineColor, Color.black);
        if (outlined.HasProperty(ShaderUtilities.ID_OutlineWidth))
            outlined.SetFloat(ShaderUtilities.ID_OutlineWidth, outlineWidth);
        if (outlined.HasProperty(ShaderUtilities.ID_GradientScale))
            ShaderUtilities.UpdateShaderRatios(outlined);
        OutlinedMaterials[key] = outlined;
        return outlined;
    }

    private static void PruneOutlinedMaterials()
    {
        if (OutlinedMaterials.Count == 0)
            return;
        List<(TMP_FontAsset Font, Material Base, int Width)> stale = null;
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
        if (_bindingSubscribed)
        {
            InputSystem.onActionChange -= OnBindingChange;
            _bindingSubscribed = false;
        }
        BindingCache.Clear();
        _bindingActions = null;
        _cachedBindingVersion = _bindingVersion;
    }

    internal static void ApplyFont(TextMeshProUGUI label, TextMeshProUGUI source, bool outlined)
    {
        var font = FontManager.instance ? FontManager.instance.GetFont(FontType.Regular) : null;
        label.font = font;
        label.fontStyle = RatLab.API.TextTable.Language is "Chinese (Simplified)" or "Chinese (Traditional)"
            ? FontStyles.Bold : FontStyles.Bold | FontStyles.Italic;
        var baseMaterial = source && source.font == font && source.fontSharedMaterial
            ? source.fontSharedMaterial : font ? font.material : null;
        if (!baseMaterial)
            return;
        var material = outlined ? OutlinedMaterial(font, baseMaterial, DefaultOutlineWidth) : baseMaterial;
        if (material)
            label.fontSharedMaterial = material;
    }

    public static void Set(TextMeshProUGUI label, string text)
    {
        if (label.text != text)
            label.text = text;
    }

    private static void OnBindingChange(object source, InputActionChange change)
    {
        if (change == InputActionChange.BoundControlsChanged)
            _bindingVersion++;
    }

    // 右下角的原生行可同时显示两种设备。教程和小键帽只用当前输入方案。
    internal static string Binding(string action, bool pathOnly = false)
    {
        var input = InputController.instance;
        if (!input || !input.PlayerInput || !input.PlayerInput.actions || string.IsNullOrEmpty(action))
            return NativeHud.Unbound;
        var actions = input.PlayerInput.actions;
        if (!_bindingSubscribed)
        {
            InputSystem.onActionChange += OnBindingChange;
            _bindingSubscribed = true;
        }
        if (!ReferenceEquals(_bindingActions, actions) || _cachedBindingVersion != _bindingVersion || BindingCache.Count >= 64)
        {
            BindingCache.Clear();
            _bindingActions = actions;
            _cachedBindingVersion = _bindingVersion;
        }
        bool controller = input.CurrentSchemeIsController;
        int device = controller && Gamepad.current != null ? Gamepad.current.deviceId : 0;
        var cacheKey = (action, pathOnly, controller, device);
        if (BindingCache.TryGetValue(cacheKey, out string cached))
            return cached ?? NativeHud.Unbound;

        var key = actions[action];
        var bindings = key.bindings;
        string resolved = null;
        for (int index = 0; index < bindings.Count; index++)
        {
            string path = bindings[index].effectivePath;
            if (string.IsNullOrEmpty(path) || bindings[index].isComposite || bindings[index].isPartOfComposite)
                continue;
            if (path.StartsWith("<Gamepad>", StringComparison.OrdinalIgnoreCase) != controller)
                continue;
            if (pathOnly)
            {
                resolved = path;
                break;
            }
            string display = key.GetBindingDisplayString(index);
            if (!string.IsNullOrWhiteSpace(display))
            {
                resolved = display;
                break;
            }
        }
        BindingCache[cacheKey] = resolved;
        return resolved ?? NativeHud.Unbound;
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
