using System.Collections.Generic;
using RatLab.API;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace RatLab.Config;

// 板子用到的小零件：原版圆角图、原版按钮、原版字体。控件按行复用，点击只消费一次。
internal sealed partial class Board
{
    private static readonly Color Cream = new Color32(255, 243, 227, 255);
    private static readonly Color PaperWhite = new Color32(255, 250, 241, 255);
    private static readonly Color Wheat = new Color32(237, 215, 185, 255);
    private static readonly Color Line = new Color32(217, 189, 151, 255);
    private static readonly Color Gold = new Color32(255, 203, 73, 255);
    private static readonly Color Ink = new Color32(32, 23, 17, 255);
    private static readonly Color Brown = new Color32(109, 74, 41, 255);
    private static readonly Color Faded = new Color32(160, 135, 105, 255);
    private static readonly Color Tack = new Color32(232, 80, 58, 255);
    private static readonly Color Sticky = new Color32(255, 217, 90, 255);
    private static readonly Color Teal = new Color32(191, 239, 230, 255);
    private static readonly Color Leaf = new Color32(88, 199, 119, 255);
    // 盖住后面的原版设置页。
    private static readonly Color Backdrop = new Color32(52, 30, 26, 255);

    private Sprite _sprite;
    private TMP_FontAsset _font;
    private Key _pressed;

    private sealed class Key
    {
        public CustomButton Button;
        public RectTransform Root, Knob;
        public Image Fill;
        public TextMeshProUGUI Text;

        public void Display(string caption, bool enabled, Color tint, Color? ink = null)
        {
            Button.ButtonEnabled = enabled;
            Tint(Fill, enabled && Button.Hovered ? Color.white : tint);
            Tint(Text, enabled ? ink ?? Ink : Faded);
            if (Text.text != caption)
                Text.text = caption;
        }

        public void Show(bool visible)
        {
            if (Root.gameObject.activeSelf != visible)
                Root.gameObject.SetActive(visible);
        }
    }

    private Key Button(Transform parent, float x, float y, float width, float height, float size = 24f, System.Action click = null)
    {
        var root = Rect(parent, "Control", x, y, width, height);
        var key = new Key
        {
            Root = root,
            Fill = Paper(root, Cream, 4),
            Text = Label(root, 0, 0, width, height, size, TextAlignmentOptions.Center),
            Button = root.gameObject.AddComponent<CustomButton>()
        };
        key.Button.SelectableWithController = false;
        key.Button.transition = Selectable.Transition.None;
        // 键盘和手柄能停的控件每帧由 Wire 连线，其余的不参与导航。
        key.Button.navigation = new Navigation { mode = Navigation.Mode.None };
        key.Button.Clicked += click ?? (() =>
        {
            // 原版按钮在确认键按下时，鼠标悬停着的那个也会响。键盘和手柄的确认只算给选中的控件。
            if (!InputController.instance.SubmitTriggered() || key.Button.IsSelected)
                _pressed = key;
        });
        return key;
    }

    // 开关：一条圆角槽，圆钮在右是开，在左是关，槽里另有「开启」「关闭」两个字。
    private Key Switch(Transform parent, float x, float y)
    {
        var key = Button(parent, x, y, SwitchWidth, SwitchHeight, 20f);
        key.Text.textWrappingMode = TextWrappingModes.NoWrap;
        key.Knob = Rect(key.Root, "Knob", 0, 0, KnobSize, KnobSize);
        Paper(key.Knob, PaperWhite, 5).transform.parent.GetComponent<Image>().raycastTarget = false;
        return key;
    }

    private void Flip(Key key, bool on)
    {
        key.Display(Plugin.Copy[on ? "toggle.on" : "toggle.off"], true, on && !Muted ? Gold : Wheat, Muted ? Faded : on ? Ink : Brown);
        Move(key.Knob, on ? SwitchWidth - KnobSize - 8f : 8f, (SwitchHeight - KnobSize) / 2);
        var margin = on ? new Vector4(6, 0, KnobSize + 8, 0) : new Vector4(KnobSize + 8, 0, 6, 0);
        if (key.Text.margin != margin)
            key.Text.margin = margin;
    }

    // 滑条用引擎自带的 Slider：拖圆钮、点轨道都由它管，这里只摆出轨道、已走的一段和圆钮。
    private Slider Slide(Transform parent, float x, float y, float width, out RectTransform tick)
    {
        var root = Rect(parent, "Slider", x, y, width, ControlHeight);
        // 透明底图让整条都接得住点击。
        root.gameObject.AddComponent<Image>().color = Color.clear;
        float top = (ControlHeight - TrackHeight) / 2;
        Paper(Rect(root, "Track", 0, top, width, TrackHeight), Wheat, 3).transform.parent.GetComponent<Image>().raycastTarget = false;
        var bar = Patch(Rect(root, "Fill", 3, top + 3, width - 6, TrackHeight - 6), "Bar", 0, 0, 0, 0, Gold, rounded: true);
        // 默认值在轨道下面的小刻度。
        tick = Patch(root, "Default", 0, ControlHeight - 10, 4, 9, Brown).rectTransform;
        var run = Rect(root, "Run", KnobSize / 2, 0, width - KnobSize, ControlHeight);
        var knob = Rect(run, "Knob", 0, 0, KnobSize, KnobSize - ControlHeight);
        knob.pivot = new Vector2(.5f, .5f);
        Paper(knob, PaperWhite, 5).transform.parent.GetComponent<Image>().raycastTarget = false;
        var slider = root.gameObject.AddComponent<Slider>();
        slider.transition = Selectable.Transition.None;
        slider.navigation = new Navigation { mode = Navigation.Mode.None };
        slider.fillRect = bar.rectTransform;
        slider.handleRect = knob;
        slider.wholeNumbers = true;
        slider.minValue = 0;
        return slider;
    }

    private static void Paint(RawImage image, Icon? icon)
    {
        if (icon is not { } art)
        {
            if (image.enabled)
                image.enabled = false;
            return;
        }
        if (image.texture != art.Texture)
            image.texture = art.Texture;
        if (image.uvRect != art.Area)
            image.uvRect = art.Area;
        if (!image.enabled)
            image.enabled = true;
    }

    private RawImage Picture(Transform parent, float x, float y, float size)
    {
        var image = Rect(parent, "Icon", x, y, size, size).gameObject.AddComponent<RawImage>();
        image.raycastTarget = false;
        image.enabled = false;
        return image;
    }

    private Image Paper(RectTransform parent, Color tint, float inset)
    {
        var rim = Rect(parent, "Edge", 0, 0, 0, 0);
        rim.anchorMin = Vector2.zero;
        rim.anchorMax = Vector2.one;
        var edge = rim.gameObject.AddComponent<Image>();
        edge.type = Image.Type.Sliced;
        edge.sprite = _sprite;
        edge.color = Ink;
        var inside = Rect(rim, "Face", inset, inset, -2 * inset, -2 * inset);
        inside.anchorMin = Vector2.zero;
        inside.anchorMax = Vector2.one;
        var face = inside.gameObject.AddComponent<Image>();
        face.sprite = _sprite;
        face.type = Image.Type.Sliced;
        face.color = tint;
        face.raycastTarget = false;
        return face;
    }

    private Image Patch(Transform parent, string name, float x, float y, float width, float height, Color color, bool rounded = false)
    {
        var image = Rect(parent, name, x, y, width, height).gameObject.AddComponent<Image>();
        if (rounded)
        {
            image.sprite = _sprite;
            image.type = Image.Type.Sliced;
        }
        image.color = color;
        image.raycastTarget = false;
        return image;
    }

    private TextMeshProUGUI Label(Transform parent, float x, float y, float width, float height, float size, TextAlignmentOptions align)
    {
        var text = Rect(parent, "Label", x, y, width, height).gameObject.AddComponent<TextMeshProUGUI>();
        text.font = _font;
        text.fontSize = text.fontSizeMax = size;
        // 界面规范：1080p 正文不小于 18 像素。长名字先缩到这里，再放不下就省略。
        text.fontSizeMin = Mathf.Min(size, 18f);
        text.textWrappingMode = TextWrappingModes.Normal;
        text.enableAutoSizing = true;
        text.fontStyle = FontStyles.Bold;
        text.color = Ink;
        text.alignment = align;
        // 名单含玩家自选昵称。标签和反斜杠转义均按原文显示。
        text.richText = false;
        text.parseCtrlCharacters = false;
        text.overflowMode = TextOverflowModes.Ellipsis;
        text.raycastTarget = false;
        return text;
    }

    private static void Write(TextMeshProUGUI label, string text)
    {
        if (label.text != text)
            label.text = text;
    }

    private static void Tint(Graphic graphic, Color color)
    {
        if (graphic.color != color)
            graphic.color = color;
    }

    private static void Show(Component part, bool visible)
    {
        if (part.gameObject.activeSelf != visible)
            part.gameObject.SetActive(visible);
    }

    private static void Move(RectTransform rect, float x, float y)
    {
        var position = new Vector2(x, -y);
        if (rect.anchoredPosition != position)
            rect.anchoredPosition = position;
    }

    private static void Size(RectTransform rect, float width, float height)
    {
        var size = new Vector2(width, height);
        if (rect.sizeDelta != size)
            rect.sizeDelta = size;
    }

    private static RectTransform Rect(Transform parent, string name, float x, float y, float width, float height)
    {
        var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
        rect.anchoredPosition = new Vector2(x, -y);
        rect.sizeDelta = new Vector2(width, height);
        return rect;
    }

    // 一格里从上往下排的行。名单和详情放不下时滚动，纸面上的格子按内容定高。
    private sealed class Box
    {
        public RectTransform Content;
        public ScrollRect Scroll;
        public float Width, Height;
        public readonly List<Row> Rows = new();
        public int Index, Visible;
        // 纸面上这一格在第几栏、栏里第几个。键盘和手柄按这个顺序走。
        public int Column, Order;
    }

    private Box Scroller(Transform parent, string name, float x, float y, float width, float height)
    {
        var view = Rect(parent, name, x, y, width, height);
        // 透明底图接住滚轮，RectMask2D 裁掉滚出去的行。
        var catcher = view.gameObject.AddComponent<Image>();
        catcher.color = Color.clear;
        view.gameObject.AddComponent<RectMask2D>();
        var content = Rect(view, "Rows", 0, 0, width, height);
        var scroll = view.gameObject.AddComponent<ScrollRect>();
        scroll.content = content;
        scroll.viewport = view;
        scroll.horizontal = false;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.inertia = false;
        // 滚轮一格走一行。
        scroll.scrollSensitivity = RowHeight;
        return new Box { Content = content, Scroll = scroll, Width = width };
    }
}
