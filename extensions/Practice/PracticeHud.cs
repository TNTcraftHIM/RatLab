using RatLab.Advanced;
using RatLab.API;
using TMPro;
using UnityEngine;

namespace RatLab.Practice;

internal static class PracticeHud
{
    internal static readonly TextTable Copy = new(typeof(PracticeHud), "practice");
    private static readonly string[] Titles = System.Array.ConvertAll(System.Enum.GetNames(typeof(Course)),
        name => "course." + name.ToLowerInvariant());
    private const string Keys = TrainingRules.Shortcuts;
    // 旧入口只列有快捷键的课程。新课从练习菜单进入，不占用键位。
    private static readonly TextMeshProUGUI[] Items = new TextMeshProUGUI[Keys.Length];
    private static RectTransform _root, _menu, _banner;
    private static TextMeshProUGUI _title, _instruction, _hint, _buttons;
    private static TextMeshProUGUI _coveredTodo;
    private static TextMeshProUGUI _restaurant;
    private static string _restaurantLanguage;
    private static int _restaurantRound;
    private static string _taunt, _sprint, _jump, _use, _eat, _map;
    internal static string UseKey => _use;
    internal static string SprintKey => _sprint;
    internal static string PlaceKey => _eat;
    internal static string JumpKey => _jump;
    internal static bool MenuVisible => _menu && _menu.gameObject.activeSelf;
    internal static bool Hidden { get; set; }
    private static bool CatalogMode => !Room.LegacyChecks;
    private static bool _pad;
    private static float _nextBindings, _changed;
    private static Course _previous;
    private static ChefTrial _previousTrial;
    private static int _previousRound;
    private static string _language, _titleText, _goal;
    internal static bool Preview;

    internal static string CourseTitle(Course course)
    {
        string key = Titles[(int)course - 1];
        return course == Course.ClosingTime ? Copy.Format(key, ClosingTime.Seconds) : Copy[key];
    }

    // 练习快捷键固定用键盘。切设备、切语言立即重取原版按键名，原设备改键仍按原间隔检查。
    private static bool RefreshBindings(bool force)
    {
        bool pad = InputController.instance.CurrentSchemeIsController;
        if (!force && pad == _pad && Time.unscaledTime < _nextBindings)
            return false;
        _pad = pad;
        _nextBindings = Time.unscaledTime + .2f;
        var keys = (HudArt.Binding("Taunt"), HudArt.Binding("Sprint"), HudArt.Binding("Jump"),
            HudArt.Binding("Interact_Use"), HudArt.Binding("Interact_RMB"), HudArt.Binding("ShowTodo"));
        if (keys == (_taunt, _sprint, _jump, _use, _eat, _map))
            return false;
        (_taunt, _sprint, _jump, _use, _eat, _map) = keys;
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
        Course.Listening => Copy.Prompt("goal.listening", _sprint),
        Course.ClosingTime => Copy["goal.closingtime"],
        Course.Dodge => Copy["goal.dodge"],
        Course.Flight => Copy.Prompt("goal.flight", _jump),
        Course.Spirit => Copy.Prompt("goal.spirit", _taunt, _use),
        Course.Thunder => Copy.Prompt("goal.thunder", _taunt),
        Course.Layout => Copy["goal.layout"],
        Course.Ring => Copy.Prompt("ring.pick", _use),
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

        if (CatalogMode)
        {
            _instruction = Line(_instruction, "Goal", -50, 600, 36, 26, Color.white);
            _hint = Line(_hint, "Action", -86, 600, 32, 22, HudArt.Gold);
            _buttons = Line(_buttons, "Controls", -118, 600, 30, 20, Color.white);
        }
        else
        {
            _instruction = Line(_instruction, "Goal", -61, 684, 48, 30, Color.white);
            _hint = Line(_hint, "Action", -109, 668, 40, 24, HudArt.Gold);
            _buttons = Line(_buttons, "Controls", -151, 668, 36, 22, Color.white);
        }
    }

    private static void Build(GameScreen screen)
    {
        _root = HudArt.Rect(screen.transform, "Room practice", HudArt.Left, 24, -24, 600, 180);
        int width = CatalogMode ? 300 : 340;
        int height = CatalogMode ? 50 : 60;
        _banner = HudArt.Rect(_root, "Course", HudArt.Left, 0, 0, width, height);
        _banner.localRotation = Quaternion.Euler(0, 0, 1.8f);
        HudArt.Ribbon(screen, _banner, HudArt.Gold);
        _title = HudArt.SingleLine(HudArt.Rect(_banner, "Title", HudArt.Mid, 0, 0, width - 25, height - 4),
            CatalogMode ? 26 : 30, 15, HudArt.Ink, TextAlignmentOptions.Center);
        BuildPrompts();
        _previous = 0;
        _language = TextTable.Language;
        if (CatalogMode)
            return;

        // 两栏按课程快捷键排序，给下方体力条和技能提示留空。
        int rows = (Items.Length + 1) / 2;
        const int pitch = 34;
        _menu = HudArt.Rect(_root, "Courses", HudArt.Left, 0, -204, 566, 30 + pitch * rows);
        _menu.localRotation = Quaternion.Euler(0, 0, 1f);
        HudArt.Ribbon(screen, _menu, HudArt.Milk);
        for (int i = 0; i < Items.Length; i++)
        {
            var label = HudArt.Rect(_menu, "Course " + (i + 1), HudArt.Left,
                26 + i / rows * 270, -14 - i % rows * pitch, 252, pitch);
            Items[i] = HudArt.SingleLine(label, 26, 15, HudArt.Ink);
        }
    }

    public static void Hide()
    {
        if (Room.Trial == ChefTrial.Orders)
            OrdersLab.Hide();
        HudArt.Visible(_root, false);
        HudArt.Visible(_restaurant, false);
        CoverTodo(null);
    }

    // 完整餐厅保留原版任务清单，快捷键放在上方中央，打开任务书时让位。
    internal static void DrawRestaurant()
    {
        if (!_restaurant || _restaurantLanguage != TextTable.Language || _restaurantRound != Round.Id)
        {
            HudArt.DestroyOwned(_restaurant);
            var screen = GameCanvas.instance.GetScreen<GameScreen>();
            var rect = HudArt.Rect(screen.transform, "Restaurant keys", HudArt.Top, 0, -16, 590, 32);
            _restaurant = HudArt.SingleLine(rect, 21, 15, Color.white, TextAlignmentOptions.Center, outlined: true);
            _restaurantLanguage = TextTable.Language;
            _restaurantRound = Round.Id;
            HudArt.Set(_restaurant, PracticeCatalog.Copy.Format("map.controls", PracticeCatalog.Current?.Title));
        }
        HudArt.Visible(_restaurant, !InputController.instance.GetShowTodo());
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

    private static string KeyName(int index) => Keys[index] switch
    {
        ';' => Copy["key.semicolon"],
        '\'' => Copy["key.quote"],
        ',' => Copy["key.comma"],
        '.' => Copy["key.period"],
        '`' => Copy["key.backquote"],
        var key => key.ToString()
    };

    private static void RefreshText(GameScreen screen, Course course)
    {
        var language = TextTable.Language;
        bool translated = _language != language;
        bool switched = _previous != course || _previousTrial != Room.Trial || CatalogMode && _previousRound != Round.Id;
        bool rebound = RefreshBindings(translated || _previous == 0);
        if (translated)
        {
            _language = language;
            var source = screen.SprintBar.GetComponentInChildren<TextMeshProUGUI>(true);
            HudArt.ApplyFont(_title, source, false);
            if (Room.LegacyChecks)
                foreach (var item in Items)
                    HudArt.ApplyFont(item, source, false);
            BuildPrompts();
        }
        if (translated || switched || rebound)
            _goal = Goal(course);
        if (!translated && !switched)
            return;
        if (switched)
        {
            _previous = course;
            _previousTrial = Room.Trial;
            _previousRound = Round.Id;
            _changed = Time.unscaledTime;
        }
        if (CatalogMode)
        {
            _titleText = PracticeCatalog.Current?.Title ?? CourseTitle(course);
            return;
        }
        for (int i = 0; i < Items.Length; i++)
        {
            var item = (Course)(i + 1);
            string name = CourseTitle(item);
            string key = KeyName(i);
            HudArt.Set(Items[i], $"{key}     {name}");
            Items[i].color = item == course && Room.Trial == ChefTrial.None ? new Color32(180, 54, 22, 255) : HudArt.Ink;
            if (item == course)
                _titleText = $"[ {key} ]     {name}";
        }
    }

    private static string Title(Course course) => course switch
    {
        Course.Branch when CatalogMode && BranchLab.Plan.LayoutName.Length > 0 => _titleText,
        Course.Branch => BranchLab.Plan.LayoutName.Length > 0 ? Copy["branch.drawing"] :
            Copy.Format("branch.generated", BranchLab.Plan.Seed),
        Course.Listening when CatalogMode && Session.Style == ChefStyle.Scarecrow && !Exercises.Chef.IsControlled =>
            Copy["hub.warden-rat"],
        Course.Listening => (CatalogMode ? "" : "[ 6 ]     ") + (Session.Style == ChefStyle.Hunter && !Exercises.Chef.IsControlled ?
            Copy["hunter.rat-view"] : Session.Style == ChefStyle.Shepherd && Exercises.Mole && Exercises.Mole.IsControlled ?
            Words.JobName(Job.Mole) : NativeHud.StyleName(Session.Style)),
        Course.Wisp when WispLesson.Rescuing => Copy["hub.wisp-revive"],
        Course.Layout when PhoneRelay.Active => PracticeCatalog.Copy["title.phone-relay"],
        _ when CatalogMode => _titleText,
        _ when Room.Dive => Copy["trial.dive"],
        Course.Sprint => Room.Trial switch
        {
            ChefTrial.Exile => Copy["trial.exile"],
            ChefTrial.Portals => Copy["trial.portals"],
            ChefTrial.Duel => Copy["trial.duel"],
            ChefTrial.Orders => Copy["trial.orders"],
            _ => TrickLesson.Title
        },
        Course.Layout when VariantLesson.Active => VariantLesson.Title,
        Course.Remix => RemixLab.Title,
        Course.Annex => AnnexLab.Title,
        Course.Wisp => CourseTitle(course),
        _ => _titleText
    };

    public static void Draw(Course course, bool menu)
    {
        var screen = GameCanvas.instance.GetScreen<GameScreen>();
        if (!_root)
            Build(screen);
        // 练习提示让位给原版任务单和被傀儡师带走时的观战提示。
        if (InputController.instance.GetShowTodo() || PuppetView.Watching(Puppet.Shell))
        {
            Hide();
            return;
        }
        CoverTodo(screen.TodoText);
        HudArt.Visible(_root, true);
        if (Room.LegacyChecks)
            HudArt.Visible(_menu, menu || Preview);
        RefreshText(screen, course);
        _banner.localScale = Vector3.one * (1f + .08f * Mathf.Sin(Mathf.Clamp01((Time.unscaledTime - _changed) * 4f) * Mathf.PI));
        HudArt.Set(_title, Title(course));
        // 收起左上教学时仍保留换课、重练和记单题面。技能条由 Room 单独绘制。
        if (Room.Trial == ChefTrial.Orders)
            OrdersLab.Draw();
        string controls = Copy[CatalogMode ? "hub.controls" : "controls.common"];
        if (CatalogMode)
        {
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
        }
        var (goal, hint, extra) = Room.Trial switch
        {
            ChefTrial.Exile => (ExileLab.Goal, ExileLab.Hint, ExileLab.Controls),
            ChefTrial.Portals => (PortalLab.Goal, PortalLab.Hint, PortalControls()),
            ChefTrial.Duel => (DuelLab.Goal, DuelLab.Hint, DuelLab.Controls),
            ChefTrial.Orders => (OrdersLab.Goal, OrdersLab.Hint, OrdersLab.Controls),
            _ when Room.Dive => FlightPitchCourse.Lesson(_jump),
            _ => CourseText(course)
        };
        HudArt.Set(_instruction, goal);
        HudArt.Set(_hint, Room.LegacyChecks && course == Course.Branch ? hint + "    " + Copy["branch.load"] : hint);
        HudArt.Set(_buttons, string.IsNullOrEmpty(extra) ? controls : controls + "      " + extra);
    }

    private static string PortalControls()
    {
        if (!PortalLab.Active)
            return null;
        return Exercises.Mice[0].HeldObject ? Copy["hub.portal-other"] : PortalLab.Controls;
    }

    private static (string Goal, string Hint, string Extra) CourseText(Course course)
    {
        bool hunters = TrainingRules.HunterCourse(course, Session.Style);
        var (goal, hint) = Lesson(course, hunters);
        return (goal, hint, Controls(course, hunters));
    }

    private static (string Goal, string Hint) Lesson(Course course, bool hunters) => course switch
    {
        Course.Sprint when TrickLesson.Experimental => TrickLesson.Lesson(_taunt),
        Course.Sprint => (_goal, Copy.Prompt("sprint.speed", _sprint)),
        Course.Escape => FighterLesson(),
        Course.Rescue => (_goal, Copy.Prompt("rescue.cage", _use)),
        Course.Capture => Exercises.Chef.HeldRat ? (Copy.Prompt("capture.cage", _use), Copy["capture.assist-cage"]) :
            (_goal, Copy["capture.assist-grab"]),
        Course.Sudoku => (_goal, Copy["sudoku.finish"]),
        Course.Listening when hunters => HunterLesson(),
        Course.Listening when Session.Style == ChefStyle.Scarecrow && !Exercises.Chef.IsControlled =>
            (Copy["warden.dodge"], Copy["warden.return"]),
        Course.Listening when LocalView.Cloaked(Exercises.Chef) => (_goal, Copy.Prompt("chef.reveal", _use)),
        Course.Listening when CageMove.Remaining(Exercises.Chef.OwnerClientId) > 0 => (_goal, Copy["chef.moved"]),
        Course.Listening when Exercises.Chef.PossibleInteractables.Exists(action => action is CageDoorInteractable) &&
            LocalView.CanMoveCage(Exercises.Chef) =>
            (_goal, Copy.Prompt("chef.move", _use)),
        Course.Listening when Session.Style == ChefStyle.Cloak => (_goal, Copy[CatalogMode ? "hub.chef-cloak" : "chef.cloak"]),
        Course.Listening when Session.Style == ChefStyle.Scarecrow => WardenLesson(),
        Course.Listening => (_goal, Exercises.Moving ? Copy["echo.stop"] : Copy["echo.run"]),
        Course.Cloak => (_goal, CloakHint()),
        Course.Swap => (_goal, Exercises.SwapScene switch
        {
            1 => Copy[CatalogMode ? "hub.to-chef" : "swap.to-chef"],
            2 => Copy[CatalogMode ? "hub.to-cage" : "swap.to-cage"],
            _ => Copy[CatalogMode ? "hub.random" : "swap.random"]
        }),
        Course.RescueRelay => (Exercises.Relay.Traded && !Exercises.Relay.Finished ?
            Exercises.Door.IsOpenVar.Value ? Copy["relay.clear"] : Copy.Prompt("relay.open", _use) : _goal, Exercises.RelayText),
        Course.TwinOvens => (_goal, TwinOvens.Text),
        Course.PrepCounter => (_goal, !PrepCounter.Root ? Copy["counter.missing"] :
            Exercises.CounterMouse ? Copy["counter.rat"] : Copy["counter.chef"]),
        Course.Layout when PhoneRelay.Active => PhoneRelay.Completed
            ? (Copy["phone.done"], Copy["phone.retry"])
            : (Copy.Prompt("phone.goal", _use), PhoneRelay.Hint),
        Course.Layout when VariantLesson.Active => VariantLesson.Lesson(_map, _use),
        Course.Layout => (_goal, Exercises.Station),
        Course.Ring when RingRun.Completed => (Copy["ring.done"], Copy["ring.once"]),
        Course.Ring when Exercises.Mice[0].HeldObject is IGameGoalObject { GameGoal: GameGoal.StealRing } =>
            (Copy["ring.home"], Copy["ring.pipe"]),
        Course.Ring => (Copy[RingRun.Site == 10 ? "ring.bar" : "ring.kitchen"],
            Exercises.Mice[0].HeldObject ? Copy["ring.drop"] : _goal),
        Course.Struggle => Exercises.StruggleLesson(_taunt),
        Course.Escort => Exercises.EscortLesson,
        Course.Traps => Exercises.TrapLesson,
        Course.LockTrap => LockTrapLesson(),
        Course.Computer => ComputerLesson(),
        Course.Toilets => Exercises.ToiletLesson,
        Course.Branch => BranchLab.Lesson,
        Course.Tubes => TubeLab.Lesson,
        Course.Doors => DoorLesson.Lesson,
        Course.Annex => AnnexLab.Lesson,
        Course.Remix => RemixLab.Lesson,
        Course.ClosingTime => (_goal, Exercises.ChallengeText),
        Course.Flight => (_goal, Movement.Climbing ? Copy.Prompt("flight.climb", _jump) : Copy.Prompt("flight.glide", _jump)),
        Course.Spirit => (Projection.Active ? Copy.Prompt("spirit.item", _use) : _goal, SpiritHint()),
        Course.PuppetAlly or Course.PuppetCorpse => PuppetLesson(course),
        Course.Wildcard => WildcardLesson(),
        Course.Wisp => WispLesson.Lesson,
        Course.Thunder => (_goal, Copy["thunder.switch"]),
        Course.Dodge => (_goal, Copy["dodge.second"]),
        _ => (_goal, "")
    };

    private static string Controls(Course course, bool hunters) => course switch
    {
        Course.Listening => hunters || !Exercises.Chef.IsControlled ? Copy["controls.style"] : Copy["controls.cage"],
        Course.Wisp => Copy[WispLesson.Preview ? "hub.wisp-play" : "hub.wisp-view"],
        Course.Sprint when CatalogMode && TrickLesson.Mode == TrickMode.MirrorSwap => Copy["hub.burst"],
        Course.Sprint => TrickLesson.Controls,
        Course.Layout when PhoneRelay.Active => PhoneRelay.Completed ? null : Copy.Prompt("phone.controls", _map),
        Course.Layout when CatalogMode => Copy["hub.tour"],
        Course.Layout => VariantLesson.Active ? Copy["controls.tour"] : Copy["controls.variants"],
        Course.Ring => Copy["ring.controls"] + "    " + Copy.Prompt("ring.book", _map),
        Course.Branch => Copy.Prompt(BranchLab.ShowMap ? "controls.hide-map" : "controls.show-map", _map),
        Course.Struggle => Copy["controls.chef"],
        Course.Escort => Copy["controls.rat"],
        Course.Traps => Copy["controls.role"],
        Course.LockTrap when Exercises.Chef.IsControlled => Copy["controls.locktrap-rat"],
        Course.LockTrap => Copy[Exercises.Door.IsTimingVar.Value ? "controls.locktrap-stop" : "controls.locktrap-chef"],
        Course.Toilets when BonusOvens.CanDrop => Copy["controls.toilet"],
        Course.Computer => Copy["controls.keyboard"],
        _ when TrainingRules.PuppetCourse(course) => PuppetPracticeView.ThirdPerson ?
            Copy["controls.first"] : Copy["controls.third"],
        _ when TrainingRules.KitchenCourse(course) => Copy["controls.counter"],
        _ => null
    };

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

    private static (string Goal, string Hint) FighterLesson()
    {
        var rat = Exercises.Mice[0];
        var frame = Jobs.State(rat);
        if (rat.IsHeldByChef)
            return (frame.Wait > 0 || frame.EscapeLock > 0 ? Copy.Prompt("fighter.tug", _taunt) :
                Copy.Prompt("fighter.escape", _taunt, Struggle.Required), Copy[CatalogMode ? "hub.drop" : "fighter.drop"]);
        return (frame.BoostUntil > rat.NetworkManager.ServerTime.Time ? Copy.Prompt("fighter.sprint", _sprint) :
            frame.Wait > 0 ? Copy["fighter.cooldown"] : Copy.Prompt("fighter.burst", _taunt), Copy[CatalogMode ? "hub.catch" : "fighter.catch"]);
    }

    private static (string Goal, string Hint) WardenLesson()
    {
        var chef = Exercises.Chef;
        string goal = Recall.Pending(chef.NetworkObjectId) ? Copy["warden.returning"] :
            chef.IsHoldingItem ? Copy.Prompt("chef.drop", _use) :
            FieldEffects.DecoyFor(chef.NetworkObjectId) ? Copy.Prompt("warden.recall", _sprint) :
            Jobs.State(chef).Wait > 0 ? Copy["warden.wait"] : Copy.Prompt("warden.send", _sprint);
        return (goal, Copy["warden.controls"]);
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
        var held = chef.HeldRat;
        if (!Exercises.Mole)
        {
            bool ready = held && !held.IsStunnedOrDead();
            return ready ? (Copy.Prompt("mole.recruit", _sprint), Copy["mole.play"]) :
                (Copy["mole.pick"], Copy["mole.awake"]);
        }
        if (Exercises.MoleDown)
        {
            bool ready = held && !held.IsStunnedOrDead() && held != Exercises.Mole && Shepherd.CanRecruit;
            return (ready ? Copy.Prompt("mole.recruit", _sprint) : Copy["mole.dead"], Copy["mole.inherit"]);
        }
        if (!Exercises.Mole.IsControlled)
            return (Shepherd.CanJump(chef) ? Copy.Prompt("mole.jump", _sprint) : Copy["mole.follow"], Copy["mole.chef"]);
        bool cooling = LocalView.TryGetState(Exercises.Mole, out var state) && state.Wait > 0;
        return (cooling ? Copy["mole.cooldown"] : Copy.Prompt("mole.report", _taunt),
            Exercises.Mole.HeldObject ? Copy.Prompt("mole.eat", _eat, Shepherd.MealReduction) : Copy["mole.rat"]);
    }

    private static (string Goal, string Hint) PuppetLesson(Course course)
    {
        var held = Exercises.Chef.HeldRat;
        bool corpse = course == Course.PuppetCorpse;
        if (held)
            return (held == Exercises.Mice[0] ? Copy["puppet.caught"] :
                corpse ? Copy["puppet.took-corpse"] : Copy["puppet.took-ally"], Copy["puppet.drop"]);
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

    private static string CloakHint() => Jobs.State(Exercises.Chef).Cloak switch
    {
        CloakPhase.Entering => Copy["cloak.enter"],
        CloakPhase.Hidden => Copy.Prompt("cloak.hidden", _taunt),
        CloakPhase.Leaving => Copy["cloak.leave"],
        _ => Copy[CatalogMode ? "hub.cloak" : "cloak.start"]
    };

    private static string SpiritHint() => Projection.Active
        ? Projection.VesselFor(Projection.Spirit) ? Copy.Prompt("spirit.claim", _taunt) : Copy.Prompt("spirit.return", _taunt)
        : Exercises.Mice[0].IsInCage() ? Copy["spirit.caged"] : Copy["spirit.body"];

    private static (string Goal, string Hint) WildcardLesson()
    {
        var rat = Exercises.Mice[0];
        var state = Jobs.State(rat);
        string goal = Projection.Active ? Copy["wildcard.projecting"] :
            Copy.Format("wildcard.skill", state.Job == Job.None ? Copy["wildcard.gap"] : Words.JobName(state.Job));
        if (rat.IsHeldByChef)
            return (goal, state.Job == Job.Magician && state.Wait == 0 ?
                Copy.Prompt("wildcard.swap", _taunt) : Copy.Prompt("wildcard.struggle", _taunt));
        if (state.Job == Job.None)
            return (goal, Copy["wildcard.wait"]);
        if (Projection.Active)
            return (goal, SpiritHint());
        if (RatStatus.CageBlocks(rat, state.Job))
            return (goal, Copy["wildcard.caged"]);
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
