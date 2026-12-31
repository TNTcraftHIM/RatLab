using System.Collections.Generic;
using System.Globalization;
using RatLab.API;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace RatLab.Config;

/// <summary>使用游戏画布、字体、圆角和原版按钮反馈。控件按行复用，点击只消费一次。</summary>
internal sealed class NativePanel : IPanelView
{
    private const float Width = 418f;
    private const float SwitchX = 296f;
    private const float SwitchWidth = 100f;
    private const float DetailsWidth = SwitchX - 22f - 10f;
    private static readonly Color Cream = new Color32(255, 243, 227, 255);
    private static readonly Color Wheat = new Color32(237, 215, 185, 255);
    private static readonly Color Gold = new Color32(255, 203, 73, 255);
    private static readonly Color Ink = new Color32(32, 23, 17, 255);
    private static readonly Color Brown = new Color32(109, 74, 41, 255);

    private readonly List<Row> _rows = new();
    private readonly LobbyNote _note = new();
    private RectTransform _root, _body;
    private GameObject _pauseMenu;
    private Sprite _sprite;
    private TMP_FontAsset _font;
    private string _language;
    private Key _tab, _close, _pressed;
    private int _index, _visibleRows;
    private float _height;
    public bool Expanded { get; private set; }

    public void Dispose() => Clear();

    private void Clear()
    {
        SetGuestScreen(null);
        _note.Clear();
        if (_root)
        {
            _root.gameObject.SetActive(false);
            Object.Destroy(_root.gameObject);
        }
        _root = _body = null;
        _tab = _close = _pressed = null;
        _rows.Clear();
    }

    private void SetGuestScreen(PauseScreen screen)
    {
        // 原版每帧重新启用大厅的开始键。只隐藏按钮所在的 Layout，保留暂停页响应取消键。
        var layout = screen && screen.StartGameButton ? screen.StartGameButton.transform.parent : null;
        if (_pauseMenu && (!layout || _pauseMenu != layout.gameObject))
        {
            _pauseMenu.SetActive(true);
            if (_pauseMenu.activeInHierarchy && GameCanvas.instance && GameCanvas.instance.CurrentScreen is PauseScreen pause)
                pause.FixNavigation();
            _pauseMenu = null;
        }
        // 不接管原本已隐藏的菜单，也不能误关 PauseScreen 本身。
        if (layout && layout.parent == screen.transform && layout.gameObject.activeSelf)
        {
            _pauseMenu = layout.gameObject;
            _pauseMenu.SetActive(false);
        }
    }

    public void Begin(bool visible, bool expand, bool lobbyNote)
    {
        ViewDiagnostics.Sample();
        // 原版切换语言时也切换字体，便签材质和已缓存的控件需一并更新。
        if ((visible || lobbyNote) && _language != TextTable.Language)
        {
            Clear();
            _language = TextTable.Language;
        }
        _note.Update(lobbyNote);
        if (!visible)
        {
            // 点击墙贴时 OpenSettings 已切换屏幕，API 到下一帧才绘制只读页。
            SetGuestScreen(lobbyNote && GameCanvas.instance
                ? GameCanvas.instance.CurrentScreen as PauseScreen : null);
            if (_root && _root.gameObject.activeSelf)
                _root.gameObject.SetActive(false);
            Expanded = false;
            _pressed = null;
            return;
        }

        var parent = GameCanvas.instance.CurrentScreen.transform;
        if (!_root)
            Build(parent);
        if (_root.parent != parent)
        {
            _root.SetParent(parent, false);
            _pressed = null;
        }
        if (!_root.gameObject.activeSelf)
            _root.gameObject.SetActive(true);
        if (expand)
        {
            Expanded = true;
            _pressed = null;
        }
        else if (_pressed == _tab)
            Expanded = !Expanded;

        bool guestOverlay = Panel.ReadOnly && Expanded;
        // 客机折叠只读页时恢复原版暂停菜单，避免停留在空白模糊界面。
        SetGuestScreen(guestOverlay && GameCanvas.instance
            ? GameCanvas.instance.CurrentScreen as PauseScreen : null);

        string tab = Panel.ReadOnly
            ? (Expanded ? "guest.hide" : "guest.show")
            : (Expanded ? "rules.hide" : "rules.show");
        _tab.Display(Plugin.Copy[tab], true, Gold);
        if (_close.Button.gameObject.activeSelf != guestOverlay)
            _close.Button.gameObject.SetActive(guestOverlay);
        if (guestOverlay)
            _close.Display("×", true, Wheat);
        if (_body.gameObject.activeSelf != Expanded)
            _body.gameObject.SetActive(Expanded);
        _height = 18;
        _index = 0;
    }

    public void End()
    {
        _pressed = null;
        // 只收回本次翻页多出来的行。折叠后不再每帧重走最长页面。
        for (int i = _index; i < _visibleRows; i++)
            _rows[i].Root.gameObject.SetActive(false);
        _visibleRows = _index;

        var size = new Vector2(Width, _height + 14f);
        if (_body.sizeDelta != size)
            _body.sizeDelta = size;
        var area = ((RectTransform)_root.parent).rect;
        // 展开时下方还有 66 高的页签和 12 的间隔。沿用贴纸的倾角，给上沿留出抬高的左角。
        float height = Expanded ? size.y + 78f : 66f;
        const float tilt = .018f; // 1° 的正弦向上取整
        float top = height + Width * tilt;
        var screen = GameCanvas.instance.CurrentScreen;
        float room = screen switch
        {
            LobbySettingsScreen => (area.width - 750f) / 2f,
            PauseScreen => (area.width - 420f) / 2f - 20f,
            _ => area.width - 778f
        };
        // 客机只读页遮蔽暂停菜单；窄屏大厅设置展开时也改居中，避免右侧空间不足把文字压扁。
        if (_pauseMenu || (Expanded && screen is LobbySettingsScreen && room < 320f))
        {
            float zoom = Mathf.Clamp(Mathf.Min((area.width - 80f) / (Width + height * tilt),
                (area.height - 80f) / top), .05f, 1.12f);
            Place(zoom, ((Width - height * tilt) * zoom - area.width) / 2, (area.height - top * zoom) / 2);
            return;
        }
        // 大厅设置只有居中的原版面板。主菜单右上有邀请栏，需要更多留白。
        const float bottom = 86f;
        float baseInset = Mathf.Clamp(room * .08f, 4f, 24f);
        float width = Expanded ? Width : 325f;
        // 锁定缩放前先计入 1° 倾角在右上角带来的横向扩宽，防止右缘避让把面板左推挤入原版设置区。
        float scale = Mathf.Min(1.12f, Mathf.Min((room - 2f * baseInset) / width,
            (room - baseInset - 4f) / (width + height * tilt)));
        if (Expanded)
        {
            float headroom = screen is LobbySettingsScreen ? 40f : 142f;
            scale = Mathf.Min(scale, (area.height - bottom - headroom) / top);
        }
        scale = Mathf.Max(.05f, scale);
        float inset = Mathf.Max(baseInset, height * scale * tilt + 4f);
        Place(scale, -inset, bottom);
    }

    private void Place(float scale, float x, float y)
    {
        var zoom = Vector3.one * scale;
        var position = new Vector2(x, y);
        if (_root.localScale != zoom)
            _root.localScale = zoom;
        if (_root.anchoredPosition != position)
            _root.anchoredPosition = position;
    }

    public void Note(string text) => Next(text, Kind.Note);
    public void Title(string text) => Next(text, Kind.Title);

    public bool Button(string caption)
    {
        var row = Next(caption, Kind.Button);
        row.Right.Display(caption, true, Wheat);
        return _pressed == row.Right;
    }

    public bool Toggle(string title, bool value)
    {
        return Switch(Next(title, Panel.ReadOnly ? Kind.Value : Kind.Toggle), value);
    }

    public bool Feature(string title, bool value, out bool open)
    {
        var row = Next(title, Panel.ReadOnly ? Kind.FeatureValue : Kind.Feature);
        row.Left.Display(title, true, Wheat);
        open = _pressed == row.Left;
        return Switch(row, value);
    }

    private bool Switch(Row row, bool value)
    {
        if (row.Type is Kind.Value or Kind.FeatureValue)
        {
            string text = value ? Plugin.Copy["toggle.on"] : Plugin.Copy["toggle.off"];
            if (row.Amount.text != text)
                row.Amount.text = text;
            row.Amount.color = value ? Ink : Brown;
            row.LastAmount = null;
            return value;
        }
        if (_pressed == row.Right)
            value = !value;
        row.Right.Display(value ? Plugin.Copy["toggle.on"] : Plugin.Copy["toggle.off"], true, value ? Gold : Wheat);
        return value;
    }

    public int Step(string title, int value, int min, int max, int scale)
    {
        var row = Next(title, Panel.ReadOnly ? Kind.Value : Kind.Step);
        if (row.Type == Kind.Step)
            value = Adjust(row, value, min, max, "-", "+");
        if (row.LastAmount != value || row.LastScale != scale)
        {
            string text = scale == 1 ? value.ToString(CultureInfo.InvariantCulture) :
                ((float)value / scale).ToString("0.0", CultureInfo.InvariantCulture);
            if (row.Amount.text != text)
                row.Amount.text = text;
            row.Amount.color = Ink;
            row.LastScale = scale;
            row.LastAmount = value;
        }
        return value;
    }

    public int Choice(string title, int value, IReadOnlyList<string> choices)
    {
        var row = Next(title, Panel.ReadOnly ? Kind.ChoiceValue : Kind.Choice);
        if (row.Type == Kind.Choice)
        {
            bool wrap = choices.Count > 1;
            if (wrap)
            {
                if (_pressed == row.Left)
                    value = value > 0 ? value - 1 : choices.Count - 1;
                else if (_pressed == row.Right)
                    value = value + 1 < choices.Count ? value + 1 : 0;
            }
            row.Left.Display("<", wrap, Wheat);
            row.Right.Display(">", wrap, Wheat);
        }
        // 客机只收到当前一项，索引始终为零；房主多选项附带紧凑序号，按显示文字与计数刷新。
        string selected = choices[value];
        int count = row.Type == Kind.Choice ? choices.Count : 0;
        if (row.LastAmount != value || row.LastScale != count || row.LastChoice != selected)
        {
            string text = count > 1
                ? string.Format(CultureInfo.InvariantCulture, "{0} ({1}/{2})", selected, value + 1, count)
                : selected;
            if (row.Amount.text != text)
                row.Amount.text = text;
            row.LastAmount = value;
            row.LastScale = count;
            row.LastChoice = selected;
        }
        return value;
    }

    private int Adjust(Row row, int value, int min, int max, string previous, string next)
    {
        if (_pressed == row.Left && value > min)
            value--;
        else if (_pressed == row.Right && value < max)
            value++;
        row.Left.Display(previous, value > min, Wheat);
        row.Right.Display(next, value < max, Wheat);
        return value;
    }

    private void Build(Transform parent)
    {
        _sprite = GameCanvas.instance.GetScreen<StartScreen>().HostButton.GetComponent<Image>().sprite;
        _font = FontManager.instance.GetFont(FontType.Regular, _language);
        _rows.Clear();
        _visibleRows = 0;
        _root = Rect(parent, "RatLab", -24, -86, Width, 66);
        _root.anchorMin = _root.anchorMax = _root.pivot = new Vector2(1, 0);
        _root.localRotation = Quaternion.Euler(0, 0, -1f);
        _tab = Button(_root, Width - 325, 0, 325, 66);
        _close = Button(_root, 0, 0, 66, 66, () =>
        {
            if (Panel.ReadOnly && GameCanvas.instance && GameCanvas.instance.CurrentScreen is PauseScreen)
                GameCanvas.instance.SetScreen<GameScreen>();
        });
        _close.Button.gameObject.name = "Close";
        _body = Rect(_root, "Options", 0, -12, Width, 0);
        _body.pivot = Vector2.zero;
        Paper(_body, Cream, 5);
    }

    private enum Kind { Note, Title, Step, Toggle, Button, Value, Feature, FeatureValue, Choice, ChoiceValue }

    private sealed class Row
    {
        public Kind Type;
        public RectTransform Root;
        public TextMeshProUGUI Title, Amount;
        public int? LastAmount;
        public int LastScale;
        public string LastChoice;
        public Key Left, Right;
        public float Height;
    }

    private Row Next(string title, Kind kind)
    {
        if (_index == _rows.Count)
            _rows.Add(CreateRow(kind));
        var row = _rows[_index];
        if (!row.Root || row.Type != kind)
        {
            if (row.Root)
            {
                row.Root.gameObject.SetActive(false);
                Object.Destroy(row.Root.gameObject);
            }
            // 主客切换或翻页时同时丢弃旧按钮引用，纯文字状态不能接收上个控件的点击。
            row = _rows[_index] = CreateRow(kind);
        }
        _index++;
        if (row.Title.text != title)
        {
            // 原版在松开鼠标时才派发点击。标题变化时也要取消尚未松开的旧按键。
            if (_pressed != null && (_pressed == row.Left || _pressed == row.Right))
                _pressed = null;
            if (row.Left != null || row.Right != null)
                row.Root.gameObject.SetActive(false);
            row.Title.text = title;
            if (kind == Kind.Note)
            {
                // 普通说明保持原高度。长段落只在最小字号也放不下时撑高，避免把整页一起缩小。
                float height = row.Title.GetPreferredValues(title, 366, Mathf.Infinity).y + 6;
                if (height > 160f)
                {
                    float size = row.Title.fontSizeMax;
                    row.Title.fontSizeMax = row.Title.fontSizeMin;
                    height = Mathf.Max(160f, row.Title.GetPreferredValues(title, 366, Mathf.Infinity).y + 6);
                    row.Title.fontSizeMax = size;
                }
                // 限制异常长的外部房规占用的空间。
                row.Height = Mathf.Clamp(height, 38, 240);
                row.Root.sizeDelta = new Vector2(Width, row.Height);
                row.Title.rectTransform.sizeDelta = new Vector2(366, row.Height);
            }
        }
        if (!row.Root.gameObject.activeSelf)
            row.Root.gameObject.SetActive(true);
        if (row.Root.anchoredPosition.y != -_height)
            row.Root.anchoredPosition = new Vector2(0, -_height);
        _height += row.Height;
        return row;
    }

    private Row CreateRow(Kind kind)
    {
        float height = kind switch
        {
            Kind.Note => 38,
            Kind.Title => 52,
            Kind.Choice or Kind.ChoiceValue => 100,
            _ => 60
        };
        var row = new Row { Type = kind, Height = height, Root = Rect(_body, kind.ToString(), 0, _height, Width, height) };
        if (kind == Kind.Button)
        {
            row.Right = Button(row.Root, 22, 4, 374, 52);
            row.Title = row.Right.Text;
            row.Title.margin = new Vector4(14, 0, 14, 0);
            row.Title.fontSizeMin = 17;
        }
        else if (kind == Kind.Title)
        {
            row.Title = Label(row.Root, 26, 366, height - 4, 30, TextAlignmentOptions.Center);
            row.Title.fontSizeMin = 18;
            Stripe(row.Root, "Rule", 26, height - 3, 366, 2, Wheat);
        }
        else if (kind == Kind.Note)
        {
            row.Title = Label(row.Root, 26, 366, height, 21, TextAlignmentOptions.Left);
            row.Title.fontSizeMin = 17;
            row.Title.color = Brown;
        }
        else if (kind is Kind.Choice or Kind.ChoiceValue)
        {
            // 选择项在标题下独占一行。客机省略按钮，把整行留给房主选中的文字。
            bool editable = kind == Kind.Choice;
            row.Title = Label(row.Root, 26, 366, 40, 25, TextAlignmentOptions.Left);
            row.Title.fontSizeMin = 17;
            row.Title.color = Brown;
            float x = editable ? 84 : 26;
            row.Amount = Label(row.Root, x, Width - 2 * x, 56, 26, TextAlignmentOptions.Center);
            row.Amount.rectTransform.anchoredPosition = new Vector2(x, -40);
            row.Amount.fontSizeMin = 17;
            if (editable)
            {
                row.Left = Button(row.Root, 22, 42, 52, 52);
                row.Right = Button(row.Root, 344, 42, 52, 52);
            }
        }
        else if (kind is Kind.Feature or Kind.FeatureValue)
        {
            row.Left = Button(row.Root, 22, 4, DetailsWidth, 52);
            row.Left.Button.gameObject.name = "Details";
            row.Title = row.Left.Text;
            row.Title.alignment = TextAlignmentOptions.Left;
            row.Title.margin = new Vector4(16, 0, 34, 0);
            row.Title.fontSizeMin = 17;
            // 箭头不占用标题，也不依赖中英文字体是否含特殊符号。
            var details = row.Left.Button.transform;
            Stripe(details, "Chevron", DetailsWidth - 26, 17, 12, 3, Brown, -45);
            Stripe(details, "Chevron", DetailsWidth - 28, 33, 12, 3, Brown, 45);
        }
        else
        {
            row.Title = Label(row.Root, 26, kind == Kind.Step ? 194 : 260, height, 26, TextAlignmentOptions.Left);
            row.Title.fontSizeMin = 17;
        }
        if (kind is Kind.Toggle or Kind.Feature)
        {
            row.Right = Button(row.Root, SwitchX, 4, SwitchWidth, 52);
            row.Right.Button.gameObject.name = "Switch";
        }
        else if (kind is Kind.Value or Kind.FeatureValue)
        {
            // 原版按钮即使禁用也会播放悬停音，客机右侧只放文字。
            row.Amount = Label(row.Root, SwitchX, SwitchWidth, height, 26, TextAlignmentOptions.Center);
            row.Amount.fontSizeMin = 17;
        }
        else if (kind == Kind.Step)
        {
            row.Left = Button(row.Root, 226, 4, 52, 52);
            row.Amount = Label(row.Root, 279, 64, 60, 29, TextAlignmentOptions.Center);
            row.Amount.fontSizeMin = 17;
            row.Right = Button(row.Root, 344, 4, 52, 52);
        }
        return row;
    }

    private static void Stripe(Transform parent, string name, float x, float y, float width, float height, Color color, float angle = 0)
    {
        var rect = Rect(parent, name, x, y, width, height);
        rect.localRotation = Quaternion.Euler(0, 0, angle);
        var line = rect.gameObject.AddComponent<Image>();
        line.color = color;
        line.raycastTarget = false;
    }

    private sealed class Key
    {
        public CustomButton Button;
        public Image Fill;
        public TextMeshProUGUI Text;

        public void Display(string caption, bool enabled, Color tint)
        {
            Button.ButtonEnabled = enabled;
            Fill.color = enabled && Button.Hovered ? Color.white : tint;
            Text.color = enabled ? Ink : new Color32(160, 135, 105, 255);
            if (Text.text != caption)
                Text.text = caption;
        }
    }

    private Key Button(RectTransform parent, float x, float y, float width, float height, System.Action click = null)
    {
        var root = Rect(parent, "Control", x, y, width, height);
        var key = new Key
        {
            Fill = Paper(root, Cream, 4),
            Text = Label(root, 0, width, height, 27, TextAlignmentOptions.Center),
            Button = root.gameObject.AddComponent<CustomButton>()
        };
        key.Button.SelectableWithController = false;
        key.Button.transition = Selectable.Transition.None;
        key.Button.Clicked += click ?? (() => _pressed = key);
        return key;
    }

    private Image Paper(RectTransform parent, Color tint, float inset)
    {
        var rim = Rect(parent, "Edge", 0, 0, 0, 0);
        rim.anchorMin = Vector2.zero;
        rim.anchorMax = Vector2.one;
        var edge = rim.gameObject.AddComponent<Image>();
        edge.type = Image.Type.Sliced;
        edge.sprite = _sprite;
        edge.color = Color.black;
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

    private TextMeshProUGUI Label(RectTransform parent, float x, float width, float height, float size, TextAlignmentOptions align)
    {
        var text = Rect(parent, "Label", x, 0, width, height).gameObject.AddComponent<TextMeshProUGUI>();
        text.font = _font;
        text.fontSize = text.fontSizeMax = size;
        text.fontSizeMin = size - 5f;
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

    private static RectTransform Rect(Transform parent, string name, float x, float y, float width, float height)
    {
        var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
        rect.anchoredPosition = new Vector2(x, -y);
        rect.sizeDelta = new Vector2(width, height);
        return rect;
    }
}
