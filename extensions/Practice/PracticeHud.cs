using RatLab.Advanced;
using RatLab.API;
using TMPro;
using UnityEngine;

namespace RatLab.Practice;

internal static class PracticeHud
{
    internal static readonly TextTable Copy = new(typeof(PracticeHud), "practice");
    internal static string CardName(TarotCard card) =>
        card == TarotCard.None ? Copy["tarot.random"] : Words.Cards[Words.CardKey(card)];
    private static readonly string[] Titles = System.Array.ConvertAll(System.Enum.GetNames(typeof(Course)),
        name => "course." + name.ToLowerInvariant());
    private static RectTransform _root, _banner;
    private static TextMeshProUGUI _title, _instruction, _hint, _buttons;
    private static TextMeshProUGUI _coveredTodo;
    private static TextMeshProUGUI _restaurant;
    internal static RectTransform LessonPanel => _root;
    internal static RectTransform RestaurantKeys => _restaurant ? _restaurant.rectTransform : null;
    private static string _restaurantLanguage;
    private static int _restaurantRound;
    private static string _taunt, _sprint, _jump, _use, _secondaryUse, _eat, _map, _prone, _poison;
    internal static string UseKey => _use;
    internal static string SecondaryUseKey => _secondaryUse;
    internal static string SprintKey => _sprint;
    internal static string PlaceKey => _eat;
    internal static string PoisonKey => _poison;
    internal static string ProneKey => _prone;
    internal static string JumpKey => _jump;
    internal static bool Hidden { get; set; }
    private static bool _pad;
    private static float _nextBindings, _changed;
    private static int _previousRound;
    private static string _language, _titleText, _goal;

    internal static string CourseTitle(Course course)
    {
#if RATLAB_TEST_ROOM
        if (course == Course.TestTask)
            return TestTasks.Active ? TestTasks.Title : "";
#endif
        string key = Titles[(int)course - 1];
        return course == Course.ClosingTime ? Copy.Format(key, ClosingTime.Seconds) : Copy[key];
    }

    internal static string CurrentTitle(Course course) =>
#if RATLAB_TRIALS
        ContentTrial.Title ?? (LidarTrial.Asked && course == Course.Rescue ? LidarTrial.Title : null) ??
#endif
        PracticeCatalog.Current?.Title ?? CourseTitle(course);

    // 练习快捷键固定用键盘。换课、切设备或切语言立即重取原版按键名，同设备改键按原间隔检查。
    private static bool RefreshBindings(bool force)
    {
        bool pad = InputController.instance.CurrentSchemeIsController;
        if (!force && pad == _pad && Time.unscaledTime < _nextBindings)
            return false;
        _pad = pad;
        _nextBindings = Time.unscaledTime + .2f;
        _poison = Plugin.FastPoison || Plugin.PoisonTraps ? HudArt.Binding("Interact_LMB") : null;
        var keys = (HudArt.Binding("Taunt"), HudArt.Binding("Sprint"), HudArt.Binding("Jump"),
            HudArt.Binding("Interact_Use"), Room.Current == Course.Traps ? HudArt.Binding("Interact_Use_2") : null,
            HudArt.Binding("Interact_RMB"), HudArt.Binding("ShowTodo"), HudArt.Binding("Prone"));
        if (keys == (_taunt, _sprint, _jump, _use, _secondaryUse, _eat, _map, _prone))
            return false;
        (_taunt, _sprint, _jump, _use, _secondaryUse, _eat, _map, _prone) = keys;
        return true;
    }

    internal static string Prompt(this TextTable copy, string key, params object[] values)
    {
        foreach (var value in values)
            if (value is string binding && binding == NativeHud.Unbound)
                return NativeHud.MissingBinding;
        return copy.Format(key, values);
    }

    // 只缓存常规目标。课程自己返回目标和提示时，直接采用当前状态。
    private static string Goal(Course course) => course switch
    {
        Course.Sprint => Copy.Prompt("goal.sprint", _taunt),
        Course.Rescue => Copy.Prompt("goal.rescue", _taunt),
        Course.Capture => Copy.Prompt("goal.capture", _use),
        Course.Sudoku => Copy.Prompt("goal.sudoku", _use),
        Course.Listening when Session.Style == ChefStyle.Listen => Copy.Prompt("goal.echo", _sprint),
        Course.Listening when Room.GamblerLesson => Room.Lessons.Prompt("gambler.start", _sprint),
        Course.Listening => Copy.Prompt("goal.listening", _sprint),
        Course.ClosingTime => Copy["goal.closingtime"],
        Course.Dodge => Copy["goal.dodge"],
        Course.Flight => Copy.Prompt("goal.flight", _jump),
        Course.Spirit => Copy.Prompt("goal.spirit", _taunt, _use),
        Course.Thunder => Copy.Prompt("goal.thunder", _taunt),
        Course.Layout => Copy["goal.layout"],
#if !RATLAB_TEST_ROOM
        Course.Ring => Copy.Prompt("ring.pick", _use),
#endif
        Course.Swap => Copy.Prompt("goal.swap", _taunt),
        Course.RescueRelay => Copy.Prompt("goal.rescuerelay", _taunt),
        Course.TwinOvens => Copy.Prompt("goal.twinovens", _use),
        Course.PrepCounter => Copy["goal.prepcounter"],
        Course.Cloak => Copy["goal.cloak"],
        _ => ""
    };

    // TMP 的描边材质实例可能仍引用上一种语言的字形图集。换语言时只重建这三行。
    private static void BuildPrompts()
    {
        TextMeshProUGUI Line(TextMeshProUGUI old, string name, int y, int width, int height, int size, Color color)
        {
            HudArt.DestroyOwned(old);
            var rect = HudArt.Rect(_root, name, HudArt.Left, 6, y, width, height);
            return HudArt.SingleLine(rect, size, 15, color, outlined: true);
        }

        _instruction = Line(_instruction, "Goal", -50, 600, 36, 26, Color.white);
        _hint = Line(_hint, "Action", -86, 600, 32, 22, HudArt.Gold);
        _buttons = Line(_buttons, "Controls", -118, 600, 30, 20, Color.white);
    }

    private static void Build(GameScreen screen)
    {
        _root = HudArt.Rect(screen.transform, "Room practice", HudArt.Left, 24, -24, 600, 180);
        const int width = 300, height = 50;
        _banner = HudArt.Rect(_root, "Course", HudArt.Left, 0, 0, width, height);
        _banner.localRotation = Quaternion.Euler(0, 0, 1.8f);
        HudArt.Ribbon(screen, _banner, HudArt.Gold);
        _title = HudArt.SingleLine(HudArt.Rect(_banner, "Title", HudArt.Mid, 0, 0, width - 25, height - 4),
            26, 15, HudArt.Ink, TextAlignmentOptions.Center);
        BuildPrompts();
        _previousRound = -1;
        _language = TextTable.Language;
    }

    public static void Hide()
    {
        if (Room.Trial == ChefTrial.Orders)
            OrdersLab.Hide();
        CaughtTrap.Hide();
        HudArt.Visible(_root, false);
        HudArt.Visible(_restaurant, false);
        CoverTodo(null);
    }

    // 完整餐厅保留原版任务清单，快捷键放在上方中央，打开任务书时让位。
    internal static void DrawRestaurant()
    {
        var screen = (GameScreen)GameCanvas.instance.CurrentScreen;
        if (!_restaurant || _restaurantLanguage != TextTable.Language || _restaurantRound != Round.Id)
        {
            HudArt.DestroyOwned(_restaurant);
#if RATLAB_TEST_ROOM
            const int width = 820; // 测试房同一行还要放前厅和水位快捷键。
#else
            const int width = 590;
#endif
            var rect = HudArt.Rect(screen.transform, "Restaurant keys", HudArt.Top, 0, -16, width, 32);
            _restaurant = HudArt.SingleLine(rect, 21, 15, Color.white, TextAlignmentOptions.Center, outlined: true);
            _restaurantLanguage = TextTable.Language;
            _restaurantRound = Round.Id;
#if RATLAB_TEST_ROOM
            HudArt.Set(_restaurant, MapTour.Controls(TestCatalog.CurrentTitle));
#else
            HudArt.Set(_restaurant, PracticeCatalog.Copy.Format("map.controls", PracticeCatalog.Current?.Title));
#endif
        }
        // 厨师按住任务键也不会开书。换边或松键时，以原版书页的展开状态为准。
        var book = screen.TodoList;
        bool reading = book && book.gameObject.activeInHierarchy && book.localScale.x > .5f;
        HudArt.Visible(_restaurant, !reading);
    }

    // GameScreen.Update 每帧按原生规则开关短清单的物件。练习提示占用左上角时，
    // 只停绘原本启用的文字，打开任务书、进专课或离开画面时归还。
    private static void CoverTodo(TextMeshProUGUI text)
    {
        if (_coveredTodo == text)
            return;
        if (_coveredTodo)
            _coveredTodo.enabled = true;
        _coveredTodo = text && text.enabled ? text : null;
        if (_coveredTodo)
            _coveredTodo.enabled = false;
    }

    private static void RefreshText(GameScreen screen, Course course)
    {
        var language = TextTable.Language;
        bool translated = _language != language;
        bool switched = _previousRound != Round.Id;
        bool rebound = RefreshBindings(translated || switched);
        if (translated)
        {
            _language = language;
            var source = screen.SprintBar.GetComponentInChildren<TextMeshProUGUI>(true);
            HudArt.ApplyFont(_title, source, false);
            BuildPrompts();
        }
        if (translated || switched || rebound)
            _goal = Goal(course);
        if (!translated && !switched)
            return;
        if (switched)
        {
            _previousRound = Round.Id;
            _changed = Time.unscaledTime;
        }
        _titleText = CurrentTitle(course);
    }

    private static string Title(Course course) => course switch
    {
        Course.Tarot when Room.Afterlife => CourseTitle(course),
        Course.Tarot => CardName(Exercises.SelectedTarot),
#if !RATLAB_TEST_ROOM
        Course.Branch when BranchLab.Plan.LayoutName.Length == 0 => Copy.Format("branch.generated", BranchLab.Plan.Seed),
        Course.Layout when VariantLesson.Active => VariantLesson.Title,
#endif
        Course.Listening when Session.Style == ChefStyle.Scarecrow && !Exercises.Chef.IsControlled => Copy["hub.warden-rat"],
        Course.Listening when Session.Style == ChefStyle.Hunter && !Exercises.Chef.IsControlled => Copy["hunter.rat-view"],
        Course.Listening when Session.Style == ChefStyle.Shepherd && Exercises.Mole && Exercises.Mole.IsControlled =>
            Words.JobName(Job.Mole),
        Course.Wisp when WispLesson.Rescuing => Copy["hub.wisp-revive"],
        _ => _titleText
    };

    public static void Draw(Course course)
    {
#if RATLAB_TEST_ROOM
        // 放逐命中后交给正式挑战画面，返回餐厅再显示厨师的操作提示。
        if (ExileDrill.Participant)
        {
            Hide();
            return;
        }
#endif
        var screen = GameCanvas.instance.GetScreen<GameScreen>();
        if (!_root)
            Build(screen);
        // 猜碗时由专属画面提示换边，收局后再显示重摆和放手。
        if (InputController.instance.GetShowTodo() || PuppetView.Watching(Puppet.Shell) || GambleView.Active)
        {
            Hide();
            return;
        }
        CoverTodo(screen.TodoText);
        HudArt.Visible(_root, true);
        RefreshText(screen, course);
        _banner.localScale = Vector3.one * (1f + .08f * Mathf.Sin(Mathf.Clamp01((Time.unscaledTime - _changed) * 4f) * Mathf.PI));
        HudArt.Set(_title, Title(course));
        // 收起左上教学时仍保留换课、重练和记单题面。技能条由 Room 单独绘制。
        if (Room.Trial == ChefTrial.Orders)
            OrdersLab.Draw();
#if RATLAB_TEST_ROOM
        string controls = TestHub.Copy["controls"];
#else
        string controls = Copy["hub.controls"];
#endif
        HudArt.Visible(_instruction, !Hidden);
        HudArt.Visible(_hint, !Hidden);
        var position = new Vector2(6, Hidden ? -50 : -118);
        if (_buttons.rectTransform.anchoredPosition != position)
            _buttons.rectTransform.anchoredPosition = position;
        if (Hidden)
        {
            HudArt.Set(_buttons, controls);
            return;
        }
        var (goal, hint, extra) = Room.Trial switch
        {
            ChefTrial.Exile => (ExileLab.Goal, ExileLab.Hint, ExileLab.Controls),
#if RATLAB_TEST_ROOM
            ChefTrial.Duel when !DuelLab.Target => (TestCatalog.LaserHint, "", ""),
#endif
            ChefTrial.Duel => (DuelLab.Goal, DuelLab.Hint, DuelLab.Controls),
            ChefTrial.Orders => (OrdersLab.Goal, OrdersLab.Hint, OrdersLab.Controls),
            _ when Room.Dive => FlightPitchCourse.Lesson(_jump),
            _ => CourseText(course)
        };
        HudArt.Set(_instruction, goal);
        HudArt.Set(_hint, hint);
        HudArt.Set(_buttons, string.IsNullOrEmpty(extra) ? controls : controls + "      " + extra);
    }

    private static (string Goal, string Hint, string Extra) CourseText(Course course)
    {
#if RATLAB_TEST_ROOM
        if (course == Course.TestTask && TestTasks.Active)
            return SabotageDrill.Active ? (SabotageDrill.Action, SabotageDrill.Hint, "") : (TestTasks.Hint, "", "");
        if (course == Course.Capture)
            return RescueDrill.Lesson(UseKey);
        if (ExileDrill.Active)
            return ExileDrill.Lesson;
#else
        if (ContentTrial.NightShift)
            return NightShiftTrial.Lesson();
        if (ContentTrial.Ram)
            return RamTrial.Lesson(_taunt);
        if (LidarTrial.Asked && course == Course.Rescue)
            return LidarTrial.Lesson();
#endif
        bool hunters = TrainingRules.HunterCourse(course, Session.Style);
        var (goal, hint) = Lesson(course, hunters);
        return (goal, hint, Controls(course, hunters));
    }

    private static (string Goal, string Hint) Lesson(Course course, bool hunters) => course switch
    {
        Course.Sprint when TrickLesson.Experimental => TrickLesson.Lesson(_taunt),
        Course.Sprint when Exercises.Mice[0].EnteredObject => BowlLesson(),
        Course.Sprint => (_goal, Copy.Prompt("sprint.speed", _sprint)),
        Course.Escape => FighterLesson(),
        Course.Rescue => (_goal, Copy.Prompt("rescue.cage", _use)),
        Course.Capture when PoisonDrill.Bottle && Exercises.Chef.HeldObject == PoisonDrill.Bottle =>
            PoisonDrill.Bottle.UsesLeftVar.Value > 0
                ? (Copy.Prompt("poison.hold", _poison, PoisonGuard.Seconds), Copy["poison.cancel"])
                : (Copy.Prompt("poison.done", _use), Room.Lessons["retry"]),
        Course.Capture when PoisonDrill.Bottle && !Exercises.Chef.IsHoldingItem && PoisonDrill.Bottle.UsesLeftVar.Value > 0 =>
            (Copy.Prompt("poison.pick", _use), _goal),
        Course.Capture => Exercises.Chef.HeldRat ? (Copy.Prompt("capture.cage", _use), Copy["capture.assist-cage"]) :
            (_goal, Copy["capture.assist-grab"]),
        Course.Sudoku => (_goal, Copy["sudoku.finish"]),
        Course.Tarot => TarotLesson(),
        Course.Listening when Room.GamblerLesson => GamblerLesson(),
#if RATLAB_TEST_ROOM
        Course.Listening when Room.MoleLesson && Exercises.Chef.IsControlled => ChefDrills.ShepherdLesson(_use, _sprint),
#endif
        Course.Listening when hunters => HunterLesson(),
        Course.Listening when Session.Style == ChefStyle.Scarecrow && !Exercises.Chef.IsControlled =>
            (Copy[Sentry.Held(Exercises.Mice[0]) ? "warden.held" : "warden.dodge"], Copy["warden.return"]),
        Course.Listening when Session.Style == ChefStyle.Scarecrow && Sentry.Holding => WardenLesson(),
        Course.Listening when LocalView.Cloaked(Exercises.Chef) => (_goal, Copy.Prompt("chef.reveal", _use)),
        Course.Listening when CageMove.Remaining(Exercises.Chef.OwnerClientId) > 0 => (_goal, Copy["chef.moved"]),
        Course.Listening when Exercises.Chef.PossibleInteractables.Exists(action => action is CageDoorInteractable) &&
            LocalView.CanMoveCage(Exercises.Chef) =>
            (_goal, Copy.Prompt("chef.move", _use)),
        Course.Listening when Session.Style == ChefStyle.Cloak => (_goal, Copy["hub.chef-cloak"]),
        Course.Listening when Session.Style == ChefStyle.Scarecrow => WardenLesson(),
        Course.Listening => (_goal, Exercises.Moving ? Copy["echo.stop"] : Copy["echo.run"]),
        Course.Cloak => (_goal, CloakHint()),
        Course.Swap => (_goal, Exercises.SwapScene switch
        {
            1 => Copy["hub.to-chef"],
            2 => Copy["hub.to-cage"],
            _ => Copy["hub.random"]
        }),
        Course.RescueRelay => (Exercises.Relay.Traded && !Exercises.Relay.Finished ?
            Exercises.Door.IsOpenVar.Value ? Copy["relay.clear"] : Copy.Prompt("relay.open", _use) : _goal, Exercises.RelayText),
        Course.TwinOvens => (_goal, TwinOvens.Text),
        Course.PrepCounter => (_goal, !PrepCounter.Root ? Copy["counter.missing"] :
            Exercises.CounterMouse ? Copy["counter.rat"] : Copy["counter.chef"]),
        Course.Layout when PhoneRelay.Active => PhoneRelay.Completed
            ? (Copy["phone.done"], Copy["phone.retry"])
            : (Copy.Prompt("phone.goal", _use), PhoneRelay.Hint),
#if !RATLAB_TEST_ROOM
        Course.Layout when VariantLesson.Active => VariantLesson.Lesson(_map, _use),
        Course.DrunkRun => (DrunkRun.Goal, DrunkRun.Hint),
        Course.VaultSnack => VaultLesson(),
        Course.Ring when RingRun.Completed => (Copy["ring.done"], Copy["ring.once"]),
        Course.Ring when RingRun.Carrying => (Copy["ring.home"], Copy["ring.pipe"]),
        Course.Ring => (Copy[RingRun.Dropped ? "ring.recover" : RingRun.Site == 10 ? "ring.bar" : "ring.kitchen"],
            Exercises.Mice[0].HeldObject ? Copy["ring.drop"] : _goal),
        Course.Toilets => Exercises.ToiletLesson,
        Course.Branch => BranchLab.Lesson,
        Course.Tubes => TubeLab.Lesson,
        Course.Doors => DoorLesson.Lesson,
        Course.Remix => RemixLab.Lesson,
#endif
        Course.Layout => (_goal, Exercises.Station),
        Course.Struggle => Exercises.StruggleLesson(_taunt),
        Course.Escort => Exercises.EscortLesson,
        Course.Traps => Exercises.TrapLesson,
        Course.LockTrap => LockTrapLesson(),
        Course.Computer => ComputerLesson(),
        Course.Annex => AnnexLab.Lesson,
        Course.ClosingTime => (_goal, Exercises.ChallengeText),
        Course.Flight => (_goal, Movement.Climbing ? Copy.Prompt("flight.climb", _jump) : Copy.Prompt("flight.glide", _jump)),
        Course.Spirit => SpiritLesson(),
        Course.PuppetAlly or Course.PuppetCorpse or Course.PuppetProp => PuppetLesson(course),
        Course.Wildcard => WildcardLesson(),
        Course.Wisp => WispLesson.Lesson,
        Course.Thunder => (_goal, Copy["thunder.switch"]),
        Course.Dodge => (_goal, Copy["dodge.second"]),
        _ => (_goal, "")
    };

    private static string Controls(Course course, bool hunters) => course switch
    {
        Course.Tarot => Copy["tarot.pick"] +
            (Exercises.CanStageTarot ? "    " + Copy[Exercises.TarotPartnerNear ? "tarot.away" : "tarot.near"] : "") +
            (Exercises.CanStageTarotCage ? "    " + Copy[Exercises.TarotCaged ? "tarot.out" : "tarot.in"] : ""),
        Course.Listening when Room.GamblerLesson => !Exercises.CanStageGamble ? Copy["controls.style"] :
            Copy[Exercises.Chef.IsHoldingItem ? "gambler.drop" : "gambler.stage"],
        Course.Listening => hunters || !Exercises.Chef.IsControlled ? Copy["controls.style"] : Copy["controls.cage"],
        Course.Wisp => Copy[WispLesson.Preview ? "hub.wisp-play" : "hub.wisp-view"],
        Course.Spirit when Exercises.CanPracticeDeath => Copy["spirit.die"],
#if RATLAB_TEST_ROOM
        Course.Sprint => Exercises.CanCoverTrickster ? TestHub.Copy["bowl"] : null,
#else
        Course.Sprint => TrickLesson.Controls,
        Course.DrunkRun => DrunkRun.Controls,
        Course.Ring => Copy["ring.controls"] + "    " + Copy.Prompt("ring.book", _map),
        Course.Branch => Copy.Prompt(BranchLab.ShowMap ? "controls.hide-map" : "controls.show-map", _map),
        Course.Toilets when BonusOvens.CanDrop => Copy["controls.toilet"],
        Course.Layout when VariantLesson.Active => null,
#endif
        Course.Layout when PhoneRelay.Active => PhoneRelay.Completed ? null : Copy.Prompt("phone.controls", _map),
        Course.Layout => Copy["hub.tour"],
        Course.Struggle => Copy["controls.chef"],
        Course.Escort => Copy["controls.rat"],
        Course.Traps => Copy["controls.role"],
        Course.LockTrap when Exercises.Chef.IsControlled => Copy["controls.locktrap-rat"],
        Course.LockTrap => Copy[Exercises.Door.IsTimingVar.Value ? "controls.locktrap-stop" : "controls.locktrap-chef"],
        Course.Computer => Copy["controls.keyboard"],
        Course.PuppetProp => Copy["controls.prop"],
        _ when TrainingRules.PuppetCourse(course) && Exercises.UsingPuppetItem => null,
        _ when TrainingRules.PuppetCourse(course) => PuppetPracticeView.ThirdPerson ?
            Copy["controls.first"] : Copy["controls.third"],
        _ when TrainingRules.KitchenCourse(course) => Copy["controls.counter"],
        _ => null
    };

#if !RATLAB_TEST_ROOM
    private static (string Goal, string Hint) VaultLesson()
    {
        if (VaultSnack.Completed)
            return (Copy["vault.done"], "");
        if (VaultSnack.Exhausted)
            return (Copy["vault.empty"], Copy["vault.retry"]);
        if (VaultSnack.InNest)
            return (Copy["vault.eat"], Copy.Prompt("vault.hold", _eat));
        if (VaultSnack.Carrying)
            return (Copy["vault.home"], Copy["vault.wait"]);
        if (VaultSnack.WrongCheese)
            return (Copy["vault.wrong"], Copy.Prompt("vault.drop", _use));
        if (!VaultSnack.Opened)
            return (Copy["vault.office"], Copy.Prompt("vault.book", _use));
        return (Copy["vault.enter"], Copy.Prompt("vault.take", _use));
    }
#endif

    private static (string Goal, string Hint) BowlLesson()
    {
        var rat = Exercises.Mice[0];
        string goal = Copy.Prompt("sprint.bowl", _taunt);
        if (LocalView.TryGetState(rat, out var state) && state.Wait > 0)
            goal = state.BoostUntil > rat.NetworkManager.ServerTime.Time ? Copy["sprint.move"] :
                NativeHud.Text.Format("meter.cooldown", Mathf.CeilToInt(state.Wait));
        return (goal, Copy.Prompt("sprint.leave", _use));
    }

    private static (string Goal, string Hint) LockTrapLesson()
    {
        var text = Room.Lessons;
        if (Exercises.Door.IsOpenVar.Value)
            return (text["locktrap.open"], Copy["relay.clear"]);
        var trap = Exercises.PracticeTrap;
        if (!trap)
            return (text["trap.missing"], text["retry"]);
        var chef = Exercises.Chef;
        if (chef.IsControlled)
        {
            if (LockTrap.Mounted)
                return LockTrap.Armed
                    ? (text["locktrap.armed"], text["locktrap.choice"])
                    : (text["locktrap.spent"], text["locktrap.rescue"]);
            if (chef.HeldObject != trap.Pickup)
                return (text["locktrap.hold"], text["trap.retry"]);
            return (text.Prompt("locktrap.place", PlaceKey), text["locktrap.preview"]);
        }
        if (LockTrap.Armed)
        {
            var action = Exercises.Door.IsTimingVar.Value
                ? text.Prompt("locktrap.cancel", UseKey, PlaceKey)
                : text.Prompt("locktrap.remove", PlaceKey);
            return (action, text.Prompt("locktrap.risk", UseKey, LockTrap.TripPoint));
        }
        if (LockTrap.Mounted && Exercises.Mice[0].RatStateVar.Value == RatController.RatState.Stunned)
            return (text["locktrap.hit"], text.Prompt("locktrap.awake", UseKey));
        return (text.Prompt("locktrap.unlock", UseKey), text[LockTrap.Mounted ? "locktrap.spent" : "locktrap.empty"]);
    }

    private static (string Goal, string Hint) ComputerLesson()
    {
        var pc = Exercises.PracticeComputer;
        if (!pc)
            return (Copy["computer.missing"], Copy["computer.retry"]);
        if (pc.IsCompleted)
            return (Copy["computer.done"], Copy["computer.again"]);
        if (!pc.IsBeingHackedVar.Value)
            return (Copy.Prompt("computer.wake", _use), Copy["computer.first"]);
        // 鼠眼看向数字键时显示器上半截会出画，直接复用原生屏幕的题面与输入。
        string entry = pc.InputText.text;
        if (string.IsNullOrEmpty(entry))
            entry = "_";
        else if (entry.Length > 7)
            entry = "…" + entry.Substring(entry.Length - 6);
        return (Copy.Format("computer.entry", pc.PuzzleText.text, entry), Copy.Prompt("computer.type", _use));
    }

    private static string FighterHeldHint(in Frame frame) =>
        frame.Wait > 0 || frame.EscapeLock > 0 ? Copy.Prompt("fighter.tug", _taunt) :
        Copy.Prompt("fighter.escape", _taunt, Fighter.EscapePresses);

    private static (string Goal, string Hint) FighterLesson()
    {
        var rat = Exercises.Mice[0];
        var frame = Jobs.State(rat);
        if (rat.IsHeldByChef)
            return (FighterHeldHint(frame), Copy["hub.drop"]);
        return (frame.BoostUntil > rat.NetworkManager.ServerTime.Time ? Copy.Prompt("fighter.sprint", _sprint) :
            frame.Wait > 0 ? Copy["fighter.cooldown"] : Copy.Prompt("fighter.burst", _taunt), Copy["hub.catch"]);
    }

    private static (string Goal, string Hint) WardenLesson()
    {
        var chef = Exercises.Chef;
        if (Sentry.Holding && !Recall.Pending(chef.NetworkObjectId))
            return (chef.IsHoldingItem ? Copy.Prompt("chef.drop", _use) : Copy.Prompt("warden.take", _use),
                Copy[Sentry.Held(Exercises.Mice[0]) ? "warden.peek" : "warden.release"]);
        string goal = Recall.Pending(chef.NetworkObjectId) ? Copy["warden.returning"] :
            chef.IsHoldingItem ? Copy.Prompt("chef.drop", _use) :
            FieldEffects.DecoyFor(chef.NetworkObjectId) ? Copy.Prompt("warden.recall", _sprint) :
            Jobs.State(chef).Wait > 0 ? Copy["warden.wait"] : Copy.Prompt("warden.send", _sprint);
        return (goal, Copy["warden.controls"]);
    }

    internal static string JumpGoal(ChefController chef, string sprint) =>
        chef.GetCurrentInteractable() ? NativeHud.Text["blocked.busy"] :
        Copy.Prompt("mole.jump", sprint);

    internal static string ShepherdHeldHint(ChefController chef)
    {
        if (chef.HeldRat && chef.HeldRat == Shepherd.Recruit)
            return Copy["mole.play"];
        return Copy[Exercises.Mole && !Exercises.MoleDown ? "mole.active" : "mole.awake"];
    }

    private static (string Goal, string Hint) HunterLesson()
    {
        var chef = Exercises.Chef;
        if (Session.Style == ChefStyle.Hunter)
        {
            var frame = Jobs.State(chef);
            bool hunting = frame.HuntUntil > chef.NetworkManager.ServerTime.Time;
            if (!chef.IsControlled)
                return (hunting ? Copy["hunter.flee"] : Copy["hunter.over"],
                    Copy.Format("hunter.retry", Exercises.CageCount));
            string goal = chef.IsHoldingItem ? Copy.Prompt("chef.drop", _use) :
                hunting && Hunt.Analyzed ? Copy["hunter.trail"] :
                hunting && Hunt.CanAnalyze ? Copy.Prompt("hunter.analyze", _use) :
                hunting ? Copy["hunter.near"] :
                frame.Wait > 0 ? Copy.Format("hunter.wait", Mathf.CeilToInt(frame.Wait)) : Copy.Prompt("hunter.start", _sprint);
            return (goal, Copy.Format("hunter.targets", Exercises.CageCount));
        }
        var mole = Exercises.Mole;
        if (!mole || chef.IsControlled)
        {
            if (Shepherd.CanRecruitHeld(chef))
                return (Copy.Prompt("mole.recruit", _sprint), Copy[Exercises.MoleDown ? "mole.inherit" : "mole.play"]);
            if (Shepherd.CanJump(chef))
                return (JumpGoal(chef, _sprint), Copy["mole.chef"]);
            if (chef.IsHoldingItem)
                return (Copy.Prompt("chef.drop", _use), ShepherdHeldHint(chef));
            if (!mole)
                return (Copy["mole.pick"], Copy["mole.awake"]);
            if (Exercises.MoleDown)
                return (NativeHud.Text["shepherd.down"], Copy["mole.dead"]);
            return (Copy.Prompt("mole.follow", _sprint), Copy["mole.chef"]);
        }
        if (!RatStatus.CanLocate(mole))
            return (Copy["mole.unavailable"], Copy["mole.controls"]);
        bool cooling = LocalView.TryGetState(mole, out var state) && state.Wait > 0;
        bool hungry = !Shepherd.CanFundReport(mole);
        var item = mole.HeldObject;
        string hint = mole.HungerAmountVar.Value < 1f && item && item.TryGetComponent<RatEatable>(out var food) && food.FoodAmount > 0
            ? Copy.Prompt("mole.eat", _eat)
            : Copy[item ? "mole.controls" : "mole.rat"];
        return (cooling ? Copy["mole.cooldown"] : hungry ? MoleRole.Text["mole.hungry"] :
            Copy.Prompt("mole.report", _taunt), hint);
    }

    private static (string Goal, string Hint) GamblerLesson()
    {
        var chef = Exercises.Chef;
        if (!chef.IsControlled)
            return (Copy["gambler.chef"], "");
        if (chef.IsHoldingItem)
            return (Copy.Prompt("chef.drop", _use), Room.Lessons["gambler.restage"]);
        if (LocalView.TryGetState(chef, out var state) && state.Wait > 0)
            return (NativeHud.Text.Format("meter.cooldown", Mathf.CeilToInt(state.Wait)), Room.Lessons["gambler.reset"]);
        if (!Gamble.CanUse(chef))
            return (NativeHud.Text[chef.GetCurrentInteractable() ? "blocked.busy" : "blocked.unavailable"], "");
        return (_goal, Room.Lessons["gambler.peek"]);
    }

    private static (string Goal, string Hint) TarotLesson()
    {
        var rat = Exercises.Mice[0];
        if (rat.RatStateVar.Value == RatController.RatState.Dead)
            return AfterlifeLesson();
        string hint = Exercises.SelectedTarot switch
        {
            TarotCard.HangedMan => Copy["tarot.cage"],
            TarotCard.Hierophant when Exercises.Door.IsOpenVar.Value => Copy["tarot.opened"],
            TarotCard.Hierophant when Exercises.CageCount == 0 => Copy["tarot.empty"],
            TarotCard.Hierophant => Copy["tarot.open"],
            TarotCard.Angel => Copy["tarot.angel"],
            TarotCard.World => Copy.Prompt("tarot.tasks", _map),
            _ => Room.Lessons["tarot.aim"]
        };
        bool unavailable = Exercises.SelectedTarot == TarotCard.Angel ||
            Exercises.SelectedTarot == TarotCard.Hierophant && !Exercises.Door.IsOpenVar.Value && Exercises.CageCount == 0;
        return (unavailable ? Copy["tarot.unavailable"] : TarotAction(rat), hint);
    }

    private static string TarotAction(RatController rat)
    {
        if (LocalView.TryGetState(rat, out var state) && state.Wait > 0)
            return NativeHud.Text.Format("meter.cooldown", Mathf.CeilToInt(state.Wait));
        if (rat.HeldObject)
            return NativeHud.Text["blocked.hands-hint"];
        if (rat.GetCurrentInteractable())
            return NativeHud.Text["blocked.busy"];
        // G 只改变起点。玩家走开或转身后，以技能实际选中的鼠为准。
        var target = Tarot.Aim(rat);
        return target ? Room.Lessons.Prompt(target == rat ? "tarot.self" : "tarot.ally", _taunt) :
            NativeHud.Text["blocked.unavailable"];
    }

    private static (string Goal, string Hint) PuppetLesson(Course course)
    {
        var held = Exercises.Chef.HeldRat;
        bool corpse = course == Course.PuppetCorpse;
        if (held)
            return (held == Exercises.Mice[0] ? Copy["puppet.caught"] :
                corpse ? Copy["puppet.took-corpse"] : Copy["puppet.took-ally"], Copy["puppet.drop"]);
        if (Room.PropLesson || Exercises.UsingPuppetItem || Exercises.Chef.HeldObject)
            return PropLesson();
        if (!corpse && Puppet.IsActor(Exercises.Mice[0]) && Puppet.Shell &&
            Puppet.Shell.RatStateVar.Value == RatController.RatState.Stunned)
            return (Copy["puppet.carry"], Copy.Prompt("puppet.put-down", _taunt));
        if (Puppet.Active)
            return (Copy["puppet.grab"], Copy.Prompt("puppet.reveal", _taunt));
        if (LocalView.TryGetState(Exercises.Mice[0], out var frame) && frame.Wait > 0)
            return (Copy["puppet.released"], Copy["puppet.again"]);
        if (!corpse && Exercises.Mice[1].RatStateVar.Value == RatController.RatState.Stunned)
            return (Copy.Prompt("puppet.stunned", _taunt), Copy["puppet.no-heal"]);
        return corpse ? (Copy.Prompt("puppet.corpse", _taunt), Copy["puppet.expect-corpse"]) :
            (Copy.Prompt("puppet.ally", _taunt), Copy["puppet.expect-ally"]);
    }

    private static (string Goal, string Hint) PropLesson()
    {
        var rat = Exercises.Mice[0];
        var text = Room.Lessons;
        var held = Exercises.Chef.HeldObject;
        if (held)
        {
            string taken = !held.GetComponent<RatEnterable>() ? "prop.taken" :
                Puppet.IsActor(rat) ? "prop.lifted-paired" : "prop.lifted";
            return (text[taken], Copy["puppet.drop"]);
        }
        if (Puppet.IsPropActor(rat))
            return (text.Prompt("prop.worn", _taunt), text.Format("prop.grab", Balance.PuppetBoostSeconds));
        if (rat.EnteredObject)
            return (text.Format("prop.lift", Balance.PuppetBoostSeconds), text.Prompt("prop.leave", _use));
        if (rat.HeldObject)
            return (text["hands.empty"], text["retry"]);
        if (!Exercises.PracticeProp || !Exercises.PracticeProp.IsSpawned)
            return (text["prop.missing"], text["retry"]);
        if (Exercises.PracticeBowl)
            return (text.Prompt("prop.enter", _use), text.Format("prop.bowl-boost", Balance.PuppetBoostSeconds));
        if (LocalView.TryGetState(rat, out var frame) && frame.Wait > 0)
            return (Copy["puppet.released"], text["prop.cooldown"]);
        return (text.Prompt("prop.wear", _taunt), text["prop.blocked"]);
    }

    private static string CloakHint() => Jobs.State(Exercises.Chef).Cloak switch
    {
        CloakPhase.Entering => Copy["cloak.enter"],
        CloakPhase.Hidden => Copy.Prompt("cloak.hidden", _taunt),
        CloakPhase.Leaving => Copy["cloak.leave"],
        _ => Copy["hub.cloak"]
    };

    private static (string Goal, string Hint) SpiritLesson()
    {
        if (Projection.Active)
            return (Copy.Prompt("spirit.item", _use), SpiritHint());
        if (Exercises.Mice[0].RatStateVar.Value == RatController.RatState.Dead)
            return AfterlifeLesson();
        return (_goal, SpiritHint());
    }

    private static (string Goal, string Hint) AfterlifeLesson()
    {
        if (GameManager.instance.GetControlledPlayerController() is not GhostController ghost ||
            !LocalView.TryGetActorFrame(ghost, out var frame))
            return (Copy["spirit.wait"], "");
        if (frame.Job == Job.Tarot && Room.Afterlife)
            return frame.Wait > 0 ? (NativeHud.Text.Format("meter.cooldown", Mathf.CeilToInt(frame.Wait)), "") :
                (Copy.Prompt("tarot.last", _taunt), Copy.Format("tarot.odds", TarotOdds.Default[TarotCard.Angel]));
        if (Projection.CanReturnAfterDeath(ghost))
            return (Projection.VesselFor(ghost) ? Copy.Prompt("spirit.revive", _taunt) : Copy["spirit.find"],
                Copy["spirit.other"]);
        return Room.Current == Course.Spirit ? (Copy["spirit.spent"], Room.Lessons["retry"]) :
            (Copy["tarot.dead"], Room.Current == Course.Tarot ? Copy["tarot.reset"] : Room.Lessons["retry"]);
    }

    private static string SpiritHint() => Projection.Active
        ? Projection.VesselFor(Projection.Spirit) ? Copy.Prompt("spirit.claim", _taunt) : Copy.Prompt("spirit.return", _taunt)
        : Exercises.Mice[0].IsInCage() ? Copy["spirit.caged"] : Copy["spirit.body"];

    private static (string Goal, string Hint) WildcardLesson()
    {
        var rat = Exercises.Mice[0];
        if (!Projection.Active && rat.RatStateVar.Value == RatController.RatState.Dead)
            return AfterlifeLesson();
        var state = Jobs.State(rat);
        string goal = Projection.Active ? Copy["wildcard.projecting"] :
            Copy.Format("wildcard.skill", state.Job == Job.None ? Copy["wildcard.gap"] : Words.JobName(state.Job));
        if (rat.IsHeldByChef && state.Job == Job.Fighter)
            return (goal, FighterHeldHint(state) + " · " + Copy["hub.drop"]);
        if (rat.IsHeldByChef)
            return (goal, state.Job == Job.Magician && state.Wait == 0 ?
                Copy.Prompt("wildcard.swap", _taunt) : Copy.Prompt("wildcard.struggle", _taunt));
        if (Exercises.Chef.HeldObject || state.Job == Job.Puppeteer && Exercises.UsingPuppetItem)
            return PropLesson();
        if (state.Job == Job.None)
            return (goal, Copy["wildcard.wait"]);
        if (Projection.Active)
            return (goal, SpiritHint());
        if (RatStatus.CageBlocks(rat, state.Job))
            return (goal, Copy["wildcard.caged"]);
        if (state.Job == Job.Wisp)
            return (goal, WispLesson.MoveHint);
        if (state.Job == Job.Tarot)
            return (goal, TarotAction(rat));
        if (Exercises.Chef.HeldRat)
            return (goal, Copy.Prompt("wildcard.use", _taunt));
        return (goal, state.Job switch
        {
            Job.Glider => Copy.Prompt("wildcard.glider", _jump),
            Job.Scout => Copy.Prompt("wildcard.scout", _taunt),
            Job.Fighter => Copy.Prompt("wildcard.fighter", _taunt),
            Job.Shaman => Copy.Prompt("wildcard.shaman", _taunt),
            Job.Magician => Copy.Prompt("wildcard.magician", _taunt),
            Job.Medium => Copy.Prompt("wildcard.medium", _taunt),
            Job.Puppeteer when !Puppet.Active && state.Wait > 0 => Copy["wildcard.call"],
            Job.Puppeteer => Puppet.Active ? Copy["wildcard.grab"] : Copy.Prompt("wildcard.disguise", _taunt),
            Job.Trickster => Copy.Prompt("wildcard.trickster", _taunt),
            _ => Copy["wildcard.wait"]
        });
    }
}
