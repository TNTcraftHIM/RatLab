using System;
using System.Linq;
using System.Reflection;
using UnityEngine;

internal static partial class Scenarios
{
    private const GameGoal Sinks = (GameGoal)1006;

    private static void CheckSinks()
    {
        var roles = MatchOption("Enabled");
        var locked = MatchOption("GoalLock");
        var preset = (roles.Value, locked.Value, SokLoc.instance.CurrentLanguage, Game.RatCage.LocationVar.Value);
        var host = Runner.CharacterController.transform;
        var guest = Fighter.CharacterController.transform;
        var camera = Chef.CameraPositionTransform;
        var positions = (host.position, guest.position, camera.position);
        try
        {
            roles.Value = true;
            locked.Value = false;
            SokLoc.instance.CurrentLanguage = "Chinese (Simplified)";
            var kitchen = new SinkOverflow(Location.Kitchen, 6010);
            var restroom = new SinkOverflow(Location.RestRoom, 6011);
            var a = kitchen.Tap;
            var b = restroom.Tap;
            // The faucet collider is on its handle in the stock scene. The kitchen basin root is over 1m lower.
            host.position = camera.position = a.Hit.bounds.center = a.transform.position = new Vector3(-5.38f, 1.45f, -7.67f);
            guest.position = b.Hit.bounds.center = b.transform.position = new Vector3(6.28f, 1.47f, -12.54f);
            TaskScene.Sinks = new[] { restroom, kitchen };
            GameGoal[] stock = { GameGoal.PlayTape, GameGoal.RingBell, GameGoal.OpenSafe, GameGoal.PrankCall };
            bool Original() => Game.ChosenGoals.SequenceEqual(stock.Select(goal => (int)goal));
            OpenServiceRound(stock, "0.0.25");
            Require(Original(), "a v25 peer retains the native draw with both faucets available");
            roles.Value = false;
            foreach (var conflict in new[] { GameGoal.OverflowSinkKitchen, GameGoal.OverflowSinkToilet,
                GameGoal.ClogToiletMale, GameGoal.ClogToiletFemale, GameGoal.SleepingPill })
            {
                BeginExperimentalRound(SinkPool, GameGoal.RingBell, GameGoal.OpenSafe, conflict);
                Require(!Game.ChosenGoalsContains(Sinks), $"the spare {conflict} still reserves its objective");
            }
            Game.RatCage.LocationVar.Value = Location.Kitchen;
            BeginExperimentalRound(SinkPool, GameGoal.RingBell, GameGoal.GasLeak);
            Require(!Game.ChosenGoalsContains(Sinks), "the kitchen cage excludes simultaneous gas and water goals");
            BeginExperimentalRound(SinkPool, GameGoal.OverflowSinkKitchen, GameGoal.PlayTape, GameGoal.OpenSafe);
            a.Send(Runner);
            kitchen.Update();
            Require(kitchen.Updates == 1 && kitchen.FillAmountVar.Value > 0 && kitchen.CompletedBy == Runner,
                "the original single sink retains the stock toggle, timer and owner");
            a.Send(Chef);
            BeginExperimentalRound(SinkPool, stock);
            Require(Original(), "an already filling sink cannot enter the new draw");
            kitchen.FillAmountVar.Value = 0;
            kitchen.CompletedBy = null;
            b.Hit.enabled = false;
            BeginExperimentalRound(SinkPool, stock);
            Require(Original(), "both handles need live physical colliders");
            b.Hit.enabled = true;
            restroom.Location = Location.Kitchen;
            BeginExperimentalRound(SinkPool, stock);
            Require(Original(), "two kitchen sinks do not substitute for a restroom sink");
            restroom.Location = Location.RestRoom;
            TaskScene.Sinks = new[] { kitchen };
            BeginExperimentalRound(SinkPool, stock);
            Require(Original(), "a missing restroom prevents the draw");
            TaskScene.Sinks = new[] { restroom, kitchen };
            int range = Game.GetPickableGoals().Count - 1;
            UnityEngine.Random.Pick = (low, high) => low == 0 && high == range ? 1 : null;
            BeginExperimentalRound(SinkPool, stock);
            Require(Original(), "both faucets cannot take the reserve slot");
            UnityEngine.Random.Pick = null;
            BeginExperimentalRound(SinkPool, stock);
            Require(Game.ChosenGoals.SequenceEqual(new[] { (int)GameGoal.PlayTape, (int)Sinks,
                (int)GameGoal.OpenSafe, (int)GameGoal.PrankCall }) && Game.RestaurantRatingVar.Value == 3,
                "the isolated draw trades one main card while retaining its reserve and props");

            locked.Value = true;
            BeginExperimentalRound(SinkPool, GameGoal.RingBell, GameGoal.PlayTape, Sinks, GameGoal.OpenSafe);
            int lockSeconds = GoalLockRules.ScaleSeconds(GoalLockRules.BaseSeconds, Game.RatControllers.Count);
            int alerts = Game.alerts.Count;
            a.Send(Runner);
            Require(!kitchen.IsOpenVar.Value && !a.CanBeInteractedBy(Runner) && TaskScene.Nearest(Sinks, host.position) == null &&
                Game.alerts.Count == alerts, "a hidden faucet does not offer input, an alarm or a scout target");
            Game.SettleGoals(GameGoal.RingBell);
            CheckGoalHints((a, lockSeconds), (b, lockSeconds));
            a.StartInteract(Runner);
            b.Send(Fighter);
            Require(a.Starts == 0 && !restroom.IsOpenVar.Value, "the lock blocks both local and delayed interactions");
            Tick(Time.time + lockSeconds);
            Require(Sinks.GetGoalLocation() == Location.Multiple && TaskScene.Nearest(Sinks, guest.position) == b &&
                a.CanBeInteractedBy(Runner) && !a.CanBeInteractedBy(Chef) &&
                PlanElement.GetGoalText(Sinks, true, false).Contains("0/8"), "an unlocked rat can choose either faucet");
            a.Send(Chef);
            b.Send(Runner);
            a.Send(Fighter, Runner.OwnerClientId);
            a.Send(Runner, length: 9);
            a.Send(Runner, length: 11);
            a.Send(new RatController(Runner.OwnerClientId));
            a.NetworkObjectId++;
            a.Send(Runner);
            a.NetworkObjectId--;
            Require(!kitchen.IsOpenVar.Value && !restroom.IsOpenVar.Value && Game.alerts.Count == alerts,
                "wrong identity, reference length, distance, stale handle and chef opening all leave the valves unchanged");
            a.Send(Runner);
            kitchen.Update();
            Tick(Time.time + 22);
            Require(kitchen.Updates == 2 && kitchen.IsOpenVar.Value && kitchen.FillAmountVar.Value == 0 &&
                kitchen.CompletedBy == Runner && Game.alerts.Count == alerts + 1 && a.CanBeInteractedBy(Chef) &&
                TaskScene.Nearest(Sinks, host.position) == b && PlanElement.GetGoalText(Sinks, false, false).Contains("去洗手间"),
                "one faucet alone keeps the original running effects and alert without filling");
            b.Send(Fighter);
            a.Hit.enabled = false;
            Tick(Time.time + 1);
            a.Hit.enabled = true;
            Tick(Time.time + 1);
            Tick(Time.time + 2.75f);
            Require(kitchen.FillAmountVar.Value == .25f && restroom.FillAmountVar.Value == .25f &&
                Game.alerts.Count == alerts + 2 && TaskScene.Nearest(Sinks, host.position) == null &&
                PlanElement.GetGoalText(Sinks, true, false).Contains("2/8"), "the task book reflects only whole seconds of overlap");
            a.Send(Chef);
            Tick(Time.time + 11);
            Require(!kitchen.IsOpenVar.Value && restroom.IsOpenVar.Value && TaskScene.Nearest(Sinks, guest.position) == a &&
                PlanElement.GetGoalText(Sinks, true, false).Contains("去厨房") && kitchen.FillAmountVar.Value == .25f,
                "closing one tap pauses the existing credit and redirects the scout");
            a.Send(Runner);
            Tick(Time.time + .25f);
            Require(restroom.FillAmountVar.Value == .375f, "a fractional second after reopening adds to the banked fraction");
            Game.SettleGoals(GameGoal.PlayTape);
            a.Send(Chef);
            Tick(Time.time + 1.5f);
            Require(kitchen.IsOpenVar.Value && kitchen.FillAmountVar.Value == .375f && Game.RestaurantRatingVar.Value == 1,
                "a second lock pauses a running pair and blocks a late close");
            Tick(Time.time + (lockSeconds - 1.5f) + 4.875f);
            Game.SettleGoals();
            Require(!Game.GoalCompleted(Sinks) && kitchen.FillAmountVar.Value == .875f,
                "7.875s of actual overlap does not score, even across the unlock");
            b.Send(Fighter);
            b.Send(Fighter);
            int naturalWrites = 0;
            kitchen.IsOpenVar.OnValueChanged += (_, _) => naturalWrites++;
            restroom.IsOpenVar.OnValueChanged += (_, _) => naturalWrites++;
            Tick(Time.time + .125f);
            SettleService();
            SettleService();
            Require(naturalWrites == 2 && Game.GoalCompleted(Sinks) && Game.GoalCredits.Single() == (Sinks, Fighter.OwnerClientId) &&
                Game.RestaurantRatingVar.Value == 0 && Last(Chef).GoalLockUntil == 0 &&
                !kitchen.IsOpenVar.Value && !restroom.IsOpenVar.Value && kitchen.FillAmountVar.Value == 1 &&
                !kitchen.IsOverflownVar.Value && !a.CanBeInteractedBy(Runner) && TaskScene.Nearest(Sinks, host.position) == null &&
                PlanElement.GetGoalText(Sinks, false, false).Contains("已满 8 秒"),
                "the final reopen in the same frame receives one star and both faucets stop after eight cumulative seconds");
            var screen = GameCanvas.instance.GetScreen<GameScreen>();
            S.Terms["label_game_goals_left"] = "还剩 [amount] 项";
            screen.ShowGoalCompletedMessage(Sinks, 0, "放水鼠");
            S.Terms.Remove("label_game_goals_left");
            Require(screen.CompletedText.Contains("放水鼠") && screen.RemainingText == "还剩 0 项",
                "the native announcement retains the credited rat and remaining count");
            locked.Value = false;
            roles.Value = true;
            CheckSinkWorld();
            TaskScene.Sinks = new[] { restroom, kitchen };
            kitchen.FillAmountVar.Value = restroom.FillAmountVar.Value = 0;
            BeginExperimentalRound(SinkPool, Sinks, GameGoal.RingBell, GameGoal.OpenSafe);
            b.Send(Fighter);
            a.Send(Runner);
            Tick(Time.time + 3.5f);
            a.Send(Chef);
            Tick(Time.time + .5f);
            AsExperimentalGuest(Fighter, messages =>
            {
                SokLoc.instance.CurrentLanguage = "English";
                Require(PlanElement.GetGoalText(Sinks, true, false).Contains("kitchen faucet · 3/8s") &&
                    TaskScene.Nearest(Sinks, guest.position) == a && !a.CanBeInteractedBy(Chef),
                    "the guest restores a paused pair and next target from the native water and valve variables");
            });
        }
        finally
        {
            UnityEngine.Random.Pick = null;
            TaskScene.Sinks = Array.Empty<SinkOverflow>();
            (host.position, guest.position, camera.position) = positions;
            (roles.Value, locked.Value, SokLoc.instance.CurrentLanguage, Game.RatCage.LocationVar.Value) = preset;
        }
    }

    private static void CheckSinkWorld()
    {
        var complete = _advanced.GetType().Assembly.GetType("RatLab.Advanced.TarotGoal", true)
            .GetMethod("Complete", BindingFlags.NonPublic | BindingFlags.Static);
        var lookup = typeof(GameManager).GetMethod("GetObjectForGoal", BindingFlags.NonPublic | BindingFlags.Instance);

        void Settle(string label, bool other = false)
        {
            UnityEngine.Random.Pick = (low, high) => low == 0 && high == 2 ? (other ? 1 : 0) : null;
            Require((bool)complete.Invoke(null, new object[] { Runner }), $"World settles a revealed card: {label}");
            UnityEngine.Random.Pick = null;
            Game.SettleGoals();
            var expected = other ? GameGoal.RingBell : Sinks;
            Require(Game.GoalCompleted(expected) && Game.RestaurantRatingVar.Value == 1 &&
                Game.GoalCredits.Single() == (expected, Runner.OwnerClientId), $"World credits the recipient once: {label}");
        }

        void Check(string label, Action<SinkOverflow> invalidate = null, bool other = false)
        {
            var kitchen = new SinkOverflow(Location.Kitchen, 6012);
            var restroom = new SinkOverflow(Location.RestRoom, 6013);
            TaskScene.Sinks = new[] { kitchen, restroom };
            BeginExperimentalRound(SinkPool, Sinks, GameGoal.RingBell, GameGoal.OpenSafe);
            kitchen.Tap.Hit.bounds.center = Runner.CharacterController.transform.position;
            restroom.Tap.Hit.bounds.center = Fighter.CharacterController.transform.position;
            kitchen.Tap.Send(Runner);
            restroom.Tap.Send(Fighter);
            Tick(Time.time + 2.5f);
            Require(kitchen.IsOpenVar.Value && restroom.IsOpenVar.Value && kitchen.FillAmountVar.Value == .25f,
                $"World starts with two running taps and two credited seconds: {label}");
            invalidate?.Invoke(restroom);

            int first = 0, second = 0;
            kitchen.IsOpenVar.OnValueChanged += (_, _) =>
            {
                // Re-enter the real lookup while World is still providing its temporary credit.
                if (++first == 1)
                    lookup.Invoke(Game, new object[] { Sinks });
            };
            restroom.IsOpenVar.OnValueChanged += (_, _) => second++;
            Settle(label, other);
            Require(first == (other ? 0 : 1) && second == (other || invalidate != null ? 0 : 1) &&
                kitchen.IsOpenVar.Value == other && restroom.IsOpenVar.Value == (other || invalidate != null) &&
                kitchen.FillAmountVar.Value == .25f && restroom.FillAmountVar.Value == .25f,
                $"World closes only its original writable taps once: {label}");
        }

        Check("both taps");
        Check("other card", other: true);
        Check("missing tap", sink => sink.Tap.IsSpawned = false);
        Check("disabled basin", sink => sink.enabled = false);
        Check("replaced tap", sink => sink.Tap.NetworkObjectId++);
        Check("lost ownership", sink => sink.IsOwner = false);

        // A pre-existing card can survive a failed scan. Never take over the unrelated native sink.
        var unbound = new SinkOverflow(Location.Kitchen, 6014);
        unbound.IsOpenVar.Value = true;
        TaskScene.Sinks = new[] { unbound };
        BeginExperimentalRound(SinkPool, Sinks, GameGoal.RingBell, GameGoal.OpenSafe);
        Settle("no bound pair");
        Require(unbound.IsOpenVar.Value, "settling without a bound pair leaves the stock tap untouched");
    }

    private static void CheckFaucetPriority()
    {
        var cage = Game.RatCage.LocationVar;
        var original = cage.Value;
        GameGoal[] stock = { GameGoal.RingBell, GameGoal.PrankCall, GameGoal.ChewCables, GameGoal.HackComputer };
        var range = Game.GetPickableGoals().Count + 1;
        TaskScene.Sinks = new[] { new SinkOverflow(Location.Kitchen, 6001), new SinkOverflow(Location.RestRoom, 6002) };
        try
        {
            MatchOption("Enabled").Value = false;
            UnityEngine.Random.PickLast = true;
            foreach (var cageSite in new[] { Location.None, Location.Kitchen, Location.StorageRoom })
                foreach (var conflict in new[] { GameGoal.OverflowSinkKitchen, GameGoal.OverflowSinkToilet, GameGoal.ClogToiletMale, GameGoal.ClogToiletFemale, GameGoal.GasLeak, GameGoal.SleepingPill, GameGoal.HackComputer })
                {
                    cage.Value = cageSite;
                    bool eligible = conflict == GameGoal.HackComputer || conflict == GameGoal.GasLeak && cageSite == Location.StorageRoom;
                    BeginExperimentalRound(SinkPool | Priority, GameGoal.OpenSafe, GameGoal.RingBell, GameGoal.PrankCall, conflict);
                    Require(Game.ChosenGoalsContains(Sinks) == eligible && Game.ChosenGoals[1] == (int)(eligible ? Sinks : GameGoal.RingBell),
                        $"faucet compatibility for cage {cageSite} with stock reserve {conflict}");
                }
            foreach (bool prefer in new[] { false, true })
                foreach (int bowlSlot in new[] { 0, 1, 2, 3, 4 })
                    foreach (int tapSlot in new[] { 0, 1, 2, 3, 4 })
                        foreach (int tie in new[] { 0, 1 })
                        {
                            bool eligibleRoll = bowlSlot <= 3 || tapSlot <= 2;
                            UnityEngine.Random.Pick = (low, high) => high == range ? bowlSlot :
                                high == range + 1 ? tapSlot : high == 2 ? tie : null;
                            BeginExperimentalRound(SinkPool | ToiletPool | (prefer ? Priority : 0), stock);
                            var active = Game.GetCurrentGoals();
                            bool hasBowl = Game.ChosenGoalsContains(Toilets), hasTaps = Game.ChosenGoalsContains(Sinks);
                            bool actual = active.Contains(Toilets) || active.Contains(Sinks);
                            bool expectedOpening = prefer || bowlSlot < 2 || (bowlSlot > 3 && tapSlot < 2);
                            Require(actual == expectedOpening && (hasBowl || hasTaps) == (eligibleRoll || prefer)
                                && !(hasBowl && hasTaps) && Game.ChosenGoals.Distinct().Count() == 4 &&
                                Game.ChosenGoals[3] != (int)Sinks && Game.GoalCountVar.Value == 3 &&
                                (bowlSlot >= 4 || hasBowl) && (bowlSlot < 4 || tapSlot > 2 || hasTaps),
                                $"double fixture draw {prefer} {bowlSlot} {tapSlot} {tie}");
                        }
            foreach (var bowlSlot in new[] { 0, 1, 2, 3, 4 })
            {
                int scans = 0;
                TaskScene.Scanning = type =>
                {
                    if (type == typeof(Cloggable) && ++scans == 2)
                        TaskScene.Paper[0].Item.IsSpawned = false;
                };
                UnityEngine.Random.Pick = (low, high) => high == range ? bowlSlot : high == 2 ? 0 : null;
                BeginExperimentalRound(SinkPool | ToiletPool | Priority, stock);
                Require(scans == 2 && Game.GetCurrentGoals().Contains(Sinks) && !Game.ChosenGoalsContains(Toilets),
                    $"fallback to faucets on failed paper provision at {bowlSlot}");
                TaskScene.Paper[0].Item.IsSpawned = true;
            }
        }
        finally
        {
            TaskScene.Scanning = null;
            TaskScene.Paper[0].Item.IsSpawned = true;
            TaskScene.Sinks = Array.Empty<SinkOverflow>();
            UnityEngine.Random.PickLast = false;
            UnityEngine.Random.Pick = null;
            MatchOption("Enabled").Value = true;
            cage.Value = original;
        }
    }
}
