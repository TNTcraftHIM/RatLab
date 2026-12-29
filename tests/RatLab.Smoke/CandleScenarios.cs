using System;
using System.Linq;
using UnityEngine;

internal static partial class Scenarios
{
    private const GameGoal Candles = (GameGoal)1004;

    private static CandleInteractable StockCandle(int id, bool small)
    {
        var c = new CandleInteractable { NetworkObjectId = (ulong)id };
        c.transform.position = new Vector3((id - 4100) * .13f, 0, 0);
        c.transform.parent = new Transform
        {
            name = small ? "ReadyTable_2p(Clone)" : "Setting",
            parent = small ? null : new Transform { name = "BigTable" }
        };
        return c;
    }

    private static void CheckCandles()
    {
        var option = MatchOption("GoalCandles");
        Require(!option.Value, "candles do not alter an existing preset on upgrade");
        var old = new[] { MatchOption("GoalOvens"), MatchOption("GoalToilets"), MatchOption("GoalDoors") };
        var locked = MatchOption("GoalLock");
        var roles = MatchOption("Enabled");
        var duration = HostTimer("GoalLockSeconds");
        var preset = (locked.Value, duration.Value, roles.Value, SokLoc.instance.CurrentLanguage);
        var host = Runner.CharacterController.transform;
        var guest = Fighter.CharacterController.transform;
        var positions = (host.position, guest.position);
        try
        {
            foreach (var previous in old)
                previous.Value = false;
            option.Value = true;
            locked.Value = false;
            roles.Value = true;
            SokLoc.instance.CurrentLanguage = "Chinese (Simplified)";
            host.position = guest.position = Vector3.zero;
            var a = StockCandle(4100, true);
            var b = StockCandle(4101, true);
            var c = StockCandle(4102, false);
            var d = StockCandle(4103, false);
            var spare = StockCandle(4104, false);
            spare.transform.parent.parent.name = "Pentagram";
            TaskScene.Candles = new[] { a, b, c, d, spare };
            GameGoal[] original = { GameGoal.PlayTape, GameGoal.RingBell, GameGoal.OpenSafe, GameGoal.PrankCall };
            bool Unchanged() => Game.ChosenGoals.SequenceEqual(original.Select(v => (int)v));
            void CheckRejected(string label)
            {
                BeginServiceRound(original);
                Require(Unchanged(), label);
            }

            OpenServiceRound(original, "0.0.19");
            Require(Unchanged(), "a mismatched peer retains the native candle rules");
            roles.Value = false;
            d.NetworkObjectId = c.NetworkObjectId;
            CheckRejected("network aliases cannot make up the required spare candle");
            d.NetworkObjectId = 4103;
            b.Hit.enabled = false;
            CheckRejected("an unavailable collider cannot make a playable table");
            b.Hit.enabled = true;
            d.IsOnVar.Value = false;
            CheckRejected("an initially dark candle never looks like guest progress");
            d.IsOnVar.Value = true;
            var conflict = original.ToArray();
            conflict[3] = GameGoal.ExtinguishCandles;
            BeginServiceRound(conflict);
            Require(!Game.ChosenGoalsContains(Candles) && a.CanBeInteractedBy(Runner),
                "the original candle goal excludes its custom counterpart even in the fallback slot");
            a.Send(Runner);
            Require(a.RawCredits == 1 && a.Effects == 1 && !a.IsOnVar.Value,
                "an original-only draw still runs the native raw counter and sound");
            a.IsOnVar.Value = true;
            int range = Game.GetPickableGoals().Count - 1;
            UnityEngine.Random.Pick = (low, high) => low == 0 && high == range ? 1 : null;
            CheckRejected("a roll that hits the fallback slot cannot insert the new main task there");
            UnityEngine.Random.Pick = null;
            BeginServiceRound(original);
            Require(Game.ChosenGoals.SequenceEqual(new[] { (int)GameGoal.PlayTape, (int)Candles,
                (int)GameGoal.OpenSafe, (int)GameGoal.PrankCall }) && Game.GoalCountVar.Value == 3 &&
                Game.RestaurantRatingVar.Value == 3 && !Game.GetPickableGoals().Contains(Candles),
                "one main slot changes, props, native pool, rating and spare all stay intact");

            // Force a hidden slot, as the existing scenarios do for other service cards.
            locked.Value = true;
            duration.Value = 2;
            BeginServiceRound(GameGoal.RingBell, GameGoal.PlayTape, Candles, GameGoal.OpenSafe);
            int alerts = Game.NamedAlerts.Count;
            a.Send(Runner);
            Require(a.IsOnVar.Value && !a.CanBeInteractedBy(Runner) && TaskScene.Nearest(Candles, Vector3.zero) == null &&
                Game.NamedAlerts.Count == alerts, "a hidden card keeps all flames, scout hints and alerts untouched");
            Game.SettleGoals(GameGoal.RingBell);
            CheckGoalHints((a, 2));
            a.StartInteract(Runner);
            a.Send(Runner);
            Require(a.IsOnVar.Value && a.Starts == 0 && a.CanBeInteractedBy(Runner) && Game.NamedAlerts.Count == alerts,
                "lock preserves the interaction label but blocks starts and late dispatches");
            Tick(Time.time + 2.125f);
            Require(GoalExtensions.GetGoalLocation(Candles) == Location.MainRestaurant &&
                PlanElement.GetGoalText(Candles, false, false).Contains("双人桌和长桌") &&
                PlanElement.GetGoalText(Candles, true, true).Contains("MainRestaurant") &&
                TaskScene.Nearest(Candles, Vector3.zero) == a, "the book and scout show the dining room and nearest live table");
            a.Send(Chef);
            a.Send(Fighter, Runner.OwnerClientId);
            a.Send(Runner, 88);
            a.Send(Runner, length: 9);
            a.Send(Runner, length: 11);
            var oldBody = new RatController(Runner.OwnerClientId);
            a.Send(oldBody);
            Runner.RatStateVar.Value = RatController.RatState.Stunned;
            a.Send(Runner);
            Runner.RatStateVar.Value = RatController.RatState.Normal;
            Runner.caged = true;
            a.Send(Runner);
            Runner.caged = false;
            host.position = new Vector3(8);
            a.Send(Runner);
            host.position = new Vector3(float.NaN);
            a.Send(Runner);
            host.position = Vector3.zero;
            a.IsSpawned = false;
            a.Send(Runner);
            a.IsSpawned = true;
            a.NetworkObjectId++;
            a.Send(Runner);
            a.NetworkObjectId--;
            spare.Send(Runner);
            Require(a.IsOnVar.Value && spare.IsOnVar.Value && Game.NamedAlerts.Count == alerts &&
                a.RawCredits == 1 && a.Effects == 1 && PlanElement.GetGoalText(Candles, true, false).Contains("0/2"),
                "rejected clients, bodies, range, stale objects and malformed references create no effect");
            void Repeat(bool oldValue, bool newValue) => b.Send(Fighter);
            a.IsOnVar.OnValueChanged += Repeat;
            a.Send(Runner);
            a.IsOnVar.OnValueChanged -= Repeat;
            a.Send(Fighter);
            b.Send(Fighter);
            Require(!a.IsOnVar.Value && b.IsOnVar.Value && !b.CanBeInteractedBy(Fighter) &&
                a.RawCredits == 1 && b.RawCredits == 0 && a.Effects == 2 && b.Effects == 0 &&
                Game.NamedAlerts.Count == alerts + 1 && Game.NamedAlerts.Last().Point == a.transform.position &&
                Game.NamedAlerts.Last().Id == "ratlab.candle.small" && Game.GoalCredits.Count == 0 &&
                TaskScene.Nearest(Candles, Vector3.zero) == c &&
                PlanElement.GetGoalText(Candles, true, false).Contains("长桌吹灭一支蜡烛 1/2"),
                "reentrancy, the same object and its same-table alternative cannot count twice");
            Game.SettleGoals(GameGoal.PlayTape);
            c.Send(Fighter);
            Require(c.IsOnVar.Value && Game.NamedAlerts.Count == alerts + 1,
                "a second goal lock preserves the first table and the remaining flame");
            Tick(Time.time + 2.125f);
            c.Send(Fighter);
            d.Send(Runner);
            Require(!c.IsOnVar.Value && d.IsOnVar.Value && c.Effects == 1 && c.RawCredits == 0 &&
                Game.NamedAlerts.Count == alerts + 1, "the second candle waits for settlement before the final alert");
            SettleService();
            SettleService();
            d.Send(Runner);
            Require(Game.GoalCompleted(Candles) && Game.GoalCredits.Single() == (Candles, Fighter.OwnerClientId) &&
                Game.RestaurantRatingVar.Value == 0 && Game.NamedAlerts.Count == alerts + 2 &&
                Game.NamedAlerts.Last().Point == c.transform.position && Game.NamedAlerts.Last().Id == "ratlab.candle.long" &&
                PlanElement.GetGoalText(Candles, false, false).Contains("2/2") &&
                TaskScene.Nearest(Candles, Vector3.zero) == null && d.IsOnVar.Value && Last(Chef).GoalLockUntil == 0,
                "the last actual rat earns one native star and both checks leave the final result unchanged");

            a.IsOnVar.Value = c.IsOnVar.Value = true;
            locked.Value = false;
            roles.Value = true;
            BeginServiceRound(Candles, GameGoal.RingBell, GameGoal.OpenSafe);
            Require(PlanElement.GetGoalText(Candles, true, false).Contains("0/2"), "new round clears the previous table mask");
            c.Send(Fighter);
            SettleService();
            Require(!c.IsOnVar.Value && Game.GoalCredits.Count == 0 &&
                PlanElement.GetGoalText(Candles, false, false).Contains("双人桌吹灭一支蜡烛 1/2"),
                "the opposite group order works with roles enabled");
            AsGuest(Fighter, messages =>
            {
                Require(PlanElement.GetGoalText(Candles, false, false).Contains("双人桌吹灭一支蜡烛 1/2") &&
                    TaskScene.Nearest(Candles, c.transform.position) == b && !d.CanBeInteractedBy(Fighter) &&
                    b.CanBeInteractedBy(Fighter), "a late guest reconstructs progress from the replicated flames");
                SokLoc.instance.CurrentLanguage = "English";
                Require(PlanElement.GetGoalText(Candles, true, true).Contains("table for two 1/2"),
                    "the guest's short English prompt points at the unfinished table");
                a.IsOnVar.Value = false;
                Require(PlanElement.GetGoalText(Candles, true, false).Contains("2/2") &&
                    TaskScene.Nearest(Candles, Vector3.zero) == null, "guest visibility follows native updates without a progress frame");
            });
            a.IsOnVar.Value = c.IsOnVar.Value = true;
            BeginServiceRound(Candles, GameGoal.RingBell, GameGoal.OpenSafe);
            c.Send(Fighter);
            b.Send(Runner);
            Game.SettleGoals();
            Require(Game.GoalCredits.Single() == (Candles, Runner.OwnerClientId) && Game.RestaurantRatingVar.Value == 1,
                "two distinct table types in the same tick award only the second sender");
        }
        finally
        {
            UnityEngine.Random.Pick = null;
            (locked.Value, duration.Value, roles.Value, SokLoc.instance.CurrentLanguage) = preset;
            foreach (var previous in old)
                previous.Value = true;
            option.Value = false;
            (host.position, guest.position) = positions;
            TaskScene.Candles = Array.Empty<CandleInteractable>();
        }
    }
}
