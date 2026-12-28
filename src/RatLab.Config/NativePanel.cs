using System.Collections.Generic;
using RatLab.API;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace RatLab.Config;

/// <summary>使用游戏画布、字体、圆角和原版按钮反馈。控件按行复用，点击只消费一次。</summary>
internal sealed class NativePanel : IPanelView
{
    private const float Width = 418f;
    private static readonly Color Cream = new Color32(255, 243, 227, 255);
    private static readonly Color Wheat = new Color32(237, 215, 185, 255);
    private static readonly Color Gold = new Color32(255, 203, 73, 255);
    private static readonly Color Ink = new Color32(32, 23, 17, 255);

    private readonly List<Row> _rows = new();
    private readonly LobbyNote _note = new();
    private RectTransform _root, _body;
    private Sprite _sprite;
    private TMP_FontAsset _font;
    private string _language;
    private Key _tab, _pressed;
    private int _index;
    private float _height;
    public bool Expanded { get; private set; }

    public void Dispose() => Clear();

    private void Clear()
    {
        _note.Clear();
        if (_root)
        {
            _root.gameObject.SetActive(false);
            Object.Destroy(_root.gameObject);
        }
        _root = _body = null;
        _tab = _pressed = null;
        _rows.Clear();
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

        _tab.Display(Expanded ? Plugin.Copy["rules.hide"] : Plugin.Copy["rules.show"], true, Gold);
        if (_body.gameObject.activeSelf != Expanded)
            _body.gameObject.SetActive(Expanded);
        _height = 18;
        _index = 0;
    }

    public void End()
    {
        _pressed = null;
        for (int i = _index; i < _rows.Count; i++)
            _rows[i].Root.gameObject.SetActive(false);

        _body.sizeDelta = new Vector2(Width, _height + 14f);
        // 左侧留给主菜单或居中 750 宽的原版设置页，右下留出版本号。
        var area = ((RectTransform)_root.parent).rect;
        float room = GameCanvas.instance.CurrentScreen is LobbySettingsScreen ? (area.width - 750f) / 2f : area.width - 778f;
        float width = Expanded ? Width : 325f;
        float scale = Mathf.Min(1.12f, (room - 48f) / width);
        if (Expanded)
            scale = Mathf.Min(scale, (area.height - 228f) / (_height + 94f));
        _root.localScale = Vector3.one * Mathf.Max(.35f, scale);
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
        var row = Next(title, Kind.Toggle);
        if (_pressed == row.Right)
            value = !value;
        row.Right.Display(value ? Plugin.Copy["toggle.on"] : Plugin.Copy["toggle.off"], true, value ? Gold : Wheat);
        return value;
    }

    public int Step(string title, int value, int min, int max, int scale)
    {
        var row = Next(title, Kind.Step);
        if (_pressed == row.Left && value > min)
            value--;
        else if (_pressed == row.Right && value < max)
            value++;
        row.Left.Display("-", value > min, Wheat);
        row.Right.Display("+", value < max, Wheat);
        if (row.LastAmount != value || row.LastScale != scale)
        {
            row.Amount.text = scale == 1 ? value.ToString() : ((float)value / scale).ToString("0.0");
            row.LastScale = scale;
            row.LastAmount = value;
        }
        return value;
    }

    private void Build(Transform parent)
    {
        _sprite = GameCanvas.instance.GetScreen<StartScreen>().HostButton.GetComponent<Image>().sprite;
        _font = FontManager.instance.GetFont(FontType.Regular, _language);
        _rows.Clear();
        _root = Rect(parent, "RatLab", -24, -86, Width, 66);
        _root.anchorMin = _root.anchorMax = _root.pivot = new Vector2(1, 0);
        _root.localRotation = Quaternion.Euler(0, 0, -1f);
        _tab = Button(_root, Width - 325, 0, 325, 66);
        _body = Rect(_root, "Options", 0, -12, Width, 0);
        _body.pivot = Vector2.zero;
        Paper(_body, Cream, 5);
    }

    private enum Kind { Note, Title, Step, Toggle, Button }

    private sealed class Row
    {
        public Kind Type;
        public RectTransform Root;
        public TextMeshProUGUI Title, Amount;
        public int? LastAmount;
        public int LastScale;
        public Key Left, Right;
    }

    private Row Next(string title, Kind kind)
    {
        if (_index == _rows.Count)
            _rows.Add(new Row());
        var row = _rows[_index++];
        float height = kind == Kind.Note ? 38 : kind == Kind.Title ? 44 : 60;
        if (!row.Root || row.Type != kind)
        {
            if (row.Root)
            {
                row.Root.gameObject.SetActive(false);
                Object.Destroy(row.Root.gameObject);
            }
            row.Type = kind;
            row.Root = Rect(_body, kind.ToString(), 0, _height, Width, height);
            if (kind == Kind.Button)
            {
                row.Right = Button(row.Root, 22, 4, 374, 52);
                row.Title = row.Right.Text;
            }
            else if (kind == Kind.Title)
                row.Title = Label(row.Root, 26, 366, height, 29, TextAlignmentOptions.Center);
            else if (kind == Kind.Note)
            {
                row.Title = Label(row.Root, 26, 366, height, 22, TextAlignmentOptions.Left);
                // 较长的说明可在同一行控件里排成两行文字。
                row.Title.fontSizeMin = 15;
                row.Title.color = new Color32(109, 74, 41, 255);
            }
            else
                row.Title = Label(row.Root, 26, kind == Kind.Toggle ? 230 : 197, height, 27, TextAlignmentOptions.Left);
            if (kind == Kind.Toggle)
                row.Right = Button(row.Root, 264, 4, 132, 52);
            if (kind == Kind.Step)
            {
                row.Left = Button(row.Root, 226, 4, 52, 52);
                row.Amount = Label(row.Root, 279, 64, 60, 29, TextAlignmentOptions.Center);
                row.LastAmount = null;
                row.Right = Button(row.Root, 344, 4, 52, 52);
            }
        }
        if (!row.Root.gameObject.activeSelf)
            row.Root.gameObject.SetActive(true);
        row.Root.anchoredPosition = new Vector2(0, -_height);
        // 条件选项可能在按下和绘制之间变化，旧行的点击不能交给新选项。
        if (_pressed != null && (_pressed == row.Left || _pressed == row.Right) && row.Title.text != title)
            _pressed = null;
        row.Title.text = title;
        _height += height;
        return row;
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
            Text.text = caption;
        }
    }

    private Key Button(RectTransform parent, float x, float y, float width, float height)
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
        key.Button.Clicked += () => _pressed = key;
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
        text.richText = false;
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
