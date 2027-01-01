using System;
using RatLab.Advanced;
using RatLab.API;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace RatLab.Practice;

internal static partial class PracticeMenu
{
    private const float Width = 1240, Height = 868, Margin = 32;
    private const float ListY = 118, ListHeight = 556;
    private static readonly Color Ink = HudArt.Ink, Gold = HudArt.Gold, Milk = HudArt.Milk;
    private static readonly Color Wheat = new Color32(238, 216, 182, 255);
    private static readonly Color Ivory = new Color32(255, 251, 242, 255);
    private static readonly Color Brown = new Color32(102, 66, 36, 255);
    private static readonly Color Stamp = new Color32(153, 52, 24, 255);
    private static readonly Color Highlight = new Color32(255, 230, 148, 255);
    private static readonly TextTable Copy = new(typeof(PracticeMenu), "menu");

    private static RectTransform _root, _sheet, _list, _actions;
    private static Sprite _paper;
    private static string _language;
    private static int _group;
    private static float _refreshAt;
    private static bool _focused, _tarot;
    private static TextMeshProUGUI _current, _navigation;
    private static Control _pressed, _resume;
    private static Control[] _groups, _rows, _tools;
#if !RATLAB_TEST_ROOM
    private const float ListX = 340, ListWidth = Width - ListX - Margin;
    private static RectTransform _pager;
    private static string _heading;
    private static int _parent, _page;
    private static TextMeshProUGUI _instruction, _number;
    private static Control _back, _previous, _next;
    private static bool PageChanged =>
        _group != PracticeHub.Group || _parent != PracticeHub.Parent || _page != PracticeHub.Page ||
        _tarot != PracticeHub.PickingTarot;
#endif

    // 原版按钮松开时派发 Clicked，切屏和选课留到 Draw 统一消费。
    private sealed class Control
    {
        internal readonly RectTransform Root;
        internal readonly CustomButton Button;
        internal readonly Action Activate;
        internal TextMeshProUGUI Title, Count;
#if !RATLAB_TEST_ROOM
        internal RectTransform Enter;
#endif
        private readonly Image _edge, _fill;

        internal Control(Transform parent, string name, float x, float y, float w, float h, Action activate)
        {
            Root = Rect(parent, name, x, y, w, h);
            // CustomButton 会着色同层 Image。和 NativePanel 一样，把可命中的纸边放在子层。
            _edge = Paper(Root, "Edge", 0, Ink);
            _edge.raycastTarget = true;
            _fill = Paper(Root, "Face", 4, Milk);
            Button = Root.gameObject.AddComponent<CustomButton>();
            Button.SelectableWithController = false;
            Button.navigation = new Navigation { mode = Navigation.Mode.None };
            Button.transition = Selectable.Transition.None;
            Activate = activate;
            Button.Clicked += () => _pressed = this;
        }

        internal void Draw(Color fill, Color edge, Color hover, bool pointer = true)
        {
            // OnDisable 同时清空原生按钮的按住和悬停状态，失焦后松开不会选课。
            if (Button.enabled != _focused)
                Button.enabled = _edge.raycastTarget = _focused;
            bool hovered = pointer && Button.Hovered;
            _edge.color = hovered ? Ink : edge;
            _fill.color = hovered ? hover : fill;
        }
    }

    private static RectTransform Rect(Transform parent, string name, float x, float y, float w, float h) =>
        HudArt.Rect(parent, name, HudArt.Left, x, -y, w, h);

    private static Image Paper(RectTransform parent, string name, float inset, Color color)
    {
        var size = parent.sizeDelta - Vector2.one * (inset * 2);
        return HudArt.Paint(Rect(parent, name, inset, inset, size.x, size.y), _paper, color);
    }

    private static TextMeshProUGUI Label(Transform parent, string name, string text, float x, float y,
        float w, float h, int size, Color color, TextAlignmentOptions align = TextAlignmentOptions.Left)
    {
        var label = HudArt.SingleLine(Rect(parent, name, x, y, w, h), size, 17, color, align);
        label.fontStyle = FontStyles.Bold;
        label.overflowMode = TextOverflowModes.Ellipsis;
        label.parseCtrlCharacters = false;
        HudArt.Set(label, text);
        return label;
    }

    private static RectTransform Keycap(RectTransform parent, string key, float x, float width)
    {
        var cap = Rect(parent, key, x, (parent.sizeDelta.y - 40) / 2, width, 40);
        HudArt.Paint(cap, _paper, Ink);
        Label(cap, "Key", key, 5, 0, width - 10, 40, 23, Milk, TextAlignmentOptions.Center);
        return cap;
    }

    private static void WithKey(Control control, string key, string caption)
    {
        var size = control.Root.sizeDelta;
        float width = Mathf.Min(size.x - 24, 172);
        float left = (size.x - width) / 2;
        float cap = key.Length == 1 ? 42 : 64;
        Keycap(control.Root, key, left, cap);
        control.Title = Label(control.Root, "Title", caption, left + cap + 6, 0, width - cap - 6, size.y,
            29, Ink, TextAlignmentOptions.Center);
    }

#if !RATLAB_TEST_ROOM
    // 用两笔画箭头，英文和中文字体都不必包含特殊符号。
    private static void Arrow(Transform parent, float x, float y, int direction)
    {
        for (int side = -1; side <= 1; side += 2)
        {
            var line = Rect(parent, "Stroke", x, y, 18, 5);
            line.pivot = HudArt.Mid;
            line.anchoredPosition = new Vector2(x, -y + side * 5);
            line.localRotation = Quaternion.Euler(0, 0, -42 * direction * side);
            HudArt.Paint(line, null, Ink);
        }
    }

#endif
    private static void BuildSheet(PauseScreen pause, string name)
    {
        Hide();
        HudArt.DestroyOwned(_root);
        _language = TextTable.Language;
        _paper = GameCanvas.instance.GetScreen<StartScreen>().HostButton.GetComponent<Image>().sprite;
        _root = HudArt.Rect(pause.transform, name, HudArt.Mid, 0, 0, 0, 0);
        _root.anchorMin = Vector2.zero;
        _root.anchorMax = Vector2.one;
        HudArt.Paint(_root, null, new Color32(26, 16, 12, 145)).raycastTarget = true;
        _sheet = HudArt.Rect(_root, "Sheet", HudArt.Mid, 0, 0, Width, Height);
        HudArt.Paint(Rect(_sheet, "Shadow", 6, 9, Width, Height), _paper, new Color32(12, 6, 3, 150));
        Paper(_sheet, "Edge", 0, Ink);
        Paper(_sheet, "Cream", 6, Milk);
        _list = _actions = null;
        _tools = Array.Empty<Control>();
    }

#if !RATLAB_TEST_ROOM
    private static void Build(PauseScreen pause)
    {
        BuildSheet(pause, "Practice menu");
        var ribbon = Rect(_sheet, "Practice room", Margin - 6, 28, 292, 78);
        ribbon.localRotation = Quaternion.Euler(0, 0, 1.6f);
        HudArt.Ribbon(GameCanvas.instance.GetScreen<GameScreen>(), ribbon, Gold);
        Label(ribbon, "Title", Copy["title"], 16, 0, 260, 78, 42, Ink, TextAlignmentOptions.Center);
        _instruction = Label(_sheet, "Start", "", ListX + 4, 26, 635, 74, 32, Ink);
        _resume = new Control(_sheet, "Resume", 996, 31, 212, 64, PracticeHub.Close);
        WithKey(_resume, "H", Copy["resume"]);
        _back = new Control(_sheet, "Back", 775, 31, 200, 64, PracticeHub.Back);
        WithKey(_back, "Esc", Copy["back"]);

        _pager = Rect(_sheet, "Pages", 775, 36, 200, 54);
        _previous = new Control(_pager, "Previous", 0, 0, 54, 54, () => PracticeHub.Turn(-1));
        _next = new Control(_pager, "Next", 146, 0, 54, 54, () => PracticeHub.Turn(1));
        Arrow(_previous.Root, 26, 27, -1);
        Arrow(_next.Root, 28, 27, 1);
        _number = Label(_pager, "Page", "", 54, 0, 92, 54, 25, Ink, TextAlignmentOptions.Center);

        _groups = new Control[PracticeCatalog.GroupCount + 1];
        float pitch = ListHeight / _groups.Length;
        for (int i = 0; i < _groups.Length; i++)
        {
            int group = i;
            bool home = i == PracticeCatalog.GroupCount;
            var tab = _groups[i] = new Control(_sheet, "Group" + i, Margin, ListY + (home ? 0 : i + 1) * pitch,
                280, pitch - 8, () => PracticeHub.ChooseGroup(group));
            tab.Title = Label(tab.Root, "Title", home ? Copy["home"] : PracticeCatalog.GroupTitle(i), 20, 0, 196, pitch - 8, 27, Ink);
            int count = home ? PracticeCatalog.Featured.Length : PracticeCatalog.Count(i);
            tab.Count = Label(tab.Root, "Count", count.ToString(), 226, 0, 35, pitch - 8,
                22, Brown, TextAlignmentOptions.Right);
        }
        HudArt.Paint(Rect(_sheet, "Rule", Margin, 684, Width - Margin * 2, 3), null, Wheat);
        var stamp = Rect(_sheet, "Current", Margin + 3, 711, 158, 46);
        stamp.localRotation = Quaternion.Euler(0, 0, 2);
        Paper(stamp, "Edge", 0, Stamp);
        Paper(stamp, "Face", 3, Milk);
        Label(stamp, "Caption", Copy["current"], 10, 0, 138, 46, 24, Stamp, TextAlignmentOptions.Center);
        _current = Label(_sheet, "Current lesson", "", 210, 697, 388, 68, 31, Ink);
        _navigation = Label(_sheet, "Navigation", "", 612, 700, 596, 63, 22, Brown, TextAlignmentOptions.Right);
    }

    private static void ShowPage()
    {
        _group = PracticeHub.Group;
        _parent = PracticeHub.Parent;
        _page = PracticeHub.Page;
        _tarot = PracticeHub.PickingTarot;
        bool paged = PracticeHub.Pages > 1;
        bool expanded = _parent >= 0;
        _heading = expanded ? PracticeCatalog.RowTitle(_group, _parent) : Copy["start"];
        HudArt.Visible(_back.Root, expanded || _tarot);
        HudArt.Visible(_pager, paged);
        _instruction.rectTransform.sizeDelta = new Vector2(paged || expanded || _tarot ? 415 : 635, 74);
        HudArt.Set(_number, Copy.Format("page", _page + 1, PracticeHub.Pages));
        HudArt.Set(_navigation, paged ? Copy["navigation"] + "     " + Copy["pages"] : Copy["navigation"]);

        // 换层或翻页时更换整组命中对象，按下后再切换不会在松开时选到新行。
        HudArt.DestroyOwned(_list);
        _list = Rect(_sheet, "Lessons", ListX, ListY, ListWidth, ListHeight);
        if (_tarot)
        {
            _heading = Copy["tarot.pick"];
            HudArt.Set(_navigation, Copy["tarot.navigation"]);
            _rows = new Control[PracticeHub.Count];
            const int columns = PracticeHub.TarotColumns;
            const float column = (ListWidth + 8) / columns, line = ListHeight / 4;
            for (int i = 0; i < _rows.Length; i++)
            {
                int index = i;
                var card = _rows[i] = new Control(_list, "Card" + i, i % columns * column, i / columns * line,
                    column - 8, line - 8, () => PracticeHub.Enter(index));
                Label(card.Root, "Title", PracticeHud.CardName((TarotCard)i), 10, 15, column - 28, 52, 27, Ink,
                    TextAlignmentOptions.Center).fontSizeMin = 12;
                Label(card.Root, "Goal", Copy["card." + ((TarotCard)i).ToString().ToLowerInvariant()],
                    10, 68, column - 28, 42, 21, Brown, TextAlignmentOptions.Center).fontSizeMin = 13;
            }
            return;
        }
        if (PracticeHub.Home)
        {
            _heading = Copy["home.start"];
            _rows = new Control[PracticeCatalog.Featured.Length];
            const float half = (ListWidth - 12) / 2;
            for (int i = 0; i < _rows.Length; i++)
            {
                int index = i;
                var entry = PracticeCatalog.Featured[i];
                float width = half;
                var card = _rows[i] = new Control(_list, "Lesson" + i, i % 2 * (half + 12), i / 2 * 139, width, 131,
                    () => PracticeHub.Enter(index));
                Label(card.Root, "Title", entry.Title, 21, 15, width - 161, 49, 32, Ink);
                Label(card.Root, "Goal", Copy["hint." + entry.Id], 21, 68, width - 43, 43, 22, Brown);
                card.Enter = Keycap(card.Root, "Enter", width - 129, 81);
                card.Enter.anchoredPosition += Vector2.up * 26f;
                Arrow(card.Root, width - 25, 65, 1);
            }
            return;
        }
        int start = _page * PracticeHub.PageSize;
        _rows = new Control[Math.Min(PracticeHub.PageSize, PracticeHub.Count - start)];
        float pitch = ListHeight / Mathf.Max(4, _rows.Length);
        float h = pitch - 8;
        const float textWidth = ListWidth - 183, countWidth = 130;
        for (int i = 0; i < _rows.Length; i++)
        {
            int index = start + i;
            var option = expanded ? PracticeCatalog.At(_group, _parent, index) : null;
            int count = expanded ? 1 : PracticeCatalog.OptionCount(_group, index);
            string title = option?.MenuTitle ?? PracticeCatalog.RowTitle(_group, index);
            string goal = option?.Goal ?? PracticeCatalog.RowGoal(_group, index);
            var row = _rows[i] = new Control(_list, "Lesson" + i, 0, i * pitch, ListWidth, h,
                () => PracticeHub.Enter(index));
            float titleWidth = count > 1 ? textWidth - countWidth - 10 : textWidth;
            Label(row.Root, "Title", title, 24, h / 2 - 38, titleWidth, 40, 31, Ink);
            if (count > 1)
                Label(row.Root, "Count", Copy.Format("lessons", count), 24 + textWidth - countWidth, h / 2 - 38, countWidth, 40,
                    22, Brown, TextAlignmentOptions.Right);
            Label(row.Root, "Goal", goal, 24, h / 2 + 2, textWidth, 34, 24, Brown);
            row.Enter = Keycap(row.Root, "Enter", ListWidth - 140, 86);
            Arrow(row.Root, ListWidth - 29, h / 2, 1);
        }
    }

#endif
    private static bool ToolsChanged()
    {
        if (_tools.Length != PracticeTools.Count)
            return true;
        for (int i = 0; i < _tools.Length; i++)
            if (_tools[i].Title.text != PracticeTools.Label(i))
                return true;
        return false;
    }

    private static void ShowTools()
    {
        HudArt.DestroyOwned(_actions);
        _actions = Rect(_sheet, "Actions", Margin, 770, Width - Margin * 2, 66);
        _tools = new Control[PracticeTools.Count];
        if (_tools.Length == 0)
            return;
        float pitch = (_actions.sizeDelta.x + 10) / _tools.Length;
        for (int i = 0; i < _tools.Length; i++)
        {
            int index = i;
            var tool = _tools[i] = new Control(_actions, "Tool" + i, pitch * i, 0, pitch - 10, 66,
                () => PracticeHub.Tool(index));
            if (i == 0)
                WithKey(tool, "R", PracticeTools.Label(i));
            else
                tool.Title = Label(tool.Root, "Title", PracticeTools.Label(i), 12, 0, pitch - 34, 66,
                    26, Ink, TextAlignmentOptions.Center);
        }
    }

    internal static void Hide()
    {
        HudArt.Visible(_root, false);
        _group = -1;
        _pressed = null;
        _refreshAt = 0;
    }

    private static void FitSheet()
    {
        var area = _root.rect;
        var scale = Vector3.one * Mathf.Min(area.width * .96f / Width, area.height * .94f / Height);
        if (_sheet.localScale != scale)
            _sheet.localScale = scale;
    }

#if !RATLAB_TEST_ROOM
    internal static void Draw()
    {
        if (!PracticeHub.Open || !GameCanvas.instance || GameCanvas.instance.CurrentScreen is not PauseScreen pause)
        {
            Hide();
            return;
        }
        if (!_root || _root.parent != pause.transform || _language != TextTable.Language)
            Build(pause);
        HudArt.Visible(_root, true);
        _focused = PracticeFocus.Focused;
        // 先校验课内操作。冷却结束等变化会让同一位置对应另一个动作。
        if (_pressed != null || Time.unscaledTime >= _refreshAt)
        {
            _refreshAt = Time.unscaledTime + .15f;
            HudArt.Set(_current, PracticeCatalog.Current?.Title ?? PracticeHud.CourseTitle(Room.Current));
            if (ToolsChanged())
                ShowTools();
        }
        var pressed = _pressed;
        _pressed = null;
        if (_focused && !PageChanged && pressed?.Button && pressed.Button.isActiveAndEnabled)
        {
            pressed.Activate();
            if (!PracticeHub.Open)
                return;
        }
        if (PageChanged)
            ShowPage();
        HudArt.Set(_instruction, PracticeHub.MapFailed ? Room.Lessons["map.failed"] : _heading);
        FitSheet();
        _resume.Draw(Wheat, Ink, Gold);
        _back.Draw(Wheat, Ink, Gold);
        _previous.Draw(Wheat, Wheat, Gold);
        _next.Draw(Wheat, Wheat, Gold);
        for (int i = 0; i < _groups.Length; i++)
        {
            bool active = i == _group;
            var tab = _groups[i];
            tab.Draw(active ? Ink : Wheat, active ? Ink : Wheat, active ? Brown : Ivory);
            tab.Title.color = active ? Milk : Ink;
            tab.Count.color = active ? Gold : Brown;
        }
        for (int i = 0; i < _rows.Length; i++)
        {
            bool selected = _page * PracticeHub.PageSize + i == PracticeHub.Index;
            _rows[i].Draw(selected ? Gold : Ivory, selected ? Ink : Wheat, Highlight);
            if (!_tarot)
                HudArt.Visible(_rows[i].Enter, selected);
        }
        for (int i = 0; i < _tools.Length; i++)
            _tools[i].Draw(i == 0 ? Gold : Wheat, Ink, Ivory);
    }
#endif
}
