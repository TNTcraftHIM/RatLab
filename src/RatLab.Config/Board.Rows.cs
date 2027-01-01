using System.Collections.Generic;
using System.Globalization;
using RatLab.API;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace RatLab.Config;

// 板子上的行：名单项、开关、数值、选项、说明、按钮和小标题。
internal sealed partial class Board
{
    private const float SwitchWidth = 104f, SwitchHeight = 40f, KnobSize = 26f, ControlHeight = 44f, TrackHeight = 16f;
    private const float CardPad = 18f, CardGap = 18f, TackSize = 14f, ResetHeight = 36f, WasWidth = 150f;
    // 详情那一格宽 920，标题之外放得下 236 的滑条。窄一些的格子用短滑条，再窄就只留加减号。
    private const float SliderWide = 236f, SliderShort = 150f, WideBox = 800f, ShortBox = 560f;
    // 「改动」便签那一格用黄色便签纸。
    private const string ChangesCard = "changes";

    private enum Kind { Item, Note, Head, Step, Toggle, Button, Choice, Value }

    private sealed class Row
    {
        public Kind Type;
        public bool Guest;
        public RectTransform Root, Tick;
        public TextMeshProUGUI Title, Amount, Was;
        public Image Back, Tack;
        public RawImage Icon;
        public Slider Slider;
        public int? LastAmount;
        public int LastScale;
        public string LastChoice, LastWas, ResetCaption;
        public Key Left, Right, Name, Reset;
        public float Height, TitleWidth, TitleHeight, Edge, ResetY, ResetWidth;
        // 滑条上一帧的起点、格数和位置。标题或范围变了先不读，免得把换了一行当成玩家拖动。
        public int SlideMin, SlideCount = -1, SlideAt;
    }

    // 纸面上的一格。同一个键的组画进同一格，位置在这一帧画完后按版面表排。
    private sealed class Card
    {
        public RectTransform Root;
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
            new[] { ChangesCard }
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
                Paper(root, key == ChangesCard ? Sticky : PaperWhite, 4);
            float pad = framed ? CardPad : 0f;
            card.Rows = new Box
            {
                Content = Rect(root, "Rows", pad, framed ? 6f : 0f, width - 2 * pad, 0),
                Width = width - 2 * pad,
                Column = column,
                Order = order
            };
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

    private static string Number(int value, int scale) => scale == 1 ? value.ToString(CultureInfo.InvariantCulture) :
        ((float)value / scale).ToString("0.0", CultureInfo.InvariantCulture);

    private static string OnOff(bool on) => Plugin.Copy[on ? "toggle.on" : "toggle.off"];

    // 改过的行左边钉一颗图钉。房主那边控件左侧多一个写着默认值的键，按一下回到默认；客机只看到字。
    // was 为 null 是不知道默认是哪一项，只钉图钉。
    private void Pin(Row row, bool changed, string was)
    {
        Show(row.Tack, changed);
        bool label = changed && was != null;
        if (label && row.LastWas != was)
        {
            row.LastWas = was;
            row.ResetCaption = Plugin.Copy.Format("board.default", was);
            if (row.Reset != null)
            {
                row.ResetWidth = Mathf.Clamp(row.Reset.Text.GetPreferredValues(row.ResetCaption).x + 30f, 84f, 240f);
                Size(row.Reset.Root, row.ResetWidth, ResetHeight);
                Size(row.Reset.Text.rectTransform, row.ResetWidth, ResetHeight);
                Move(row.Reset.Root, row.Edge - row.ResetWidth, row.ResetY);
            }
            else
                row.Was.text = row.ResetCaption;
        }
        if (row.Reset != null)
        {
            row.Reset.Show(label);
            if (label)
                row.Reset.Display(row.ResetCaption, true, PaperWhite);
        }
        else
            Show(row.Was, label);
        float taken = !label ? 0f : (row.Reset != null ? row.ResetWidth : WasWidth) + 8f;
        Size(row.Title.rectTransform, row.TitleWidth - taken, row.TitleHeight);
    }

    private bool Restore(Row row) => row.Reset != null && _pressed == row.Reset;

    public bool Item(string key, string title, Icon? icon, bool? value, bool? initial, Mark mark, bool selected, out bool next)
    {
        var row = Next(_list, title, Kind.Item);
        Show(row.Back, selected);
        Paint(row.Icon, icon);
        Show(row.Tack, mark == Mark.Changed);
        Write(row.Name.Text, title);
        row.Name.Button.ButtonEnabled = true;
        // 键盘和手柄走到哪一项，详情就跟到哪一项。刚换页签的那一帧不算：行是复用的，选中项还停在上一页的那一行上。
        bool open = _pressed == row.Name ||
            (_keyed && _home == Home.Stay && !selected && (row.Name.Button.IsSelected || row.Right.Button.IsSelected));
        next = value ?? false;
        bool editable = value.HasValue && !Panel.ReadOnly;
        row.Right.Show(editable);
        _names.Add((row.Name.Button, editable ? row.Right.Button : null));
        if (selected)
            _pickedName = row.Name.Button;
        Show(row.Amount, mark is Mark.Ok or Mark.Alert || (value.HasValue && Panel.ReadOnly));
        if (value.HasValue)
        {
            _switches++;
            if (Panel.ReadOnly)
            {
                Write(row.Amount, OnOff(next));
                Tint(row.Amount, next ? Ink : Brown);
            }
            else
            {
                if (_pressed == row.Right)
                    next = !next;
                Flip(row.Right, next);
            }
            // 名单统计勾选了几种。总开关只改变当前是否生效，不改房主预设。
            if (next)
                _switchesOn++;
            bool active = next && !Muted;
            Tint(row.Name.Text, active ? Ink : Faded);
            Tint(row.Icon, active ? Color.white : new Color(1, 1, 1, .45f));
        }
        else
        {
            Tint(row.Name.Text, Ink);
            Tint(row.Icon, Color.white);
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

    public bool Pane(string key, string title, Icon? icon, string reset)
    {
        _current = _pane;
        _stack.Clear();
        _paneSeen = true;
        Write(_paneTitle, title);
        Paint(_paneIcon, icon);
        Move(_paneTitle.rectTransform, PanePad + (icon.HasValue ? PaneIcon + 14f : 0f), 10);
        _paneReset.Show(reset != null);
        _paneResetShown = reset != null;
        if (reset == null)
            return false;
        Fit(_paneReset, reset, PaneWidth - PanePad, 24);
        return _pressed == _paneReset;
    }

    public bool Group(string key, string title, bool? value, bool? initial)
    {
        Box box;
        bool fresh = true;
        if (_listing || _current != null)
            box = _current ?? _pane;
        else
            box = OpenCard(key, framed: value.HasValue || title.Length == 0 || key == ChangesCard, out fresh).Rows;
        _stack.Add((_current, Muted));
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
            if (initial.HasValue && Restore(row))
                on = initial.Value;
            else if (_pressed == row.Right)
                on = !on;
            Flip(row.Right, on);
            AddStop(box, row, row.Right.Button);
        }
        else if (value.HasValue)
        {
            Write(row.Amount, OnOff(on));
            Tint(row.Amount, on ? Ink : Brown);
        }
        bool changed = value.HasValue && initial.HasValue && initial.Value != on;
        Pin(row, changed, changed ? OnOff(initial.Value) : null);
        // 带开关的组是一项功能，标题用正文色和大一号的字。没有开关的只是分组的小标题。
        Tint(row.Title, !value.HasValue ? Brown : Muted ? Faded : Ink);
        // 右边有开关时标题和它居中对齐。
        row.Title.alignment = value.HasValue ? TextAlignmentOptions.Left : TextAlignmentOptions.BottomLeft;
        float size = value.HasValue ? 27f : 21f;
        if (row.Title.fontSizeMax != size)
            row.Title.fontSize = row.Title.fontSizeMax = size;
        // 组关着，里面的行都不起作用。
        Muted |= value.HasValue && !on;
        return on;
    }

    public void EndGroup()
    {
        (_current, Muted) = _stack[_stack.Count - 1];
        _stack.RemoveAt(_stack.Count - 1);
    }

    public void Note(string text)
    {
        Next(Target(), text, Kind.Note);
    }

    public bool Button(string caption)
    {
        var box = Target();
        var row = Next(box, caption, Kind.Button);
        row.Right.Display(caption, true, Wheat);
        AddStop(box, row, row.Right.Button);
        return _pressed == row.Right;
    }

    public bool Toggle(string title, bool value, bool? initial)
    {
        var box = Target();
        var row = Next(box, title, Panel.ReadOnly ? Kind.Value : Kind.Toggle);
        if (row.Type == Kind.Value)
        {
            Write(row.Amount, OnOff(value));
            Tint(row.Amount, value ? Ink : Brown);
            row.LastAmount = null;
        }
        else
        {
            if (initial.HasValue && Restore(row))
                value = initial.Value;
            else if (_pressed == row.Right)
                value = !value;
            Flip(row.Right, value);
            AddStop(box, row, row.Right.Button);
        }
        bool changed = initial.HasValue && initial.Value != value;
        Pin(row, changed, changed ? OnOff(initial.Value) : null);
        Tint(row.Title, Muted ? Faded : Ink);
        return value;
    }

    public int Step(string title, int value, int min, int max, int scale, int step, int? initial)
    {
        var box = Target();
        var row = Next(box, title, Panel.ReadOnly ? Kind.Value : Kind.Step);
        if (row.Type == Kind.Step)
        {
            if (initial.HasValue && Restore(row))
                value = initial.Value;
            else if (_pressed == row.Left && value > min)
                value = Mathf.Max(min, value - step);
            else if (_pressed == row.Right && value < max)
                value = Mathf.Min(max, value + step);
            if (row.Slider)
                value = Drag(row, value, min, max, step, initial);
            row.Left.Display("−", value > min, Wheat);
            row.Right.Display("+", value < max, Wheat);
            // 有滑条的行停在滑条上，左右直接调值。没有滑条的窄行停在加减号上。
            if (row.Slider)
                AddStop(box, row, row.Slider, slides: true);
            else
                AddStop(box, row, row.Left.Button, row.Right.Button);
        }
        if (row.LastAmount != value || row.LastScale != scale)
        {
            Write(row.Amount, Number(value, scale));
            row.LastScale = scale;
            row.LastAmount = value;
        }
        bool changed = initial.HasValue && initial.Value != value;
        Pin(row, changed, changed ? Number(initial.Value, scale) : null);
        Tint(row.Title, Muted ? Faded : Ink);
        Tint(row.Amount, Muted ? Faded : Ink);
        return value;
    }

    // 滑条按步长分格，最后一格可以不足一步。读到的位置和上一帧放的不一样，就是玩家动了它。
    private static int Drag(Row row, int value, int min, int max, int step, int? initial)
    {
        var slider = row.Slider;
        int count = (max - min + step - 1) / step;
        bool same = row.SlideCount == count && row.SlideMin == min;
        if (same)
        {
            int at = Mathf.RoundToInt(slider.value);
            if (at != row.SlideAt)
                value = Mathf.Min(max, min + at * step);
        }
        else
        {
            row.SlideCount = count;
            row.SlideMin = min;
            slider.maxValue = count;
            slider.interactable = count > 0;
        }
        int now = value >= max ? count : Mathf.Clamp((value - min + step / 2) / step, 0, count);
        if (!same || now != row.SlideAt || Mathf.RoundToInt(slider.value) != now)
        {
            slider.SetValueWithoutNotify(now);
            row.SlideAt = now;
        }
        bool marked = initial.HasValue && max > min && initial.Value >= min && initial.Value <= max;
        Show(row.Tick, marked);
        if (marked)
        {
            float run = ((RectTransform)slider.transform).sizeDelta.x - KnobSize;
            Move(row.Tick, KnobSize / 2 + run * (initial.Value - min) / (max - min) - 2f, ControlHeight - 10f);
        }
        return value;
    }

    public int Choice(string title, int value, IReadOnlyList<string> choices, int? initial)
    {
        bool editable = !Panel.ReadOnly && choices.Count > 1;
        var box = Target();
        var row = Next(box, title, Kind.Choice);
        row.Left.Show(editable);
        row.Right.Show(editable);
        if (editable)
        {
            AddStop(box, row, row.Left.Button, row.Right.Button);
            if (initial.HasValue && Restore(row))
                value = initial.Value;
            else if (_pressed == row.Left)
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
        // 客机只知道「不是默认」，传来的是 −1。
        bool changed = initial.HasValue && initial.Value != value;
        Pin(row, changed, changed && initial.Value >= 0 ? choices[initial.Value] : null);
        return value;
    }

    private Row Next(Box box, string title, Kind kind)
    {
        if (box.Index == box.Rows.Count)
            box.Rows.Add(CreateRow(box, kind));
        var row = box.Rows[box.Index];
        if (!row.Root || row.Type != kind || row.Guest != Panel.ReadOnly)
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
            if (_pressed != null && (_pressed == row.Left || _pressed == row.Right || _pressed == row.Name || _pressed == row.Reset))
                _pressed = null;
            row.SlideCount = -1;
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
        bool stacked = kind == Kind.Choice && width < 700f;
        float height = kind switch
        {
            Kind.Note => 34f,
            Kind.Head => 50f,
            Kind.Choice => stacked ? 104f : RowHeight,
            _ => RowHeight
        };
        var row = new Row
        {
            Type = kind,
            Guest = Panel.ReadOnly,
            Height = height,
            Root = Rect(box.Content, kind.ToString(), 0, box.Height, width, height)
        };
        float middle = (height - ControlHeight) / 2;
        // line：标题那一行多高。controls：右边的控件一共占多宽，标题和「默认」键排在它左边。
        float line = height, controls = 0f, size = 24f;
        var align = TextAlignmentOptions.Left;
        switch (kind)
        {
            case Kind.Item:
                row.Back = Paper(row.Root, Wheat, 4).transform.parent.GetComponent<Image>();
                row.Back.raycastTarget = false;
                row.Name = Button(row.Root, 4, 4, width - 8, height - 8, 24f);
                // 名字这一格只借原版按钮的点击和悬停音，底色由选中状态决定。
                row.Name.Fill.transform.parent.gameObject.SetActive(false);
                var catcher = row.Name.Root.gameObject.AddComponent<Image>();
                catcher.color = Color.clear;
                row.Name.Button.Image = null;
                row.Title = row.Name.Text;
                row.Title.alignment = TextAlignmentOptions.Left;
                row.Title.margin = new Vector4(54, 0, SwitchWidth + 36, 0);
                row.Icon = Picture(row.Root, 10, (height - 40f) / 2, 40f);
                row.Tack = Patch(row.Root, "Tack", width - SwitchWidth - 32, (height - TackSize) / 2, TackSize, TackSize, Tack, rounded: true);
                row.Right = Switch(row.Root, width - SwitchWidth - 8, (height - SwitchHeight) / 2);
                row.Amount = Label(row.Root, width - SwitchWidth - 8, 0, SwitchWidth, height, 24, TextAlignmentOptions.Center);
                return row;
            case Kind.Note:
                row.Title = Label(row.Root, 32, 0, width - 36, height, 21, TextAlignmentOptions.Left);
                row.Title.color = Brown;
                return row;
            case Kind.Button:
                row.Right = Button(row.Root, 28, middle, Mathf.Min(width - 32, 420f), ControlHeight, 22f);
                row.Title = row.Right.Text;
                return row;
            case Kind.Head:
                line = height - 6;
                controls = SwitchWidth;
                size = 21f;
                align = TextAlignmentOptions.BottomLeft;
                Patch(row.Root, "Rule", 0, height - 3, width, 3, Line);
                row.Right = Switch(row.Root, right - SwitchWidth, 2);
                row.Amount = Label(row.Root, right - SwitchWidth, 0, SwitchWidth, line, 24, TextAlignmentOptions.Center);
                break;
            case Kind.Toggle:
                controls = SwitchWidth;
                row.Right = Switch(row.Root, right - SwitchWidth, (height - SwitchHeight) / 2);
                break;
            case Kind.Value:
                controls = 130f;
                row.Amount = Label(row.Root, right - 130, 0, 130, height, 26, TextAlignmentOptions.Right);
                break;
            case Kind.Step:
                float slider = width >= WideBox ? SliderWide : width >= ShortBox ? SliderShort : 0f;
                if (slider > 0)
                {
                    // 减号、滑条、加号、数字。
                    float x = right - 76f;
                    row.Amount = Label(row.Root, x, 0, 76, height, 27, TextAlignmentOptions.Center);
                    x -= ControlHeight + 6f;
                    row.Right = Button(row.Root, x, middle, ControlHeight, ControlHeight, 28f);
                    x -= slider + 8f;
                    row.Slider = Slide(row.Root, x, middle, slider, out row.Tick);
                    x -= ControlHeight + 8f;
                    row.Left = Button(row.Root, x, middle, ControlHeight, ControlHeight, 28f);
                    controls = right - x;
                }
                else
                {
                    controls = 180f;
                    row.Left = Button(row.Root, right - 180, middle, ControlHeight, ControlHeight, 28f);
                    row.Amount = Label(row.Root, right - 132, 0, 84, height, 27, TextAlignmentOptions.Center);
                    row.Right = Button(row.Root, right - ControlHeight, middle, ControlHeight, ControlHeight, 28f);
                }
                break;
            case Kind.Choice:
                if (stacked)
                {
                    // 窄格里标题一行，选项另起一行。「默认」键排在标题那一行的右头。
                    line = 46f;
                    row.Left = Button(row.Root, 28, 52, ControlHeight, ControlHeight, 26f);
                    row.Amount = Label(row.Root, 28 + ControlHeight + 6, 46, width - 2 * ControlHeight - 72, 56, 24, TextAlignmentOptions.Center);
                    row.Right = Button(row.Root, right - ControlHeight, 52, ControlHeight, ControlHeight, 26f);
                }
                else
                {
                    controls = 440f;
                    row.Left = Button(row.Root, right - 440, middle, ControlHeight, ControlHeight, 26f);
                    row.Amount = Label(row.Root, right - 440 + ControlHeight + 6, 0, 440 - 2 * ControlHeight - 12, height, 24, TextAlignmentOptions.Center);
                    row.Right = Button(row.Root, right - ControlHeight, middle, ControlHeight, ControlHeight, 26f);
                }
                break;
        }
        row.Edge = right - controls - (controls > 0 ? 10f : 0f);
        row.ResetY = (line - ResetHeight) / 2;
        row.TitleWidth = row.Edge - 32f - 4f;
        row.TitleHeight = line;
        row.Title = Label(row.Root, 32, 0, row.TitleWidth, line, size, align);
        row.Tack = Patch(row.Root, "Tack", 9, (line - TackSize) / 2, TackSize, TackSize, Tack, rounded: true);
        if (row.Guest)
        {
            row.Was = Label(row.Root, row.Edge - WasWidth, 0, WasWidth, line, 20, TextAlignmentOptions.Right);
            row.Was.color = Faded;
            row.Was.textWrappingMode = TextWrappingModes.NoWrap;
        }
        else
        {
            row.Reset = Button(row.Root, row.Edge - 96, row.ResetY, 96, ResetHeight, 20f);
            row.Reset.Text.textWrappingMode = TextWrappingModes.NoWrap;
        }
        if (kind != Kind.Head)
            Patch(row.Root, "Dots", 0, height - 2, width, 2, Line);
        return row;
    }
}
