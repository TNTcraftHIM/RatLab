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
    private static bool HubPaused => PracticeHub.Open && PracticeFocus.Blocked && Time.timeScale == 0 &&
        GameCanvas.instance.CurrentScreen is PauseScreen pause && !pause.ContinueButton.gameObject.activeInHierarchy &&
        HubMenu && HubMenu.gameObject.activeInHierarchy &&
        (Application.isBatchMode || Cursor.visible && Cursor.lockState == CursorLockMode.None);
    private static bool HubPlaying => Round.Active && !PracticeHub.Open && !PracticeFocus.Blocked &&
        Time.timeScale == 1 && GameCanvas.instance.CurrentScreen is GameScreen && (!HubMenu || !HubMenu.gameObject.activeInHierarchy) &&
        (Application.isBatchMode || !Cursor.visible && Cursor.lockState == CursorLockMode.Locked);

    private static string HubLabel(string path)
    {
        var label = GameCanvas.instance.GetScreen<GameScreen>().transform.Find("Room practice/" + path);
        return label && label.gameObject.activeInHierarchy && label.TryGetComponent<TextMeshProUGUI>(out var text)
            ? text.text : "";
    }

    private static void HubSnapshot(string name)
    {
        if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
            return;
        if (name is "en" or "en-page2")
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
    private static IEnumerator HubClick(string name, bool cancel = false)
    {
        if (Room.HasArg("-ratlab-hub-ray"))
        {
            yield return HubRayClick(name, cancel);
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

    private static IEnumerator HubRayClick(string name, bool cancel = false)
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

    private static bool HubRow(string name, string title, string goal = null)
    {
        var button = HubButton(name);
        if (!HubHit(button, out _))
            return false;
        var lines = button.GetComponentsInChildren<TextMeshProUGUI>();
        bool Shows(string text) => lines.Any(t => t.isActiveAndEnabled && !t.canvasRenderer.cull &&
            t.text == text && !t.isTextTruncated && !t.isTextOverflowing);
        bool visible = Shows(title) && (goal == null || Shows(goal));
        if (!visible)
            Room.Trace($"Hub {name} expected {title}, saw {string.Join(" / ", lines.Select(t => t.text))}");
        return visible;
    }

    private static IEnumerator HubBrowse(string language, string preview)
    {
        if (TextTable.Language != language)
            SokLoc.instance.SetLanguage(language);
        yield return null;
        yield return null;
        HubSnapshot(preview);
        int round = Round.Id;
        var ids = new HashSet<string>();
        for (int group = 0; group < PracticeCatalog.GroupCount; group++)
        {
            yield return HubRayClick("Group" + group);
            int count = PracticeCatalog.Count(group);
            bool shown = count > 0 && HubRow("Group" + group, PracticeCatalog.GroupTitle(group));
            for (int first = 0; first < count; first += PracticeHub.PageSize)
            {
                if (first > 0)
                    yield return HubRayClick("Next");
                Canvas.ForceUpdateCanvases();
                shown &= PracticeHub.Group == group && PracticeHub.Index == first;
                foreach (var label in HubMenu.GetComponentsInChildren<TextMeshProUGUI>())
                {
                    if (!label.isTextTruncated && !label.isTextOverflowing)
                        continue;
                    Room.Trace($"Hub clipped {language} {label.name} {label.text}");
                    shown = false;
                }
                for (int slot = 0; slot < PracticeHub.PageSize; slot++)
                {
                    if (first + slot >= count)
                    {
                        shown &= !HubButton("Lesson" + slot);
                        continue;
                    }
                    var entry = PracticeCatalog.At(group, first + slot);
                    shown &= ids.Add(entry.Id) && !string.IsNullOrWhiteSpace(entry.Goal) &&
                        !string.IsNullOrWhiteSpace(entry.MenuTitle) && HubRow("Lesson" + slot, entry.MenuTitle, entry.Goal);
                }
            }
            Check($"{language} · {PracticeCatalog.GroupTitle(group)} · {count} distinct readable buttons", shown);
        }
        Check($"{language} · browsed {ids.Count} entries without starting a lesson", HubCatalogMatches(ids) &&
            HubPaused && Round.Id == round && TextTable.Language == language);
        yield return HubRayClick("Group0");
    }

    private static IEnumerator HubOpen()
    {
        if (PracticeHub.Open)
            yield break;
        int round = Round.Id;
        yield return HubKey(Key.H);
        Check($"H focuses the current lesson {PracticeCatalog.Current?.Id}", HubPaused && Round.Id == round &&
            PracticeCatalog.At(PracticeHub.Group, PracticeHub.Index).IsCurrent);
    }

    private static IEnumerator HubSelect(string id)
    {
        yield return HubOpen();
        for (int group = 0; group < PracticeCatalog.GroupCount; group++)
        {
            for (int index = 0; index < PracticeCatalog.Count(group); index++)
            {
                if (PracticeCatalog.At(group, index).Id != id)
                    continue;
                if (group != PracticeHub.Group)
                    yield return HubClick("Group" + group);
                int pages = index / PracticeHub.PageSize - PracticeHub.Page;
                for (int i = 0; i < Mathf.Abs(pages); i++)
                    yield return HubClick(pages > 0 ? "Next" : "Previous");
                int round = Round.Id;
                var entry = PracticeCatalog.At(group, index);
                bool reload = entry.Layout > 0 || NativeReorder.Active || id == "ring" || Room.Current == Course.Ring;
                string target = "Lesson" + index % PracticeHub.PageSize;
                if (!HubRow(target, entry.MenuTitle, entry.Goal))
                    throw new System.InvalidOperationException($"The lesson row for {id} is not visible");
                yield return HubClick(target);
                if (reload)
                    yield return HubAwaitLoad(id, round);
                bool selected = HubPlaying && Round.Id == round + 1 && entry.IsCurrent;
                Check($"click enters {id} once and returns to play", selected);
                if (!selected)
                    throw new System.InvalidOperationException($"Selecting {id} reached {PracticeCatalog.Current?.Id}, round {round} -> {Round.Id}, playing={HubPlaying}");
                yield break;
            }
        }
        throw new System.InvalidOperationException($"No catalog entry for {id}");
    }

    private static IEnumerator HubTool(int index)
    {
        yield return HubOpen();
        int slot = index < 0 ? PracticeTools.Count - 1 : index;
        var entry = PracticeCatalog.Current;
        int round = Round.Id;
        bool reload = slot == 0 && entry.Layout > 0 || entry.Id == "ring" && slot is 0 or 1;
        yield return HubClick("Tool" + slot);
        if (reload)
            yield return HubAwaitLoad(entry.Id, round);
        bool returned = HubPlaying && (slot != 0 || entry.IsCurrent && Round.Id == round + 1);
        Check($"tool {slot} in {entry.Id} returns to play", returned);
        if (!returned)
            throw new System.InvalidOperationException($"Tool {slot} in {entry.Id} reached {PracticeCatalog.Current?.Id}, round {round} -> {Round.Id}, playing={HubPlaying}");
    }

    private static IEnumerator HubNavigation()
    {
        int round = Round.Id;
        yield return HubClick("Group1");
        Check("the pointer selects a category on release", PracticeHub.Group == 1 && HubPaused && Round.Id == round);
        yield return HubClick("Group0");
        yield return HubClick("Lesson1", cancel: true);
        Check("releasing outside a lesson cancels the click", HubPaused && Round.Id == round);
        yield return HubKey(Key.RightArrow);
        yield return HubKey(Key.DownArrow);
        Check("arrows address one row in the next group", PracticeHub.Group == 1 && PracticeHub.Index == 1);
        yield return HubKey(Key.UpArrow);
        Check("up returns to the first row", PracticeHub.Index == 0);
        yield return HubKey(Key.PageDown);
        Check("PageDown changes the visible buttons", PracticeHub.Page == 1 &&
            HubRow("Lesson0", PracticeCatalog.At(1, PracticeHub.PageSize).Title));
        yield return HubKey(Key.PageUp);
        Check("PageUp restores the first page", PracticeHub.Page == 0 && PracticeHub.Index == 0);
        yield return HubKey(Key.LeftArrow);
        Check("keyboard browsing leaves the player untouched", HubPaused && Round.Id == round &&
            PracticeHub.Group == 0 && PracticeHub.Index == 0);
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
            HubRow("Tool0", PracticeCatalog.Copy["mix.retry"]) && HubMenu.GetComponentsInChildren<TextMeshProUGUI>()
                .Any(label => label.name == "Current lesson" && label.text == PracticeCatalog.Current?.Title));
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

            // 两次按键各自避开 120 ms 防连按窗口，防止旧键只因过早按下而被忽略。
            yield return Delay(.17f);
            yield return HubKey(previous);
            Check($"{trial} ignores old key", Playing() && !game.Showing && game.Index == 0);
            yield return Delay(.17f);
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
        yield return HubClick("Group1");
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
        yield return HubSelect("wisp");
        if (Room.Current == Course.Wisp && HubPlaying)
            yield return CheckHubWisp();
        yield return HubSelect("closingtime");
        yield return HubOpen();
        Check("scored closing time offers only retry and hints", PracticeTools.Count == 2 && !HubButton("Tool2"));
        yield return HubKey(Key.Escape);
        Check("Escape releases the menu and restores the chef", HubPlaying && Exercises.Chef.CanControlCharacter());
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
        Check("restored hints do not reopen the old course list", !PracticeHud.Hidden && HubLabel("Goal").Length > 0 &&
            HubLabel("Action").Length > 0 && !PracticeHud.MenuVisible);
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

    private static IEnumerator HubRoutine()
    {
        Check("hub initially owns the pause page on the solo range", HubPaused && PracticeHub.Group == 0 &&
            PracticeHub.Index == 0 && HubButton("Resume") && HubButton("Lesson0") && DuelLab.Gun &&
            PracticeCatalog.Current?.Id == "duel" && !PortalLab.Active);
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
            if (Room.HasArg("-ratlab-hub-maps"))
                yield return PracticeMapChecks();
            else if (Room.HasArg("-ratlab-hub-ring"))
                yield return PracticeRingChecks();
            else if (Room.HasArg("-ratlab-hub-lock-trap"))
                yield return CheckHubLockTrap();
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
