using System;
using System.Collections.Generic;
using RatLab.API;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UI;
using Keys = UnityEngine.InputSystem.Key;

namespace RatLab.Config;

// 键盘和手柄照原版菜单的办法走：被选中的控件就是焦点。方向键、摇杆和十字键由原版的输入模块搬动选中项，
// 确认键由原版按钮自己响应，滑条被选中时左右就是调值。这里只告诉每个控件上下左右是谁，
// 再补上换页签、恢复默认和翻详情三组快捷键。
internal sealed partial class Board
{
    // 详情和纸面上能停的一行。First 和 Last 是这一行最左和最右能选中的控件，多数行只有一个。
    private struct Stop
    {
        public Selectable First, Last;
        public Row Row;
        public bool Slides;
        public int Column, Order, Seq;
    }

    // 选中项这一帧该去哪：不动、回到页签那一排、回到内容里。
    private enum Home { Stay, Strip, Content }

    private const float RingGap = 6f, RingWidth = 4f, HintHeight = 40f;
    // 翻详情一次走四行。
    private const float PageRows = 4f;

    // 最近一次操作是键盘或手柄时才画焦点框，动了鼠标就收起。
    private static bool _keyed;
    private static readonly Keys[] MoveKeys =
    {
        Keys.UpArrow, Keys.DownArrow, Keys.LeftArrow, Keys.RightArrow, Keys.W, Keys.A, Keys.S, Keys.D
    };
    private static readonly Vector3[] Corners = new Vector3[4];
    private static readonly Comparison<Stop> ByPlace = (a, b) =>
        a.Column != b.Column ? a.Column.CompareTo(b.Column) :
        a.Order != b.Order ? a.Order.CompareTo(b.Order) : a.Seq.CompareTo(b.Seq);

    private readonly List<Stop> _stops = new();
    private readonly List<(Selectable Name, Selectable Switch)> _names = new();
    private Selectable _pickedName;
    private GameObject _revealed;
    private RectTransform _ring;
    private TextMeshProUGUI _hint;
    private Home _home;
    private bool _bulkShown, _paneResetShown, _footResetShown;
    private int _tabShift, _tabSelected;

    private static bool Down(Keys key, GamepadButton button)
    {
        var input = InputController.instance;
        return input.GetKeyDown(key) || input.GetButtonDown(button);
    }

    private void BuildFocus()
    {
        _ring = Rect(_frame, "Focus", 0, 0, 0, 0);
        void Side(Vector2 from, Vector2 to, Vector2 size)
        {
            var bar = Patch(_ring, "Side", 0, 0, 0, 0, Ink).rectTransform;
            bar.anchorMin = from;
            bar.anchorMax = to;
            bar.pivot = (from + to) / 2;
            bar.anchoredPosition = Vector2.zero;
            bar.sizeDelta = size;
        }
        Side(new Vector2(0, 1), Vector2.one, new Vector2(0, RingWidth));
        Side(Vector2.zero, new Vector2(1, 0), new Vector2(0, RingWidth));
        Side(Vector2.zero, new Vector2(0, 1), new Vector2(RingWidth, 0));
        Side(new Vector2(1, 0), Vector2.one, new Vector2(RingWidth, 0));
        // 板子下面一行按键提示。
        _hint = Label(_frame, 0, TabHeight + BoardHeight + 8f, BoardWidth - 8f, HintHeight, 20, TextAlignmentOptions.Right);
        _hint.color = Wheat;
        _hint.textWrappingMode = TextWrappingModes.NoWrap;
    }

    private void ReadKeys()
    {
        _tabShift = Down(Keys.Q, GamepadButton.LeftShoulder) ? -1 : Down(Keys.E, GamepadButton.RightShoulder) ? 1 : 0;
        var input = InputController.instance;
        bool moved = _tabShift != 0 || input.CurrentSchemeIsController;
        foreach (var key in MoveKeys)
            moved |= input.GetKeyDown(key);
        var mouse = Mouse.current;
        if (moved)
            _keyed = true;
        else if (mouse != null && (mouse.delta.ReadValue() != Vector2.zero || mouse.scroll.ReadValue() != Vector2.zero))
            _keyed = false;
    }

    private void AddStop(Box box, Row row, Selectable first, Selectable last = null, bool slides = false) =>
        _stops.Add(new Stop
        {
            First = first,
            Last = last ? last : first,
            Row = row,
            Slides = slides,
            Column = box.Column,
            Order = box.Order,
            Seq = _stops.Count
        });

    private static void Link(Selectable control, Selectable up, Selectable down, Selectable left, Selectable right) =>
        control.navigation = new Navigation
        {
            mode = Navigation.Mode.Explicit,
            selectOnUp = up,
            selectOnDown = down,
            selectOnLeft = left,
            selectOnRight = right
        };

    // 纸面上往左右走：到隔壁那一栏里高度最接近的一行。
    private Selectable Beside(in Stop from, int direction)
    {
        Selectable best = null;
        float gap = float.MaxValue, y = from.First.transform.position.y;
        foreach (var other in _stops)
        {
            if (other.Column != from.Column + direction)
                continue;
            float distance = Mathf.Abs(other.First.transform.position.y - y);
            if (distance >= gap)
                continue;
            gap = distance;
            best = direction > 0 ? other.First : other.Last;
        }
        return best;
    }

    // 从页签往下、或者选中的那一行不见了，落到这里：名单里选中的那一项，纸面上是第一行。
    private Selectable ContentHome() =>
        _listing ? _pickedName ?? (_names.Count > 0 ? _names[0].Name : null) : _stops.Count > 0 ? _stops[0].First : null;

    // 每帧按这一帧画出来的东西重连一遍。原版的设置页会重算整屏的导航，把板上的滑条也算进去，这里排在它后面。
    private void Wire()
    {
        Selectable Tab(int index) => index >= 0 && index < _tabCount ? _tabKeys[index].Button : null;
        Selectable current = Tab(_tabSelected);
        Selectable allOn = _listing && _bulkShown ? _allOn.Button : null, allOff = allOn ? _allOff.Button : null;
        Selectable paneReset = _listing && _paneResetShown ? _paneReset.Button : null;
        Selectable footReset = _footResetShown ? _footReset.Button : null;
        if (!_listing)
            _stops.Sort(ByPlace);
        Selectable firstBody = _stops.Count > 0 ? _stops[0].First : null;
        // 从名单往右进详情，先落在「恢复默认」，没有就落在第一行。
        Selectable bodyTop = paneReset ?? firstBody;
        Selectable picked = ContentHome();

        for (int i = 0; i < _tabCount; i++)
            Link(Tab(i), null, picked, Tab(i - 1), i + 1 < _tabCount ? Tab(i + 1) : _close.Button);
        Link(_close.Button, null, bodyTop ?? picked, Tab(_tabCount - 1), null);

        if (allOn)
        {
            Link(allOn, current, _names[0].Name, null, allOff);
            Link(allOff, current, _names[0].Switch ?? _names[0].Name, allOn, bodyTop);
        }
        for (int i = 0; i < _names.Count; i++)
        {
            var (name, toggle) = _names[i];
            bool last = i + 1 == _names.Count;
            Link(name, i > 0 ? _names[i - 1].Name : allOn ?? current, last ? footReset : _names[i + 1].Name, null, toggle ?? bodyTop);
            if (toggle)
                Link(toggle, i > 0 ? _names[i - 1].Switch ?? _names[i - 1].Name : allOff ?? current,
                    last ? footReset : _names[i + 1].Switch ?? _names[i + 1].Name, name, bodyTop);
        }
        if (paneReset)
            Link(paneReset, current, firstBody, picked, null);

        for (int i = 0; i < _stops.Count; i++)
        {
            var stop = _stops[i];
            Selectable up = i > 0 ? _stops[i - 1].First : paneReset ?? current;
            Selectable down = i + 1 < _stops.Count ? _stops[i + 1].First : footReset;
            Selectable left = _listing ? picked : Beside(stop, -1), right = _listing ? null : Beside(stop, 1);
            // 滑条左右两边空着，引擎的滑条才会把左右当成调值。
            if (stop.Slides)
                Link(stop.First, up, down, null, null);
            else if (stop.First == stop.Last)
                Link(stop.First, up, down, left, right);
            else
            {
                Link(stop.First, up, down, left, stop.Last);
                Link(stop.Last, up, down, stop.First, right);
            }
        }
        if (footReset)
            Link(footReset, _stops.Count > 0 ? _stops[_stops.Count - 1].First :
                _names.Count > 0 ? _names[_names.Count - 1].Name : current, null, null, null);
    }

    private void Focus()
    {
        bool pad = InputController.instance.CurrentSchemeIsController;
        Write(_hint, Plugin.Copy[(pad ? "board.pad" : "board.keys") + (Panel.ReadOnly ? "-guest" : "")]);
        int page = Down(Keys.PageDown, GamepadButton.RightTrigger) ? 1 : Down(Keys.PageUp, GamepadButton.LeftTrigger) ? -1 : 0;
        if (page != 0 && _listing)
            Scroll(_pane, _pane.Content.anchoredPosition.y + page * PageRows * RowHeight);

        var system = EventSystem.current;
        var selected = system.currentSelectedGameObject;
        bool mine = selected && selected.activeInHierarchy && selected.transform.IsChildOf(_frame);
        if (_keyed && (!mine || _home != Home.Stay))
        {
            Selectable tab = _tabKeys[_tabSelected].Button;
            // 页签键直接挂在板框下面。选中项本来就在页签那一排，换页签后跟到新页签上。
            bool strip = _home == Home.Strip || (mine && selected.transform.parent == _frame);
            selected = (strip ? tab : ContentHome() ?? tab).gameObject;
            system.SetSelectedGameObject(selected);
            mine = true;
        }
        else if (!mine && selected)
            // 板子盖着原版设置页。那边留着的选中项要清掉，不然按确认键会按到看不见的原版按钮。
            system.SetSelectedGameObject(null);
        _home = Home.Stay;

        bool ring = _keyed && mine;
        Show(_ring, ring);
        if (!ring)
        {
            _revealed = null;
            return;
        }
        var target = (RectTransform)selected.transform;
        // 手柄方案下原版会把选中项滚到中间。键盘方案下自己滚：选中项换了，就把它拉回看得见的地方。
        if (!pad && _revealed != selected)
            foreach (var box in new[] { _list, _pane })
                if (target.IsChildOf(box.Content))
                    Reveal(box, target);
        _revealed = selected;
        target.GetWorldCorners(Corners);
        Vector3 topLeft = _frame.InverseTransformPoint(Corners[1]), bottomRight = _frame.InverseTransformPoint(Corners[3]);
        var size = _frame.rect.size;
        Move(_ring, topLeft.x + size.x * _frame.pivot.x - RingGap, size.y * (1 - _frame.pivot.y) - topLeft.y - RingGap);
        Size(_ring, bottomRight.x - topLeft.x + 2 * RingGap, topLeft.y - bottomRight.y + 2 * RingGap);
        _ring.SetAsLastSibling();

        if (Down(Keys.R, GamepadButton.West))
            ResetSelected(selected);
    }

    // R 或手柄 X：选中的这一行回到默认。选中的是名单项，就恢复它那一页。下一帧画到那一行时生效。
    private void ResetSelected(GameObject selected)
    {
        foreach (var stop in _stops)
            if (stop.First.gameObject == selected || stop.Last.gameObject == selected)
            {
                if (stop.Row.Reset != null && stop.Row.Reset.Root.gameObject.activeSelf)
                    _pressed = stop.Row.Reset;
                return;
            }
        if (_paneResetShown)
            foreach (var (name, toggle) in _names)
                if (name.gameObject == selected || (toggle && toggle.gameObject == selected))
                    _pressed = _paneReset;
    }

    private static void Scroll(Box box, float offset)
    {
        float view = ((RectTransform)box.Scroll.transform).rect.height;
        box.Content.anchoredPosition = new Vector2(0, Mathf.Clamp(offset, 0, Mathf.Max(0, box.Content.sizeDelta.y - view)));
    }

    private static void Reveal(Box box, Transform target)
    {
        var row = target;
        while (row.parent != box.Content)
            row = row.parent;
        var place = (RectTransform)row;
        float top = -place.anchoredPosition.y, bottom = top + place.sizeDelta.y;
        float offset = box.Content.anchoredPosition.y, view = ((RectTransform)box.Scroll.transform).rect.height;
        if (top < offset)
            Scroll(box, top);
        else if (bottom > offset + view)
            Scroll(box, bottom - view);
    }
}
