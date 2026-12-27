using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace RatLab.API;

/// <summary>使用游戏画布、字体、圆角和原版按钮反馈。控件按行复用，点击只消费一次。</summary>
internal sealed class NativePanel
{
    private const float Width = 418f;
    private static readonly Color Cream = new Color32(255, 243, 227, 255);
    private static readonly Color Wheat = new Color32(237, 215, 185, 255);
    private static readonly Color Gold = new Color32(255, 203, 73, 255);
    private static readonly Color Ink = new Color32(32, 23, 17, 255);

    private readonly List<Row> _rows = new();
    private RectTransform _root, _body;
    private Sprite _sprite;
    private TMP_FontAsset _font;
    private Key _tab, _pressed;
    private int _index;
    private float _height;
    public bool Expanded { get; private set; }

    public void Begin(bool visible, string notice)
    {
        var canvas = GameCanvas.instance;
        if (notice != null)
        {
            var screen = canvas.GetScreen<GameScreen>();
            var toast = Object.Instantiate(screen.GameMessageElementPrefab, screen.GameMessageParent, false);
            toast.MessageText.richText = false;
            toast.MessageText.text = notice;
            toast.Timer = 6f;
            toast.PlaySoundOnDestroy = false;
        }
        if (!visible)
        {
            if (_root && _root.gameObject.activeSelf)
                _root.gameObject.SetActive(false);
            _pressed = null;
            return;
        }

        var parent = canvas.CurrentScreen.transform;
        if (!_root)
            Build(parent);
        if (_root.parent != parent)
        {
            _root.SetParent(parent, false);
            _pressed = null;
        }
        if (!_root.gameObject.activeSelf)
            _root.gameObject.SetActive(true);
        if (_pressed == _tab)
            Expanded = !Expanded;

        _tab.Display(Expanded ? "RAT LAB    收起规则   -" : "RAT LAB    房间规则   +", true, Gold);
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

    public bool Toggle(string title, bool value)
    {
        var row = Next(title, Kind.Toggle);
        if (_pressed == row.Right)
            value = !value;
        row.Right.Display(value ? "开启" : "关闭", true, value ? Gold : Wheat);
        return value;
    }

    public int Step(string title, int value, int min, int max)
    {
        var row = Next(title, Kind.Step);
        if (_pressed == row.Left && value > min)
            value--;
        else if (_pressed == row.Right && value < max)
            value++;
        row.Left.Display("-", value > min, Wheat);
        row.Right.Display("+", value < max, Wheat);
        if (row.LastAmount != value)
        {
            row.Amount.text = value.ToString();
            row.LastAmount = value;
        }
        return value;
    }

    private void Build(Transform parent)
    {
        _sprite = GameCanvas.instance.GetScreen<StartScreen>().HostButton.GetComponent<Image>().sprite;
        _font = FontManager.instance.GetFont(FontType.Regular, "Chinese (Simplified)");
        _rows.Clear();
        _root = Rect(parent, "RatLab", -24, -86, Width, 66);
        _root.anchorMin = _root.anchorMax = _root.pivot = new Vector2(1, 0);
        _root.localRotation = Quaternion.Euler(0, 0, -1f);
        _tab = Button(_root, Width - 325, 0, 325, 66);
        _body = Rect(_root, "Options", 0, -12, Width, 0);
        _body.pivot = Vector2.zero;
        Paper(_body, Cream, 5);
    }

    private enum Kind { Note, Step, Toggle }

    private sealed class Row
    {
        public Kind Type;
        public RectTransform Root;
        public TextMeshProUGUI Title, Amount;
        public int? LastAmount;
        public Key Left, Right;
    }

    private Row Next(string title, Kind kind)
    {
        if (_index == _rows.Count)
            _rows.Add(new Row());
        var row = _rows[_index++];
        bool note = kind == Kind.Note;
        float height = note ? 38 : 60;
        if (!row.Root || row.Type != kind)
        {
            if (row.Root)
            {
                row.Root.gameObject.SetActive(false);
                Object.Destroy(row.Root.gameObject);
            }
            row.Type = kind;
            row.Root = Rect(_body, kind.ToString(), 0, _height, Width, height);
            row.Title = Label(row.Root, 26, note ? 366 : 197, height, note ? 22 : 27, TextAlignmentOptions.Left);
            if (note)
                row.Title.color = new Color32(109, 74, 41, 255);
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
