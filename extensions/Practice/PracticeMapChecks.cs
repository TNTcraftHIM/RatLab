using System.Collections;
using System.Linq;
using RatLab.Advanced;
using RatLab.API;
using RatLab.Rooms;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    // 按整厅选课编号排列，与菜单位置和实际布局号分开核对。
    private static readonly (string Id, int Choice)[] HubLayouts =
    {
        ("reorder-back", 1), ("reorder-front", 2), ("reorder-both", 3), ("reorder-four", 4),
        ("reorder-pantry", 5), ("reorder-north", 6), ("reorder-south", 7), ("reorder-tables", 8),
        ("reorder-cross", 9), ("reorder-delivery", 10), ("reorder-circuit", 11), ("reorder-dispatch", 12),
        ("reorder-east-loop", 13), ("reorder-openkitchen", 16), ("reorder-anomaly", 17),
        ("reorder-storm", 18), ("reorder-mirror", 20),
        ("reorder-flooded", 21), ("reorder-closing", 22), ("reorder-unfinished", 23)
    };
    private static readonly string[] HubVariants =
    {
        "reorder-storm", "reorder-mirror", "reorder-flooded", "reorder-closing", "reorder-unfinished"
    };

    // 独立核对菜单里的标题。选课编号与联机手选编号相同，布局编号另查实景。
    private static string HubMapTitle(string id) => id switch
    {
        "reorder-openkitchen" => AnnexNames.Words["rooms.open-kitchen-layout"],
        "reorder-anomaly" => AnnexNames.Words["rooms.gravity-layout"],
        "reorder-storm" => AnnexNames.Words["rooms.storm-layout"],
        "reorder-mirror" => AnnexNames.Words["rooms.mirror-layout"],
        "reorder-flooded" => AnnexNames.Words["rooms.flooded-layout"],
        "reorder-closing" => AnnexNames.Words["rooms.closing-layout"],
        "reorder-unfinished" => AnnexNames.Words["rooms.unfinished-layout"],
        _ => PracticeCatalog.Copy["title." + id]
    };

    private static readonly GameGoal[] CircuitGoals = { ServiceTask.Ovens, ServiceTask.Toilets, ServiceTask.Heist };

    private static IEnumerator HubAwaitLoad(string id, int round)
    {
        float limit = Time.realtimeSinceStartup + 45f;
        bool changing = Room.Changing;
        while (Room.Changing || !Room.Ready || Round.Id == round || !HubPlaying)
        {
            changing |= Room.Changing;
            if (Time.realtimeSinceStartup > limit)
                throw new System.TimeoutException($"Loading {id} from round {round}: changing={Room.Changing}, ready={Room.Ready}, round={Round.Id}");
            yield return null;
        }
        yield return new WaitForSecondsRealtime(.55f);
        Check($"automatic restaurant reload to {id} finishes once", changing && Room.Ready &&
            Round.Id == round + 1 && PracticeCatalog.Current?.Id == id && HubPlaying && !Mouse.current.leftButton.isPressed);
        HubTheme(id);
    }

    // 分开检查前后两块。即使目录和模式号吻合，场景未换、上张图的管道未拆或办公桌未搬也会失败。
    private static void HubFixtures(int choice, GameObject previous)
    {
        int layout = choice switch
        {
            ReorderLab.Delivery => 9,
            ReorderLab.Circuit => 10,
            ReorderLab.Dispatch => 11,
            ReorderLab.East => 12,
            ReorderLab.OpenKitchen => 13,
            ReorderLab.GravityAnomaly => 15,
            ReorderLab.Storm => 17,
            ReorderLab.Mirror => 22,
            ReorderLab.Flooded => 23,
            ReorderLab.ClosingTime => 16,
            ReorderLab.Unfinished => 24,
            _ => choice
        };
        bool pantry = layout is 5 or 10;
        bool north = layout is 6 or 10 or 12;
        var game = GameManager.instance;
        var desk = GameObject.Find("computerTable");
        var table = GameObject.Find("BigTable");
        var pc = Object.FindAnyObjectByType<Computer>();
        int pipes = Object.FindObjectsByType<MeshCollider>(FindObjectsSortMode.None).Count(c => c.name == "RatLab · West pipe");
        bool back = ReorderBack(layout);
        var office = back ? new Vector3(-5.036f, 1.086f, -20.668f) : new Vector3(-6.964f, 1.086f, .668f);
        var dining = ReorderTables(layout).Long;
        var terminal = back ? new Vector3(-5.215f, 1.104f, -20.85f) : new Vector3(-6.785f, 1.104f, .85f);
        Room.Trace($"Hub restaurant {layout} choice={choice} desk={desk?.transform.position:F3} table={table?.transform.position:F3} pc={pc?.transform.position:F3} pipes={pipes}");
        Check($"restaurant lesson {choice} loads layout {layout}", PracticeCatalog.Current?.ReorderChoice == choice &&
            ReorderLab.Choice == choice && NativeReorder.Layout == layout);
        CheckReorderInk(layout);
        Check($"restaurant {layout} rebuilt the real desk, keyboard, table and pipe", !previous && desk && table &&
            pc && pc.IsSpawned && pc.GetComponentsInChildren<NumpadInteractable>().Length == 10 &&
            Vector3.Distance(desk.transform.position, office) < .02f && Vector3.Distance(table.transform.position, dining) < .02f &&
            Vector3.Distance(pc.transform.position, terminal) < .02f && pipes == (back ? 1 : 0));
        if (layout is 4 or 5 && table)
            ReorderCentralDining($"menu round {Round.Id}", table);
        if (layout is 0 or 1 or 8 or 9 && table)
            ReorderFourTables($"menu round {Round.Id}", layout, table);
        Check($"restaurant {layout} has only the requested passages", NativeAnnex.Room == (pantry ? 6 : 0) &&
            NativeNorth.Active == north && NativeReorder.WithPantry == pantry &&
            NativeReorder.WithNorth == north && NativeReorder.WithSouth == (layout == 7) &&
            NativeReorder.WithDispatch == (layout == NativeDispatch.Layout) && NativeReorder.WithEastLoop == (layout == 12) &&
            NativeReorder.WithOpenKitchen == (layout is 13 or 16) && NativeOpenKitchen.Active == (layout is 13 or 16) &&
            NativeReorder.WithGravityAnomaly == (layout == 15) && NativeGravityAnomaly.Active == (layout == 15) &&
            NativeReorder.LongTableMoved == (layout is 2 or 3 or 4 or 5) &&
            NativeReorder.WithFourTables == (layout is 8 or 9) && NativeReorder.BackRoomsSwapped == back &&
            Object.FindObjectsByType<Transform>(FindObjectsSortMode.None).Count(t =>
                t.name == "RatLab · Pantry hatch") == (pantry ? 1 : 0));
        if (pantry)
            PantryFixtures($"menu round {Round.Id}", layout);
        if (north || layout == 0)
            NorthFixtures($"menu round {Round.Id}", layout, Object.FindAnyObjectByType<BookInteractable>(), false);
        if (layout is 0 or 7)
            SouthFixtures($"menu round {Round.Id}", layout);
        if (layout is 0 or NativeDispatch.Layout)
            DispatchFixtures($"menu round {Round.Id}", layout);
        if (layout is 0 or 12)
            EastFixtures($"menu round {Round.Id}", layout);
        if (layout == 13)
            OpenKitchenFixtures();
        if (layout == 15)
            GravityAnomalyFixtures();
        if (layout is 0 or 16 or 17 or 21 or 22 or 23 or 24)
            ManualMapFixtures(layout);
        Check($"restaurant {layout} is isolated with five bodies and no old lesson props",
            Room.Ready && Isolation.LocalProfile && game.CurrentLevel.Id == LevelId.Restaurant &&
            game.InTestModeVar.Value == (layout != 10) && ReorderLab.CircuitActive == (layout == 10) &&
            game.RatCage && game.RatCage.IsSpawned &&
            game.RatControllers.Count == 4 && game.ChefControllers.Count == 1 &&
            game.GetControlledPlayerController() == Exercises.Mice[0] && Exercises.Mice[0].CanControlCharacter() &&
            NativeReorder.Active == (layout != 0) && ReorderLab.Requested == (choice != 0) &&
            Restaurant.Layout == 0 && !TestingBonus && !TestingGoalLock && !NativeRemix.Root && !RoomsGeometry.Root &&
            !PrepCounter.Root && !FlightPitchCourse.Root && !DuelLab.Gun &&
            OrdersLab.Game == null && ExileLab.Game == null && Room.Trial == ChefTrial.None && !Room.Dive);
        var hints = GameCanvas.instance.GetScreen<GameScreen>().GetComponentsInChildren<TMPro.TextMeshProUGUI>()
            .Where(label => label.name == "Restaurant keys" && label.isActiveAndEnabled).ToArray();
        Check($"restaurant {layout} shows only its own controls", layout == 0 ? hints.Length == 0 :
            hints.Length == 1 && !hints[0].isTextTruncated && !hints[0].isTextOverflowing &&
            hints[0].text == PracticeCatalog.Copy.Format("map.controls", PracticeCatalog.Current?.Title));
        if (layout == 10)
            HubFixedBook(CircuitGoals, 0);
        else if (layout > 0)
        {
            var cards = LayoutGoals();
            Check($"restaurant {layout} has one spare card and two revealed goals", cards.Length == game.GoalCountVar.Value + 1 &&
                cards.Distinct().Count() == cards.Length && game.GetCurrentGoals().SequenceEqual(cards.Take(2).Select(i => (GameGoal)i)));
        }
        if (layout == 9)
        {
            var box = Object.FindAnyObjectByType<ElectricalBox>();
            Check($"lesson {choice} starts with the live electric box in the west and a fresh computer in the south",
                box && box.IsSpawned && box.CurrentCableIndexVar.Value == 0 &&
                Vector3.Distance(box.transform.position, new Vector3(-7.051f, 1.747f, -5.901f)) < .02f &&
                pc && !pc.IsBeingHackedVar.Value && !pc.IsCompleted && pc.CurrentPuzzleIndexVar.Value == 0);
            HubFixedBook(choice == ReorderLab.Delivery ? DeliveryGoals : CrossGoals, 0);
        }
    }

    private static void HubFixedBook(GameGoal[] goals, int done)
    {
        var game = GameManager.instance;
        var screen = GameCanvas.instance.GetScreen<GameScreen>();
        var pages = screen.PlanParent.GetComponentsInChildren<PlanElement>(true);
        Check($"{goals[0]} lesson credits {done} goals to the rat", ReorderLab.Scoring && game.GoalCountVar.Value == 3 &&
            game.RestaurantRatingVar.Value == 3 - done && game.ScoreDatas.Count == 1 && !game.ScoreDatas[0].IsChefData &&
            game.ScoreDatas[0].ClientId == Exercises.Mice[0].OwnerClientId &&
            game.ScoreDatas[0].GetValue(ScoreDataField_Rat.GoalsCompleted) == done);
        Check($"{goals[0]} book and short list reveal only the current pair after {done} goals",
            LayoutGoals().SequenceEqual(goals.Select(goal => (int)goal)) &&
            game.GetCurrentGoals().SequenceEqual(goals.Skip(done).Take(2)) &&
            pages.Select(p => p.MyGoal).SequenceEqual(goals) &&
            pages.Take(done).All(p => game.GoalCompleted(p.MyGoal) && p.GoalText.text.Contains("<s>")) &&
            pages.Skip(done).All(p => !game.GoalCompleted(p.MyGoal) && !p.GoalText.text.Contains("<s>")) &&
            pages.Skip(done).Take(2).All(p => p.GoalText.text.Contains(PlanElement.GetGoalText(p.MyGoal)) &&
                screen.TodoText.text.Contains(PlanElement.GetGoalText(p.MyGoal, true, true))) &&
            pages.Skip(done + 2).All(p => p.GoalText.text.Contains("???") &&
                !screen.TodoText.text.Contains(PlanElement.GetGoalText(p.MyGoal, true, true))) &&
            screen.TodoText.text == screen.GetGoalsText() && !screen.TodoText.text.Contains("---MISSING---"));
    }

    // 菜单入口走正常计分。这里只调用原生按键，桌面站位与准星由重排专项另查。
    private static IEnumerator HubCrossComputer(RatController rat)
    {
        var pc = Object.FindAnyObjectByType<Computer>();
        var digits = pc.GetComponentsInChildren<NumpadInteractable>()
            .ToDictionary(k => k.GetComponentInChildren<TMPro.TextMeshPro>().text);
        var enter = pc.GetComponentsInChildren<ComputerSpecialKeyInteractable>()
            .Single(k => k.SpecialKey == ComputerSpecialKey.Submit);
        Check("cross uses the native addition puzzles", digits["0"].CanBeInteractedBy(rat) &&
            enter.CanBeInteractedBy(rat) && pc.Puzzles.Count == GameDifficultySettings.Current.ComputerPuzzleCount &&
            pc.Puzzles.All(p => p.GetText() == $"{p.InputA}+{p.InputB} = ?"));
        digits["0"].StartInteract(rat);
        foreach (var puzzle in pc.Puzzles)
        {
            foreach (char digit in (puzzle.InputA + puzzle.InputB).ToString())
                digits[digit.ToString()].StartInteract(rat);
            enter.StartInteract(rat);
            yield return null;
        }
        yield return Delay(.25f);
        Check("cross credits the controlled rat and locks the completed keyboard", pc.IsCompleted &&
            pc.CompletedBy == rat && !enter.CanBeInteractedBy(rat));
        HubFixedBook(CrossGoals, 1);
    }

    private static IEnumerator HubMapRows(string id, int choice)
    {
        var (group, row, option) = HubFind(id);
        (int restaurantRow, string[] options) = choice switch
        {
            ReorderLab.Circuit => (0, null),
            ReorderLab.Dispatch => (1, null),
            1 => (2, null),
            2 or 8 => (3, new[] { "reorder-front", "reorder-tables" }),
            3 or 4 => (4, new[] { "reorder-both", "reorder-four" }),
            9 or ReorderLab.Delivery => (5, new[] { "reorder-cross", "reorder-delivery" }),
            ReorderLab.East => (6, null),
            ReorderLab.OpenKitchen => (7, null),
            ReorderLab.GravityAnomaly => (8, null),
            >= ReorderLab.Storm and <= ReorderLab.Unfinished => (9, HubVariants),
            5 or 6 or 7 => (-1, new[] { "reorder-pantry", "reorder-north", "reorder-south" }),
            _ => throw new System.ArgumentOutOfRangeException(nameof(choice))
        };
        var copy = PracticeCatalog.Copy;
        string category = restaurantRow < 0 ? "group.rooms" : "group.restaurant";
        Check($"{id} reopens on its own row in {category}", HubFocused(id) &&
            PracticeCatalog.GroupTitle(group) == copy[category] && PracticeHub.Parent == (options == null ? -1 : row) &&
            (restaurantRow < 0 || group == 5 && row == restaurantRow && PracticeCatalog.Count(group) == 10));
        if (choice is ReorderLab.East or ReorderLab.OpenKitchen or ReorderLab.GravityAnomaly)
            Check($"{id} opens directly on restaurant page two", option == 0 &&
                PracticeHub.Page == 1 && PracticeHub.Pages == 2 && HubButton("Previous") && HubButton("Next") &&
                HubButton("Lesson0") && HubButton("Lesson1") && HubButton("Lesson2") && HubButton("Lesson3") && !HubButton("Lesson4"));
        if (options == null)
            yield break;
        bool shown = PracticeHub.Pages == 1 && PracticeHub.Count == options.Length && !HubButton("Lesson" + options.Length);
        for (int i = 0; i < options.Length; i++)
            shown &= HubRow(HubSlot(i), HubMapTitle(options[i]), copy["goal." + options[i]]);
        Check($"{id} shows only the matching restaurant choices in order", shown);
        if (option != options.Length - 1)
            yield break;
        int round = Round.Id;
        yield return HubClick("Back");
        Check($"back from {id} keeps the same restaurant and selected row", HubCursor(group, -1, row) &&
            Round.Id == round && ReorderLab.Choice == choice && HubCaption("Current lesson", HubMapTitle(id)));
        yield return HubKey(Key.Enter);
        Check($"expanding again does not load {options[0]}", HubCursor(group, row, 0) && Round.Id == round &&
            ReorderLab.Choice == choice && HubCaption("Current lesson", HubMapTitle(id)));
    }

    private static IEnumerator PracticeMapChecks()
    {
        var previous = GameObject.Find("computerTable");
        var loan = DuelLab.Gun;
        Check("the hub starts in a stock restaurant with a live range", previous && loan && !NativeReorder.Active);
        foreach (var (id, choice) in HubLayouts)
        {
            yield return HubSelect(id);
            HubFixtures(choice, previous);
            int layout = NativeReorder.Layout;
            Check($"{id} clears the former gun and lesson HUD", !loan && HubLabel("Course/Title") == "");
            HubSnapshot(id);
            previous = GameObject.Find("computerTable");
            int round = Round.Id;
            yield return HubOpen();
            yield return HubMapRows(id, choice);
            Check($"{id} has restart and side controls", PracticeTools.Count == 2 && !HubButton("Tool2") &&
                HubRow("Tool0", PracticeTools.Label(0)) && HubRow("Tool1", PracticeTools.Label(1)));
            yield return HubTool(1);
            var chef = Exercises.Chef;
            Check($"{id} switches to the current chef", chef && chef.IsControlled && chef.CanControlCharacter() &&
                !Exercises.Mice[0].IsControlled && Round.Id == round && GameManager.instance.GetControlledPlayerController() == chef);
            yield return HubKey(Key.V);
            var rat = Exercises.Mice[0];
            Check($"{id} returns to the same rat without reloading", HubPlaying && rat.IsControlled &&
                !chef.IsControlled && rat.CanControlCharacter() && Round.Id == round);
            if (choice == ReorderLab.East)
                yield return NorthBook();
            yield return HubOpen();
            yield return HubClick("Resume");
            InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState(Key.W));
            yield return null;
            bool moved = InputController.instance.GetMove().y > .5f;
            InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState());
            yield return null;
            Check($"{id} restores movement and release", moved && HubPlaying && InputController.instance.GetMove() == Vector2.zero &&
                Round.Id == round && ReorderLab.Choice == choice && NativeReorder.Layout == layout);
            if (choice == 1)
                continue;
            if (choice == 9)
                yield return HubCrossComputer(rat);
            if (choice == 2)
                yield return HubTool(0);
            else
            {
                yield return HubKey(Key.R);
                yield return HubAwaitLoad(id, round);
            }
            HubFixtures(choice, previous);
            previous = GameObject.Find("computerTable");
            if (choice is ReorderLab.Delivery or ReorderLab.Circuit)
            {
                yield return HubSelect("reorder-tables");
                HubFixtures(8, previous);
                var screen = GameCanvas.instance.GetScreen<GameScreen>();
                var pages = screen.PlanParent.GetComponentsInChildren<PlanElement>(true);
                Check($"leaving {id} restores the ordinary practice book and short list",
                    pages.Select(p => (int)p.MyGoal).SequenceEqual(LayoutGoals()) &&
                    pages.All(p => !p.GoalText.text.Contains("???") && !p.GoalText.text.Contains("<s>") &&
                        !CircuitGoals.Contains(p.MyGoal)) && screen.TodoText.text == screen.GetGoalsText());
                previous = GameObject.Find("computerTable");
            }
            // 回普通课后检查旧桌位、门洞、通风管和上局的独立场景根。
            if (choice is not (ReorderLab.Circuit or ReorderLab.Dispatch or ReorderLab.East or
                (>= ReorderLab.OpenKitchen and <= ReorderLab.Unfinished)))
                continue;
            string leaving = PracticeCatalog.Current.Id;
            yield return HubSelect("sprint");
            HubFixtures(0, previous);
            Check($"leaving {leaving} restores the ordinary sprint lesson", TourReady(PracticeCatalog.Current));
            previous = GameObject.Find("computerTable");
        }
        yield return HubSelect("duel");
        Check("after the restaurant tour a fresh range is playable", DuelLab.Running && DuelLab.Gun &&
            DuelLab.Gun.IsSpawned && DuelLab.Gun.BulletCountVar.Value == 3 && Exercises.Chef.CanControlCharacter());
        yield return HubSelect("sprint");
        Check("ordinary lessons are ready again without map or gun state", HubPlaying && !ReorderLab.Requested &&
            !DuelLab.Gun && !NativeReorder.Active && Exercises.Mice[0].CanControlCharacter());
    }
}
