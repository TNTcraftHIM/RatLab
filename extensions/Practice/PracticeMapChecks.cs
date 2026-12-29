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
    private static readonly string[] HubLayouts =
    {
        "reorder-back", "reorder-front", "reorder-both", "reorder-four", "reorder-pantry", "reorder-north",
        "reorder-south", "reorder-tables"
    };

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
    }

    // 分开检查前后两块。即使目录和模式号吻合，场景未换、上张图的管道未拆或办公桌未搬也会失败。
    private static void HubFixtures(int layout, GameObject previous)
    {
        var game = GameManager.instance;
        var desk = GameObject.Find("computerTable");
        var table = GameObject.Find("BigTable");
        var pc = Object.FindAnyObjectByType<Computer>();
        int pipes = Object.FindObjectsByType<MeshCollider>(FindObjectsSortMode.None).Count(c => c.name == "RatLab · West pipe");
        bool back = layout is 1 or 3 or 4;
        var office = back ? new Vector3(-5.036f, 1.086f, -20.668f) : new Vector3(-6.964f, 1.086f, .668f);
        var dining = ReorderTables(layout).Long;
        var terminal = back ? new Vector3(-5.215f, 1.104f, -20.85f) : new Vector3(-6.785f, 1.104f, .85f);
        Room.Trace($"Hub restaurant {layout} desk={desk?.transform.position:F3} table={table?.transform.position:F3} pc={pc?.transform.position:F3} pipes={pipes}");
        Check($"restaurant {layout} rebuilt the real desk, keyboard, table and pipe", !previous && desk && table &&
            pc && pc.IsSpawned && pc.GetComponentsInChildren<NumpadInteractable>().Length == 10 &&
            Vector3.Distance(desk.transform.position, office) < .02f && Vector3.Distance(table.transform.position, dining) < .02f &&
            Vector3.Distance(pc.transform.position, terminal) < .02f && pipes == (back ? 1 : 0));
        if (layout is 4 or 5 && table)
            ReorderCentralDining($"menu round {Round.Id}", table);
        if (layout is 0 or 8 && table)
            ReorderFourTables($"menu round {Round.Id}", layout, table);
        Check($"restaurant {layout} has only the requested passage", NativeAnnex.Room == (layout == 5 ? 6 : 0) &&
            NativeNorth.Active == (layout == 6) && NativeReorder.WithPantry == (layout == 5) &&
            NativeReorder.WithNorth == (layout == 6) && NativeReorder.WithSouth == (layout == 7) &&
            NativeReorder.WithFourTables == (layout == 8) &&
            Object.FindObjectsByType<Transform>(FindObjectsSortMode.None).Count(t =>
                t.name == "RatLab · Pantry hatch") == (layout == 5 ? 1 : 0));
        if (layout == 6)
            NorthFixtures($"menu round {Round.Id}", layout, Object.FindAnyObjectByType<BookInteractable>(), false);
        if (layout is 0 or 7)
            SouthFixtures($"menu round {Round.Id}", layout);
        Check($"restaurant {layout} is isolated with five bodies and no old lesson props",
            Room.Ready && Isolation.LocalProfile && game.CurrentLevel.Id == LevelId.Restaurant &&
            game.InTestModeVar.Value && game.RatCage && game.RatCage.IsSpawned &&
            game.RatControllers.Count == 4 && game.ChefControllers.Count == 1 &&
            game.GetControlledPlayerController() == Exercises.Mice[0] && Exercises.Mice[0].CanControlCharacter() &&
            NativeReorder.Layout == layout && NativeReorder.Active == (layout != 0) && ReorderLab.Requested == (layout != 0) &&
            Restaurant.Layout == 0 && !TestingBonus && !TestingGoalLock && !NativeRemix.Root && !RoomsGeometry.Root &&
            !PrepCounter.Root && !FlightPitchCourse.Root && !DuelLab.Gun && !PortalLab.Active &&
            OrdersLab.Game == null && ExileLab.Game == null && Room.Trial == ChefTrial.None && !Room.Dive);
        var hints = GameCanvas.instance.GetScreen<GameScreen>().GetComponentsInChildren<TMPro.TextMeshProUGUI>()
            .Where(label => label.name == "Restaurant keys" && label.isActiveAndEnabled).ToArray();
        Check($"restaurant {layout} shows only its own controls", layout == 0 ? hints.Length == 0 :
            hints.Length == 1 && !hints[0].isTextTruncated && !hints[0].isTextOverflowing &&
            hints[0].text == PracticeCatalog.Copy.Format("map.controls", PracticeCatalog.Current?.Title));
        if (layout > 0)
        {
            var cards = LayoutGoals();
            Check($"restaurant {layout} retains its native draw and two revealed goals", cards.Length == game.GoalCountVar.Value + 1 &&
                cards.Distinct().Count() == cards.Length && game.GetCurrentGoals().SequenceEqual(cards.Take(2).Select(i => (GameGoal)i)));
        }
    }

    private static IEnumerator PracticeMapChecks()
    {
        var previous = GameObject.Find("computerTable");
        var loan = DuelLab.Gun;
        Check("the hub starts in a stock restaurant with a live range", previous && loan && !NativeReorder.Active);
        for (int i = 0; i < HubLayouts.Length; i++)
        {
            string id = HubLayouts[i];
            int layout = i + 1;
            yield return HubSelect(id);
            HubFixtures(layout, previous);
            Check($"{id} clears the former gun and lesson HUD", !loan && HubLabel("Course/Title") == "" &&
                PracticeCatalog.Current?.Layout == layout);
            HubSnapshot(id);
            previous = GameObject.Find("computerTable");
            int round = Round.Id;
            yield return HubOpen();
            if (layout == 7)
            {
                yield return HubKey(Key.PageUp);
                Check("the first page still ends with the north passage", PracticeHub.Pages == 2 &&
                    PracticeHub.Page == 0 && HubRow("Lesson5", PracticeCatalog.Copy["title.reorder-north"]));
                yield return HubKey(Key.PageDown);
            }
            if (layout is 7 or 8)
                Check($"page two focuses {id} and offers only the south door and four tables", HubPaused &&
                    Round.Id == round && PracticeHub.Page == 1 && PracticeHub.Index == i && !HubButton("Lesson2") &&
                    HubRow("Lesson0", PracticeCatalog.Copy["title.reorder-south"], PracticeCatalog.Copy["goal.reorder-south"]) &&
                    HubRow("Lesson1", PracticeCatalog.Copy["title.reorder-tables"], PracticeCatalog.Copy["goal.reorder-tables"]));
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
            yield return HubOpen();
            yield return HubClick("Resume");
            InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState(Key.W));
            yield return null;
            bool moved = InputController.instance.GetMove().y > .5f;
            InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState());
            yield return null;
            Check($"{id} restores movement and release", moved && HubPlaying && InputController.instance.GetMove() == Vector2.zero &&
                Round.Id == round && NativeReorder.Layout == layout);
            if (layout == 1)
                continue;
            if (layout == 2)
                yield return HubTool(0);
            else
            {
                yield return HubKey(Key.R);
                yield return HubAwaitLoad(id, round);
            }
            HubFixtures(layout, previous);
            previous = GameObject.Find("computerTable");
        }
        yield return HubSelect("sprint");
        HubFixtures(0, previous);
        Check("leaving the four tables restores the ordinary sprint lesson", TourReady(PracticeCatalog.Current));
        yield return HubSelect("duel");
        Check("after the restaurant tour a fresh range is playable", DuelLab.Running && DuelLab.Gun &&
            DuelLab.Gun.IsSpawned && DuelLab.Gun.BulletCountVar.Value == 3 && Exercises.Chef.CanControlCharacter());
        yield return HubSelect("sprint");
        Check("ordinary lessons are ready again without map or gun state", HubPlaying && !ReorderLab.Requested &&
            !DuelLab.Gun && !NativeReorder.Active && Exercises.Mice[0].CanControlCharacter());
    }
}
