using RatLab.Advanced;
using RatLab.API;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace RatLab.Practice;

// 分类和已进入的练习留在原位。移动选择只更新右侧说明，点击或确认才切换场景。
internal static partial class PracticeMenu
{
    private const float GroupWidth = 226, Gap = 16;
    private const float ItemsX = Margin + GroupWidth + Gap, ItemsWidth = 556;
    private const float PreviewX = ItemsX + ItemsWidth + Gap, PreviewWidth = Width - Margin - PreviewX;
    private const float PreviewHeight = ListHeight - 8;
    private static Control _start;
    private static TextMeshProUGUI _identity, _previewTitle, _hint, _action, _startKey, _resumeKey;
    private static RawImage _previewIcon;
    private static string _shortcuts;
    private static int _previewIndex;
    private static bool _previewPad;

    private static TextMeshProUGUI Wrapped(Transform parent, string name, string text, float x, float y,
        float w, float h, int size, Color color, TextAlignmentOptions align = TextAlignmentOptions.Left)
    {
        var label = Label(parent, name, text, x, y, w, h, size, color, align);
        label.textWrappingMode = TextWrappingModes.Normal;
        return label;
    }

    private static TextMeshProUGUI KeyButton(Control control, string binding, string title)
    {
        var size = control.Root.sizeDelta;
        var cap = Keycap(control.Root, binding, 16, 72);
        control.Title = Label(control.Root, "Title", title, 94, 0, size.x - 108, size.y, 28, Ink, TextAlignmentOptions.Center);
        return cap.GetComponentInChildren<TextMeshProUGUI>(true);
    }

    private static string QuickMap(int key)
    {
        var (group, index) = TestCatalog.Map(TestHub.Pinned[key]);
        return TestCatalog.Title(group, index);
    }

    private static void BuildTestRoom(PauseScreen pause)
    {
        BuildSheet(pause, "Test Room");
        var text = TestHub.Copy;
        var ribbon = Rect(_sheet, "Header", Margin - 6, 24, 240, 72);
        ribbon.localRotation = Quaternion.Euler(0, 0, 1.6f);
        HudArt.Ribbon(GameCanvas.instance.GetScreen<GameScreen>(), ribbon, Gold);
        Label(ribbon, "Title", text["title"], 14, 0, 212, 72, 40, Ink, TextAlignmentOptions.Center);

        var badge = Rect(_sheet, "Identity", ItemsX, 32, 114, 57);
        Paper(badge, "Edge", 0, Stamp);
        Paper(badge, "Face", 3, Milk);
        _identity = Label(badge, "Side", "", 6, 0, 102, 57, 26, Stamp, TextAlignmentOptions.Center);
        Label(_sheet, "Playing", text["current"], 408, 18, 560, 30, 21, Brown);
        _current = Label(_sheet, "Current", "", 408, 49, 560, 48, 32, Ink);
        _resume = new Control(_sheet, "Resume", 986, 27, 222, 66, PracticeHub.Back);
        _resumeKey = KeyButton(_resume, "H", text["resume"]);

        _groups = new Control[TestCatalog.GroupCount];
        float step = ListHeight / _groups.Length;
        for (int i = 0; i < _groups.Length; i++)
        {
            int group = i;
            var tab = _groups[i] = new Control(_sheet, "Group" + i, Margin, ListY + step * i, GroupWidth, step - 8,
                () => TestHub.ChooseGroup(group));
            tab.Title = Wrapped(tab.Root, "Title", TestCatalog.GroupTitle(i), 14, 4, GroupWidth - 62, step - 16, 25, Ink);
            tab.Count = Label(tab.Root, "Count", TestCatalog.Count(i).ToString(), GroupWidth - 47, 0, 33,
                step - 8, 22, Brown, TextAlignmentOptions.Right);
        }

        var preview = Rect(_sheet, "Preview", PreviewX, ListY, PreviewWidth, PreviewHeight);
        Paper(preview, "Edge", 0, Wheat);
        Paper(preview, "Face", 4, Ivory);
        _previewIcon = RoleIcons.Create(Rect(preview, "Icon", 18, 15, 88, 88));
        const float inner = PreviewWidth - 44;
        _previewTitle = Wrapped(preview, "Title", "", 22, 14, inner, 92, 33, Ink, TextAlignmentOptions.Center);
        HudArt.Paint(Rect(preview, "Rule", 22, 118, inner, 3), null, Wheat);
        Label(preview, "Effect", text["effect"], 22, 134, inner, 32, 23, Stamp);
        _hint = Wrapped(preview, "Hint", "", 22, 170, inner, 119, 24, Ink, TextAlignmentOptions.TopLeft);
        Label(preview, "Controls", text["action"], 22, 290, inner, 32, 23, Stamp);
        _action = Wrapped(preview, "Action", "", 22, 326, inner, 119, 24, Ink, TextAlignmentOptions.TopLeft);
        _start = new Control(preview, "Enter", 18, 462, PreviewWidth - 36, 68, () => SelectItem(TestIndex));
        _startKey = KeyButton(_start, "Enter", text["enter"]);

        HudArt.Paint(Rect(_sheet, "Rule", Margin, 684, Width - 2 * Margin, 3), null, Wheat);
        _shortcuts = text.Format("navigation", QuickMap(0), QuickMap(1), QuickMap(2));
        _navigation = Wrapped(_sheet, "Navigation", "", Margin, 693, Width - 2 * Margin, 68,
            23, Brown, TextAlignmentOptions.Center);
    }

    private static bool TestPageChanged => _group != TestHub.Group || _tarot != PracticeHub.PickingTarot;
    private static int TestIndex => _tarot ? PracticeHub.Index : TestHub.Index;

    private static void TestPage()
    {
        _group = TestHub.Group;
        _tarot = PracticeHub.PickingTarot;
        _previewIndex = -1;
        // 翻页时销毁旧命中对象，按住鼠标切页再松开不会进入新页同一位置。
        HudArt.DestroyOwned(_list);
        _list = Rect(_sheet, "Items", ItemsX, ListY, ItemsWidth, ListHeight);
        _rows = new Control[_tarot ? PracticeHub.Count : TestCatalog.Count(_group)];
        int columns = _tarot ? PracticeHub.TarotColumns : TestHub.Columns;
        float pitch = (ItemsWidth + 8) / columns;
        float step = ListHeight / Mathf.Max(4, (_rows.Length + columns - 1) / columns);
        float w = pitch - 8, h = step - 8;
        for (int i = 0; i < _rows.Length; i++)
        {
            int index = i;
            var item = _rows[i] = new Control(_list, "Item" + i, i % columns * pitch, i / columns * step,
                w, h, () => SelectItem(index));
            bool current = _tarot ? i == (int)Exercises.SelectedTarot : TestHub.Playing == (_group, i);
            if (current)
                HudArt.Paint(Rect(item.Root, "Playing", 7, 10, 5, h - 20), null, Stamp);

            float inset = 15;
            if (!_tarot && TestCatalog.IconKey(_group, i) is string key)
            {
                float side = Mathf.Min(h - 12, 68);
                var image = RoleIcons.Create(Rect(item.Root, "Icon", inset, (h - side) / 2, side, side));
                RoleIcons.Set(image, key);
                if (image.enabled)
                    inset += side + 8;
            }
            string title = _tarot ? PracticeHud.CardName((TarotCard)i) : TestCatalog.Title(_group, i);
            item.Title = Wrapped(item.Root, "Title", title, inset, 4, w - inset - 15, h - 8, 27,
                current ? Stamp : Ink, inset == 15 ? TextAlignmentOptions.Center : TextAlignmentOptions.Left);
        }
    }

    private static void SelectItem(int index)
    {
        if (_tarot)
            PracticeHub.Enter(index);
        else
            TestHub.Enter(index);
    }

    private static void ShowTestPreview(int index, bool pad)
    {
        _previewIndex = index;
        _previewPad = pad;
        var text = TestHub.Copy;
        string key = _tarot ? "job.tarot" : TestCatalog.IconKey(_group, index);
        if (key == null)
            _previewIcon.enabled = false;
        else
            RoleIcons.Set(_previewIcon, key);
        float left = _previewIcon.enabled ? 112 : 22;
        var rect = _previewTitle.rectTransform;
        rect.anchoredPosition = new Vector2(left, -14);
        rect.sizeDelta = new Vector2(PreviewWidth - left - 22, 92);
        HudArt.Set(_previewTitle, _rows[index].Title.text);
        HudArt.Set(_hint, _tarot ? Copy["card." + ((TarotCard)index).ToString().ToLowerInvariant()] :
            TestCatalog.Hint(_group, index));
        HudArt.Set(_action, _tarot ? Copy["tarot.pick"] : TestCatalog.Action(_group, index));
        HudArt.Set(_startKey, pad ? "A" : "Enter");
        HudArt.Set(_start.Title, text[_tarot ? "pick" : "enter"]);
        HudArt.Set(_resumeKey, pad ? "B" : _tarot ? "Esc" : "H");
        HudArt.Set(_resume.Title, _tarot ? Copy["back"] : text["resume"]);
        HudArt.Set(_navigation, PracticeHub.MapFailed ? Room.Lessons["map.failed"] :
            _tarot ? (pad ? text["tarot.pad"] : Copy["tarot.navigation"]) : pad ? text["pad"] : _shortcuts);
    }

    internal static void DrawTestRoom()
    {
        if (!PracticeHub.Open || !GameCanvas.instance || GameCanvas.instance.CurrentScreen is not PauseScreen pause)
        {
            Hide();
            return;
        }
        if (!_root || _root.parent != pause.transform || _language != TextTable.Language)
            BuildTestRoom(pause);
        HudArt.Visible(_root, true);
        _focused = PracticeFocus.Focused;
        bool refresh = _pressed != null || Time.unscaledTime >= _refreshAt;
        if (refresh)
        {
            _refreshAt = Time.unscaledTime + .15f;
            var (group, index) = TestHub.Playing;
            HudArt.Set(_current, group >= 0 ? TestCatalog.Title(group, index) : PracticeHud.CourseTitle(Room.Current));
            var actor = GameManager.instance.GetControlledPlayerController();
            HudArt.Set(_identity, TestHub.Copy[actor switch
            {
                ChefController => "side.chef",
                GhostController => "side.ghost",
                RatController rat when rat == Exercises.Mole => "side.mole",
                _ => "side.rat"
            }]);
            if (ToolsChanged())
                ShowTools();
        }

        var pressed = _pressed;
        _pressed = null;
        if (_focused && !TestPageChanged && pressed?.Button && pressed.Button.isActiveAndEnabled)
        {
            pressed.Activate();
            if (!PracticeHub.Open)
                return;
        }
        if (TestPageChanged)
            TestPage();
        FitSheet();

        bool pointer = _focused && TestHub.PointerActive;
        _resume.Draw(Wheat, Ink, Gold, pointer);
        _start.Draw(Gold, Ink, Highlight, pointer);
        for (int i = 0; i < _groups.Length; i++)
        {
            var tab = _groups[i];
            bool active = i == _group;
            tab.Draw(active ? Ink : Wheat, active ? Ink : Wheat, active ? Brown : Ivory, pointer);
            tab.Title.color = active ? Milk : Ink;
            tab.Count.color = active ? Gold : Brown;
        }
        if (pointer)
            for (int i = 0; i < _rows.Length; i++)
                if (_rows[i].Button.Hovered)
                {
                    TestHub.Hover(i);
                    break;
                }
        int selected = TestIndex;
        for (int i = 0; i < _rows.Length; i++)
            _rows[i].Draw(i == selected ? Gold : Ivory, i == selected ? Ink : Wheat, Gold, pointer);
        bool pad = InputController.instance.CurrentSchemeIsController;
        if (selected != _previewIndex || pad != _previewPad || refresh)
            ShowTestPreview(selected, pad);
        for (int i = 0; i < _tools.Length; i++)
            _tools[i].Draw(i == 0 ? Gold : Wheat, Ink, Ivory, pointer);
    }
}
