using System.Collections;
using System.Collections.Generic;
using System.Linq;
using RatLab.Advanced;
using RatLab.API;
using RatLab.Rooms;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    private static Transform HubMenu => GameCanvas.instance.GetScreen<PauseScreen>().transform.Find("Practice menu");
    // 原版 GameCamera.UpdateCursorState 在手柄模式下仍锁住鼠标，即便已经暂停。
    private static bool HubPointer(bool visible) => Application.isBatchMode ||
        Cursor.visible == visible && Cursor.lockState == (visible ? CursorLockMode.None : CursorLockMode.Locked);
    private static bool HubPaused => PracticeHub.Open && PracticeFocus.Blocked && Time.timeScale == 0 &&
        GameCanvas.instance.CurrentScreen is PauseScreen pause && !pause.ContinueButton.gameObject.activeInHierarchy &&
        HubMenu && HubMenu.gameObject.activeInHierarchy && HubPointer(!InputController.instance.CurrentSchemeIsController);
    private static bool HubPlaying => Round.Active && !PracticeHub.Open && !PracticeFocus.Blocked &&
        Time.timeScale == 1 && GameCanvas.instance.CurrentScreen is GameScreen && (!HubMenu || !HubMenu.gameObject.activeInHierarchy) &&
        HubPointer(false);

    private static string HubLabel(string path)
    {
        var label = GameCanvas.instance.GetScreen<GameScreen>().transform.Find("Room practice/" + path);
        return label && label.TryGetComponent<TextMeshProUGUI>(out var text) && text.isActiveAndEnabled ? text.text : "";
    }

    private static void HubSnapshot(string name)
    {
        if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
            return;
        if (name is "en" or "en-page2" or "en-restaurant" or "en-restaurant-2" or "en-variants")
            Snapshot("hub-" + name, width: 1280, height: 720);
        else
            Snapshot("hub-" + name);
    }

    // 只向隔离进程的 Input System 排队。保留按键沿、原版动作绑定、Update 和 LateUpdate 的相对次序。
    private static IEnumerator HubKey(Key key, float hold = 0f)
    {
        InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState(key));
        yield return null;
        if (!Keyboard.current[key].wasPressedThisFrame)
            Check($"keyboard received {key}", false);
        if (hold > 0)
            yield return Delay(hold);
        InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState());
        yield return null;
        yield return null;
    }

    private static IEnumerator HubPad(Gamepad pad, GamepadButton button)
    {
        InputSystem.QueueStateEvent(pad, new GamepadState().WithButton(button, true));
        yield return null;
        if (Gamepad.current != pad || !pad[button].wasPressedThisFrame)
            Check($"gamepad received {button}", false);
        InputSystem.QueueStateEvent(pad, new GamepadState());
        yield return null;
        yield return null;
    }

    private static CustomButton HubButton(string name) => !HubMenu ? null :
        HubMenu.GetComponentsInChildren<CustomButton>().FirstOrDefault(b => b.name == name && b.isActiveAndEnabled);

    // 按钮可能还在层级中，却被原版暂停页或透明背景截住。只接受屏幕中心点射线的首个命中。
    private static bool HubHit(CustomButton button, out PointerEventData pointer)
    {
        pointer = null;
        if (!button || !button.ButtonEnabled || !button.IsInteractable() || !EventSystem.current)
            return false;
        var rect = (RectTransform)button.transform;
        var canvas = GameCanvas.instance.MyCanvas;
        var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        var center = RectTransformUtility.WorldToScreenPoint(camera, rect.TransformPoint(rect.rect.center));
        pointer = new PointerEventData(EventSystem.current)
        {
            button = PointerEventData.InputButton.Left,
            position = center,
            pressPosition = center
        };
        var hits = new List<RaycastResult>();
        EventSystem.current.RaycastAll(pointer, hits);
        var hit = hits.FirstOrDefault();
        if (hit.gameObject && ExecuteEvents.GetEventHandler<IPointerDownHandler>(hit.gameObject) == button.gameObject)
        {
            pointer.pointerCurrentRaycast = pointer.pointerPressRaycast = hit;
            return true;
        }
        Room.Trace($"Hub ray {button.name} at {center} intercepted by {hit.gameObject?.name ?? "nothing"}");
        return false;
    }

    // 中英文翻页另用原生指针事件逐项核对射线。实际选课和操作默认经 InputSystemUIInputModule 收按下和松开。
    private static IEnumerator HubClick(string name, bool cancel = false, Key whileHeld = Key.None)
    {
        if (Room.HasArg("-ratlab-hub-ray"))
        {
            yield return HubRayClick(name, cancel, whileHeld);
            yield break;
        }
        var button = HubButton(name);
        if (!HubPaused || !HubHit(button, out var pointer))
            throw new System.InvalidOperationException($"No pointer target {name} on group {PracticeHub.Group} page {PracticeHub.Page}");
        var mouse = Mouse.current;
        var outside = new Vector2(3, 3);
        void Send(Vector2 point, bool held = false)
        {
            var state = new MouseState { position = point, delta = point - mouse.position.ReadValue() };
            InputSystem.QueueStateEvent(mouse, state.WithButton(MouseButton.Left, held));
        }
        // 上次点过同一位置时也要给重新启用的原版按钮一次移入。
        if ((mouse.position.ReadValue() - pointer.position).sqrMagnitude < 1f)
        {
            Send(outside);
            yield return null;
        }
        Send(pointer.position);
        yield return null;
        yield return null;
        bool hovered = button && button.Hovered;
        int round = Round.Id;
        Send(pointer.position, true);
        yield return null;
        bool down = mouse.leftButton.isPressed && HubPaused && Round.Id == round;
        if (whileHeld != Key.None)
            yield return HubKey(whileHeld);
        if (cancel)
        {
            Send(outside, true);
            yield return null;
        }
        Send(cancel ? outside : pointer.position);
        yield return null;
        yield return null;
        // 松开所在帧的 LateUpdate 才消费点击，再等一帧画出本课 HUD 或新一页文字。
        yield return null;
        if (!hovered || !down || mouse.leftButton.isPressed)
            throw new System.InvalidOperationException($"Pointer {name} at {pointer.position}: hover={hovered} down={down} released={!mouse.leftButton.isPressed}");
    }

    private static IEnumerator HubRayClick(string name, bool cancel = false, Key whileHeld = Key.None)
    {
        var button = HubButton(name);
        if (!HubPaused || !HubHit(button, out var pointer))
        {
            Check($"clickable {name} on group {PracticeHub.Group} page {PracticeHub.Page}", false);
            yield break;
        }
        var hit = pointer.pointerCurrentRaycast.gameObject;
        ExecuteEvents.ExecuteHierarchy(hit, pointer, ExecuteEvents.pointerEnterHandler);
        var pressed = ExecuteEvents.ExecuteHierarchy(hit, pointer, ExecuteEvents.pointerDownHandler);
        yield return null;
        if (whileHeld != Key.None)
            yield return HubKey(whileHeld);
        if (!pressed)
        {
            if (whileHeld == Key.None)
                Check($"pointer press reached {name}", false);
            yield break;
        }
        if (cancel)
            ExecuteEvents.Execute(pressed, pointer, ExecuteEvents.pointerExitHandler);
        ExecuteEvents.Execute(pressed, pointer, ExecuteEvents.pointerUpHandler);
        if (!cancel)
        {
            ExecuteEvents.Execute(pressed, pointer, ExecuteEvents.pointerClickHandler);
            ExecuteEvents.Execute(pressed, pointer, ExecuteEvents.pointerExitHandler);
        }
        yield return null;
        yield return null;
    }

    private static bool HubShows(TextMeshProUGUI label, string text) =>
        label && label.isActiveAndEnabled && !label.canvasRenderer.cull && label.text == text &&
        !string.IsNullOrWhiteSpace(text) && !label.isTextTruncated && !label.isTextOverflowing;

    private static bool HubRow(string name, string title, string goal = null, string count = null)
    {
        var button = HubButton(name);
        if (!HubHit(button, out _))
            return false;
        var lines = button.GetComponentsInChildren<TextMeshProUGUI>();
        bool Shows(string part, string text) => lines.Any(t => t.name == part && HubShows(t, text));
        bool visible = Shows("Title", title) && (goal == null || Shows("Goal", goal)) &&
            (count == null || Shows("Count", count));
        if (!visible)
            Room.Trace($"Hub {name} expected {title}, saw {string.Join(" / ", lines.Select(t => t.text))}");
        return visible;
    }

    // 独立遍历可点选的路径，反查焦点不依赖菜单自己的 Locate 结果。
    private static (int Group, int Row, int Option) HubFind(string id)
    {
        for (int group = 0; group < PracticeCatalog.GroupCount; group++)
            for (int row = 0; row < PracticeCatalog.Count(group); row++)
                for (int option = 0; option < PracticeCatalog.OptionCount(group, row); option++)
                    if (PracticeCatalog.At(group, row, option).Id == id)
                        return (group, row, option);
        throw new System.InvalidOperationException($"No catalog entry for {id}");
    }

    private static string HubSlot(int index) => "Lesson" + index % PracticeHub.PageSize;

    private static bool HubCaption(string name, string title) =>
        HubMenu && HubShows(HubMenu.Find("Sheet/" + name)?.GetComponent<TextMeshProUGUI>(), title);

    private static bool HubCursor(int group, int parent, int index)
    {
        if (!HubPaused || PracticeHub.Group != group || PracticeHub.Parent != parent ||
            PracticeHub.Index != index || (HubButton("Back") != null) != (parent >= 0))
            return false;
        var key = HubButton(HubSlot(index))?.transform.Find("Enter/Key")?.GetComponent<TextMeshProUGUI>();
        return HubShows(key, "Enter") && HubMenu.GetComponentsInChildren<TextMeshProUGUI>()
            .Count(t => t.name == "Key" && t.transform.parent.name == "Enter") == 1;
    }

    private static bool HubFocused(string id)
    {
        var (group, row, option) = HubFind(id);
        var entry = PracticeCatalog.At(group, row, option);
        bool nested = PracticeCatalog.OptionCount(group, row) > 1;
        int index = nested ? option : row;
        return entry.IsCurrent && HubCursor(group, nested ? row : -1, index) &&
            HubRow(HubSlot(index), entry.MenuTitle, entry.Goal) && HubCaption("Current lesson", entry.Title);
    }

    private static bool HubPage(int group, int parent, int first, int count, TextTable copy, HashSet<string> ids)
    {
        Canvas.ForceUpdateCanvases();
        bool shown = count > 0 && HubCursor(group, parent, first) && PracticeHub.Count == count &&
            HubCaption("Current lesson", PracticeCatalog.Current?.Title);
        if (parent >= 0)
            shown &= HubRow("Back", copy["back"]) && HubCaption("Start", PracticeCatalog.RowTitle(group, parent));
        else
            shown &= HubCaption("Start", copy["start"]);
        foreach (var label in HubMenu.GetComponentsInChildren<TextMeshProUGUI>())
        {
            if (!label.isTextTruncated && !label.isTextOverflowing)
                continue;
            Room.Trace($"Hub clipped {TextTable.Language} {label.name} {label.text}");
            shown = false;
        }
        for (int slot = 0; slot < PracticeHub.PageSize; slot++)
        {
            int index = first + slot;
            string target = HubSlot(index);
            if (index >= count)
                shown &= !HubButton(target);
            else if (parent < 0 && PracticeCatalog.OptionCount(group, index) > 1)
                shown &= HubRow(target, PracticeCatalog.RowTitle(group, index), PracticeCatalog.RowGoal(group, index),
                    copy.Format("lessons", PracticeCatalog.OptionCount(group, index)));
            else
            {
                var entry = parent < 0 ? PracticeCatalog.At(group, index) : PracticeCatalog.At(group, parent, index);
                shown &= HubRecordLesson(ids, entry);
                if (entry.ReorderChoice >= ReorderLab.OpenKitchen)
                    shown &= entry.MenuTitle == HubMapTitle(entry.Id);
                shown &= HubRow(target, entry.MenuTitle, entry.Goal);
            }
        }
        return shown;
    }

    private static readonly string[] HubShortcuts =
    {
        "reorder-storm", "reorder-mirror", "reorder-flooded", "reorder-closing", "reorder-unfinished",
        "drunk-run", "vault-snack", "duel"
    };

    private static bool HubHome()
    {
        var ids = HubShortcuts;
        var copy = new TextTable(typeof(PracticeMenu), "menu");
        Canvas.ForceUpdateCanvases();
        if (!HubCursor(PracticeCatalog.GroupCount, -1, 0) || !PracticeHub.Home || PracticeHub.Pages != 1 ||
            PracticeHub.Count != ids.Length || HubButton("Next") || HubButton("Previous") ||
            !HubRow("Group" + PracticeCatalog.GroupCount, copy["home"], count: ids.Length.ToString()) ||
            !HubCaption("Start", copy["home.start"]))
            return false;
        for (int i = 0; i < ids.Length; i++)
        {
            var (group, row, option) = HubFind(ids[i]);
            var entry = PracticeCatalog.At(group, row, option);
            if (PracticeCatalog.Featured[i] != entry ||
                !HubRow("Lesson" + i, entry.Title, copy["hint." + ids[i]]))
                return false;
        }
        return !HubButton("Lesson8");
    }

    // 每张首页卡直接进入原课程。重练后再按 H 应回到原分类和具体选项。
    private static IEnumerator CheckHubFeatured()
    {
        for (int i = 0; i < HubShortcuts.Length; i++)
        {
            yield return HubOpen();
            yield return HubClick("Group" + PracticeCatalog.GroupCount);
            string id = HubShortcuts[i];
            var (group, row, option) = HubFind(id);
            var entry = PracticeCatalog.At(group, row, option);
            Check($"home still offers {id} in slot {i}", HubHome() && PracticeCatalog.Featured[i] == entry);
            yield return HubActivate(entry, "Lesson" + i);

            int round = Round.Id;
            yield return HubKey(Key.R);
            if (entry.ReorderChoice > 0 || entry.Id == "vault-snack")
                yield return HubAwaitLoad(id, round);
            Check($"R repeats the same featured lesson {id} once", HubPlaying && Round.Id == round + 1 && entry.IsCurrent);
            yield return HubOpen();
            Check($"H returns from {id} to its original category", !PracticeHub.Home && HubFocused(id));
        }
        yield return HubSelect("sprint");
    }

    private static IEnumerator HubBrowse(string language, string preview)
    {
        yield return HubRayClick("Group" + PracticeCatalog.GroupCount);
        if (TextTable.Language != language)
            SokLoc.instance.SetLanguage(language);
        yield return null;
        yield return null;
        Check($"{language} · eight single-click shortcuts use original entries", HubHome());
        HubSnapshot(preview);
        int round = Round.Id;
        int rows = 0, expanded = 0, lessons = 0;
        var current = PracticeCatalog.Current;
        var copy = new TextTable(typeof(PracticeMenu), "menu");
        var ids = new HashSet<string>();
        for (int group = 0; group < PracticeCatalog.GroupCount; group++)
        {
            yield return HubRayClick("Group" + group);
            int count = PracticeCatalog.Count(group);
            rows += count;
            bool restaurant = PracticeCatalog.GroupTitle(group) == PracticeCatalog.Copy["group.restaurant"];
            bool shown = count > 0 && HubRow("Group" + group, PracticeCatalog.GroupTitle(group), count: count.ToString());
            if (restaurant)
                shown &= group == 5 && count == 10 &&
                    Enumerable.Range(0, count).Sum(row => PracticeCatalog.OptionCount(group, row)) == 17;
            if (PracticeCatalog.GroupTitle(group) == PracticeCatalog.Copy["group.tasks"])
            {
                string[] tasks = { "drunk-run", "vault-snack", "layout", "computer", "twinovens", "toilets", "phone-relay", "ring" };
                shown &= group == 4 && count == tasks.Length && PracticeHub.Pages == 2 &&
                    Enumerable.Range(0, count).All(row => PracticeCatalog.OptionCount(group, row) == 1 &&
                        PracticeCatalog.At(group, row).Id == tasks[row]);
            }
            for (int first = 0; first < count; first += PracticeHub.PageSize)
            {
                if (first > 0)
                    yield return HubRayClick("Next");
                shown &= HubPage(group, -1, first, count, copy, ids);
                if (restaurant)
                    HubSnapshot(preview + (first == 0 ? "-restaurant" : "-restaurant-2"));
                for (int row = first; row < count && row < first + PracticeHub.PageSize; row++)
                {
                    int options = PracticeCatalog.OptionCount(group, row);
                    lessons += options;
                    if (options == 1)
                        continue;
                    expanded++;
                    yield return HubRayClick(HubSlot(row));
                    shown &= options <= PracticeHub.PageSize && HubPage(group, row, 0, options, copy, ids) &&
                        !HubButton("Next") && !HubButton("Previous");
                    if (restaurant && row == 9)
                    {
                        shown &= first == PracticeHub.PageSize && options == HubVariants.Length &&
                            PracticeCatalog.RowTitle(group, row) == PracticeCatalog.Copy["row.variants"] &&
                            Enumerable.Range(0, options).Select(i => PracticeCatalog.At(group, row, i).Id)
                                .SequenceEqual(HubVariants);
                        HubSnapshot(preview + "-variants");
                    }
                    yield return HubRayClick("Back");
                    shown &= HubCursor(group, -1, row) && HubCaption("Start", copy["start"]) &&
                        Round.Id == round && current.IsCurrent &&
                        HubRow(HubSlot(row), PracticeCatalog.RowTitle(group, row), PracticeCatalog.RowGoal(group, row));
                }
            }
            Check($"{language} · {PracticeCatalog.GroupTitle(group)} · {count} readable rows and their options", shown);
        }
        Check($"{language} · browsed {rows} rows and {ids.Count} lessons without starting one " +
            $"({rows - expanded} direct, {expanded} expandable)", HubCatalogMatches(ids) &&
            PracticeCatalog.GroupCount == 8 && rows == 54 && expanded == 14 && lessons == 86 && ids.Count == lessons &&
            current.IsCurrent && HubPaused && Round.Id == round && TextTable.Language == language);
        yield return HubRayClick("Group" + HubFind(current.Id).Group);
    }

    private static IEnumerator HubOpen()
    {
        if (PracticeHub.Open)
            yield break;
        int round = Round.Id;
        string id = PracticeCatalog.Current.Id;
        yield return HubKey(Key.H);
        Check($"H focuses the current lesson {id}", Round.Id == round && HubFocused(id));
    }

    private static IEnumerator HubGoToPage(int index)
    {
        int pages = index / PracticeHub.PageSize - PracticeHub.Page;
        for (int i = 0; i < Mathf.Abs(pages); i++)
            yield return HubClick(pages > 0 ? "Next" : "Previous");
    }

    private static IEnumerator HubSelect(string id)
    {
        yield return HubOpen();
        var (group, row, option) = HubFind(id);
        var entry = PracticeCatalog.At(group, row, option);
        int round = Round.Id;
        if (group != PracticeHub.Group)
            yield return HubClick("Group" + group);
        else if (PracticeHub.Parent >= 0 && PracticeHub.Parent != row)
            yield return HubClick("Back");
        bool nested = PracticeCatalog.OptionCount(group, row) > 1;
        if (PracticeHub.Parent < 0)
        {
            yield return HubGoToPage(row);
            if (nested)
            {
                if (!HubRow(HubSlot(row), PracticeCatalog.RowTitle(group, row), PracticeCatalog.RowGoal(group, row)))
                    throw new System.InvalidOperationException($"No parent row for {id}");
                yield return HubClick(HubSlot(row));
                Check($"expanding the row for {id} keeps the game paused", HubCursor(group, row, 0) && Round.Id == round);
            }
        }
        string target = HubSlot(nested ? option : row);
        if (PracticeHub.Group != group || PracticeHub.Parent != (nested ? row : -1) || Round.Id != round ||
            !HubRow(target, entry.MenuTitle, entry.Goal))
            throw new System.InvalidOperationException($"The lesson row for {id} is not visible");
        yield return HubActivate(entry, target);
    }

    private static IEnumerator HubActivate(PracticeEntry entry, string target)
    {
        string id = entry.Id;
        int round = Round.Id;
        bool reload = entry.ReorderChoice > 0 || NativeReorder.Active ||
            id is "ring" or "vault-snack" || Room.Current is Course.Ring or Course.VaultSnack;
        yield return HubClick(target);
        if (reload)
            yield return HubAwaitLoad(id, round);
        bool selected = HubPlaying && Round.Id == round + 1 && entry.IsCurrent;
        Check($"click enters {id} once and returns to play", selected);
        if (!selected)
            throw new System.InvalidOperationException($"Selecting {id} reached {PracticeCatalog.Current?.Id}, round {round} -> {Round.Id}, playing={HubPlaying}");
    }

    private static IEnumerator HubTool(int index)
    {
        yield return HubOpen();
        int slot = index < 0 ? PracticeTools.Count - 1 : index;
        var entry = PracticeCatalog.Current;
        int round = Round.Id;
        bool reload = slot == 0 && (entry.ReorderChoice > 0 || entry.Id == "vault-snack") ||
            entry.Id == "ring" && slot is 0 or 1;
        yield return HubClick("Tool" + slot);
        if (reload)
            yield return HubAwaitLoad(entry.Id, round);
        bool returned = HubPlaying && (slot != 0 || entry.IsCurrent && Round.Id == round + 1);
        Check($"tool {slot} in {entry.Id} returns to play", returned);
        if (!returned)
            throw new System.InvalidOperationException($"Tool {slot} in {entry.Id} reached {PracticeCatalog.Current?.Id}, round {round} -> {Round.Id}, playing={HubPlaying}");
    }

    private static IEnumerator HubPadNavigation()
    {
        var mirror = HubFind("mirror-swap");
        var input = InputController.instance;
        var player = input.PlayerInput;
        var scheme = input.SchemeOverride;
        bool manual = player.neverAutoSwitchControlSchemes;
        Gamepad pad = null;
        int round = Round.Id;
        try
        {
            // 只给隔离进程新建的手柄发事件，保留原版 PlayerInput 已配对的设备。
            player.neverAutoSwitchControlSchemes = true;
            input.SchemeOverride = ControlScheme.Controller;
            pad = InputSystem.AddDevice<Gamepad>();
            yield return HubPad(pad, GamepadButton.RightShoulder);
            Check("right shoulder advances one page", HubCursor(mirror.Group, -1, PracticeHub.PageSize));
            yield return HubPad(pad, GamepadButton.LeftShoulder);
            Check("left shoulder restores the first page", HubCursor(mirror.Group, -1, 0));
            yield return HubPad(pad, GamepadButton.DpadRight);
            Check("gamepad changes group", HubCursor((mirror.Group + 1) % PracticeCatalog.GroupCount, -1, 0));
            yield return HubPad(pad, GamepadButton.DpadLeft);
            for (int i = 0; i < mirror.Row; i++)
                yield return HubPad(pad, GamepadButton.DpadDown);
            yield return HubPad(pad, GamepadButton.South);
            Check("gamepad opens the row at its first choice", HubCursor(mirror.Group, mirror.Row, 0));
            yield return HubPad(pad, GamepadButton.DpadDown);
            Check("gamepad focuses Mirror Swap without starting it", HubCursor(mirror.Group, mirror.Row, mirror.Option) &&
                Round.Id == round && PracticeCatalog.Current?.Id == "duel");
            yield return HubPad(pad, GamepadButton.East);
            Check("gamepad cancel returns to the same parent row", HubCursor(mirror.Group, -1, mirror.Row));
            yield return HubPad(pad, GamepadButton.South);
            yield return HubPad(pad, GamepadButton.DpadDown);
            yield return HubPad(pad, GamepadButton.South);
            Check("gamepad confirms just the selected variant once", HubPlaying && Round.Id == round + 1 &&
                PracticeCatalog.Current?.Id == "mirror-swap" && TrickLesson.Mode == TrickMode.MirrorSwap);
        }
        finally
        {
            if (pad != null)
                InputSystem.RemoveDevice(pad);
            input.SchemeOverride = scheme;
            player.neverAutoSwitchControlSchemes = manual;
        }
    }

    private static IEnumerator HubNavigation()
    {
        int round = Round.Id;
        var duel = HubFind("duel");
        var sprint = HubFind("sprint");
        var flight = HubFind("flight");
        int nextGroup = (duel.Group + 1) % PracticeCatalog.GroupCount;
        yield return HubClick("Group" + nextGroup);
        Check("the pointer selects a category on release", HubCursor(nextGroup, -1, 0) && Round.Id == round);
        yield return HubClick("Group" + duel.Group);
        yield return HubClick("Lesson1", cancel: true);
        Check("releasing outside a lesson cancels the click", HubFocused("duel") && Round.Id == round);
        yield return HubKey(Key.RightArrow);
        yield return HubKey(Key.DownArrow);
        Check("arrows address one row in the next group", HubCursor(nextGroup, -1, 1));
        yield return HubKey(Key.UpArrow);
        Check("up returns to the first row", HubCursor(nextGroup, -1, 0));
        yield return HubKey(Key.LeftArrow);
        Check("left returns to the original group", HubCursor(duel.Group, -1, 0));
        yield return HubClick("Group" + flight.Group);
        yield return HubKey(Key.PageDown);
        Check("PageDown changes the visible buttons", HubCursor(flight.Group, -1, PracticeHub.PageSize) &&
            HubRow("Lesson0", PracticeCatalog.RowTitle(flight.Group, PracticeHub.PageSize)));
        yield return HubClick(HubSlot(flight.Row));
        yield return HubKey(Key.DownArrow);
        var dive = PracticeCatalog.At(flight.Group, flight.Row, 1);
        Check("arrows select Dive within Glider", dive.Id == "dive" && HubCursor(flight.Group, flight.Row, 1) &&
            HubRow("Lesson1", dive.MenuTitle, dive.Goal));
        yield return HubKey(Key.Escape);
        Check("Escape returns to Glider on page two", HubCursor(flight.Group, -1, flight.Row) && PracticeHub.Page == 1);
        yield return HubKey(Key.PageUp);
        Check("PageUp restores the first page", HubCursor(sprint.Group, -1, 0));
        for (int i = 0; i < sprint.Row; i++)
            yield return HubKey(Key.DownArrow);
        // 换层前后复用同一槽位，旧按钮的松开不能再点到新按钮。
        yield return HubClick(HubSlot(sprint.Row), whileHeld: Key.Enter);
        Check("release after Enter leaves the choices open", HubCursor(sprint.Group, sprint.Row, 0));
        yield return HubClick("Lesson0", whileHeld: Key.Escape);
        Check("release after Escape does not reopen the row", HubCursor(sprint.Group, -1, sprint.Row));
        yield return HubKey(Key.NumpadEnter);
        Check("numpad Enter expands the selected row", HubCursor(sprint.Group, sprint.Row, 0));
        yield return HubKey(Key.RightArrow);
        Check("switching groups leaves the options", HubCursor((sprint.Group + 1) % PracticeCatalog.GroupCount, -1, 0));
        yield return HubClick("Group" + sprint.Group);
        yield return HubClick(HubSlot(sprint.Row));
        yield return HubClick("Group" + sprint.Group);
        Check("reselecting a category collapses the options without starting a lesson", HubCursor(sprint.Group, -1, 0) &&
            Round.Id == round && PracticeCatalog.Current?.Id == "duel" && HubCaption("Current lesson", PracticeCatalog.Current.Title));

        yield return HubPadNavigation();
        yield return HubOpen();
        round = Round.Id;
        foreach (string language in new[] { "English", "Chinese (Simplified)" })
        {
            SokLoc.instance.SetLanguage(language);
            yield return null;
            yield return null;
            Check($"{language} keeps the focused variant and translates its parent", Round.Id == round &&
                TextTable.Language == language && HubFocused("mirror-swap") && HubCaption("Start", PracticeCatalog.Copy["row.trickster"]));
        }
        yield return HubKey(Key.Escape);
        yield return HubKey(Key.Escape);
        Check("two Escapes resume the same variant", HubPlaying && Round.Id == round &&
            PracticeCatalog.Current?.Id == "mirror-swap" && Exercises.Mice[0].CanControlCharacter());
        yield return HubOpen();
        yield return HubClick("Group" + duel.Group);
        for (int i = 0; i < duel.Row; i++)
            yield return HubKey(Key.DownArrow);
        yield return HubKey(Key.Enter);
        Check("Enter starts the selected solo range exactly once", HubPlaying && Round.Id == round + 1 &&
            DuelLab.Running && Exercises.Chef.CanControlCharacter());
    }

    private static IEnumerator HubLegacyKeys()
    {
        yield return HubSelect("sprint");
        var rat = Exercises.Mice[0];
        int round = Round.Id;
        // 数字、地图、字母与符号逐一按下松开。即使误切后又回到相同课程，局号也会暴露它。
        foreach (var key in new[]
        {
            Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4, Key.Digit5, Key.Digit6, Key.Digit7, Key.Digit8,
            Key.Digit9, Key.Digit0, Key.Minus, Key.Equals, Key.X, Key.J, Key.K, Key.P, Key.B, Key.U, Key.I, Key.N,
            Key.O, Key.M, Key.Comma, Key.Period, Key.Slash, Key.LeftBracket, Key.RightBracket, Key.Semicolon,
            Key.Quote, Key.Backquote, Key.Backslash, Key.Tab
        })
        {
            yield return HubKey(key);
            if (Round.Id != round || !HubPlaying || PracticeCatalog.Current?.Id != "sprint")
            {
                Check($"{key} changed the running lesson or left the game screen", false);
                yield break;
            }
        }
        Check("all former global selectors and Tab stay in the same lesson", Round.Id == round && rat.CanControlCharacter());
        rat.HungerAmountVar.Value = .35f;
        yield return HubKey(Key.R);
        Check("R restarts the same trickster once, restoring hunger", Round.Id == round + 1 && HubPlaying &&
            PracticeCatalog.Current?.Id == "sprint" && rat.HungerAmountVar.Value == 1 && rat.CanControlCharacter());
    }

    private static IEnumerator HubExileMix()
    {
        bool PlayingDraw() => HubPlaying && PracticeCatalog.Current?.Id == "exile-mix" &&
            HubLabel("Course/Title") == PracticeCatalog.Copy[Room.Trial == ChefTrial.Exile ? "mix.rope" : "mix.orders"] &&
            (Room.Trial == ChefTrial.Exile && ExileLab.Running && OrdersLab.Game == null ||
             Room.Trial == ChefTrial.Orders && OrdersLab.Running && ExileLab.Game == null);

        yield return HubSelect("exile-mix");
        var first = Room.Trial;
        Check("random exile loads exactly the challenge named on the HUD", PlayingDraw());
        yield return HubTool(1);
        Check("changing pace or order mode keeps the draw", PlayingDraw() && Room.Trial == first);
        int round = Round.Id;
        yield return HubKey(Key.R);
        // 两次可抽中同一项。检查局号和实际载入的挑战，不强制轮换。
        Check("R makes one fresh exile draw", Round.Id == round + 1 && PlayingDraw());
        yield return HubOpen();
        Check("the menu keeps the random entry and shows the actual draw",
            HubRow("Tool0", PracticeCatalog.Copy["mix.retry"]) && HubFocused("exile-mix"));
        yield return HubTool(0);
        Check("the menu redraws exile once", Round.Id == round + 2 && PlayingDraw());
        string single = Room.Trial == ChefTrial.Exile ? "exile" : "orders";
        yield return HubSelect(single);
        yield return HubKey(Key.R);
        Check("choosing the drawn challenge directly leaves random mode", !Room.RandomExile &&
            PracticeCatalog.Current?.Id == single && HubPlaying);
    }

    // 菜单自检走原版键盘事件。只改第一支箭头对应的组合部件，题目由真实画布读取。
    private static IEnumerator HubRebindOrder()
    {
        var keyboard = Keyboard.current;
        if (keyboard.native)
        {
            Room.Trace("Orders rebind skipped on a native keyboard");
            yield break;
        }

        var game = OrdersLab.Game;
        int direction = ReadOrderBoard(game)?[0] ?? -1;
        if (direction < 0 || game.Index != 0)
            throw new System.InvalidOperationException("No first order cue to rebind");
        var previous = OrderKeys[direction];
        var move = InputController.instance.PlayerInput.actions["Move"];
        int slot = Enumerable.Range(0, move.bindings.Count).Single(i => move.bindings[i].isPartOfComposite &&
            string.Equals(move.bindings[i].effectivePath, "<Keyboard>/" + previous, System.StringComparison.OrdinalIgnoreCase));
        var saved = move.bindings[slot];
        string trial = $"orders rebind memory={game.Memory} {previous} to I";
        bool Playing() => HubPlaying && Keyboard.current == keyboard && OrdersLab.Running &&
            OrdersLab.Game == game && game.Errors == 0;
        bool Shows(Key key)
        {
            var label = GameCanvas.instance.GetScreen<GameScreen>().transform
                .Find("RatLab Orders/Step 1/Key")?.GetComponent<TextMeshProUGUI>();
            return Playing() && ReadOrderBoard(game)?[0] == direction && label && !label.canvasRenderer.cull &&
                !label.isTextTruncated && string.Equals(label.text, key.ToString(), System.StringComparison.OrdinalIgnoreCase);
        }

        Check($"{trial} shows original key", Shows(previous));
        yield return HubOpen();
        if (!HubPaused)
            throw new System.InvalidOperationException($"{trial} could not pause");
        try
        {
            var binding = saved;
            binding.overridePath = "<Keyboard>/i";
            move.ApplyBindingOverride(slot, binding);
            yield return HubKey(Key.H);
            if (!HubPlaying)
                throw new System.InvalidOperationException($"{trial} did not resume");
            Check($"{trial} shows I for the same direction", Shows(Key.I));
            if (game.Memory)
                yield return WaitOrderCard(game);

            yield return HubKey(previous);
            Check($"{trial} ignores old key", Playing() && !game.Showing && game.Index == 0);
            yield return HubKey(Key.I);
            Check($"{trial} accepts I once", Playing() && game.Index == 1 && ReadOrderBoard(game) != null);
        }
        finally
        {
            move.ApplyBindingOverride(slot, saved);
        }
        var restored = move.bindings[slot];
        Check($"{trial} restored Move", restored.overridePath == saved.overridePath &&
            restored.overrideInteractions == saved.overrideInteractions && restored.overrideProcessors == saved.overrideProcessors);
    }

    private static IEnumerator HubTimed()
    {
        yield return HubSelect("exile");
        Check("rope opens with general jump controls", HubLabel("Action") ==
            Room.Lessons.Prompt("exile.move", PracticeHud.JumpKey));
        var original = ExileLab.Pace;
        yield return HubTool(1);
        var pace = ExileLab.Pace;
        var game = ExileLab.Game;
        yield return HubKey(Key.R);
        Check("R keeps the chosen rope pace and restarts its round", pace != original && ExileLab.Pace == pace &&
            ExileLab.Running && ExileLab.Game != game);
        float deadline = Time.time + 4f;
        while (ExileLab.Running && ExileLab.Game.Resolved == 0 && Time.time < deadline)
            yield return null;
        yield return null;
        Check("first sweep clears the jump tip and leaves progress and shortcuts", ExileLab.Running &&
            ExileLab.Game.Resolved > 0 && HubLabel("Action") == "" && HubLabel("Goal") == ExileLab.Goal &&
            HubLabel("Controls").Contains(Room.Lessons["exile.controls"]));

        yield return HubSelect("orders");
        Check("orders replaces the rope course and shows its own board", !GameObject.Find(RopeName) &&
            ExileLab.Game == null && OrdersLab.Running && OrdersView.Visible);
        yield return HubRebindOrder();
        yield return HubTool(1);
        var orders = OrdersLab.Game;
        yield return HubOpen();
        float remaining = OrdersLab.Remaining;
        yield return new WaitForSecondsRealtime(.55f);
        Check("orders pauses without answering, ticking or showing the board", HubPaused && !OrdersView.Visible &&
            orders != null && !orders.Memory && OrdersLab.Game == orders && OrdersLab.Remaining == remaining);
        yield return HubKey(Key.R);
        Check("R from the menu keeps the paced mode", HubPlaying && OrdersLab.Running &&
            OrdersLab.Game != orders && !OrdersLab.Game.Memory && OrdersView.Visible);
        yield return HubRebindOrder();

        yield return HubExileMix();
        yield return HubSelect("duel");
        var gun = DuelLab.Gun;
        Check("solo gun uses the chef and drops the order board", gun && gun.BulletCountVar.Value == 3 &&
            DuelLab.Running && Exercises.Chef.CanControlCharacter() && !OrdersView.Visible && OrdersLab.Game == null);
        if (!gun || !DuelLab.Running)
            yield break;
        yield return HubOpen();
        HubSnapshot("duel-menu");
        remaining = DuelLab.Remaining;
        var point = TrialFeet(DuelLab.Target);
        var input = InputController.instance;
        var mouse = new MouseState { position = new Vector2(3, 3), delta = new Vector2(30, 5) };
        InputSystem.QueueStateEvent(Mouse.current, mouse.WithButton(MouseButton.Left));
        InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState(Key.W, Key.F, Key.Space, Key.Tab));
        yield return null;
        Check("modal consumes movement, look, taunt, jumping, map and firing",
            Keyboard.current.wKey.isPressed && Mouse.current.leftButton.isPressed &&
            input.GetMove() == Vector2.zero && input.GetLook() == Vector2.zero && !input.GetShowTodo() &&
            !input.GetJumpStarted() && !input.GetTauntTriggered() && !input.GetInteractionStartTriggered(InteractionKey.LeftMouseButton));
        InputSystem.QueueStateEvent(Mouse.current, new MouseState { position = mouse.position });
        InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState());
        yield return null;
        Check("modal consumes button release", !input.GetInteractionEndTriggered(InteractionKey.LeftMouseButton));
        yield return new WaitForSecondsRealtime(.55f);
        Check("paused range keeps the timer, target and ammunition", HubPaused && DuelLab.Remaining == remaining &&
            DuelLab.Target && TrialFeet(DuelLab.Target) == point && gun && gun.BulletCountVar.Value == 3);
        yield return HubClick("Resume");
        yield return new WaitForSecondsRealtime(.15f);
        Check("Resume restores the same live timer without a shot", HubPlaying && DuelLab.Remaining < remaining &&
            DuelLab.Running && Exercises.Chef.CanControlCharacter() && gun && gun.BulletCountVar.Value == 3);
        yield return HubTool(0);
        Check("mouse retry equips the same live gun without spending a shot", DuelLab.Running && gun &&
            DuelLab.Gun == gun && gun.IsSpawned && gun.BulletCountVar.Value == 3 &&
            Exercises.Chef.HeldObject == gun.GetComponent<PickUpInteractable>());
    }

    private static IEnumerator HubLocations()
    {
        var rat = Exercises.Mice[0];
        var loan = DuelLab.Gun;
        int rounds = DuelGun.OriginalAmmo;
        var home = DuelGun.Home.position;
        yield return HubSelect("dive");
        Check("leaving the range returns its original gun", loan && loan.IsSpawned && !DuelLab.Gun &&
            !loan.GetComponent<PickUpInteractable>().HeldBy && loan.BulletCountVar.Value == rounds &&
            Vector3.Distance(loan.GetComponent<Rigidbody>().position, home) < .15f);
        var runway = FlightPitchCourse.Root;
        Check("the flight hall defaults to new handling", !Movement.PracticeClassic &&
            HubLabel("Controls").Contains("Y"));
        yield return HubKey(Key.Y);
        Check("Y changes handling without rebuilding the hall", Movement.PracticeClassic &&
            FlightPitchCourse.Root == runway && !Movement.Gliding);
        yield return HubKey(Key.R);
        Check("R rebuilds the dive pads and the gun is gone", HubPlaying && !DuelLab.Gun && Room.Dive &&
            Movement.PracticeClassic && !runway && FlightPitchCourse.Root &&
            Exercises.CurrentJob == Job.Glider && rat.CanControlCharacter());
        yield return HubOpen();
        yield return HubTool(PracticeTools.Count - 2);
        Check("the flight tool switches back to new handling", !Movement.PracticeClassic && Room.Dive);
        yield return HubKey(Key.Y);

        yield return HubSelect("northsouth");
        Check("leaving the hall clears the stored handling", !Movement.PracticeClassic && !Room.Dive);
        yield return HubKey(Key.G);
        int spot = NativeRemix.Spot;
        yield return HubKey(Key.R);
        Check("R preserves the second bell in the north-south layout", !Room.Dive && !FlightPitchCourse.Root &&
            NativeRemix.Root && NativeRemix.Layout == NativeRemix.NorthSouth && spot == 1 && NativeRemix.Spot == spot);
        yield return HubOpen();
        SokLoc.instance.SetLanguage("English");
        yield return null;
        yield return null;
        yield return HubClick("Group" + HubFind("flight").Group);
        yield return HubClick("Next");
        HubSnapshot("en-page2");
        Check("English second page keeps the current layout and six usable tools",
            PracticeHub.Page == 1 && NativeRemix.Spot == spot && PracticeTools.Count == 6 &&
            Enumerable.Range(0, 6).All(i => HubRow("Tool" + i, PracticeTools.Label(i))));
        yield return HubClick("Previous");
        Check("previous button returns to page one", HubPaused && PracticeHub.Page == 0);
        yield return HubClick("Tool1");
        Check("layout tool switches to chef without remaking the map", HubPlaying && Exercises.Chef.CanControlCharacter() &&
            !rat.IsControlled && NativeRemix.Layout == NativeRemix.NorthSouth && NativeRemix.Spot == spot);
        SokLoc.instance.SetLanguage("Chinese (Simplified)");
        yield return null;
        yield return HubSelect("prepcounter");
        Check("counter starts at the chef after clearing the old map", Exercises.Chef.IsControlled && !NativeRemix.Root);
        yield return HubTool(1);
        Check("counter tool gives the rat control", Exercises.CounterMouse && rat.CanControlCharacter());
        yield return HubTool(1);
        Check("counter tool gives the chef control again", !Exercises.CounterMouse && Exercises.Chef.CanControlCharacter());

        yield return HubSelect("mirror-swap");
        yield return HubTool(0);
        Check("retry button keeps the chosen mirror variant", TrickLesson.Mode == TrickMode.MirrorSwap &&
            PracticeCatalog.Current?.Id == "mirror-swap" && rat.CanControlCharacter());
        yield return HubSelect("thunder");
        var held = Exercises.Chef.HeldRat;
        int round = Round.Id;
        rat.TauntServerRpc();
        yield return new WaitForSecondsRealtime(.2f);
        Check("thunder spends its cooldown and drops the held rat", held && !held.IsHeldByChef && Jobs.State(rat).Wait > 0);
        yield return HubTool(2);
        Check("skill tool clears only the cooldown without retrying", Jobs.State(rat).Wait == 0 &&
            !Exercises.Chef.HeldRat && Round.Id == round && Room.Current == Course.Thunder);
        yield return HubTarotAndGambler();
        yield return HubSelect("wisp");
        if (Room.Current == Course.Wisp && HubPlaying)
            yield return CheckHubWisp();
        yield return HubSelect("closingtime");
        yield return HubOpen();
        Check("scored closing time offers only retry and hints", PracticeTools.Count == 2 && !HubButton("Tool2"));
        yield return HubKey(Key.Escape);
        Check("Escape releases the menu and restores the chef", HubPlaying && Exercises.Chef.CanControlCharacter());
    }

    private static IEnumerator HubTarotAndGambler()
    {
        var tools = new TextTable(typeof(PracticeTools), "tools");
        yield return HubSelect("tarot");
        int round = Round.Id;
        var partner = Exercises.Mice[1];
        var rat = Exercises.Mice[0];
        var start = partner.CharacterController.transform.position;
        var ratStart = rat.CharacterController.transform.position;
        bool quick = Room.Quick;
        yield return HubOpen();
        Check("Tarot is the last direct lesson on rat page two with the partner nearby",
            HubFocused("tarot") && PracticeHub.Group == HubFind("sprint").Group && PracticeHub.Page == 1 &&
            PracticeHub.Parent == -1 && PracticeHub.Index == PracticeHub.Count - 1 && !HubButton("Lesson5") &&
            PracticeTools.Count == 5 && HubRow("Tool1", tools["refill"]) && HubRow("Tool2", tools["tarot.away"]) &&
            HubRow("Tool3", tools["tarot.pick"]) && Exercises.SelectedTarot == TarotCard.None);
        yield return HubTool(2);
        yield return HubKey(Key.T);
        Canvas.ForceUpdateCanvases();
        Check("T offers random plus fifteen cards without resetting the aim or starting a draw",
            HubPaused && PracticeHub.PickingTarot && PracticeHub.Count == 16 && !HubButton("Card16") &&
            Enumerable.Range(0, 16).All(i => HubRow("Card" + i, PracticeHud.CardName((TarotCard)i))) &&
            Round.Id == round && !Exercises.TarotPartnerNear);
        HubSnapshot("tarot-picker");
        yield return HubKey(Key.Escape);
        Check("leaving the picker restores the current course row", HubFocused("tarot"));
        yield return HubClick("Resume");
        yield return HubKey(Key.V);
        Check("Tarot moves the partner away without enabling cage or style shortcuts",
            HubPlaying && Round.Id == round && Room.Current == Course.Tarot && Room.Quick == quick &&
            rat.IsControlled && Exercises.CurrentJob == Job.Tarot && !Exercises.TarotPartnerNear &&
            LayoutDrills.Flat(rat.CharacterController.transform.position - ratStart).magnitude < .1f &&
            LayoutDrills.Flat(partner.CharacterController.transform.position - start).magnitude > .5f);
        yield return HubOpen();
        Check("Tarot now offers to bring the same partner back",
            HubFocused("tarot") && HubRow("Tool2", tools["tarot.near"]));
        yield return HubClick("Resume");
        yield return HubKey(Key.G);
        Check("G returns the Tarot partner without restarting", Round.Id == round && HubRoleMatches("tarot") &&
            LayoutDrills.Flat(partner.CharacterController.transform.position - start).magnitude < .1f);
        yield return HubKey(Key.G);
        yield return HubKey(Key.R);
        Check("R restores the nearby Tarot partner", Round.Id == round + 1 && HubRoleMatches("tarot") &&
            LayoutDrills.Flat(partner.CharacterController.transform.position - start).magnitude < .1f);

        yield return HubOpen();
        yield return HubClick("Tool3");
        yield return HubClick("Card1");
        Check("choosing Sun starts the same course with a ready skill", HubPlaying && HubRoleMatches("tarot") &&
            Round.Id == round + 2 && Exercises.SelectedTarot == TarotCard.Sun && Jobs.State(rat).Wait == 0);
        yield return Delay(.45f);
        yield return HubKey(Key.F);
        Check("selected Sun still requires a real F cast", Jobs.State(rat).Wait > 0 && partner.HungerAmountVar.Value == 1f);
        yield return HubKey(Key.T);
        yield return HubKey(Key.RightArrow);
        yield return HubKey(Key.Enter);
        Check("keyboard selects Moon and starts a fresh drill", HubPlaying && Exercises.SelectedTarot == TarotCard.Moon &&
            Round.Id == round + 3 && Jobs.State(rat).Wait == 0);
        yield return HubKey(Key.R);
        Check("R retains the selected card", Exercises.SelectedTarot == TarotCard.Moon && Round.Id == round + 4);
        yield return HubKey(Key.T);
        yield return HubClick("Card15");
        Check("bottom-right card starts Angel with no fabricated ghost", HubPlaying &&
            Exercises.SelectedTarot == TarotCard.Angel && Round.Id == round + 5 && HubRoleMatches("tarot") &&
            Exercises.Mice.All(mouse => !mouse.IsStunnedOrDead()));

        yield return HubSelect("hunter");
        Check("leaving Tarot returns the draw to random", Exercises.SelectedTarot == TarotCard.None);
        round = Round.Id;
        yield return HubKey(Key.V);
        Check("V from Hunter starts Gambler without an active guess", Round.Id == round + 1 && HubRoleMatches("gambler"));
        var chef = Exercises.Chef.CharacterController.transform;
        var home = chef.position;
        yield return HubKey(Key.T);
        yield return HubOpen();
        Check("Gambler ignores T before a guess and offers only staging and style controls",
            Round.Id == round + 1 && Exercises.Chef.IsControlled && LayoutDrills.Flat(chef.position - home).magnitude < .1f &&
            HubFocused("gambler") &&
            PracticeHub.Group == HubFind("duel").Group && PracticeHub.Page == 1 && PracticeHub.Parent == -1 &&
            PracticeHub.Index == PracticeHub.PageSize && !HubButton("Lesson1") && PracticeTools.Count == 4 &&
            HubRow("Tool1", tools["targets"]) && HubRow("Tool2", tools["style"]));
        yield return HubClick("Resume");
        yield return HubKey(Key.W, .2f);
        bool walked = LayoutDrills.Flat(chef.position - home).magnitude > .05f;
        yield return HubKey(Key.G);
        Check("G restages the Gambler without restarting", walked && Round.Id == round + 1 &&
            HubRoleMatches("gambler") && LayoutDrills.Flat(chef.position - home).magnitude < .1f);
        yield return HubKey(Key.R);
        Check("R keeps the Gambler's empty-handed start", Round.Id == round + 2 && HubRoleMatches("gambler"));
        yield return HubKey(Key.V);
        Check("V returns from Gambler to Echo", HubPlaying && Round.Id == round + 3 &&
            PracticeCatalog.Current?.Id == "listen" && HubRoleMatches("listen"));
    }

    private static IEnumerator HubRecovery()
    {
        var rat = Exercises.Mice[0];
        var task = GameCanvas.instance.GetScreen<GameScreen>().TodoText;
        int round = Round.Id;
        rat.HungerAmountVar.Value = rat.SprintAmountVar.Value = .35f;
        yield return HubTool(1);
        Check("refill restores both resources in place", rat.HungerAmountVar.Value == 1 &&
            rat.SprintAmountVar.Value == 1 && Round.Id == round);
        yield return HubTool(-1);
        Check("hidden hints retain the lesson and H/R controls", PracticeHud.Hidden && HubLabel("Course/Title").Length > 0 &&
            HubLabel("Controls").Contains("H") && HubLabel("Controls").Contains("R") &&
            HubLabel("Goal") == "" && HubLabel("Action") == "");
        Check("stock objective stays clear of the compact HUD", !task.isActiveAndEnabled);
        HubSnapshot("hidden");
        yield return HubTool(-1);
        Check("restoring hints keeps the same lesson playable", HubPlaying && Round.Id == round &&
            !PracticeHud.Hidden && HubLabel("Goal").Length > 0 && HubLabel("Action").Length > 0);
        Check("stock objective stays clear of the full HUD", !task.isActiveAndEnabled);
        HubSnapshot("play");
        for (int i = 0; i < 3; i++)
        {
            yield return HubOpen();
            yield return i == 1 ? HubClick("Resume") : HubKey(Key.H);
            InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState(Key.W));
            yield return null;
            Check($"cycle {i + 1} restores native movement", HubPlaying && Round.Id == round && rat.CanControlCharacter() &&
                InputController.instance.GetMove().y > .5f);
            InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState());
            yield return null;
        }
        yield return HubKey(Key.Escape);
        Check("ordinary Escape restores the stock pause buttons", !PracticeHub.Open && !PracticeFocus.Blocked &&
            GameCanvas.instance.CurrentScreen is PauseScreen pause && pause.ContinueButton.gameObject.activeInHierarchy);
        yield return HubKey(Key.Escape);
        Check("ordinary pause resumes the same rat", HubPlaying && Round.Id == round && rat.CanControlCharacter());
    }

    private static void HubTheme(string id)
    {
        bool regular = Room.HasArg("-ratlab-regular"), holidays = Room.HasArg("-ratlab-holidays");
        if (!regular && !holidays)
            return;
        var theme = GameManager.instance.LevelThemeVar.Value;
        var decor = UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects()
            .FirstOrDefault(root => root && root.name == "ActiveForHolidays");
        Check($"hub {id} theme={theme} holiday decor={decor?.activeInHierarchy}", regular != holidays &&
            theme == (holidays ? LevelTheme.Holidays : LevelTheme.Regular) && decor && decor.activeInHierarchy == holidays);
    }

    private static IEnumerator HubRoutine()
    {
        HubTheme("start");
        Check("hub opens on the featured drills with the solo range still paused", HubHome() &&
            PracticeCatalog.Current?.Id == "duel" && HubButton("Resume") && DuelLab.Gun);
        if (!HubPaused)
            yield break;
        string language = TextTable.Language;
        string preference = GameSettings.Current.LanguageName;
        var keyboard = Keyboard.current == null ? InputSystem.AddDevice<Keyboard>() : null;
        var mouse = Mouse.current == null ? InputSystem.AddDevice<Mouse>() : null;
        var input = InputController.instance;
        var scheme = input.SchemeOverride;
        var actions = input.PlayerInput.actions;
        var devices = actions.devices;
        var disabled = actions.Where(a => !a.enabled).ToArray();
        try
        {
            // 批处理启动时 PlayerInput 可能没有配对用户，直接给原版动作表绑定本进程的虚拟设备。
            if (keyboard != null || mouse != null)
            {
                input.SchemeOverride = ControlScheme.KeyboardMouse;
                actions.devices = new InputDevice[] { Keyboard.current, Mouse.current };
                actions.Enable();
            }
            Room.Trace($"Hub devices keyboard={Keyboard.current} mouse={Mouse.current} move={actions["Move"].controls.Count} " +
                $"module={EventSystem.current.currentInputModule} ray-only={Room.HasArg("-ratlab-hub-ray")}");
            yield return HubRayClick("Group" + HubFind("duel").Group);
            Check("the original categories still open at the solo range", HubFocused("duel"));
            if (Room.HasArg("-ratlab-hub-featured"))
                yield return CheckHubFeatured();
            else if (Room.HasArg("-ratlab-hub-maps"))
                yield return PracticeMapChecks();
            else if (Room.HasArg("-ratlab-hub-ring"))
                yield return PracticeRingChecks();
            else if (Room.HasArg("-ratlab-hub-drunk-run"))
            {
                yield return HubSelect("drunk-run");
                yield return DrunkRunChecks();
            }
            else if (Room.HasArg("-ratlab-hub-vault-snack"))
            {
                yield return HubSelect("vault-snack");
                yield return CheckVaultSnack();
            }
            else if (Room.HasArg("-ratlab-hub-lock-trap"))
                yield return CheckHubLockTrap();
            else if (Room.HasArg("-ratlab-bottle-check"))
                yield return CheckBottleInput();
            else
            {
                yield return HubBrowse("English", "en");
                yield return HubBrowse("Chinese (Simplified)", "zh");
                yield return HubNavigation();
                if (!HubPlaying || !DuelLab.Running)
                    yield break;
                yield return CheckTrialLanguage(ChefTrial.Duel);
                yield return HubLegacyKeys();
                yield return HubTimed();
                yield return HubLocations();
                yield return HubTasks();
                yield return HubRecovery();
                if (Room.HasArg("-ratlab-hub-tour"))
                    yield return CheckHubTour();
            }
        }
        finally
        {
            foreach (var action in disabled)
                action.Disable();
            actions.devices = devices;
            if (input)
                input.SchemeOverride = scheme;
            if (keyboard != null)
                InputSystem.RemoveDevice(keyboard);
            if (mouse != null)
                InputSystem.RemoveDevice(mouse);
            if (TextTable.Language != language && !string.IsNullOrEmpty(language))
                SokLoc.instance.SetLanguage(language);
        }
        yield return null;
        Check("hub restored language and left a single local player in control",
            GameSettings.Current.LanguageName == preference && TextTable.Language == language &&
            HubPlaying && GameManager.instance.GetControlledPlayerController() == Exercises.Mice[0] &&
            Exercises.Mice[0].CanControlCharacter() && Isolation.LocalProfile);
    }

    // Unity 的 Update 及子协程出错后，外层协程仍可能继续。捕捉两条路径，避免最后误报通过。
    private static IEnumerator PracticeMenuChecks()
    {
        string failure = null;
        void Observe(string text, string stack, LogType type)
        {
            if (type is LogType.Exception or LogType.Assert or LogType.Error)
                failure ??= text;
        }
        Application.logMessageReceived += Observe;
        var pending = new Stack<IEnumerator>();
        pending.Push(HubRoutine());
        try
        {
            while (pending.Count > 0 && failure == null)
            {
                var current = pending.Peek();
                try
                {
                    if (!current.MoveNext())
                    {
                        pending.Pop();
                        continue;
                    }
                }
                catch (System.Exception error)
                {
                    failure = error.ToString();
                    break;
                }
                if (current.Current is IEnumerator child && child is not CustomYieldInstruction)
                    pending.Push(child);
                else
                    yield return current.Current;
            }
        }
        finally
        {
            Application.logMessageReceived -= Observe;
            while (pending.Count > 0)
                (pending.Pop() as System.IDisposable)?.Dispose();
        }
        Check("hub completed without exceptions or Unity errors" + (failure == null ? "" : " · " + failure), failure == null);
    }
}
