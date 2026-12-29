using System;
using System.Linq;
using RatLab.Advanced;
using UnityEngine;

internal static partial class Scenarios
{
    private const GameGoal Pour = (GameGoal)1005;
    private static int PourStatus() => TaskProgress.Pour(Last(Chef).TaskProgress);

    private static BeerTapGoal Bar()
    {
        // Multiple behaviours can share one stock NetworkObject. Handle identity still matters.
        var bar = new BeerTapGoal { NetworkObjectId = 4200 };
        bar.Handles = Enumerable.Range(0, 3).Select(i =>
        {
            var tap = new BeerTapInteractable { NetworkObjectId = 4200, GoalParent = bar };
            tap.Stream = new AlcoholInteractable { NetworkObjectId = 4200, GoalParent = bar };
            tap.transform.position = tap.Stream.transform.position = new Vector3(0, 0, .2f * i);
            return tap;
        }).ToArray();
        return bar;
    }

    private static void CheckPour()
    {
        var option = MatchOption("GoalPour");
        var others = new[] { "GoalOvens", "GoalToilets", "GoalDoors", "GoalCandles" }.Select(MatchOption).ToArray();
        var enabled = others.Select(o => o.Value).ToArray();
        var roles = MatchOption("Enabled");
        var locked = MatchOption("GoalLock");
        var seconds = HostTimer("GoalLockSeconds");
        var preset = (roles.Value, locked.Value, seconds.Value, SokLoc.instance.CurrentLanguage,
            Runner.DrunkAmountVar.Value, Runner.TimeSinceLastDrink);
        var host = Runner.CharacterController.transform;
        var guest = Fighter.CharacterController.transform;
        var camera = Chef.CameraPositionTransform;
        var positions = (host.position, guest.position, camera.position);
        Require(!option.Value, "an upgraded room does not silently add the bar task");
        try
        {
            foreach (var other in others)
                other.Value = false;
            option.Value = true;
            roles.Value = true;
            locked.Value = false;
            SokLoc.instance.CurrentLanguage = "Chinese (Simplified)";
            host.position = guest.position = camera.position = Vector3.zero;
            Runner.DrunkAmountVar.Value = 0;
            var bar = Bar();
            TaskScene.Bars = new[] { bar };
            var a = bar.Handles[0];
            var b = bar.Handles[1];
            var c = bar.Handles[2];
            GameGoal[] stock = { GameGoal.PlayTape, GameGoal.RingBell, GameGoal.OpenSafe, GameGoal.PrankCall };
            bool Original() => Game.ChosenGoals.SequenceEqual(stock.Select(goal => (int)goal));
            OpenServiceRound(stock, "0.0.25");
            Require(Original(), "a v25 peer keeps the stock draw with the pour option enabled");
            roles.Value = false;
            c.IsOpenVar.Value = true;
            BeginServiceRound(stock);
            Require(Original(), "an already open tap cannot enter the pool");
            c.IsOpenVar.Value = false;
            c.Stream.IsSpawned = false;
            BeginServiceRound(stock);
            Require(Original(), "an unavailable stream prevents this draw");
            c.Stream.IsSpawned = true;
            bar.Handles[2] = b;
            BeginServiceRound(stock);
            Require(Original(), "a duplicate tap cannot count as a third station");
            bar.Handles[2] = c;
            BeginServiceRound(GameGoal.PlayTape, GameGoal.RingBell, GameGoal.OpenSafe, GameGoal.EmptyBeerTaps);
            Require(!Game.ChosenGoalsContains(Pour), "the reserve beer task also excludes the new main task");
            BeginServiceRound(GameGoal.EmptyBeerTaps, GameGoal.PlayTape, GameGoal.OpenSafe);
            a.Send(Runner);
            bar.Update();
            Require(!Game.ChosenGoalsContains(Pour) && a.NativeToggles == 1 && a.IsOpenVar.Value &&
                bar.CompletedBy == Runner && bar.Updates == 1, "the original task owns its normal toggle, credit and timer");
            a.Send(Chef);
            bar.CompletedBy = null;
            int range = Game.GetPickableGoals().Count - 1;
            UnityEngine.Random.Pick = (low, high) => low == 0 && high == range ? 1 : null;
            BeginServiceRound(stock);
            Require(Original(), "the new task cannot replace the reserve slot");
            UnityEngine.Random.Pick = null;
            BeginServiceRound(stock);
            Require(Game.ChosenGoals.SequenceEqual(new[] { (int)GameGoal.PlayTape, (int)Pour,
                (int)GameGoal.OpenSafe, (int)GameGoal.PrankCall }) && Game.GoalCountVar.Value == 3 &&
                Game.RestaurantRatingVar.Value == 3, "the bar takes one regular slot without changing the star budget");

            locked.Value = true;
            seconds.Value = 2;
            BeginServiceRound(GameGoal.RingBell, GameGoal.PlayTape, Pour, GameGoal.OpenSafe);
            int alerts = Game.NamedAlerts.Count;
            a.Send(Runner);
            Require(!a.IsOpenVar.Value && !a.CanBeInteractedBy(Runner) && TaskScene.Nearest(Pour, Vector3.zero) == null &&
                Game.NamedAlerts.Count == alerts, "no hidden tap, scout point or alarm");
            Game.SettleGoals(GameGoal.RingBell);
            CheckGoalHints((a, 2), (a.Stream, 0));
            a.StartInteract(Runner);
            a.Send(Runner);
            Require(a.Starts == 0 && !a.IsOpenVar.Value && Game.NamedAlerts.Count == alerts, "the lock blocks local starts and delayed toggles");
            Tick(Time.time + 2);
            Require(Pour.GetGoalLocation() == Location.Bar && TaskScene.Nearest(Pour, Vector3.zero) == a &&
                PlanElement.GetGoalText(Pour, true, false).Contains("85～100") && !a.CanBeInteractedBy(Chef) &&
                a.GetText(Runner).Contains("开酒头"), "after unlocking only the rat can start the pour");
            a.Send(Chef);
            a.Send(Fighter, Runner.OwnerClientId);
            a.Send(Runner, length: 9);
            a.Send(Runner, length: 11);
            a.Send(new RatController(Runner.OwnerClientId));
            host.position = new Vector3(9);
            a.Send(Runner);
            host.position = Vector3.zero;
            a.NetworkObjectId++;
            a.Send(Runner);
            a.NetworkObjectId--;
            Require(!a.IsOpenVar.Value && a.NativeToggles == 2 && a.Sounds == 2 && Game.NamedAlerts.Count == alerts,
                "invalid sender, body, reference, range and stale station have no effect");
            var page = new PlanElement { MyGoal = Pour };
            var screen = GameCanvas.instance.GetScreen<GameScreen>();
            page.Update();
            int refreshes = screen.TodoRefreshes;
            a.Send(Runner);
            page.Update();
            page.Update();
            Require(PourStatus() == 0 && page.Updates == 2 && screen.TodoRefreshes == refreshes + 1 &&
                PlanElement.GetGoalText(Pour, true, false).Contains("开着 1 个酒头"),
                "opening a tap at the same fill level refreshes both lists exactly once");
            bar.Update();
            Tick(Time.time + 4);
            Require(a.IsOpenVar.Value && a.CanBeInteractedBy(Chef) && bar.Updates == 1 && !bar.CompletedBy &&
                Game.NamedAlerts.Count == alerts + 1 && Game.NamedAlerts.Last().Id == "beer_tap" && PourStatus() == 20 &&
                Last(Runner).TaskProgress == Last(Chef).TaskProgress && TaskScene.Nearest(Pour, c.transform.position) == a,
                "only the open tap is marked, with one native alarm and no stock timer");
            Game.SettleGoals(GameGoal.PlayTape);
            a.Send(Chef);
            Tick(Time.time + 1.5f);
            Require(a.IsOpenVar.Value && PourStatus() == 20 && Game.RestaurantRatingVar.Value == 1,
                "the second lock also blocks the chef and freezes a running tap");
            Tick(Time.time + 17.5f);
            Require(PourStatus() == 105 && a.Stream.GetText(Runner).Contains("喝一口") &&
                PlanElement.GetGoalText(Pour, false, false).Contains("105 格"), "only time after the unlock counts");
            a.Stream.Send(Runner, Fighter.OwnerClientId);
            a.Stream.Send(Runner, length: 9);
            a.Stream.Send(Runner, length: 11);
            a.Stream.Send(new RatController(Runner.OwnerClientId));
            Require(a.Stream.Drinks == 0 && Runner.DrunkAmountVar.Value == 0, "a rejected drink cannot change the native intoxication");
            a.Stream.Send(Runner);
            Tick(Time.time);
            Require(a.Stream.Drinks == 1 && Runner.DrunkAmountVar.Value == .2f && PourStatus() == 90 &&
                a.GetText(Runner).Contains("全关交杯") && a.GetText(Chef).Contains("全关会帮鼠") &&
                a.Stream.GetText(Runner).Contains("瞄上方把手关阀") &&
                !Game.GoalCompleted(Pour), "one native drink rescues the cup and both sides see their closing prompts");
            a.Send(Chef);
            a.Send(Runner);
            SettleService();
            SettleService();
            Require(Game.GoalCompleted(Pour) && Game.GoalCredits.Single() == (Pour, Runner.OwnerClientId) &&
                Game.RestaurantRatingVar.Value == 0 && Last(Chef).GoalLockUntil == 0 && a.Sounds == 4 &&
                !a.IsOpenVar.Value && TaskScene.Nearest(Pour, Vector3.zero) == null &&
                PlanElement.GetGoalText(Pour, false, false).Contains("酒头已全关，酒量正好"),
                "the chef's close awards the opener exactly once without scoring the reserve");
            S.Terms["label_game_goals_left"] = "还剩 [amount] 项";
            screen.ShowGoalCompletedMessage(Pour, 0, "开阀鼠");
            S.Terms.Remove("label_game_goals_left");
            Require(screen.CompletedText == "开阀鼠接好了这杯酒！" && screen.RemainingText == "还剩 0 项",
                "the completion message keeps the credited rat and native remaining count");

            locked.Value = false;
            roles.Value = true;
            CheckPourRetry(a, b, c);
            BeginServiceRound(Pour, GameGoal.RingBell, GameGoal.OpenSafe);
            Require(PourStatus() == 0 && Game.GoalCredits.Count == 0, "a new role round starts with an empty cup");
            b.Send(Fighter);
            Tick(Time.time + 18);
            ulong id = Fighter.OwnerClientId;
            Net.Disconnect(id);
            try
            {
                b.Send(Chef);
                SettleService();
                Require(Game.GoalCompleted(Pour) && Game.RestaurantRatingVar.Value == 1 && Game.GoalCredits.Count == 0,
                    "the team keeps the star without transferring a disconnected opener's personal point");
            }
            finally { Net.ConnectedClients.Add(id, new object()); }

            BeginServiceRound(Pour, GameGoal.RingBell, GameGoal.OpenSafe);
            c.Send(Runner);
            Tick(Time.time + 18);
            AsGuest(Fighter, messages =>
            {
                SokLoc.instance.CurrentLanguage = "English";
                Require(PlanElement.GetGoalText(Pour, true, false).Contains("Close the taps now! 1 left · 90") &&
                    TaskScene.Nearest(Pour, Vector3.zero) == c && c.GetText(Chef).Contains("helps rats"),
                    "a late guest combines the host amount with the visible stock handle and local language");
            });
        }
        finally
        {
            UnityEngine.Random.Pick = null;
            TaskScene.Bars = Array.Empty<BeerTapGoal>();
            (host.position, guest.position, camera.position) = positions;
            (roles.Value, locked.Value, seconds.Value, SokLoc.instance.CurrentLanguage,
                Runner.DrunkAmountVar.Value, Runner.TimeSinceLastDrink) = preset;
            option.Value = false;
            for (int i = 0; i < others.Length; i++)
                others[i].Value = enabled[i];
        }
    }

    private static void CheckPourRetry(BeerTapInteractable a, BeerTapInteractable b, BeerTapInteractable c)
    {
        BeginServiceRound(Pour, GameGoal.RingBell, GameGoal.OpenSafe);
        a.Send(Runner);
        b.Send(Runner);
        c.Send(Runner);
        Tick(Time.time + 7);
        Require(PourStatus() == 105 && a.Stream.GetText(Runner).Contains("喝一口") &&
            PlanElement.GetGoalText(Pour, true, false).Contains("105 格"), "a single rat can operate all three taps");
        Runner.DrunkAmountVar.Value = 1;
        Require(c.Stream.GetText(Runner).Contains("已醉满"), "a full meter warns the rat that drinking will not help");
        c.Stream.Send(Runner);
        Tick(Time.time);
        Require(PourStatus() == 105 && c.Stream.Drinks == 1 && Runner.DrunkAmountVar.Value > 1,
            "an ordinary full-meter drink cannot rescue the cup");
        Tick(Time.time + 1);
        a.Send(Chef);
        a.Send(Runner);
        b.Send(Runner);
        Require(PourStatus() == 116 && !a.IsOpenVar.Value && !b.IsOpenVar.Value && c.IsOpenVar.Value &&
            !a.CanBeInteractedBy(Runner) && c.GetText(Runner).Contains("全关重接") &&
            TaskScene.Nearest(Pour, a.transform.position) == c, "a spill prevents reopening until all taps are closed");
        c.Send(Runner);
        SettleService();
        Require(PourStatus() == 0 && Game.GoalCredits.Count == 0 && Game.RestaurantRatingVar.Value == 2,
            "closing the last spilled tap rearms the empty cup without awarding a star");
        a.Send(Runner);
        Tick(Time.time + 18);
        a.Send(Runner);
        SettleService();
        Require(Game.GoalCredits.Single() == (Pour, Runner.OwnerClientId) && Game.RestaurantRatingVar.Value == 1,
            "the same rat can retry in this round and score once without a teammate or chef");
    }
}
