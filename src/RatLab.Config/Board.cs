using System.Collections.Generic;
using RatLab.API;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace RatLab.Config;

/// <summary>F8 的房规板。居中一张纸，顶上一排页签，最多两层：页签，再到名单里的一项。</summary>
internal sealed partial class Board : IPanelView
{
    // 尺寸按 1920×1080 的设计稿取，整块跟着屏幕等比放大缩小。
    private const float DesignWidth = 1920f, DesignHeight = 1080f;
    private const float BoardWidth = 1464f, BoardHeight = 788f, TabHeight = 60f, TabLift = 16f;
    private const float BodyX = 28f, BodyY = 26f, BodyWidth = 1408f, BodyHeight = 680f, FootHeight = 62f;
    private const float ListWidth = 404f, Gap = 28f, PaneWidth = BodyWidth - ListWidth - Gap;
    private const float ListHead = 44f, PaneHead = 94f, PanePad = 28f, PaneIcon = 64f;
    private const float RowHeight = 56f;
    private const float StickerWidth = 325f, StickerHeight = 66f, BrandWidth = 276f;

    private readonly LobbyNote _note = new();
    private readonly List<Key> _tabKeys = new();
    private readonly List<Image> _tabTacks = new();
    private readonly List<(Box Box, bool Muted)> _stack = new();
    private RectTransform _sticker, _screen, _frame, _sheet, _listArea, _paneArea, _paperArea, _brandNote;
    private Key _stickerKey, _close, _allOn, _allOff, _paneReset, _footReset;
    private Box _list, _pane, _current;
    private TextMeshProUGUI _brand, _paneTitle, _listCount, _footLeft, _footRight;
    private Image _brandFace, _footDot, _footTack;
    private RawImage _paneIcon;
    private GameObject _pauseMenu;
    private string _language, _tab, _footText;
    private bool _listing, _paneSeen;
    private int _tabCount, _switches, _switchesOn;
    public bool Expanded { get; private set; }
    public bool Muted { private get; set; }

    public void Dispose() => Clear();

    private void Clear()
    {
        SetGuestScreen(null);
        _note.Clear();
        foreach (var part in new[] { _sticker, _screen })
            if (part)
            {
                part.gameObject.SetActive(false);
                Object.Destroy(part.gameObject);
            }
        _sticker = _screen = _frame = null;
        _stickerKey = _close = _pressed = null;
        _tabKeys.Clear();
        _tabTacks.Clear();
        _cards.Clear();
        _stops.Clear();
        _names.Clear();
        _pickedName = null;
        _list = _pane = _current = null;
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
            if (_sticker && _sticker.gameObject.activeSelf)
                _sticker.gameObject.SetActive(false);
            if (_screen && _screen.gameObject.activeSelf)
                _screen.gameObject.SetActive(false);
            Expanded = false;
            _pressed = null;
            return;
        }

        var parent = GameCanvas.instance.CurrentScreen.transform;
        // 贴纸这一帧才出现在这一屏上。
        bool arrived = !_sticker || _sticker.parent != parent || !_sticker.gameObject.activeSelf;
        if (!_sticker)
            Build(parent);
        if (_sticker.parent != parent)
        {
            _sticker.SetParent(parent, false);
            _screen.SetParent(parent, false);
            _pressed = null;
        }
        bool wasExpanded = Expanded;
        if (expand)
        {
            Expanded = true;
            _pressed = null;
        }
        else if (_pressed == _stickerKey)
            Expanded = true;
        // 取消键（Esc、手柄 B）和右上角的叉一样收起板子。大厅里原版同时会关掉设置页。
        else if (_pressed == _close || (Expanded && InputController.instance.CancelTriggered()))
            Expanded = false;
        // 刚展开时选中项先落在页签上：手柄按确认键点开贴纸的那一帧，新选中的控件也会收到这次确认，页签再点一次不碍事。
        if (Expanded && !wasExpanded)
            _home = Home.Strip;

        // 客机收起只读页时恢复原版暂停菜单，避免停留在空白模糊界面。
        SetGuestScreen(Panel.ReadOnly && Expanded && GameCanvas.instance
            ? GameCanvas.instance.CurrentScreen as PauseScreen : null);

        Show(_sticker, !Expanded);
        Show(_screen, Expanded);
        if (!Expanded)
        {
            _stickerKey.Display(Plugin.Copy[Panel.ReadOnly ? "guest.show" : "rules.show"], true, Gold);
            // 大厅设置页和暂停页的手柄导航是原版按位置排好的一张表。贴纸出现后请它重排一次，把贴纸排进去，
            // 也清掉指向板上控件的旧连线。标题页不用这张表，贴纸照引擎默认的办法找邻居。
            if (arrived && GameCanvas.instance.CurrentScreen is not StartScreen)
                GameCanvas.instance.CurrentScreen.FixNavigation();
            return;
        }
        ReadKeys();
        _screen.SetAsLastSibling();
        string brand = Plugin.Copy[Panel.ReadOnly ? "board.guest" : "board.title"];
        if (_brand.text != brand)
        {
            _brand.text = brand;
            float width = _brand.GetPreferredValues(brand).x + 66f;
            Size(_brandNote, width, 54);
            Size(_brand.rectTransform, width - 46f, 54);
            Move(_brandNote, BoardWidth - 64f, 2);
        }
        Tint(_brandFace, Panel.ReadOnly ? Teal : Sticky);
        _close.Display("×", true, Wheat);
        _stack.Clear();
        _current = null;
        _switches = _switchesOn = 0;
    }

    private void Build(Transform parent)
    {
        _sprite = GameCanvas.instance.GetScreen<StartScreen>().HostButton.GetComponent<Image>().sprite;
        _font = FontManager.instance.GetFont(FontType.Regular, _language);

        // 收起时只在右下角留一张贴纸，和以前的位置一样。
        _sticker = Rect(parent, "RatLab", -24, -86, StickerWidth, StickerHeight);
        _sticker.anchorMin = _sticker.anchorMax = _sticker.pivot = new Vector2(1, 0);
        _sticker.localRotation = Quaternion.Euler(0, 0, -1f);
        _stickerKey = Button(_sticker, 0, 0, StickerWidth, StickerHeight, 27f);
        // 贴纸要能用手柄走到，交给原版的导航去排。
        _stickerKey.Button.SelectableWithController = true;
        _stickerKey.Button.navigation = Navigation.defaultNavigation;

        // 展开时盖住整屏，压暗后面的原版界面并挡住点击。
        _screen = Rect(parent, "RatLabBoard", 0, 0, 0, 0);
        _screen.anchorMin = Vector2.zero;
        _screen.anchorMax = Vector2.one;
        _screen.pivot = new Vector2(.5f, .5f);
        var dim = _screen.gameObject.AddComponent<Image>();
        dim.color = Backdrop;

        _frame = Rect(_screen, "Frame", 0, 0, BoardWidth, BoardHeight + TabHeight);
        _frame.anchorMin = _frame.anchorMax = _frame.pivot = new Vector2(.5f, .5f);
        // 往上让 20，底下留给按键提示。
        _frame.anchoredPosition = new Vector2(0, 20f);

        // 右上角的便签。宽度跟着字走，右边给关闭键让出位置。
        _brandNote = Rect(_frame, "Brand", 0, 2, BrandWidth, 54);
        _brandNote.pivot = new Vector2(1, 1);
        _brandNote.localRotation = Quaternion.Euler(0, 0, -1.6f);
        _brandFace = Patch(_brandNote, "Face", 0, 0, 0, 0, Sticky);
        _brandFace.rectTransform.anchorMin = Vector2.zero;
        _brandFace.rectTransform.anchorMax = Vector2.one;
        Patch(_brandNote, "Pin", 14, 16, 22, 22, Tack, rounded: true);
        _brand = Label(_brandNote, 46, 0, BrandWidth, 54, 22, TextAlignmentOptions.Left);
        _brand.textWrappingMode = TextWrappingModes.NoWrap;
        _brand.enableAutoSizing = false;

        _sheet = Rect(_frame, "Sheet", 0, TabHeight, BoardWidth, BoardHeight);
        Paper(_sheet, Cream, 6);
        _close = Button(_sheet, BoardWidth - 46, -22, 52, 52, 30f);
        _close.Root.gameObject.name = "Close";

        var body = Rect(_sheet, "Body", BodyX, BodyY, BodyWidth, BodyHeight);
        _listArea = Rect(body, "List", 0, 0, ListWidth, BodyHeight);
        _listCount = Label(_listArea, 10, 0, 200, ListHead - 6, 21, TextAlignmentOptions.Left);
        _listCount.color = Brown;
        _allOn = Button(_listArea, ListWidth - 2 * 86f - 8f, 0, 82, 36, 20f);
        _allOff = Button(_listArea, ListWidth - 86f - 4f, 0, 82, 36, 20f);
        _list = Scroller(_listArea, "Items", 0, ListHead, ListWidth, BodyHeight - ListHead);

        _paneArea = Rect(body, "Pane", ListWidth + Gap, 0, PaneWidth, BodyHeight);
        Paper(_paneArea, PaperWhite, 4);
        _paneIcon = Picture(_paneArea, PanePad, (PaneHead - PaneIcon) / 2 - 2f, PaneIcon);
        _paneTitle = Label(_paneArea, PanePad, 10, PaneWidth - 2 * PanePad - 300f, PaneHead - 24, 34, TextAlignmentOptions.Left);
        _paneReset = Button(_paneArea, PaneWidth - PanePad - 160f, 24, 160, ControlHeight, 22f);
        _paneReset.Text.textWrappingMode = TextWrappingModes.NoWrap;
        Patch(_paneArea, "Rule", PanePad, PaneHead - 3, PaneWidth - 2 * PanePad, 3, Line);
        _pane = Scroller(_paneArea, "Rows", PanePad, PaneHead, PaneWidth - 2 * PanePad, BodyHeight - PaneHead - 8);

        _paperArea = Rect(body, "Paper", 0, 0, BodyWidth, BodyHeight);

        var foot = Rect(_sheet, "Foot", BodyX, BoardHeight - FootHeight - 6, BodyWidth, FootHeight);
        Patch(foot, "Rule", 0, 0, BodyWidth, 3, Line);
        _footTack = Patch(foot, "Tack", 2, (FootHeight - 16f) / 2 + 2f, 16, 16, Tack, rounded: true);
        _footLeft = Label(foot, 28, 3, BodyWidth / 2 - 28, FootHeight - 3, 22, TextAlignmentOptions.Left);
        _footReset = Button(foot, 0, (FootHeight - 40f) / 2 + 3f, 160, 40, 20f);
        _footReset.Text.textWrappingMode = TextWrappingModes.NoWrap;
        _footText = null;
        _footRight = Label(foot, BodyWidth / 2, 3, BodyWidth / 2, FootHeight - 3, 22, TextAlignmentOptions.Right);
        _footRight.color = Brown;
        _footDot = Patch(foot, "Dot", 0, 0, 16, 16, Leaf, rounded: true);
        BuildFocus();
        _tab = null;
        _tabCount = 0;
    }

    public int Tabs(IReadOnlyList<string> titles, IReadOnlyList<bool> changed, int selected)
    {
        for (int i = 0; i < titles.Count; i++)
        {
            if (i == _tabKeys.Count)
            {
                var key = Button(_frame, 0, 0, 120, TabHeight + TabLift, 28f);
                key.Root.SetSiblingIndex(0);
                key.Text.textWrappingMode = TextWrappingModes.NoWrap;
                _tabKeys.Add(key);
                _tabTacks.Add(Patch(key.Root, "Tack", 0, 0, 16, 16, Tack, rounded: true));
            }
            if (_pressed == _tabKeys[i])
                selected = i;
        }
        // Q/E 和手柄的肩键换页签，到头了绕回另一头。
        selected = (selected + _tabShift + titles.Count) % titles.Count;
        if (selected != _tabSelected && _home == Home.Stay)
            _home = Home.Content;
        _tabSelected = selected;
        float x = 40;
        for (int i = 0; i < _tabKeys.Count; i++)
        {
            var key = _tabKeys[i];
            key.Show(i < titles.Count);
            if (i >= titles.Count)
                continue;
            bool on = i == selected;
            key.Display(titles[i], true, on ? Cream : Wheat, on ? Ink : Brown);
            float width = Mathf.Max(96f, key.Text.GetPreferredValues(titles[i]).x + 60f);
            // 选中的页签高出一截，和纸连成一片。其余的略歪一点，像插在后面的索引卡。
            float height = on ? TabHeight + TabLift : TabHeight;
            Size(key.Root, width, height + 14f);
            Size(key.Text.rectTransform, width, height);
            Move(key.Root, x, TabHeight - height + 6f);
            // 这一页有改动，右上角钉一颗图钉。
            Show(_tabTacks[i], changed[i]);
            Move(_tabTacks[i].rectTransform, width - 20f, -4f);
            var tilt = Quaternion.Euler(0, 0, on ? 0f : i % 2 == 0 ? 1.2f : -.9f);
            if (key.Root.localRotation != tilt)
                key.Root.localRotation = tilt;
            x += width + 10f;
        }
        _tabCount = titles.Count;
        return selected;
    }

    public bool? Layout(string tab, bool list)
    {
        bool? all = _pressed == _allOn ? true : _pressed == _allOff ? false : null;
        _listing = list;
        Muted = false;
        _paneSeen = _paneResetShown = false;
        _stops.Clear();
        _names.Clear();
        _pickedName = null;
        Show(_listArea, list);
        Show(_paneArea, list);
        Show(_paperArea, !list);
        if (_tab != tab)
        {
            // 换页签回到顶上。
            _list.Content.anchoredPosition = _pane.Content.anchoredPosition = Vector2.zero;
            _tab = tab;
        }
        _list.Index = _pane.Index = 0;
        _list.Height = _pane.Height = 0;
        foreach (var card in _cards.Values)
        {
            card.Seen = false;
            card.Rows.Index = 0;
            card.Rows.Height = 0;
        }
        _current = list ? _pane : null;
        return all;
    }

    // 键宽跟着字走，右边对齐到 right。
    private static void Fit(Key key, string caption, float right, float y)
    {
        if (key.Text.text != caption)
        {
            float width = key.Text.GetPreferredValues(caption).x + 44f;
            float height = key.Root.sizeDelta.y;
            Size(key.Root, width, height);
            Size(key.Text.rectTransform, width, height);
            Move(key.Root, right - width, y);
        }
        key.Display(caption, true, Wheat);
    }

    public bool Footer(string note, bool changed, string reset, string status, bool alert)
    {
        Show(_footTack, changed);
        Write(_footLeft, note ?? "");
        // 没钉图钉时，字往左靠齐。
        Move(_footLeft.rectTransform, changed ? 28f : 4f, 3);
        _footReset.Show(reset != null);
        _footResetShown = reset != null;
        if (reset != null)
        {
            // 恢复键跟在「已改 N 项」后面。
            string text = note + reset;
            if (_footText != text)
            {
                _footText = text;
                float width = _footReset.Text.GetPreferredValues(reset).x + 40f;
                Size(_footReset.Root, width, 40f);
                Size(_footReset.Text.rectTransform, width, 40f);
                Move(_footReset.Root, 28f + _footLeft.GetPreferredValues(note ?? "").x + 20f, (FootHeight - 40f) / 2 + 3f);
            }
            _footReset.Display(reset, true, Wheat);
        }
        Write(_footRight, status ?? "");
        Tint(_footRight, alert ? Ink : Brown);
        Show(_footDot, status != null);
        if (status != null)
        {
            Tint(_footDot, alert ? Tack : Leaf);
            float width = Mathf.Min(BodyWidth / 2, _footRight.GetPreferredValues(status).x);
            Move(_footDot.rectTransform, BodyWidth - width - 28f, (FootHeight - 16f) / 2 + 2f);
        }
        return reset != null && _pressed == _footReset;
    }

    public void End()
    {
        _pressed = null;
        if (!Expanded)
            return;
        Finish(_list, BodyHeight - ListHead);
        Finish(_pane, BodyHeight - PaneHead - 8);
        if (_listing)
        {
            Write(_listCount, _switches > 0 ? Plugin.Copy.Format("board.in-play", _switchesOn, _switches) : "");
            // 名单上有两个以上的开关，房主才用得上全开全关。
            bool bulk = _bulkShown = _switches > 1 && !Panel.ReadOnly;
            _allOn.Show(bulk);
            _allOff.Show(bulk);
            if (bulk)
            {
                _allOn.Display(Plugin.Copy["board.all-on"], true, Wheat);
                _allOff.Display(Plugin.Copy["board.all-off"], true, Wheat);
            }
            if (!_paneSeen)
            {
                Write(_paneTitle, "");
                Paint(_paneIcon, null);
                _paneReset.Show(false);
            }
        }
        else
            Arrange();
        Wire();
        Focus();

        // 原版画布的单位跟着「界面大小」设置变。板子按屏幕占比定大小：1920×1080 时一个单位就是一个像素。
        var area = _screen.rect;
        var zoom = Vector3.one * Mathf.Min(area.width / DesignWidth, area.height / DesignHeight);
        if (_frame.localScale != zoom)
            _frame.localScale = zoom;
    }

    // 收回这一帧没用到的行，再按内容定高。
    private static void Finish(Box box, float viewHeight = 0)
    {
        for (int i = box.Index; i < box.Visible; i++)
            box.Rows[i].Root.gameObject.SetActive(false);
        box.Visible = box.Index;
        float height = box.Scroll ? Mathf.Max(box.Height, viewHeight) : box.Height;
        Size(box.Content, box.Width, height);
    }
}
