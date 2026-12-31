using System;
using System.Linq;
using RatLab.Advanced;
using UnityEngine;

internal static partial class Scenarios
{
    private const GameGoal Candles = (GameGoal)1004;

    private static PickUpInteractable StockLighter() => new() { NetworkObjectId = 4120, ItemId = "lighter" };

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

    private static void CheckRelight()
    {
        var locked = MatchOption("GoalLock");
        var roles = MatchOption("Enabled");
        var preset = (locked.Value, roles.Value, SokLoc.instance.CurrentLanguage);
        var host = Runner.CharacterController.transform;
        var guest = Fighter.CharacterController.transform;
        var positions = (host.position, guest.position);
        var lighter = StockLighter();
        var a = StockCandle(4102, false);
        var b = StockCandle(4103, false);
        var other = StockCandle(4100, true);
        int Step() => TaskProgress.Relight(Last(Chef).TaskProgress);
        string Brief() => PlanElement.GetGoalText(Relight, true, false);
        try
        {
            host.position = guest.position = Vector3.zero;
            SokLoc.instance.CurrentLanguage = "English";
            S.Terms["interact_extinguish"] = "Blow out";
            S.Terms["interact_light"] = "Light";
            TaskScene.Candles = new[] { other, a, b, StockCandle(4101, true) };
            GameGoal[] stock = { GameGoal.PlayTape, GameGoal.RingBell, GameGoal.OpenSafe, GameGoal.PrankCall };
            locked.Value = roles.Value = false;
            BeginServiceRound(stock);
            bool Offered()
            {
                Game.SetGoals(stock);
                TaskScene.DrawLive(128 | Priority);
                return Game.ChosenGoalsContains(Relight);
            }
            Require(!Offered(), "no relighting draw without a lighter");
            TaskScene.Pickups = new[] { lighter };
            b.Hit.enabled = false;
            Require(!Offered(), "both long-table candle colliders must be available");
            b.Hit.enabled = true;
            stock[3] = GameGoal.ExtinguishCandles;
            Require(!Offered(), "the original candle goal in the spare slot blocks relighting");
            stock[3] = GameGoal.PrankCall;
            Game.SetGoals(stock);
            Game.GoalCountVar.Value = Game.RestaurantRatingVar.Value = stock.Length;
            TaskScene.DrawLive(128 | Priority);
            Require(!Game.ChosenGoalsContains(Relight), "priority cannot add a lighter-dependent card without a spare goal");
            BeginExperimentalRound(CandlePool | 128 | Priority, stock);
            Require(Game.ChosenGoalsContains(Candles) && !Game.ChosenGoalsContains(Relight),
                "the old two-table experiment keeps its own candle pair");

            locked.Value = true;
            BeginServiceRound(GameGoal.RingBell, GameGoal.PlayTape, Relight, GameGoal.PrankCall);
            int lockSeconds = GoalLockRules.ScaleSeconds(GoalLockRules.BaseSeconds, Game.RatControllers.Count);
            int alerts = Game.NamedAlerts.Count;
            a.Send(Runner);
            Require(!a.CanBeInteractedBy(Runner) && a.IsOnVar.Value && TaskScene.Nearest(Relight, Vector3.zero) == null,
                "a hidden relight card cannot leak an action, a flame or a scout point");
            Game.SettleGoals(GameGoal.RingBell);
            CheckGoalHints((a, lockSeconds));
            a.StartInteract(Runner);
            a.Send(Runner);
            Require(a.Starts == 0 && a.IsOnVar.Value && Game.NamedAlerts.Count == alerts,
                "the goal lock blocks both interaction and a delayed candle request");
            Tick(Time.time + lockSeconds + .125f);
            lighter.StartInteract(Runner);
            a.Send(Runner);
            lighter.Drop(Runner);
            a.Send(Fighter, Runner.OwnerClientId);
            a.Send(Runner, length: 9);
            other.Send(Runner);
            Require(a.IsOnVar.Value && other.IsOnVar.Value && a.GetText(Runner) == "Blow out" &&
                TaskScene.Nearest(Relight, Vector3.zero) == a && Brief().Contains("0/2"),
                "only a valid empty-handed action on the long table can blow out a candle");
            a.Send(Runner);
            a.Send(Runner);
            SettleService();
            Require(Step() == 1 && a.Effects == 1 && b.IsOnVar.Value && Game.NamedAlerts.Count == alerts &&
                TaskScene.Nearest(Relight, Vector3.zero) == b && Brief().Contains("1/2"),
                "a repeated first blow leaves the second candle lit and sends no alert");
            b.Send(Fighter);
            SettleService();
            Require(Step() == 2 && !a.IsOnVar.Value && !b.IsOnVar.Value && !a.CanBeInteractedBy(Runner) &&
                Game.NamedAlerts.Count == alerts + 1 && Game.NamedAlerts.Last().Id == "ratlab.candle.relight" &&
                Game.NamedAlerts.Last().Point == b.transform.position && Brief().Contains("lighter 0/2"),
                "the second blow announces its location once and switches to the lighter action");
            a.Send(Runner);
            var sign = CarryForMove(Runner, 4121, sign: true);
            a.Send(Runner);
            sign.Drop(Runner);
            lighter.StartInteract(Runner);
            lighter.OwnerClientId = Fighter.OwnerClientId;
            a.Send(Runner);
            lighter.OwnerClientId = Runner.OwnerClientId;
            Require(!a.IsOnVar.Value && a.CanBeInteractedBy(Runner) && a.GetText(Runner) == "Light",
                "empty hands, a sign and a stale lighter owner cannot relight a candle");
            a.Send(Runner);
            a.Send(Runner);
            SettleService();
            Require(Step() == 3 && a.IsOnVar.Value && !b.IsOnVar.Value && lighter.HeldBy == Runner &&
                TaskScene.Nearest(Relight, a.transform.position) == b && Brief().Contains("lighter 1/2"),
                "the first relight keeps the lighter and points at the other dark candle");
            lighter.Drop(Runner);
            lighter.StartInteract(Fighter);
            b.Send(Fighter);
            SettleService();
            b.Send(Fighter);
            SettleService();
            Require(Step() == 4 && b.IsOnVar.Value && Game.GoalCompleted(Relight) && Game.RestaurantRatingVar.Value == 1 &&
                Game.GoalCredits.Single() == (Relight, Fighter.OwnerClientId) && Game.NamedAlerts.Count == alerts + 1 &&
                a.RawCredits == 0 && b.RawCredits == 0 && a.Effects == 1 && b.Effects == 1 &&
                TaskScene.Nearest(Relight, Vector3.zero) == null && Brief().Contains("2/2"),
                "the final lighter holder earns one star without repeating a blow, native credit or alarm");

            lighter.Drop(Fighter);
            roles.Value = true;
            locked.Value = false;
            BeginServiceRound(Relight, GameGoal.RingBell, GameGoal.PrankCall);
            Require(Step() == 0 && Brief().Contains("0/2"), "a role round starts with a fresh pair");
            a.Send(Runner);
            SettleService();
            byte[] first = Snapshot(Fighter);
            b.Send(Runner);
            SettleService();
            byte[] dark = Snapshot(Fighter);
            lighter.StartInteract(Fighter);
            b.Send(Fighter);
            SettleService();
            byte[] third = Snapshot(Fighter);
            AsGuest(Fighter, messages =>
            {
                Require(Brief().Contains("Blow out") && TaskScene.Nearest(Relight, Vector3.zero) == b,
                    "a late guest sees the next blow on the one lit candle");
                messages.Inject(0, dark);
                Require(TaskScene.Nearest(Relight, Vector3.zero) == null && !a.CanBeInteractedBy(Fighter),
                    "an early progress packet with mismatched flame states hides the target");
                messages.Inject(0, third);
                Require(Brief().Contains("lighter 1/2") && TaskScene.Nearest(Relight, Vector3.zero) == a &&
                    a.CanBeInteractedBy(Fighter) && a.GetText(Fighter) == "Light" && messages.Sent.Count == 0,
                    "the same flame pattern switches direction when the guest receives the relight phase");
            }, first);
        }
        finally
        {
            if (lighter.HeldBy)
                lighter.Drop(lighter.HeldBy);
            S.Terms.Remove("interact_extinguish");
            S.Terms.Remove("interact_light");
            (locked.Value, roles.Value, SokLoc.instance.CurrentLanguage) = preset;
            (host.position, guest.position) = positions;
            TaskScene.Pickups = Array.Empty<PickUpInteractable>();
            TaskScene.Candles = Array.Empty<CandleInteractable>();
        }
    }

    private static void CheckCandles()
    {
        var locked = MatchOption("GoalLock");
        var roles = MatchOption("Enabled");
        var preset = (locked.Value, roles.Value, SokLoc.instance.CurrentLanguage);
        var host = Runner.CharacterController.transform;
        var guest = Fighter.CharacterController.transform;
        var positions = (host.position, guest.position);
        try
        {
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
                BeginExperimentalRound(CandlePool, original);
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
            BeginExperimentalRound(CandlePool, conflict);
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
            BeginExperimentalRound(CandlePool, original);
            Require(Game.ChosenGoals.SequenceEqual(new[] { (int)GameGoal.PlayTape, (int)Candles,
                (int)GameGoal.OpenSafe, (int)GameGoal.PrankCall }) && Game.GoalCountVar.Value == 3 &&
                Game.RestaurantRatingVar.Value == 3 && !Game.GetPickableGoals().Contains(Candles),
                "one main slot changes, props, native pool, rating and spare all stay intact");

            // Force a hidden slot, as the existing scenarios do for other service cards.
            locked.Value = true;
            BeginExperimentalRound(CandlePool, GameGoal.RingBell, GameGoal.PlayTape, Candles, GameGoal.OpenSafe);
            int lockSeconds = GoalLockRules.ScaleSeconds(GoalLockRules.BaseSeconds, Game.RatControllers.Count);
            int alerts = Game.NamedAlerts.Count;
            a.Send(Runner);
            Require(a.IsOnVar.Value && !a.CanBeInteractedBy(Runner) && TaskScene.Nearest(Candles, Vector3.zero) == null &&
                Game.NamedAlerts.Count == alerts, "a hidden card keeps all flames, scout hints and alerts untouched");
            Game.SettleGoals(GameGoal.RingBell);
            CheckGoalHints((a, lockSeconds));
            a.StartInteract(Runner);
            a.Send(Runner);
            Require(a.IsOnVar.Value && a.Starts == 0 && a.CanBeInteractedBy(Runner) && Game.NamedAlerts.Count == alerts,
                "lock preserves the interaction label but blocks starts and late dispatches");
            Tick(Time.time + lockSeconds + .125f);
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
            Tick(Time.time + lockSeconds + .125f);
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
            BeginExperimentalRound(CandlePool, Candles, GameGoal.RingBell, GameGoal.OpenSafe);
            Require(PlanElement.GetGoalText(Candles, true, false).Contains("0/2"), "new round clears the previous table mask");
            c.Send(Fighter);
            SettleService();
            Require(!c.IsOnVar.Value && Game.GoalCredits.Count == 0 &&
                PlanElement.GetGoalText(Candles, false, false).Contains("双人桌吹灭一支蜡烛 1/2"),
                "the opposite group order works with roles enabled");
            AsExperimentalGuest(Fighter, messages =>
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
            BeginExperimentalRound(CandlePool, Candles, GameGoal.RingBell, GameGoal.OpenSafe);
            c.Send(Fighter);
            b.Send(Runner);
            Game.SettleGoals();
            Require(Game.GoalCredits.Single() == (Candles, Runner.OwnerClientId) && Game.RestaurantRatingVar.Value == 1,
                "two distinct table types in the same tick award only the second sender");
        }
        finally
        {
            UnityEngine.Random.Pick = null;
            (locked.Value, roles.Value, SokLoc.instance.CurrentLanguage) = preset;
            (host.position, guest.position) = positions;
            TaskScene.Candles = Array.Empty<CandleInteractable>();
        }
    }
}
