using RatLab.Advanced;
using RatLab.API;
using TMPro;
using UnityEngine;

namespace RatLab.Practice;

// 复用单人房的原生按钮、暂停纸面和课内动作。组内所有入口平铺，不再分课和子页。
internal static partial class PracticeMenu
{
    private const float Body = Width - Margin * 2;
    private static Control[] _pins;
    private static TextMeshProUGUI _tip;

    private static void BuildTestRoom(PauseScreen pause)
    {
        BuildSheet(pause, "Test Room");
        var ribbon = Rect(_sheet, "Header", Margin - 6, 24, 288, 72);
        ribbon.localRotation = Quaternion.Euler(0, 0, 1.6f);
        HudArt.Ribbon(GameCanvas.instance.GetScreen<GameScreen>(), ribbon, Gold);
        Label(ribbon, "Title", TestHub.Copy["title"], 16, 0, 256, 72, 42, Ink, TextAlignmentOptions.Center);
        _navigation = Label(_sheet, "Navigation", "", 335, 24, 632, 72, 24, Brown, TextAlignmentOptions.Center);
        _resume = new Control(_sheet, "Resume", Width - Margin - 210, 28, 210, 62, PracticeHub.Close);
        WithKey(_resume, "H", TestHub.Copy["resume"]);

        _groups = new Control[TestCatalog.GroupCount];
        float tab = (Body + 7) / _groups.Length;
        for (int i = 0; i < _groups.Length; i++)
        {
            int group = i;
            var button = _groups[i] = new Control(_sheet, "Group" + i, Margin + tab * i, 110, tab - 7, 64,
                () => TestHub.ChooseGroup(group));
            button.Title = Label(button.Root, "Title", TestCatalog.GroupTitle(i), 7, 0, tab - 21, 64,
                27, Ink, TextAlignmentOptions.Center);
        }

        _tip = Label(_sheet, "Hint", "", Margin + 5, 536, Body - 10, 64, 24, Brown, TextAlignmentOptions.Center);
        _tip.textWrappingMode = TextWrappingModes.Normal;
        _pins = new Control[TestHub.Pinned.Length];
        float pitch = (Body + 10) / _pins.Length;
        for (int i = 0; i < _pins.Length; i++)
        {
            int room = TestHub.Pinned[i];
            var (group, index) = TestCatalog.Map(room);
            var pin = _pins[i] = new Control(_sheet, "Map" + room, Margin + pitch * i, 610, pitch - 10, 68,
                () => TestHub.OpenMap(room));
            Keycap(pin.Root, (i + 1).ToString(), 15, 42);
            pin.Title = Label(pin.Root, "Title", TestCatalog.Title(group, index), 70, 0, pitch - 102, 68,
                28, Ink, TextAlignmentOptions.Center);
        }
        HudArt.Paint(Rect(_sheet, "Rule", Margin, 697, Body, 3), null, Wheat);
        Label(_sheet, "Playing", TestHub.Copy["current"], Margin, 703, 154, 58, 24, Stamp);
        _current = Label(_sheet, "Current", "", Margin + 160, 703, Body - 160, 58, 28, Ink);
    }

    private static bool TestPageChanged => _group != TestHub.Group || _tarot != PracticeHub.PickingTarot;

    private static void TestPage()
    {
        _group = TestHub.Group;
        _tarot = PracticeHub.PickingTarot;
        // 重建命中对象。按住鼠标时切页，松开不能选到新页的同一格。
        HudArt.DestroyOwned(_list);
        _list = Rect(_sheet, "Items", Margin, 192, Body, 344);
        _rows = new Control[_tarot ? PracticeHub.Count : TestCatalog.Count(_group)];
        int columns = _tarot ? PracticeHub.TarotColumns : TestHub.Columns;
        float pitch = (Body + 9) / columns;
        float line = 344f / Mathf.Max(3, (_rows.Length + columns - 1) / columns);
        for (int i = 0; i < _rows.Length; i++)
        {
            int index = i;
            var button = _rows[i] = new Control(_list, "Item" + i, i % columns * pitch, i / columns * line,
                pitch - 9, line - 7, () => SelectItem(index));
            string text = _tarot ? PracticeHud.CardName((TarotCard)i) : TestCatalog.Title(_group, i);
            button.Title = Label(button.Root, "Title", text, 10, 0, pitch - 29, line - 7, 27, Ink, TextAlignmentOptions.Center);
        }
    }

    private static void SelectItem(int index)
    {
        if (_tarot)
            PracticeHub.Enter(index);
        else
            TestHub.Enter(index);
    }

    internal static void DrawTestRoom()
    {
        if (!GameCanvas.instance || GameCanvas.instance.CurrentScreen is not PauseScreen pause)
            return;
        if (!_root || _root.parent != pause.transform || _language != TextTable.Language)
            BuildTestRoom(pause);
        HudArt.Visible(_root, true);
        _focused = PracticeFocus.Focused;
        if (_pressed != null || Time.unscaledTime >= _refreshAt)
        {
            _refreshAt = Time.unscaledTime + .15f;
            var (group, index) = TestHub.Playing;
            HudArt.Set(_current, group >= 0 ? TestCatalog.Title(group, index) : PracticeHud.CourseTitle(Room.Current));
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
        _resume.Draw(Wheat, Ink, Gold);
        HudArt.Set(_navigation, _tarot ? Copy["tarot.navigation"] :
            TestHub.Copy[InputController.instance.CurrentSchemeIsController ? "pad" : "navigation"]);
        for (int i = 0; i < _groups.Length; i++)
        {
            bool active = i == _group;
            _groups[i].Draw(active ? Ink : Wheat, active ? Ink : Wheat, active ? Brown : Ivory);
            _groups[i].Title.color = active ? Milk : Ink;
        }
        int selected = _tarot ? PracticeHub.Index : TestHub.Index;
        int preview = selected;
        for (int i = 0; i < _rows.Length; i++)
        {
            var item = _rows[i];
            if (_focused && item.Button.Hovered)
                preview = i;
            bool current = _tarot ? i == (int)Exercises.SelectedTarot : TestHub.Playing == (_group, i);
            item.Draw(i == selected ? Gold : Ivory, current || i == selected ? Ink : Wheat, Highlight);
            item.Title.color = current ? Stamp : Ink;
        }
        HudArt.Set(_tip, PracticeHub.MapFailed ? Room.Lessons["map.failed"] :
            _tarot ? Copy["card." + ((TarotCard)preview).ToString().ToLowerInvariant()] : TestCatalog.Hint(_group, preview));
        foreach (var pin in _pins)
            pin.Draw(Wheat, Ink, Gold);
        for (int i = 0; i < _tools.Length; i++)
            _tools[i].Draw(i == 0 ? Gold : Wheat, Ink, Ivory);
    }
}
