using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BepInEx;
using BepInEx.Bootstrap;
using RatLab.Advanced;
using RatLab.API;
using UnityEngine;

internal static partial class Scenarios
{
    private sealed class LanternTask : TaskLogic
    {
        public int Checks, Disposals;
        public PlayerController Courier;
        public Exception Failure;
        public bool Allowed => CanProgress;

        public LanternTask() => Require(!CanProgress, "constructing a task cannot start progression");

        public override bool TryComplete(GameManager game, out PlayerController completedBy)
        {
            Checks++;
            Require(CanProgress, "the host polls a task only while its events can advance it");
            if (Failure != null)
                throw Failure;
            completedBy = Courier;
            // This query rebuilds the same list the native settlement enumerates.
            return game == Game && game.GoalIsActive(GameGoal.OpenSafe) && completedBy != null;
        }

        public override void Dispose()
        {
            Require(!CanProgress, "progress closes before the provider's disposal callback");
            Disposals++;
        }
    }

    private static void CheckExternalTargets(GameGoal goal, Component lantern)
    {
        // Both views call the provider while enumerating. Its GoalIsActive query refills the native list.
        var expected = Game.GetCurrentGoals().ToArray();
        var outline = TaskScene.CurrentGoals();
        int found = 0;
        foreach (var step in outline)
        {
            if (step != goal)
                continue;
            Require(TaskScene.HasTargets(step, Fighter, lantern), "the external task supplies exactly one outline");
            var scout = TaskScene.CurrentGoals();
            foreach (var target in scout)
                if (target == goal && TaskScene.Nearest(target, Fighter.CharacterController.transform.position) == lantern)
                    found++;
            Require(scout.SequenceEqual(expected), "the scout retains all revealed goals in order");
        }
        Require(found == 1 && outline.SequenceEqual(expected), "the nested scout lookup leaves the outline list intact");
    }

    private static void CheckExternalTasks()
    {
        const string id = "example.lantern", version = "1.0.0";
        var plugin = new BaseUnityPlugin();
        plugin.Info = new PluginInfo { Instance = plugin, Metadata = new BepInPlugin(id, "Lantern", version) };
        var words = new TextTable(typeof(Scenarios), "external-smoke");
        var rules = new List<LanternTask>();
        var lantern = new PickUpInteractable { ItemId = "lighter" };
        bool available = true;
        var info = new TaskInfo("bring-light", words)
        {
            Location = Location.MainRestaurant,
            ExclusiveGroups = new[] { "ratlab.fire", "example.lamp" },
            CanOffer = game => game == Game && available,
            Nearest = _ => Game.GoalIsActive(GameGoal.OpenSafe) ? lantern : null,
            Logic = () =>
            {
                var rule = new LanternTask();
                rules.Add(rule);
                return rule;
            }
        };
        var options = new[] { "Enabled", "Tasks", "ExpandedGoals", "GoalLock", "GoalOvens", "GoalToilets",
            "GoalHeist", "GoalPaper", "GoalRelight", "GoalFlour", "GoalNapkins" }
            .Select(MatchOption).Select(option => (Option: option, Saved: option.Value)).ToArray();
        var scene = (TaskScene.Candles, TaskScene.Pickups, TaskScene.Paper, UnityEngine.Random.Pick);
        // The tape and safe cannot be replaced. The fixture's first legal draw lands in the hidden third slot.
        GameGoal[] stock = { GameGoal.PlayTape, GameGoal.OpenSafe, GameGoal.RingBell, GameGoal.HackComputer };
        GameGoal[] visible = { GameGoal.RingBell, GameGoal.OpenSafe, GameGoal.PlayTape, GameGoal.HackComputer };
        void Open(GameGoal[] original, bool missingTask = false)
        {
            EnterLobby(Time.time + 1);
            // One peer can load the same binary but fail to register this task.
            string modules = LobbySync.Local;
            string withoutTask = string.Join("|", modules.Split('|').Select(row =>
                row.StartsWith(id + "=", StringComparison.Ordinal) ? id + "=" + version : row));
            foreach (ulong peer in Net.ConnectedClientsIds.Where(peer => peer != Net.LocalClientId))
                ReportModules(Net, peer, missingTask && peer == Fighter.OwnerClientId ? withoutTask : modules);
            Draw();
            Require(Panel.AllClientsReportModule(id, version) && Panel.TaskSetMatches(id, version) == !missingTask,
                "task registration must agree independently of the plugin version");
            Game.SetGoals(original);
            StartSession(Time.time + 1, MatchOption("Enabled").Value ? Phase.Match : Phase.Tasks);
            Game.InitGoals();
            SettleService();
        }

        Chainloader.PluginInfos.Add(id, plugin.Info);
        try
        {
            using var registration = Tasks.Register(plugin, info);
            var entry = Tasks.All.Single(task => task.Guid == id);
            var goal = entry.Goal;
            EnterLobby(Time.time + 1);
            SeatPlayers(3, 3);
            foreach (var (option, _) in options)
                option.Value = false;
            MatchOption("Tasks").Value = MatchOption("ExpandedGoals").Value = MatchOption("GoalLock").Value = true;
            int skips = 0;
            Debug.TaskSkipped = () => skips++;
            BeginServiceRound(stock);
            Require(entry.Enabled.Value && Game.ChosenGoals.SequenceEqual(stock.Select(g => (int)g)) && rules.Count == 0 && skips == 1,
                "peers with only the core modules keep the stock draw without constructing an external rule");
            Open(stock, missingTask: true);
            Debug.TaskSkipped = null;
            Require(Game.ChosenGoals.SequenceEqual(stock.Select(g => (int)g)) && rules.Count == 0 && skips == 2,
                "a single peer missing the task keeps the native draw even with matching module versions");
            available = false;
            Open(stock);
            Require(Game.ChosenGoals.SequenceEqual(stock.Select(g => (int)g)) && rules.Count == 0,
                "a missing scene prerequisite excludes the external offer on a matched host");
            available = true;
            Open(stock);
            var rule = rules.Single();
            Require(Game.RegisteredGoals.Contains(goal) && Game.ChosenGoals.SequenceEqual(new[] {
                    (int)stock[0], (int)stock[1], (int)goal, (int)stock[3] }) &&
                Game.RestaurantRatingVar.Value == 3 && Game.GoalCountVar.Value == 3 && rule.Checks == 0 && !rule.Allowed,
                "a hidden external card preserves both protected goals, the spare and the star count");
            Require(TaskScene.HasTargets(goal, Fighter) && !TaskScene.Nearest(goal, Vector3.zero),
                "a hidden external task offers neither an outline nor a scout marker");

            Game.SettleGoals(GameGoal.PlayTape);
            SettleService();
            double until = Last(Chef).GoalLockUntil;
            Require(until > Time.time && Game.GoalIsActive(goal) && !rule.Allowed &&
                rule.Checks == 0 && Game.RestaurantRatingVar.Value == 2,
                "the native tape reveals the external card but the new lock suspends its callback");
            Tick((float)until + .125f);
            SettleService();
            Require(rule.Allowed && rule.Checks > 0 && !Game.GoalCompleted(goal) && Game.GoalCredits.Count == 0 &&
                Game.RestaurantRatingVar.Value == 2,
                "an unlocked rule can report pending without taking a star or credit");
            rule.Courier = Fighter;
            int pending = rule.Checks;
            Game.SettleGoals();
            Require(rule.Checks == pending && !Game.GoalCompleted(goal),
                "the native goal loop never calls a provider that rebuilds the shared current list");
            Tick(Time.time + .5f);
            rule.Courier = null;
            Require(rule.Checks == pending + 1 && Game.GoalIsCompleteNow(goal) && !rule.Allowed && rule.Disposals == 0,
                "one host tick latches the courier for the next native settlement");
            SettleService();
            Require(rule.Disposals == 1 && !rule.Allowed && Last(Chef).GoalLockUntil > Time.time,
                "the first tick after settlement releases the provider even during the new lock");
            SettleService();
            Require(rule.Checks == pending + 1 && Game.GoalCompleted(goal) && Game.RestaurantRatingVar.Value == 1 &&
                Game.GoalCredits.Single() == (goal, Fighter.OwnerClientId) && Last(Chef).GoalLockUntil > Time.time &&
                Game.GetCurrentGoals().SequenceEqual(new[] { stock[1], stock[3] }),
                "native rechecks reuse one completion owner, charge one star, lock and reveal the spare");
            Require(TaskScene.HasTargets(goal, Fighter) && !TaskScene.Nearest(goal, Vector3.zero),
                "settlement clears the external outline and scout marker while the safe is still active");
            var screen = GameCanvas.instance.GetScreen<GameScreen>();
            S.Terms["label_game_goals_left"] = "[amount] left";
            screen.ShowGoalCompletedMessage(goal, 1, "Rat A");
            Require(screen.CompletedText == words.Format("bring-light.complete", "Rat A") && screen.RemainingText == "1 left",
                "an external completion formats the courier and keeps the native remaining count");
            EnterLobby(Time.time + 1);
            Require(rule.Disposals == 1, "returning to the lobby does not dispose the settled rule again");

            Open(visible);
            var broken = rules[1];
            Require(broken.Allowed && !rule.Allowed && broken.Checks > 0 && broken.Courier == null &&
                !Game.GoalCompleted(goal) && Game.ChosenGoals[0] == (int)goal,
                "the next round checks a fresh external rule with no previous courier");
            int errors = 0, checks = broken.Checks;
            broken.Failure = new InvalidOperationException("lantern went out");
            Debug.TaskError = error =>
            {
                Require(!broken.Allowed && error.InnerException == broken.Failure,
                    "a failed provider stops accepting progress and reports the original exception");
                errors++;
            };
            SettleService();
            SettleService();
            Debug.TaskError = null;
            Require(errors == 1 && broken.Checks == checks + 1 && broken.Disposals == 1 &&
                Game.ChosenGoals.SequenceEqual(visible.Select(g => (int)g)) && Game.RestaurantRatingVar.Value == 3 &&
                !Game.GoalCompleted(goal) && Game.GoalCredits.Count == 0,
                "a failed check restores its original slot once without awarding the task");

            MatchOption("Enabled").Value = true;
            Open(visible);
            var chosen = Game.ChosenGoals.Select(code => (GameGoal)code).ToArray();
            Require(chosen[0] == goal && rules.Count == 3, "the next role round can draw the same task after a provider error");
            CheckExternalTargets(goal, lantern);
            var opening = Snapshot(Fighter);
            var world = _advanced.GetType().Assembly.GetType("RatLab.Advanced.TarotGoal", true)
                .GetMethod("Complete", BindingFlags.NonPublic | BindingFlags.Static);
            Require((bool)world.Invoke(null, new object[] { Fighter }) && !rules[2].Allowed,
                "World immediately closes progress on the external card");
            Tick(Time.time + .5f);
            Require(Game.GoalCompleted(goal) && Game.GoalCredits.Single() == (goal, Fighter.OwnerClientId) &&
                Game.RestaurantRatingVar.Value == 2 && rules[2].Disposals == 1 && Last(Chef).GoalLockUntil > Time.time,
                "World credits its recipient and releases the external rule on the first locked tick");
            AsGuest(Fighter, messages =>
            {
                // The native list can arrive after the client has built its goal object cache.
                Game.SetGoals(chosen);
                CheckExternalTargets(goal, lantern);
                Require(Game.RegisteredGoals.Contains(goal) && goal.GetGoalLocation() == Location.MainRestaurant &&
                    PlanElement.GetGoalText(goal, true) == "• " + words["bring-light"] &&
                    PlanElement.GetGoalText(goal) == "• " + words["bring-light.detail"] &&
                    !Game.GoalIsCompleteNow(goal) && messages.Sent.Count == 0 && rules.Count == 3,
                    "a late guest resolves the host's card and location without running a second rule");
            }, opening, beforeFrame: _ =>
            {
                Game.SetGoals();
                Game.InitGoals();
            });

            // With two protected cards the first and second offers roll up to count - 1 and count.
            // Place the built-in first, then try to put the competing task in the spare.
            MatchOption("Enabled").Value = MatchOption("GoalLock").Value = false;
            int count = Game.GetPickableGoals().Count;
            UnityEngine.Random.Pick = (low, high) => low == 0 && high == count ? 1 : null;
            TaskScene.Candles = Enumerable.Range(4100, 5).Select(i => StockCandle(i, i < 4102)).ToArray();
            TaskScene.Pickups = new[] { StockLighter() };
            TaskScene.Paper = Enumerable.Range(6220, 6).Select(i => new Cloggable((ulong)i)).ToArray();
            foreach (var (key, fire) in new[] { ("GoalRelight", Relight), ("GoalNapkins", Napkins) })
            {
                MatchOption(key).Value = true;
                Open(visible);
                Require(Game.ChosenGoals[0] == (int)fire && Game.ChosenGoals[3] == (int)visible[3] && rules.Count == 3,
                    $"{key} excludes a competing ratlab.fire task from the spare");
                MatchOption(key).Value = false;
            }

            // Reverse the order. An external card already in the spare also occupies its groups.
            UnityEngine.Random.Pick = (low, high) => low == 0 && high == count - 1 ? 1 : null;
            foreach (string group in new[] { "example.lamp", "example.door", null })
            {
                var other = new TaskInfo("hang-lamp", words) { Logic = info.Logic };
                if (group != null)
                    other.ExclusiveGroups = new[] { group };
                using var second = Tasks.Register(plugin, other);
                int before = rules.Count;
                Open(visible);
                var ids = Tasks.All.Where(t => t.Guid == id).Select(t => (int)t.Goal).ToArray();
                int expected = group == "example.lamp" ? 1 : 2;
                Require(ids.Contains(Game.ChosenGoals[3]) && Game.ChosenGoals.Count(code => ids.Contains(code)) == expected &&
                    rules.Count == before + expected, $"the spare blocks only a shared group ({group ?? "undeclared"})");
                if (group == null)
                {
                    Game.SettleGoals(GameGoal.OpenSafe);
                    Game.SettleGoals(GameGoal.PlayTape);
                    var unnamed = new PlanElement { MyGoal = (GameGoal)ids.Single(code => code != (int)goal) };
                    unnamed.Update();
                    var brief = GameCanvas.instance.GetScreen<GameScreen>().GetGoalsText();
                    Require(unnamed.GoalText == "• " + words["hang-lamp.detail"] + "\n<i>Multiple" &&
                        brief.Contains("• " + words["hang-lamp"] + "\n") &&
                        brief.Contains("• " + words["bring-light"] + " <size=70%>(MainRestaurant)</size>"),
                        "the book uses Multiple for an unspecified location and the short list shows only the explicit place");
                }
            }
            EnterLobby(Time.time + 1);
            Require(rules.All(task => !task.Allowed && task.Disposals == 1),
                "failed and successful rules stop accepting events and are each disposed exactly once");
        }
        finally
        {
            Debug.TaskError = null;
            Debug.TaskSkipped = null;
            S.Terms.Remove("label_game_goals_left");
            Chainloader.PluginInfos.Remove(id);
            (TaskScene.Candles, TaskScene.Pickups, TaskScene.Paper, UnityEngine.Random.Pick) = scene;
            foreach (var (option, saved) in options)
                option.Value = saved;
        }
    }
}
