using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Bootstrap;
using RatLab.Advanced;
using RatLab.API;
using RatLab.Rooms;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace RatLab.Practice;

// 只由显式自检启动。选项和重来均从菜单进入，不直接切换课程或写任务进度。
internal static partial class TestRoomChecks
{
    private const string Night = "rooms.furniture-layout";
    private const string RandomMap = "rooms.random-reorder";

    // 相邻的相同入口表示按 R 重来。所有路线都从默认页开始，结束时切回鼠职。
    private static (string Name, string[] Entries) Route()
    {
        const string prefix = "-ratlab-test-room-check-";
        string option = Environment.GetCommandLineArgs().SingleOrDefault(arg => arg.StartsWith(prefix, StringComparison.Ordinal));
        var routes = new (string Name, string[] Entries)[]
        {
            ("Core", new[] { "escape", "laser", "laser", "hunter", "hunter", "computer", "pool.paper", "pool.paper",
                "pool.flour", "pool.flour", "pool.napkins", "pool.napkins",
                Night, Night, "reorder-back", Night, "reorder-storm", "reorder-storm", "sprint" }),
            ("Rats", new[] { "escape", "sprint", "puppetally", "wisp", "spirit", "swap", "tarot",
                "thunder", "thunder", "rescue", "rescue", "flight", "flight", "wildcard", "sprint" }),
            ("Chefs", new[] { "exiler", "exiler", "listen", "warden", "cloak-chef", "hunter",
                "gambler", "shepherd", "shepherd", "sabotage", "sabotage", "capture", "capture", "sprint" }),
            ("Tasks", new[] { "twinovens", "twinovens", "toilets", "toilets",
                "original-opensafe", "original-playtape", "original-clogtoiletmale", "sprint" }),
            ("Maps", new[] { "tour-original", "reorder-openkitchen", RandomMap, "reorder-closing",
                "reorder-anomaly", "reorder-mirror", "reorder-flooded", "reorder-flooded", "reorder-unfinished",
                "reorder-storm", "annex-stock", "pantry", "screen-west", "screen-east", "screen-east", "sprint" })
        };
        foreach (var route in routes)
            if (option == (route.Name == "Core" ? null : prefix + route.Name.ToLowerInvariant()))
                return route;
        if (option != prefix + "sweep")
            throw new ArgumentException("Unknown Test Room check " + option);

        // 按菜单顺序补测其余入口。课程增删或移进专项路线时无需再改一份清单。
        var covered = new HashSet<string>(routes.SelectMany(route => route.Entries));
        var missing = new List<string>();
        for (int group = 0; group < TestCatalog.GroupCount; group++)
            for (int i = 0; i < TestCatalog.Count(group); i++)
            {
                string id = TestCatalog.Id(group, i);
                if (!covered.Contains(id))
                    missing.Add(id);
            }
        missing.Add("sprint");
        return ("Sweep", missing.ToArray());
    }

    internal static void Require(bool ok, string step)
    {
        if (!ok)
            throw new InvalidOperationException(step);
        Debug.Log("TEST ROOM PASS " + step);
    }

    private static bool LocalOnlyRoom()
    {
        var net = GameManager.instance.NetworkManagerReal;
        return Isolation.LocalProfile && net.IsHost && net.ConnectedClientsIds.Count == 1 &&
            net.NetworkConfig.NetworkTransport is LocalOnly;
    }

    private static Dictionary<string, (int Group, int Index)> Catalog(out Dictionary<string, byte> fixedMaps)
    {
        var entries = new Dictionary<string, (int Group, int Index)>();
        for (int group = 0; group < TestCatalog.GroupCount; group++)
        {
            Require(TestCatalog.Count(group) > 0 && !string.IsNullOrWhiteSpace(TestCatalog.GroupTitle(group)),
                $"category {group} has playable options");
            for (int i = 0; i < TestCatalog.Count(group); i++)
            {
                string id = TestCatalog.Id(group, i);
                if (string.IsNullOrWhiteSpace(TestCatalog.Title(group, i)) || string.IsNullOrWhiteSpace(TestCatalog.Hint(group, i)) ||
                    string.IsNullOrWhiteSpace(TestCatalog.Action(group, i)))
                    throw new InvalidOperationException($"Missing title, hint or action for {id}");
                entries.Add(id, (group, i));
            }
        }
        foreach (var map in ShortcutRoute.ManualMaps)
        {
            var (group, index) = TestCatalog.Map(map.Room);
            Require(TestCatalog.Title(group, index) == AnnexNames.Words[map.Title], $"map {map.Room} title");
        }
        var draw = TestCatalog.Map(ShortcutRoute.FirstReorder);
        Require(entries[Night] == draw && TestCatalog.Count(draw.Group) == ShortcutRoute.ManualMaps.Length + 2 &&
            entries["tour-original"].Group == draw.Group && entries[RandomMap].Group == draw.Group,
            "original restaurant, manual maps and random reorder");
        // 抽签的菜单项和实际加载的布局不同。按正式编号逐一找出可直达的入口，含保留的旧房号。
        fixedMaps = new Dictionary<string, byte>();
        int layouts = entries["reorder-back"].Group, variants = 0;
        for (int code = 1; code <= byte.MaxValue; code++)
        {
            if (ShortcutRoute.ReorderLayout(code) == 0)
                continue;
            int room = ShortcutRoute.Room(code);
            bool variant = ShortcutRoute.IsFurniture(code);
            var row = room == ShortcutRoute.FirstReorder ? entries["reorder-back"] : TestCatalog.Map(room);
            string id = TestCatalog.Id(row.Group, row.Index);
            Require(row.Group == (variant ? layouts : draw.Group) && id.StartsWith("reorder-", StringComparison.Ordinal),
                $"direct map entry {id} for room {room}");
            fixedMaps.Add(id, (byte)code);
            if (variant)
                variants++;
        }
        Require(layouts != draw.Group && TestCatalog.Map(ReorderLab.OpenKitchen) == entries["reorder-openkitchen"] &&
            TestCatalog.Map(ReorderLab.ClosingTime) == entries["reorder-closing"] &&
            entries["reorder-openkitchen"].Group == layouts && entries["reorder-closing"].Group == layouts &&
            TestCatalog.Count(layouts) == variants + ShortcutRoute.Rooms + 2 &&
            fixedMaps.Count == ShortcutRoute.ManualMaps.Length - 1 + variants,
            $"{ShortcutRoute.ManualMaps.Length} map choices, {variants} individual setups, {fixedMaps.Count} layouts");
        Require(entries["laser"] == (1, 0) && !entries.ContainsKey("duel"), "chef menu starts with the restaurant laser");
        int originals = entries["computer"].Group;
        Require(OriginalTaskChecks.CheckCatalog() && TestCatalog.Count(originals) == OriginalTasks.Goals.Length &&
            OriginalTasks.Goals.All(goal => entries[OriginalTasks.Id(goal)].Group == originals), "all stock goals have menu entries");
        return entries;
    }

    private static bool Staged(string id) => id switch
    {
        "sprint" => Exercises.Mice[0].IsControlled && Exercises.CurrentJob == Job.Trickster && !NativeReorder.Active,
        "escape" => Exercises.Mice[0].IsControlled && Exercises.CurrentJob == Job.Fighter,
        "laser" => RoomChecks.TestLaserReady(),
        "hunter" => Exercises.Chef.IsControlled && Jobs.State(Exercises.Chef).Style == ChefStyle.Hunter,
        "computer" => OriginalTaskChecks.Ready(GameGoal.HackComputer),
        "original-opensafe" => OriginalTaskChecks.Ready(GameGoal.OpenSafe),
        "original-playtape" => OriginalTaskChecks.Ready(GameGoal.PlayTape),
        "original-clogtoiletmale" => OriginalTaskChecks.Ready(GameGoal.ClogToiletMale),
        "pool.paper" => Exercises.Mice[0].IsControlled && PaperTask.Open && PaperTask.Status == 0 &&
            ServiceTask.Status(ServiceTask.Paper) == 0,
        "pool.flour" => FlourTask.Status == 0 && FlourTask.Last is null,
        "pool.napkins" => NapkinTask.Status == 0 && NapkinTask.Last is null,
        "reorder-storm" => NativeReorder.WithStormCycle && GameObject.Find(NativeStormCycle.RootName),
        Night => NativeReorder.Active && NativeReorder.Layout == ReorderLab.ActiveLayout,
        "reorder-back" => NativeReorder.Active && NativeReorder.Layout == ShortcutRoute.ReorderLayout(ShortcutRoute.Encode(ShortcutRoute.FirstReorder)),
        _ => false
    };

    private static IEnumerable<object> CheckScene(string suite, string id, bool retry, bool returning)
    {
        if (suite == "Core" || returning || id.StartsWith("original-", StringComparison.Ordinal))
        {
            Require(Staged(id), $"scene ready {id}");
            return Array.Empty<object>();
        }
        return (suite, id) switch
        {
            ("Rats", _) => CheckRat(id, retry),
            ("Chefs", "exiler") => CheckExiler(retry),
            ("Chefs", "listen" or "warden" or "cloak-chef" or "hunter" or "gambler") => CheckChefStyle(id),
            ("Chefs", "shepherd") => CheckShepherd(retry),
            ("Chefs", "sabotage") => CheckSabotage(retry),
            ("Chefs", "capture") => CheckCapture(retry),
            ("Tasks", "twinovens" or "toilets") => CheckTask(id, retry),
            ("Maps", "annex-stock" or "pantry" or "screen-west" or "screen-east") => CheckAnnex(id, retry),
            ("Maps", _) => CheckMap(id, retry),
            _ => throw new InvalidOperationException($"No check for {suite} / {id}")
        };
    }

    private static bool VisibleText(string path, string expected)
    {
        var pause = GameCanvas.instance.GetScreen<PauseScreen>();
        var label = pause.transform.Find("Test Room/Sheet/" + path)?.GetComponent<TextMeshProUGUI>();
        return label && label.isActiveAndEnabled && !label.isTextTruncated && !label.isTextOverflowing &&
            label.text == expected;
    }

    private static bool VisibleButton(string path, string title)
    {
        var sheet = GameCanvas.instance.GetScreen<PauseScreen>().transform.Find("Test Room/Sheet");
        var button = sheet ? sheet.Find(path)?.GetComponent<CustomButton>() : null;
        return button && button.isActiveAndEnabled && button.ButtonEnabled && VisibleText(path + "/Title", title);
    }

    private static IEnumerable<object> Browse(int total)
    {
        int round = Round.Id, seen = 0;
        PracticeHub.KeyDown(Key.RightArrow);
        PracticeHub.KeyDown(Key.DownArrow);
        TestHub.Hover(1);
        Require(TestHub.Index == 3 && !TestHub.PointerActive, "stationary pointer leaves the keyboard selection alone");
        PracticeHub.KeyDown(Key.UpArrow);
        PracticeHub.KeyDown(Key.LeftArrow);
        Require(TestHub.Index == 0, "two-column navigation returns to the first rat");
        for (int group = 0; group < TestCatalog.GroupCount; group++)
        {
            if (group != 0)
                PracticeHub.KeyDown(Key.PageDown);
            yield return null;
            int count = TestCatalog.Count(group);
            Require(TestHub.Group == group && VisibleButton("Group" + group, TestCatalog.GroupTitle(group)) &&
                VisibleText($"Group{group}/Count", count.ToString()), $"category {group} shows {count} entries");
            for (int i = 0; i < count; i++)
            {
                if (!VisibleButton("Items/Item" + i, TestCatalog.Title(group, i)))
                    throw new InvalidOperationException("Missing or clipped menu item " + TestCatalog.Id(group, i));
                seen++;
            }
        }
        PracticeHub.KeyDown(Key.PageDown);
        yield return null;
        Require(seen == total && TestHub.Group == 0 && TestHub.Index == 0 && Round.Id == round && Time.timeScale == 0 &&
            VisibleText("Current", TestCatalog.Title(0, 0)), $"browsing all {total} items keeps the current rat paused");
    }

    private static bool PaperPrompt(RatController rat, PaperDispenser rack) =>
        rat.CanControlCharacter() && LayoutDrills.Selected(rat, rack) &&
        GameCanvas.instance.GetScreen<GameScreen>().InteractElements.Any(row => row && row.isActiveAndEnabled &&
            row.Enable && row.InteractText.isActiveAndEnabled && row.InteractText.text == rack.GetText(rat) &&
            row.ControlText.text == InputController.instance.GetActionDisplayString(rack.InteractionKey));

    private static IEnumerator Steps()
    {
        var route = Route();
        Debug.Log("TEST ROOM CHECK GROUP " + route.Name);
        yield return null;
        var entries = Catalog(out var fixedMaps);
        var sweepGoals = route.Name == "Sweep" ? OriginalTasks.Goals.ToDictionary(OriginalTasks.Id) : null;
        Require(LocalOnlyRoom() && Room.Silent && Chainloader.PluginInfos.Keys.Where(key =>
            key.StartsWith("ratlab.", StringComparison.OrdinalIgnoreCase)).SequenceEqual(new[] { "ratlab.testroom" }),
            "one isolated local Test Room plugin and no Steam session");
        var pause = GameCanvas.instance.GetScreen<PauseScreen>();
        var menu = pause.transform.Find("Test Room");
        Require(Room.Ready && PracticeHub.Open && Time.timeScale == 0 && menu && menu.gameObject.activeInHierarchy &&
            GameCanvas.instance.CurrentScreen == pause && TestHub.Group == 0 && TestHub.Index == 0 &&
            entries["sprint"] == (0, 0) && TestCatalog.IsCurrent(0, 0) && Staged("sprint"),
            "the new menu opens directly on the first rat");
        if (route.Name == "Core")
            foreach (var wait in Browse(entries.Count))
                yield return wait;

        // 换图沿用 PracticeMapChecks 的 45 秒上限。
        string previous = null;
        byte previousReorder = 0;
        Component previousStation = null;
        Vector3 laserStart = default;
        Dictionary<GunInteractable, int> restaurantAmmo = null;
        for (int step = 0; step < route.Entries.Length; step++)
        {
            string id = route.Entries[step];
            // 首次选欺诈师要试技能，只有末尾切回初始页才只检查复位。
            bool returning = id == "sprint" && step == route.Entries.Length - 1;
            int round = Round.Id;
            var (group, index) = entries[id];
            bool retry = previous == id;
            if (id == "laser" && !retry)
                restaurantAmmo = UnityEngine.Object.FindObjectsByType<GunInteractable>(FindObjectsSortMode.None)
                    .Where(gun => gun.IsSpawned).ToDictionary(gun => gun, gun => gun.BulletCountVar.Value);
            var oldStorm = GameObject.Find(NativeStormCycle.RootName);
            if (retry)
                PracticeHub.KeyDown(Key.R);
            else
            {
                if (!PracticeHub.Open)
                    PracticeHub.KeyDown(Key.H);
                yield return null;
                Require(PracticeHub.Open && Time.timeScale == 0 && Round.Id == round, $"menu before {id}");
                if (previous is Night or RandomMap)
                    Require(TestHub.Playing == entries[previous], $"the menu keeps the draw selected: {previous}");
                string title = TestCatalog.Title(group, index);
                if (id == "reorder-storm" && route.Name != "Sweep")
                {
                    string MapTitle(int room)
                    {
                        var pin = TestCatalog.Map(room);
                        return TestCatalog.Title(pin.Group, pin.Index);
                    }
                    var navigation = InputController.instance.CurrentSchemeIsController ? TestHub.Copy["pad"] :
                        TestHub.Copy.Format("navigation", MapTitle(21), MapTitle(23), title);
                    Require(VisibleText("Navigation", navigation), "map shortcuts in the menu footer");
                    PracticeHub.KeyDown(Key.Digit3);
                }
                else
                {
                    TestHub.ChooseGroup(group);
                    int count = TestCatalog.Count(group);
                    int moves = (index - TestHub.Index + count) % count;
                    for (int i = 0; i < moves; i++)
                        PracticeHub.KeyDown(Key.RightArrow);
                    yield return null;
                    Require(TestHub.Group == group && TestHub.Index == index && VisibleButton("Items/Item" + index, title) &&
                        VisibleText("Preview/Title", title) && VisibleText("Preview/Hint", TestCatalog.Hint(group, index)) &&
                        VisibleText("Preview/Action", TestCatalog.Action(group, index)),
                        $"visible selection {id}");
                    PracticeHub.KeyDown(Key.Enter);
                }
            }
            float end = Time.realtimeSinceStartup + 45f;
            while ((!Room.Ready || Round.Id == round) && Time.realtimeSinceStartup < end)
                yield return null;
            yield return null;
            Require(Room.Ready && Round.Id == round + 1 && LocalOnlyRoom() && !PracticeHub.Open &&
                !PracticeFocus.Blocked && Time.timeScale == 1 && GameCanvas.instance.CurrentScreen is GameScreen &&
                !oldStorm && !previousStation && TestCatalog.IsCurrent(group, index),
                $"{(retry ? "retry" : "enter")} {id} round={round}->{Round.Id}");
            previous = id;
            // Sweep 也要确认每个单练入口实际加载的是对应布局。R 保留原布局，不再抽签。
            byte landed = TestCatalog.ActiveReorder;
            if (fixedMaps.TryGetValue(id, out byte expected))
                Require(landed == expected, $"direct layout {id} code={landed}, expected={expected}");
            if (id is Night or RandomMap)
            {
                // 整图比较归并后的房号，十种摆法都算同一张图。单独抽摆法时比较原始编号。
                static int MapNumber(byte code) => code == 0 ? 0 : ShortcutRoute.NormalizeRoom(ShortcutRoute.Room(code));
                int room = MapNumber(landed);
                bool allowed = id == Night ? ShortcutRoute.IsFurniture(landed) :
                    ShortcutRoute.ManualMaps.Any(map => map.Room == room);
                bool repeated = id == Night ? landed == previousReorder : room == MapNumber(previousReorder);
                Require(allowed && ShortcutRoute.ReorderLayout(landed) == NativeReorder.Layout &&
                    TestCatalog.CurrentTitle == AnnexNames.Words[id] && PracticeCatalog.Current is { } lesson &&
                    fixedMaps.TryGetValue(lesson.Id, out byte fixedCode) && fixedCode == landed &&
                    (retry ? landed == previousReorder : !repeated),
                    $"{id} code={landed}, previous={previousReorder}, retry={retry}");
            }
            if (landed != 0)
                previousReorder = landed;
            if (sweepGoals != null && !returning)
            {
                if (sweepGoals.TryGetValue(id, out var original))
                    Require(OriginalTaskChecks.Ready(original), $"stock goal ready {id}");
                else if (id == "pool.relight")
                {
                    var rat = Exercises.Mice[0];
                    var candle = Relight.Nearest(rat.CharacterController.bounds.center) as CandleInteractable;
                    Require(TestTasks.IsCurrent(ServiceTask.Relight) && Relight.Status == 0 && !Relight.Last &&
                        !rat.HeldObject && candle && candle.IsOnVar.Value && Relight.CanUse(candle, rat) &&
                        TestTasks.Hint.Contains($"0/{Relight.Required}"),
                        "relight starts empty-handed with a lit table candle and the current target");
                }
                continue;
            }
            foreach (var wait in CheckScene(route.Name, id, retry, returning))
                yield return wait;
            if (route.Name == "Rats" && returning)
            {
                Room.Assist(Key.G);
                Require(!TrickLesson.Experimental && Room.Current == Course.Sprint && Round.Id == round + 1,
                    "G cannot switch the Trickster to a retired experiment");
            }
            if (id == "laser")
                Require(restaurantAmmo.TryGetValue(DuelLab.Gun, out int ammo) && ammo == DuelGun.OriginalAmmo &&
                    DuelLab.Gun.BulletCountVar.Value == ammo, "equipping the restaurant gun preserves its original ammunition");
            if (id == "laser" && !retry)
            {
                laserStart = Exercises.Chef.CharacterController.transform.position;
                foreach (var wait in RoomChecks.TestLaserChallenge())
                    yield return wait;
                Require(TestCatalog.IsCurrent(group, index), "laser stays selected after returning from the duel");
            }
            if (id == "laser" && retry)
                Require(LayoutDrills.Flat(Exercises.Chef.CharacterController.transform.position - laserStart).magnitude < .1f,
                    "R returns the armed chef to the restaurant start");
            if (id is "pool.flour" or "pool.napkins")
            {
                // 从本局已揭晓的任务找实物。重来或换场时，上个场景的目标必须已销毁。
                var goal = id == "pool.flour" ? ServiceTask.Flour : ServiceTask.Napkins;
                var rat = Exercises.Mice[0];
                var station = ServiceTask.FindNearest(goal, rat.CharacterController.bounds.center);
                bool found = goal == ServiceTask.Flour
                    ? station is Collider sack && sack.enabled && sack.name.StartsWith("flour_sack", StringComparison.Ordinal)
                    : station is CandleInteractable candle && candle.IsOnVar.Value ||
                      station is PickUpInteractable lighter && lighter.ItemId == "lighter";
                int required = goal == ServiceTask.Flour ? FlourTask.Required : NapkinTask.Required;
                if (goal == ServiceTask.Flour)
                {
                    int sacks = Enumerable.Range(0, TaskAmounts.Hardest).Count(i => FlourTask.Sack(i));
                    Require(required == Math.Min(GameDifficultySettings.Current.ToiletClogAmount, sacks),
                        "the flour target follows the stock difficulty and available sacks");
                }
                string progress = $"0/{required}";
                Require(rat.IsControlled && !rat.HeldObject && TestTasks.IsCurrent(goal) && ServiceTask.Revealed(goal) &&
                    ServiceTask.Status(goal) == 0 && TestTasks.Hint.Contains(progress) && found,
                    $"{id} fresh task {progress} and live target");
                previousStation = station;
            }
            if (id == "pool.paper" && !retry)
            {
                var rat = Exercises.Mice[0];
                var rack = PaperTask.Nearest() as PaperDispenser;
                Require(rack && PaperTask.CanPull, "the active paper goal has a working dispenser");
                end = Time.realtimeSinceStartup + 5f;
                while (!PaperPrompt(rat, rack) && Time.realtimeSinceStartup < end)
                    yield return null;
                Require(PaperPrompt(rat, rack) && ServiceTask.Status(ServiceTask.Paper) == 0, "paper prompt at the starting position");
                rack.CompleteInstantInteraction(rat);
                yield return new WaitForSecondsRealtime(PaperTaskRules.Interval);
                var balls = UnityEngine.Object.FindObjectsByType<PickUpInteractable>(FindObjectsSortMode.None)
                    .Where(ToiletSupply.IsDispensed).ToArray();
                Require(PaperTask.Last == rat && PaperTask.Status == 1 && ServiceTask.Status(ServiceTask.Paper) == 1,
                    "one pull advances the active paper task exactly once");
                Require(balls.Length == 1 && balls[0].IsSpawned && balls[0].isActiveAndEnabled &&
                    balls[0].HoldableByRat && balls[0].ItemId == "paper" && balls[0].GetComponent<Cloggable>(),
                    "one pull supplies a real paper ball the rat can carry");
                previousStation = balls[0];
            }
        }
        if (sweepGoals != null)
            Debug.Log($"TEST ROOM SWEEP entries={route.Entries.Length - 1} catalog={entries.Count}");
    }

    internal static Key SprintKey => RatKey("Sprint");

    internal static IEnumerator Run()
    {
        var steps = Steps();
        string failure = null;
        void Observe(string text, string stack, LogType type)
        {
            if (type is LogType.Exception or LogType.Error or LogType.Assert)
                failure ??= text;
        }
        Application.logMessageReceived += Observe;
        try
        {
            while (failure == null)
            {
                try
                {
                    if (!steps.MoveNext())
                        break;
                }
                catch (Exception error)
                {
                    failure = error.ToString();
                    break;
                }
                yield return steps.Current;
            }
        }
        finally
        {
            Application.logMessageReceived -= Observe;
            (steps as IDisposable)?.Dispose();
        }
        if (failure != null)
            Debug.LogError("TEST ROOM FAIL " + failure);
        int failures = failure == null ? 0 : 1;
        Debug.Log($"TEST ROOM CHECKS COMPLETE failures={failures}");
        Application.Quit(failures);
    }
}

internal static partial class RoomChecks
{
    // 跟鼠职一样用本机实际绑定。按下、保持、松开都经过游戏的 Input System 和 LateUpdate。
    internal static IEnumerable<object> TestSprintTap(Action inspectSight = null)
    {
        var keyboard = Keyboard.current;
        var key = TestRoomChecks.SprintKey;
        var chef = Exercises.Chef;
        string ring = Jobs.State(chef).Style switch
        {
            ChefStyle.Exile => "RatLab · 放逐预览",
            ChefStyle.Gambler => "RatLab · 赌徒预览",
            _ => null
        };
        bool aimed = ring != null || inspectSight != null;
        TestRoomChecks.Require(!RoleRuntime.View.Aiming && (ring == null || !GameObject.Find(ring)),
            "the chef starts without a held preview");
        try
        {
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(key));
            yield return null;
            TestRoomChecks.Require(keyboard[key].wasPressedThisFrame, "the bound chef skill key was pressed");
            if (aimed)
            {
                // 第一帧创建预览，下一帧再看跟随准星的落点。
                yield return null;
                yield return null;
                TestRoomChecks.Require(keyboard[key].isPressed && RoleRuntime.View.Aiming && Jobs.State(chef).Wait == 0 &&
                    !AimFx.GambleLit(chef) && (ring == null || GameObject.Find(ring)),
                    "holding the skill shows the preview without casting");
                inspectSight?.Invoke();
            }
        }
        finally { InputSystem.QueueStateEvent(keyboard, new KeyboardState()); }
        yield return null;
        TestRoomChecks.Require(keyboard[key].wasReleasedThisFrame, "the bound chef skill key was released");
        yield return null;
        TestRoomChecks.Require(!RoleRuntime.View.Aiming && (ring == null || !GameObject.Find(ring)),
            "releasing the skill removes its preview");
    }

    internal static bool TestLaserReady()
    {
        var chef = Exercises.Chef;
        var gun = DuelLab.Gun;
        return GameManager.instance.CurrentLevel.Id == LevelId.Restaurant && LaserDrill.Aiming && LaserDrill.Target &&
            !DuelLab.Running && !DuelLab.Stunned && !DuelStage.Root && !DuelMark.Lit && chef.IsControlled &&
            Jobs.State(chef) is { Style: ChefStyle.Gunslinger, Wait: 0, GunRecallUntil: 0 } &&
            gun && RatLab.Advanced.DuelGun.Held(chef) == gun && Gunslinger.HasNumbers &&
            DuelLab.Ammo == 0 && gun.BulletCountVar.Value == DuelGun.OriginalAmmo;
    }

    internal static IEnumerable<object> TestLaserChallenge()
    {
        var chef = Exercises.Chef;
        var rat = LaserDrill.Target;
        var gun = DuelLab.Gun;
        var pickup = chef.HeldObject;
        int original = DuelGun.OriginalAmmo;
        int rounds = Gunslinger.Rounds;
        bool Armed(int temporary) => DuelLab.Gun == gun && RatLab.Advanced.DuelGun.Held(chef) == gun &&
            gun.BulletCountVar.Value == original && DuelLab.Ammo == temporary;
        var body = chef.CharacterController.bounds;
        var floor = body.center - Vector3.up * body.extents.y;
        // 保留菜单摆好的枪和陪练。第一发平视越过鼠头，第二发瞄准原来那只鼠。
        foreach (bool hit in new[] { false, true })
        {
            var aim = DuelHitbox(rat).bounds.center;
            if (!hit)
                aim.y = chef.CameraPositionTransform.position.y;
            yield return RingStand(floor, aim);
            TestRoomChecks.Require(!MarkLit() && !DuelMark.Lit, "the sight is hidden before the skill key is pressed");
            void InspectSight() => TestRoomChecks.Require(MarkLit() && !DuelMark.Lit && !LaserDrill.Locked &&
                !DuelLab.Running && Armed(0) &&
                MarkPart<MeshRenderer>("_dot").enabled == !hit && Ringed() == (hit ? rat : null),
                $"holding the key previews the gun target without firing, hit={hit}");
            foreach (var wait in TestSprintTap(InspectSight))
                yield return wait;
            TestRoomChecks.Require(DuelMark.Lit && LaserDrill.Locked == hit && !DuelLab.Running && Armed(0),
                $"the shot agrees with the preview before entering, hit={hit}");
            float deadline = Time.realtimeSinceStartup + 2f;
            while ((DuelMark.Lit || hit && !DuelLab.Running) && Time.realtimeSinceStartup < deadline)
                yield return null;
            if (!hit)
                TestRoomChecks.Require(TestLaserReady() && DuelLab.Gun == gun && LaserDrill.Target == rat,
                    "laser miss keeps the same gun, ammunition and ready skill");
        }
        TestRoomChecks.Require(!DuelMark.Lit && DuelLab.Running && DuelLab.Target == rat &&
            DuelStage.Contains(chef.CharacterController.transform.position) &&
            DuelStage.Contains(rat.CharacterController.transform.position) &&
            rounds == 4 && Armed(rounds),
            $"laser hit starts a duel with {rounds} temporary rounds and {original} restaurant rounds");

        // 瞄准厨师前方的空地。只调用原枪交互，不改枪弹量或决斗进度。
        float due = Time.time + DuelLab.Remaining;
        float limit = Time.realtimeSinceStartup + DuelLab.Seconds + 2f;
        Exercises.AimAtPrint(DuelStage.ChefStart + Vector3.forward);
        yield return null;
        TestRoomChecks.Require(gun.CanBeInteractedBy(chef) && Armed(rounds), "the original gun can fire in the arena");
        gun.CompleteInstantInteraction(chef);
        TestRoomChecks.Require(DuelLab.Running && !DuelLab.Won && Armed(rounds - 1),
            "a missed shot spends exactly one temporary round and no restaurant ammunition");
        while (!DuelLab.Finished && Time.realtimeSinceStartup < limit)
        {
            if (!Armed(rounds - 1))
                throw new InvalidOperationException("Gun or ammunition changed before timeout.");
            yield return null;
        }
        TestRoomChecks.Require(DuelLab.Finished && !DuelLab.Won && !DuelLab.Exhausted &&
            DuelLab.Remaining == 0 && Time.time + Time.deltaTime >= due && DuelLab.Stunned && !DuelStage.Root &&
            !chef.CanControlCharacter() && !chef.HeldObject && !pickup.HeldBy && pickup.HoldableByChef &&
            DuelLab.Ammo == 0 && gun.BulletCountVar.Value == original &&
            LayoutDrills.Flat(gun.GetComponent<Rigidbody>().position - DuelLab.Origin).magnitude < 1f &&
            LayoutDrills.Flat(chef.CharacterController.transform.position - DuelLab.Origin).magnitude < .1f &&
            LayoutDrills.Flat(rat.CharacterController.transform.position - DuelLab.RatOrigin).magnitude < .15f,
            "duel timeout returns both players and drops the gun with its original ammunition");
        limit = Time.realtimeSinceStartup + DuelLab.StunSeconds + 1f;
        while (DuelLab.Stunned && Time.realtimeSinceStartup < limit)
            yield return null;
        TestRoomChecks.Require(!DuelLab.Stunned && chef.CanControlCharacter() && !chef.HeldObject && !pickup.HeldBy &&
            pickup.CanBeInteractedBy(chef), "the dropped gun becomes available after the stun");
        pickup.StartInteract(chef);
        yield return null;
        TestRoomChecks.Require(Armed(0) && Jobs.State(chef).GunRecallUntil == 0,
            "normal pickup returns the same gun without granting duel rounds or using recall");
    }
}
