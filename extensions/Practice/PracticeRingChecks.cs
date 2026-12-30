using System.Collections;
using System.Collections.Generic;
using System.Linq;
using RatLab.Advanced;
using RatLab.API;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    private static StealInteractable Ring() => Object.FindObjectsByType<StealInteractable>(FindObjectsSortMode.None)
        .Single(item => item.GameGoal == GameGoal.StealRing);

    private static bool RingScore(int points)
    {
        var game = GameManager.instance;
        return game.InTestModeVar.Value && game.GoalCountVar.Value > 1 &&
            game.RestaurantRatingVar.Value == game.GoalCountVar.Value - points &&
            game.ScoreDatas.Count == 1 && !game.ScoreDatas[0].IsChefData &&
            game.ScoreDatas[0].ClientId == Exercises.Mice[0].OwnerClientId &&
            game.ScoreDatas[0].GetValue(ScoreDataField_Rat.GoalsCompleted) == points;
    }

    // 只把叼着戒指的鼠放到本局开通的外管口。入窝和得分由原版判定。
    private static IEnumerator CarryRingHome(RatController rat, StealInteractable ring, string name)
    {
        var tube = Object.FindObjectsByType<TeleportTube>(FindObjectsSortMode.None).First(t =>
            !t.IsNestTeleporter && t.IsSpawned && t.LinkedTeleporter && t.LinkedTeleporter.IsNestTeleporter);
        rat.TeleportTo(tube.StartPoint.position, Quaternion.LookRotation(tube.EndPoint.position - tube.StartPoint.position));
        Physics.SyncTransforms();
        yield return Delay(.2f);
        Check($"{name} remains unscored outside the nest", rat.HeldObject == ring && ring.HeldBy == rat &&
            !ring.IsCompleted && RingScore(0));
        var move = DrillInput.Move;
        try
        {
            yield return WalkThroughTube(tube, $"{name} returns via {tube.MyLocation}");
            // 出口朝向窝内。戒指碰撞盒尚未入窝时，继续朝前走一小段。
            DrillInput.Move = Vector2.up;
            for (int i = 0; i < 42 && !ring.IsCompleted; i++)
                yield return new WaitForFixedUpdate();
        }
        finally
        {
            DrillInput.Move = move;
        }
        yield return Delay();
    }

    private static IEnumerator PracticeRingChecks()
    {
        const GameGoal goal = GameGoal.StealRing;
        var copy = PracticeHud.Copy;
        string Card() => GameCanvas.instance.GetScreen<GameScreen>().PlanParent.GetComponentsInChildren<PlanElement>(true)
            .Single(page => page.MyGoal == goal).GoalText.text;

        IEnumerator Load(int site, IEnumerator action)
        {
            var previous = Ring();
            yield return action;
            var ring = Ring();
            var rat = Exercises.Mice[0];
            var box = GameObject.Find("ring_box");
            bool bar = site == 10;
            var feet = bar ? new Vector3(4.16f, 0, -9.02f) : new Vector3(-.55f, 0, -12.055f);
            var location = bar ? Location.Bar : Location.Kitchen;
            Check($"ring {site} starts on the floor with one new ring in its box", !previous &&
                TourReady(PracticeCatalog.Ring) && Room.Current == Course.Ring && !ReorderLab.Requested &&
                Exercises.CurrentJob == Job.None && !Room.ShowSkills && LayoutDrills.Standing(rat, feet) &&
                Restaurant.Layout == Seating.Compose(0, bar ? 1 : 5) && RingRun.Site == site &&
                box && Near(box.transform.position, Restaurant.Place(site) + Vector3.up * .045f) &&
                ring.IsSpawned && !ring.HeldBy && ring.LastHeldBy is null && !ring.IsCompleted &&
                Vector3.Distance(ring.transform.position, box.transform.position) < .1f);
            Check($"ring {site} has one unmarked card, original stars and pickup controls", RingScore(0) &&
                !RingRun.Completed && LayoutGoals().SequenceEqual(new[] { (int)goal }) &&
                GameManager.instance.GetCurrentGoals().SequenceEqual(new[] { goal }) &&
                goal.GetGoalLocation() == location && Card().Contains(location.TranslateEnum()) && !Card().Contains("<s>") &&
                HubLabel("Goal") == copy[bar ? "ring.bar" : "ring.kitchen"] &&
                HubLabel("Action") == copy.Prompt("ring.pick", PracticeHud.UseKey) &&
                HubLabel("Controls").Contains(copy["ring.controls"]));
        }

        IEnumerator Reload(Key key)
        {
            int round = Round.Id;
            yield return HubKey(key);
            yield return HubAwaitLoad("ring", round);
        }

        // 从柜面和本局实际连通的外管口分段起步。只预摆鼠，拾取、进管、送达和计分走原版。
        IEnumerator PickUp()
        {
            var ring = Ring();
            var rat = Exercises.Mice[0];
            int site = RingRun.Site;
            var face = site == 10 ? Vector3.left : Vector3.right;
            CoffeeStart(rat, Restaurant.Place(site) - face * .245f, face);
            yield return Delay(.2f);
            foreach (var step in LayoutDrills.Aim(rat, ring, face))
                yield return step;
            if (LayoutDrills.Selected(rat, ring))
                ring.StartInteract(rat);
            yield return Delay(.3f);
            Check($"ring {site} pickup changes the route hint without awarding a point",
                rat.HeldObject == ring && ring.HeldBy == rat && !ring.IsCompleted && !RingRun.Completed && RingScore(0) &&
                HubLabel("Goal") == copy["ring.home"] && HubLabel("Action") == copy["ring.pipe"]);
        }

        IEnumerator Deliver()
        {
            var ring = Ring();
            var rat = Exercises.Mice[0];
            int site = RingRun.Site;
            yield return CarryRingHome(rat, ring, $"ring {site}");
            Check($"ring {site} earns one personal point and costs one star while still held", HubPlaying &&
                ring.IsCompleted && ring.CompletedBy == rat && ring.HeldBy == rat && RingRun.Completed && RingScore(1) &&
                GameManager.instance.GetCurrentGoals().Count == 0 && Card().Contains("<s>") &&
                HubLabel("Goal") == copy["ring.done"] && HubLabel("Action") == copy["ring.once"]);
            if (ring.HeldBy == rat)
                ring.Drop(rat);
            yield return Delay();
            Check($"ring {site} drop in the nest cannot score twice", !rat.HeldObject && !ring.HeldBy &&
                ring.IsCompleted && RingRun.Completed && RingScore(1) &&
                HubLabel("Goal") == copy["ring.done"] && HubLabel("Action") == copy["ring.once"]);
        }

        yield return HubSelect("layout");
        yield return Load(10, HubSelect("ring"));
        yield return PickUp();
        var held = Ring();
        var body = Exercises.Mice[0].CharacterController;
        var start = body.transform.position;
        foreach (var key in new[] { Key.T, Key.Y, Key.V })
            yield return HubKey(key);
        Check("ring ignores other lessons' assists while carrying", held && held.HeldBy == Exercises.Mice[0] &&
            Exercises.Mice[0].IsControlled && Vector3.Distance(start, body.transform.position) < .1f && RingScore(0));
        yield return Load(7, Reload(Key.G));
        yield return PickUp();
        var dropped = Ring();
        // 把鼠带到吧台地面再松口。任务卡保留厨房起点，练习提示改为找回戒指。
        CoffeeStart(Exercises.Mice[0], new Vector3(4.16f, 0, -9.02f), Vector3.back);
        yield return Delay(.3f);
        dropped.Drop(Exercises.Mice[0]);
        yield return Delay();
        Check("dropping the ring outside the nest gives no credit", !dropped.HeldBy && dropped.LastHeldBy &&
            !dropped.IsCompleted && !RingRun.Completed && RingScore(0));
        Check("the dropped ring replaces the climb hint but keeps its kitchen starting point",
            !Exercises.Mice[0].HeldObject && Vector3.Distance(dropped.transform.position, Restaurant.Place(7)) > 1f &&
            goal.GetGoalLocation() == Location.Kitchen && Card().Contains(Location.Kitchen.TranslateEnum()) &&
            !Card().Contains("<s>") && HubLabel("Goal") == copy["ring.recover"] &&
            HubLabel("Action") == copy.Prompt("ring.pick", PracticeHud.UseKey));
        yield return Load(7, Reload(Key.R));
        yield return PickUp();
        yield return Deliver();
        yield return HubOpen();
        Check("ring is the sixth task and offers retry, switch and hints", PracticeHub.Index == 5 &&
            PracticeCatalog.GroupTitle(PracticeHub.Group) == PracticeCatalog.Copy["group.tasks"] &&
            PracticeTools.Count == 3 && Enumerable.Range(0, 3).All(i => HubRow("Tool" + i, PracticeTools.Label(i))));
        yield return Load(7, HubTool(0));
        yield return Load(10, HubTool(1));
        yield return PickUp();
        yield return Deliver();

        var delivered = Ring();
        yield return HubSelect("phone-relay");
        var game = GameManager.instance;
        Check("phone relay restores its separate paper and bar phone after delivery", !delivered &&
            TourReady(PracticeCatalog.Current) && Restaurant.Layout == Seating.Compose(0, 2) &&
            !game.GoalCompleted(goal) && LayoutGoals().SequenceEqual(new[] { (int)GameGoal.PrankCall }) &&
            game.GetCurrentGoals().Single().GetGoalLocation() == Location.Bar && RingScore(0));
        yield return CheckRelayClues("entry after ring delivery");
        yield return HubSelect("layout");
        int layout = Restaurant.Layout;
        var original = Ring();
        var stations = new HashSet<string>();
        string first = Exercises.Station;
        for (int i = 0; i < 13; i++)
        {
            stations.Add(Exercises.Station);
            yield return HubKey(Key.T);
        }
        Check("the ordinary tour still wraps after 13 stops", stations.Count == 13 && Exercises.Station == first);
        int round = Round.Id;
        yield return HubKey(Key.G);
        Check("G redraws the ordinary tour in place with its original ring sites", original && Ring() == original &&
            TourReady(PracticeCatalog.Current) && Round.Id == round + 1 && Restaurant.Layout != layout &&
            goal.GetGoalLocation() == Restaurant.Room(Seating.Site(Restaurant.Layout, 3)) && RingScore(0));

        // 原版暂停页直接返厅。若新场景接着请求换课，第二次载入前不会增加练习局号。
        yield return HubSelect("ring");
        yield return PickUp();
        var carried = Ring();
        round = Round.Id;
        yield return HubKey(Key.Escape);
        Check("Escape opens the stock lobby return while holding the ring", !PracticeHub.Open &&
            GameCanvas.instance.CurrentScreen is PauseScreen pause && pause.BackToLobbyButton.gameObject.activeInHierarchy &&
            carried.HeldBy == Exercises.Mice[0]);
        var state = GameManager.instance.CurrentGameState;
        int starts = 0;
        void CountStarts(GameState before, GameState after)
        {
            if (after == GameState.InitializingGame)
                starts++;
        }
        state.OnValueChanged += CountStarts;
        try
        {
            GameManager.instance.ReturnToLobby();
            float limit = Time.realtimeSinceStartup + 45f;
            while ((!Room.Ready || Round.Id == round) && Time.realtimeSinceStartup < limit)
                yield return null;
            yield return new WaitForSecondsRealtime(.55f);
        }
        finally
        {
            state.OnValueChanged -= CountStarts;
        }
        Check($"stock lobby return reopens the first hub entry once (starts={starts})", starts == 1 &&
            Room.Ready && Round.Id == round + 1 && !carried && HubPaused && PracticeHub.Group == 0 &&
            PracticeHub.Index == 0 && PracticeCatalog.Current?.Id == "duel" && DuelLab.Gun && HubButton("Lesson0"));
        if (!HubPaused)
            yield break;
        yield return HubSelect("sprint");
        Check("an ordinary lesson starts without another reload or the old ring", Round.Id == round + 2 &&
            TourReady(PracticeCatalog.Current) && Restaurant.Layout == 0 && !Ring().LastHeldBy && RingScore(0));
    }
}
