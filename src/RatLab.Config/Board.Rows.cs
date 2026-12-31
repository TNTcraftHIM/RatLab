using System.Collections.Generic;
using System.Globalization;
using RatLab.API;
using TMPro;
using UnityEngine;

namespace RatLab.Config;

// 板子上的行：名单项、开关、数值、选项、说明、按钮和小标题。
internal sealed partial class Board
{
    private const float SwitchWidth = 104f, ControlHeight = 44f, CardPad = 18f, CardGap = 18f;

    private enum Kind { Item, Note, Head, Step, Toggle, Button, Choice, Value }

    private sealed class Row
    {
        public Kind Type;
        public RectTransform Root;
        public TextMeshProUGUI Title, Amount;
        public UnityEngine.UI.Image Back;
        public int? LastAmount;
        public int LastScale;
        public string LastChoice;
        public Key Left, Right, Name;
        public float Height;
    }

    // 纸面上的一格。同一个键的组画进同一格，位置在这一帧画完后按版面表排。
    private sealed class Card
    {
        public RectTransform Root;
        public UnityEngine.UI.Image Edge;
        public Box Rows;
        public bool Seen, Framed;
        public int Column, Order;
    }

    // 纸面页签的版面：每一栏多宽，哪些格子按什么顺序放在哪一栏。表里没有的格子排在最后一栏的末尾。
    private static readonly Dictionary<string, (float[] Widths, string[][] Order)> Sheets = new()
    {
        ["match"] = (new[] { 480f, 430f, 462f }, new[]
        {
            new[] { "host.enabled", "host.tasks", "room" },
            new[] { "cage", "harm" },
            new[] { "changes" }
        }),
        ["tasks"] = (new[] { 690f, 690f }, new[]
        {
            new[] { "host.expanded-goals" },
            new[] { "host.goals", "extras" }
        }),
        ["maps"] = (new[] { BodyWidth }, new[] { new[] { "rooms" } })
    };

    private readonly Dictionary<string, Card> _cards = new();

    // fresh：这一帧头一回用到这一格。几个模块往同一格里放行时，组名只写一次。
    private Card OpenCard(string key, bool framed, out bool fresh)
    {
        string id = _tab + "/" + key;
        if (!_cards.TryGetValue(id, out var card))
        {
            var sheet = Sheets[_tab];
            int column = sheet.Widths.Length - 1, order = 1000 + _cards.Count;
            for (int c = 0; c < sheet.Order.Length; c++)
            {
                int at = System.Array.IndexOf(sheet.Order[c], key);
                if (at < 0)
                    continue;
                column = c;
                order = at;
            }
            float width = sheet.Widths[column];
            var root = Rect(_paperArea, key, 0, 0, width, 0);
            card = new Card { Root = root, Column = column, Order = order, Framed = framed };
            if (framed)
            {
                Paper(root, PaperWhite, 4);
                card.Edge = root.GetChild(0).GetComponent<UnityEngine.UI.Image>();
            }
            float pad = framed ? CardPad : 0f;
            card.Rows = new Box { Content = Rect(root, "Rows", pad, framed ? 6f : 0f, width - 2 * pad, 0), Width = width - 2 * pad };
            _cards.Add(id, card);
        }
        fresh = !card.Seen;
        card.Seen = true;
        Show(card.Root, true);
        return card;
    }

    private void Arrange()
    {
        var sheet = Sheets[_tab];
        float x = 0;
        for (int column = 0; column < sheet.Widths.Length; column++)
        {
            float y = 0;
            // 一栏里的格子不多，逐个按顺序找最小的。
            int last = -1;
            while (true)
            {
                Card next = null;
                foreach (var pair in _cards)
                {
                    var card = pair.Value;
                    if (!card.Seen || card.Column != column || card.Order <= last || !pair.Key.StartsWith(_tab + "/", System.StringComparison.Ordinal))
                        continue;
                    if (next == null || card.Order < next.Order)
                        next = card;
                }
                if (next == null)
                    break;
                last = next.Order;
                Finish(next.Rows);
                float height = next.Rows.Height + (next.Framed ? 14f : 0f);
                Size(next.Root, sheet.Widths[column], height);
                Move(next.Root, x, y);
                y += height + CardGap;
            }
            x += sheet.Widths[column] + (BodyWidth - Sum(sheet.Widths)) / Mathf.Max(1, sheet.Widths.Length - 1);
        }
        foreach (var card in _cards.Values)
            if (!card.Seen)
                Show(card.Root, false);
    }

    private static float Sum(float[] values)
    {
        float total = 0;
        foreach (float value in values)
            total += value;
        return total;
    }

    // 纸面上没有放进任何格子的行，合在一格里。
    private Box Target() => _current ?? OpenCard("#", framed: true, out _).Rows;

    public bool Item(string key, string title, bool? value, bool? initial, Mark mark, bool selected, out bool next)
    {
        var row = Next(_list, title, Kind.Item);
        Show(row.Back, selected);
        Write(row.Name.Text, title);
        row.Name.Button.ButtonEnabled = true;
        bool open = _pressed == row.Name;
        next = value ?? false;
        row.Right.Show(value.HasValue && !Panel.ReadOnly);
        Show(row.Amount, mark is Mark.Ok or Mark.Alert || (value.HasValue && Panel.ReadOnly));
        if (value.HasValue)
        {
            _switches++;
            if (Panel.ReadOnly)
            {
                Write(row.Amount, Plugin.Copy[next ? "toggle.on" : "toggle.off"]);
                Tint(row.Amount, next ? Ink : Brown);
            }
            else
            {
                if (_pressed == row.Right)
                    next = !next;
                row.Right.Display(Plugin.Copy[next ? "toggle.on" : "toggle.off"], true, next ? Gold : Wheat);
            }
            if (next)
                _switchesOn++;
            Tint(row.Name.Text, next ? Ink : Faded);
        }
        else
        {
            Tint(row.Name.Text, Ink);
            if (mark is Mark.Ok or Mark.Alert)
            {
                Write(row.Amount, mark == Mark.Ok ? "✓" : "!");
                Tint(row.Amount, mark == Mark.Ok ? Brown : Tack);
            }
        }
        // 这一格之后的行回到详情，直到面板说下一项。
        _current = _pane;
        return open;
    }

    public void Pane(string key, string title)
    {
        _current = _pane;
        _stack.Clear();
        Write(_paneTitle, title);
    }

    public bool Group(string key, string title, bool? value, bool? initial)
    {
        Box box;
        bool fresh = true;
        if (_listing || _current != null)
            box = _current ?? _pane;
        else
            box = OpenCard(key, framed: value.HasValue || title.Length == 0, out fresh).Rows;
        _stack.Add(_current);
        _current = box;
        bool on = value ?? false;
        if (!fresh || (title.Length == 0 && !value.HasValue))
            return on;
        var row = Next(box, title, Kind.Head);
        bool editable = value.HasValue && !Panel.ReadOnly;
        row.Right.Show(editable);
        Show(row.Amount, value.HasValue && Panel.ReadOnly);
        if (editable)
        {
            if (_pressed == row.Right)
                on = !on;
            row.Right.Display(Plugin.Copy[on ? "toggle.on" : "toggle.off"], true, on ? Gold : Wheat);
        }
        else if (value.HasValue)
        {
            Write(row.Amount, Plugin.Copy[on ? "toggle.on" : "toggle.off"]);
            Tint(row.Amount, on ? Ink : Brown);
        }
        // 带开关的组是一项功能，标题用正文色和大一号的字。没有开关的只是分组的小标题。
        Tint(row.Title, value.HasValue ? Ink : Brown);
        float size = value.HasValue ? 27f : 21f;
        if (row.Title.fontSizeMax != size)
            row.Title.fontSize = row.Title.fontSizeMax = size;
        return on;
    }

    public void EndGroup()
    {
        _current = _stack[_stack.Count - 1];
        _stack.RemoveAt(_stack.Count - 1);
    }

    public void Note(string text)
    {
        Next(Target(), text, Kind.Note);
    }

    public bool Button(string caption)
    {
        var row = Next(Target(), caption, Kind.Button);
        row.Right.Display(caption, true, Wheat);
        return _pressed == row.Right;
    }

    public bool Toggle(string title, bool value, bool? initial)
    {
        var row = Next(Target(), title, Panel.ReadOnly ? Kind.Value : Kind.Toggle);
        if (row.Type == Kind.Value)
        {
            Write(row.Amount, Plugin.Copy[value ? "toggle.on" : "toggle.off"]);
            Tint(row.Amount, value ? Ink : Brown);
            row.LastAmount = null;
            return value;
        }
        if (_pressed == row.Right)
            value = !value;
        row.Right.Display(Plugin.Copy[value ? "toggle.on" : "toggle.off"], true, value ? Gold : Wheat);
        return value;
    }

    public int Step(string title, int value, int min, int max, int scale, int step, int? initial)
    {
        var row = Next(Target(), title, Panel.ReadOnly ? Kind.Value : Kind.Step);
        if (row.Type == Kind.Step)
        {
            if (_pressed == row.Left && value > min)
                value = Mathf.Max(min, value - step);
            else if (_pressed == row.Right && value < max)
                value = Mathf.Min(max, value + step);
            row.Left.Display("−", value > min, Wheat);
            row.Right.Display("+", value < max, Wheat);
        }
        if (row.LastAmount != value || row.LastScale != scale)
        {
            Write(row.Amount, scale == 1 ? value.ToString(CultureInfo.InvariantCulture) :
                ((float)value / scale).ToString("0.0", CultureInfo.InvariantCulture));
            Tint(row.Amount, Ink);
            row.LastScale = scale;
            row.LastAmount = value;
        }
        return value;
    }

    public int Choice(string title, int value, IReadOnlyList<string> choices, int? initial)
    {
        bool editable = !Panel.ReadOnly && choices.Count > 1;
        var row = Next(Target(), title, Kind.Choice);
        row.Left.Show(editable);
        row.Right.Show(editable);
        if (editable)
        {
            if (_pressed == row.Left)
                value = value > 0 ? value - 1 : choices.Count - 1;
            else if (_pressed == row.Right)
                value = value + 1 < choices.Count ? value + 1 : 0;
            row.Left.Display("<", true, Wheat);
            row.Right.Display(">", true, Wheat);
        }
        string selected = choices[value];
        if (row.LastChoice != selected)
        {
            Write(row.Amount, selected);
            row.LastChoice = selected;
        }
        return value;
    }

    private Row Next(Box box, string title, Kind kind)
    {
        if (box.Index == box.Rows.Count)
            box.Rows.Add(CreateRow(box, kind));
        var row = box.Rows[box.Index];
        if (!row.Root || row.Type != kind)
        {
            if (row.Root)
            {
                row.Root.gameObject.SetActive(false);
                Object.Destroy(row.Root.gameObject);
            }
            // 换页签或主客切换时一并丢掉旧按钮，纯文字的行不能收到上个控件的点击。
            row = box.Rows[box.Index] = CreateRow(box, kind);
        }
        box.Index++;
        if (box.Index > box.Visible)
            box.Visible = box.Index;
        if (row.Title.text != title)
        {
            // 原版在松开鼠标时才派发点击。标题变化时也要取消尚未松开的旧按键。
            if (_pressed != null && (_pressed == row.Left || _pressed == row.Right || _pressed == row.Name))
                _pressed = null;
            row.Title.text = title;
            if (kind == Kind.Note)
            {
                // 说明按文字定高，最多四行。
                float width = row.Title.rectTransform.sizeDelta.x;
                row.Height = Mathf.Clamp(row.Title.GetPreferredValues(title, width, Mathf.Infinity).y + 10f, 34f, 112f);
                Size(row.Root, box.Width, row.Height);
                Size(row.Title.rectTransform, width, row.Height);
            }
        }
        Show(row.Root, true);
        Move(row.Root, 0, box.Height);
        box.Height += row.Height;
        return row;
    }

    private Row CreateRow(Box box, Kind kind)
    {
        float width = box.Width, right = width - 4f;
        float height = kind switch
        {
            Kind.Note => 34f,
            Kind.Head => 50f,
            Kind.Choice => width < 700f ? 104f : RowHeight,
            _ => RowHeight
        };
        var row = new Row { Type = kind, Height = height, Root = Rect(box.Content, kind.ToString(), 0, box.Height, width, height) };
        float middle = (height - ControlHeight) / 2;
        switch (kind)
        {
            case Kind.Item:
                row.Back = Paper(row.Root, Wheat, 4).transform.parent.GetComponent<UnityEngine.UI.Image>();
                row.Back.raycastTarget = false;
                row.Name = Button(row.Root, 4, 4, width - 8, height - 8, 24f);
                // 名字这一格只借原版按钮的点击和悬停音，底色由选中状态决定。
                row.Name.Fill.transform.parent.gameObject.SetActive(false);
                var catcher = row.Name.Root.gameObject.AddComponent<UnityEngine.UI.Image>();
                catcher.color = Color.clear;
                row.Name.Button.Image = null;
                row.Title = row.Name.Text;
                row.Title.alignment = TextAlignmentOptions.Left;
                row.Title.margin = new Vector4(54, 0, SwitchWidth + 12, 0);
                row.Right = Button(row.Root, width - SwitchWidth - 6, (height - 40f) / 2, SwitchWidth - 4, 40f, 21f);
                row.Amount = Label(row.Root, width - SwitchWidth - 6, 0, SwitchWidth - 4, height, 24, TextAlignmentOptions.Center);
                break;
            case Kind.Note:
                row.Title = Label(row.Root, 32, 0, width - 36, height, 21, TextAlignmentOptions.Left);
                row.Title.color = Brown;
                break;
            case Kind.Head:
                row.Title = Label(row.Root, 32, 0, width - SwitchWidth - 48, height - 6, 21, TextAlignmentOptions.BottomLeft);
                row.Title.color = Brown;
                Patch(row.Root, "Rule", 0, height - 3, width, 3, Line);
                row.Right = Button(row.Root, right - SwitchWidth, 3, SwitchWidth, 40f, 21f);
                row.Amount = Label(row.Root, right - SwitchWidth, 0, SwitchWidth, height - 6, 24, TextAlignmentOptions.Center);
                break;
            case Kind.Button:
                row.Right = Button(row.Root, 28, middle, Mathf.Min(width - 32, 420f), ControlHeight, 22f);
                row.Title = row.Right.Text;
                break;
            case Kind.Toggle:
                row.Title = Label(row.Root, 32, 0, width - SwitchWidth - 48, height, 24, TextAlignmentOptions.Left);
                row.Right = Button(row.Root, right - SwitchWidth, middle, SwitchWidth, ControlHeight, 21f);
                break;
            case Kind.Value:
                row.Title = Label(row.Root, 32, 0, width - 170, height, 24, TextAlignmentOptions.Left);
                row.Amount = Label(row.Root, right - 130, 0, 130, height, 26, TextAlignmentOptions.Right);
                break;
            case Kind.Step:
                row.Title = Label(row.Root, 32, 0, width - 230, height, 24, TextAlignmentOptions.Left);
                row.Left = Button(row.Root, right - 180, middle, ControlHeight, ControlHeight, 28f);
                row.Amount = Label(row.Root, right - 132, 0, 84, height, 27, TextAlignmentOptions.Center);
                row.Right = Button(row.Root, right - ControlHeight, middle, ControlHeight, ControlHeight, 28f);
                break;
            case Kind.Choice:
                if (width < 700f)
                {
                    // 窄格里标题一行，选项另起一行。
                    row.Title = Label(row.Root, 32, 0, width - 36, 46, 24, TextAlignmentOptions.Left);
                    row.Left = Button(row.Root, 28, 52, ControlHeight, ControlHeight, 26f);
                    row.Amount = Label(row.Root, 28 + ControlHeight + 6, 46, width - 2 * ControlHeight - 72, 56, 24, TextAlignmentOptions.Center);
                    row.Right = Button(row.Root, right - ControlHeight, 52, ControlHeight, ControlHeight, 26f);
                }
                else
                {
                    row.Title = Label(row.Root, 32, 0, width - 500, height, 24, TextAlignmentOptions.Left);
                    row.Left = Button(row.Root, right - 440, middle, ControlHeight, ControlHeight, 26f);
                    row.Amount = Label(row.Root, right - 440 + ControlHeight + 6, 0, 440 - 2 * ControlHeight - 12, height, 24, TextAlignmentOptions.Center);
                    row.Right = Button(row.Root, right - ControlHeight, middle, ControlHeight, ControlHeight, 26f);
                }
                break;
        }
        if (kind is not (Kind.Item or Kind.Note or Kind.Head or Kind.Button))
            Patch(row.Root, "Dots", 0, height - 2, width, 2, Line);
        return row;
    }
}
