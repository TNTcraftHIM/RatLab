using System;
using System.Linq;
using BepInEx.Configuration;
using RatLab.Advanced;
using UnityEngine;

internal static partial class Scenarios
{
    private const int FeaturesByte = sizeof(uint) + 229;
    // All gameplay logic runs through the ordinary host start, lobby reports and private frames.
    private static void CheckIndependentTasks()
    {
        CheckTaskMigration();
        var roles = MatchOption("Enabled");
        var tasks = MatchOption("Tasks");
        var cables = MatchOption("ShuffleCables");
        var bottle = MatchOption("BottleWeight");
        var notes = MatchOption("SafeSum");
        var priority = MatchOption("GoalPriority");
        Require(roles.Value && tasks.Value && !cables.Value && !bottle.Value && !notes.Value,
            "task variants start disabled independently of the two master settings");
        var original = new[] { GameGoal.PlayTape, GameGoal.RingBell, GameGoal.OpenSafe, GameGoal.PrankCall };
        cables.Value = bottle.Value = notes.Value = true;
        priority.Value = true;
        roles.Value = false;
        foreach (string version in new[] { null, "", "0.0.24", "0.0.25", "0.0.26", "0.0.27" })
        {
            ReportTaskVersions(version);
            Game.SetGoals(original);
            int before = Bus.Sent.Count;
            Game.StartRound();
            GameCanvas.instance.SetScreen<GameScreen>();
            Tick(Time.time + 1);
            Draw();
            Require(Bus.Sent.Skip(before).All(m => m.Channel == TestProtocol.Lobby) && UiProbe.LocalFrame == null &&
                Game.ChosenGoals.SequenceEqual(original.Select(goal => (int)goal)) && UiProbe.CableOrder == 0,
                "missing, API-only and older peers all leave a tasks-only room completely vanilla");
            CheckOriginalQuestions();
            CheckBottle(false);
        }

        roles.Value = true;
        OpenServiceRound(original, "0.0.24");
        Require(Last(Chef).Phase == Phase.Match && Last(Chef).Job == Job.Chef && Last(Chef).Features == TaskFeatures.None &&
            Last(Runner).Layout != 0 && UiProbe.CableOrder == 0 && Game.ChosenGoals.SequenceEqual(original.Select(g => (int)g)),
            "an older peer keeps the role match but suppresses the new variants and custom cards");
        CheckMixedQuestions();
        CheckBottle(false);

        tasks.Value = false;
        BeginServiceRound(original);
        Require(Last(Runner).Features == TaskFeatures.None && Last(Chef).Layout == 0 && Last(Chef).Job == Job.Chef &&
            Last(Chef).TrapMeters == 0 && Game.ChosenGoals.SequenceEqual(original.Select(g => (int)g)),
            "turning off tasks preserves roles and their trap setting while disabling all task overrides");
        CheckOriginalQuestions();
        CheckBottle(false);

        tasks.Value = true;
        priority.Value = false;
        foreach (bool withRoles in new[] { false, true })
        {
            roles.Value = withRoles;
            int start = Bus.Sent.Count;
            int attempts = UiProbe.CableAttempts;
            UiProbe.Toast = null;
            UiProbe.RejectNextCableOrder = true;
            BeginServiceRound(original);
            Tick(Time.time + 1);
            Draw();
            var packets = Bus.Sent.Skip(start).Where(m => m.Bytes.Length == FrameBytes).ToArray();
            const TaskFeatures remaining = TaskFeatures.Bottle | TaskFeatures.Notes;
            Require(packets.Length > 0 && packets.All(m => Decode<Frame>(m.Bytes).Features == remaining) &&
                Last(Runner).Features == remaining && UiProbe.CableOrder == 0 && UiProbe.CableAttempts == attempts + 1 &&
                cables.Value, "a failed host shuffle leaves both teams on stock colors throughout this round only");
            var words = new RatLab.API.TextTable(_advanced.GetType(), "events");
            Require(UiProbe.Toast?.MessageText.text == words["cables.unavailable"], "only the host receives a cable fallback notice");
            UiProbe.Toast = null;
            Tick(Time.time + 1);
            Draw();
            Require(UiProbe.Toast == null && UiProbe.CableAttempts == attempts + 1,
                "later snapshots neither retry the host shuffle nor repeat its notice");
        }
        int applied = UiProbe.CableAttempts;
        BeginServiceRound(original);
        Require(UiProbe.CableAttempts == applied + 1, "a fresh host round tries the original setting exactly once");
        Require(Last(Chef).Phase == Phase.Match && Last(Chef).Features == TaskFeatures.All &&
            Last(Fighter).Features == TaskFeatures.All && UiProbe.CableOrder == 1 + _epoch % 23 &&
            Game.ChosenGoals.Contains((int)Doors), "compatible roles and tasks share all three enabled variants");
        CheckBottle(true);

        roles.Value = false;
        for (byte mask = 0; mask <= 7; mask++)
        {
            cables.Value = (mask & 1) != 0;
            bottle.Value = (mask & 2) != 0;
            notes.Value = (mask & 4) != 0;
            BeginServiceRound(original);
            Require(Last(Runner).Features == (TaskFeatures)mask && Snapshot(Chef)[FeaturesByte] == mask &&
                UiProbe.CableOrder == (cables.Value ? 1 + _epoch % 23 : 0) && Game.ChosenGoals.Contains((int)Doors),
                $"task settings {mask} reach both teams and draw custom cards without a role roster");
            CheckBottle(bottle.Value);
        }
        MatchOption("GoalLock").Value = true;
        UiProbe.KitchenRunning = UiProbe.StorageRunning = false;
        priority.Value = true;
        MatchOption("GoalToilets").Value = MatchOption("GoalDoors").Value = false;
        UnityEngine.Random.PickLast = true;
        BeginServiceRound(GameGoal.RingBell, GameGoal.OpenSafe, GameGoal.PushBottle, GameGoal.PlayTape);
        UnityEngine.Random.PickLast = false;
        priority.Value = false;
        MatchOption("GoalToilets").Value = MatchOption("GoalDoors").Value = true;
        Require(Game.GetCurrentGoals().SequenceEqual(new[] { Ovens, GameGoal.OpenSafe }),
            "a tasks-only host prioritizes the only enabled card and keeps the native safe");
        foreach (var actor in Game.AllPlayerControllers)
        {
            var state = Last(actor);
            Require(state.Phase == Phase.Tasks && state.Actor == actor.NetworkObjectId && state.Features == TaskFeatures.All &&
                state.Job == Job.None && state.Style == ChefStyle.None && state.TrapMeters == -1 && state.BreathWait == -1 &&
                state.WispActorPlusOne == 0 && state.Duel.Empty &&
                state.Tuning.Equals(Tuning.Defaults) && state.Layout != 0 && state.Layout == Last(Chef).Layout,
                "every body, including the chef, receives the same tasks-only layout with no role or trap powers");
        }
        int sent = Bus.Sent.Count;
        Request(Chef.OwnerClientId, 0);
        Request(Chef.OwnerClientId, 4);
        Bus.Inject(Fighter.OwnerClientId, AimedRequest(45));
        Runner.TauntServerRpc();
        Require(Bus.Sent.Count == sent && UiProbe.Hud == $"tasks/{Runner.NetworkObjectId}",
            "a tasks-only room cannot use a taunt, local ability, chef choice or aimed request");
        Fighter.Grab(Chef);
        Fighter.TauntServerRpc();
        Tick(Time.time + .125f);
        Fighter.TauntServerRpc();
        Require(Bus.Sent.Count == sent && Fighter.IsHeldByChef && Fighter.HeldByVar.Subscribers == 0 &&
            Last(Fighter).Struggle == 0, "two held presses cannot activate a tug in a tasks-only room");
        Fighter.pickup.DropRatServerRpc(new(Fighter), new(Chef));
        CheckMixedQuestions();
        CheckBottle(true);
        CheckSafeNotes();

        // The host cannot change the opening flags by editing the file during the match.
        cables.Value = bottle.Value = notes.Value = false;
        TaskScene.Kitchen.Toggle(Runner.OwnerClientId);
        SettleService();
        Require(TaskProgress.Ovens(Last(Runner).TaskProgress) == (int)OvenProgress.Kitchen &&
            Last(Chef).TaskProgress == Last(Runner).TaskProgress && Last(Chef).Features == TaskFeatures.All,
            "both teams receive live oven progress with their original task flags and no role roster");
        TaskScene.Storage.Toggle(Fighter.OwnerClientId);
        SettleService();
        SettleService();
        Require(Game.GoalCompleted(Ovens) && Game.RestaurantRatingVar.Value == 2 &&
            Game.GoalCredits.Single() == (Ovens, Fighter.OwnerClientId) &&
            Last(Chef).GoalLockUntil > Net.ServerTime.Time && Last(Chef).GoalLockUntil == Last(Runner).GoalLockUntil,
            "the independent task scores a native star and pauses the next two objectives");
        var key = new SafeButtonInteractable { GoalParent = TaskScene.Safe };
        key.StartInteract(Runner);
        Require(key.Starts == 0, "the goal lock blocks a revealed safe even when roles are off");
        byte[] snapshot = Snapshot(Chef);
        var expected = Decode<Frame>(snapshot);
        AsGuest(Chef, messages =>
        {
            CheckBottle(true);
            Require(UiProbe.Hud == $"tasks/{Chef.NetworkObjectId}" && UiProbe.CableOrder == 1 + _epoch % 23 &&
                Decode<Frame>(UiProbe.LocalFrame).Equals(expected),
                "a guest with all local switches off adopts the host's exact task snapshot");
            var changed = (byte[])snapshot.Clone();
            BitConverter.GetBytes(1UL).CopyTo(changed, 72);
            messages.Inject(0, changed);
            Draw();
            Require(Decode<Frame>(UiProbe.LocalFrame).Equals(expected), "a task frame cannot introduce a wisp marker");
            changed = (byte[])snapshot.Clone();
            changed[FeaturesByte] = 0;
            messages.Inject(0, changed);
            InputController.instance.sprint = true;
            Tick(Time.time + .125f);
            InputController.instance.sprint = false;
            Draw();
            key.StartInteract(Chef);
            Require(messages.Sent.Count == 0 && key.Starts == 0 && Decode<Frame>(UiProbe.LocalFrame).Equals(expected) &&
                UiProbe.CableOrder == 1 + _epoch % 23, "a changed feature mask cannot unlock tasks or activate chef input");
            Game.CurrentGameState.Value = GameState.InLobby;
            Require(UiProbe.CableOrder == 0 && TaskScene.Notes.All(note => note.Texts.All(cell => cell.text != "?")),
                "returning to the lobby restores the original wires and both papers");
            CheckBottle(false);
        }, snapshot);
        Game.CurrentGameState.Value = GameState.InGame;
        AsGuest(Chef, messages =>
        {
            Require(UiProbe.CableOrder == 0, "an early guest snapshot cannot color a missing cable");
            messages.Inject(0, snapshot);
            Require(UiProbe.CableOrder == 1 + _epoch % 23 && messages.Sent.Count == 0,
                "a late guest applies the existing host order without a new request");
        }, snapshot, _ => UiProbe.RejectNextCableOrder = true);
        CheckGuestBottleGrades(snapshot);
        MatchOption("GoalLock").Value = false;
        UiProbe.KitchenRunning = UiProbe.StorageRunning = false;
        TaskScene.Notes = Array.Empty<PostIt>();
        TaskScene.Safe = null;
        Game.GoalDifficultyVar.Value = GoalDifficulty.Easy;
        roles.Value = true;
        BeginServiceRound(original);
        Require(Last(Chef).Phase == Phase.Match && Last(Chef).Features == TaskFeatures.None &&
            Last(Chef).GoalLockUntil == 0 && UiProbe.CableOrder == 0, "a later role match inherits no task flags or lock");
    }

    private static void CheckTaskMigration()
    {
        var type = _advanced.GetType().Assembly.GetType("RatLab.Advanced.HostOptions", throwOnError: true);
        foreach (bool roles in new[] { false, true })
            foreach (bool? saved in new bool?[] { null, false, true })
            {
                var config = new ConfigFile();
                config.Saved[("Match", "Enabled")] = roles;
                if (saved.HasValue)
                    config.Saved[("Match", "Tasks")] = saved.Value;
                Activator.CreateInstance(type, config);
                var enabled = (ConfigEntry<bool>)config.Items[("Match", "Enabled")];
                var tasks = (ConfigEntry<bool>)config.Items[("Match", "Tasks")];
                Require(enabled.Value == roles && tasks.Value == (saved ?? roles),
                    "only a missing task setting inherits the imported role switch");
                Require(!((ConfigEntry<bool>)config.Items[("Match", "GoalPriority")]).Value &&
                    !((ConfigEntry<bool>)config.Items[("Match", "GoalPour")]).Value &&
                    !((ConfigEntry<bool>)config.Items[("Match", "GoalSinks")]).Value &&
                    !((ConfigEntry<bool>)config.Items[("Match", "PoisonAlarm")]).Value &&
                    !((ConfigEntry<bool>)config.Items[("Rats", "Wisp")]).Value &&
                    !((ConfigEntry<bool>)config.Items[("Chef", "Gunslinger")]).Value,
                    "upgraded presets leave priority, pouring, both faucets, bait alerts, Wisp and Gunslinger disabled");
                enabled.Value = !roles;
                Require(tasks.Value == (saved ?? roles), "changing roles after binding cannot edit the imported task setting");
            }
    }

    // Replay one actual task packet at each possible remainder instead of hoping to roll all three bottle grades.
    private static void CheckGuestBottleGrades(byte[] snapshot)
    {
        var sample = (byte[])snapshot.Clone();
        sample[FeaturesByte] = (byte)TaskFeatures.Bottle;
        for (uint grade = 0; grade < 3; grade++)
        {
            _epoch = 300 + grade;
            BitConverter.GetBytes(_epoch).CopyTo(sample, 0);
            Game.CurrentGameState.Value = GameState.InGame;
            AsGuest(Chef, messages =>
            {
                CheckBottle(true);
                Require(UiProbe.CableOrder == 0 && TaskScene.Notes.All(note => note.Texts.All(cell => cell.text != "?")),
                    "bottle-only snapshots do not change cables or notes");
            }, sample);
        }
    }

    private static void CheckBottle(bool enabled)
    {
        var bottle = new PushableBottle();
        if (!enabled)
        {
            Require(bottle.InteractionTime == 4 && bottle.GetText(Runner) == "Push" && bottle.GetStatusBarText() == "Pushing",
                "without bottle weight the native duration and both original prompts remain unchanged");
            return;
        }
        int grade = (int)(_epoch % 3);
        var words = new RatLab.API.TextTable(_advanced.GetType(), "events");
        string label = words[new[] { "bottle.normal", "bottle.heavy", "bottle.full" }[grade]];
        Require(bottle.InteractionTime == 4 + grade && bottle.GetText(Runner) == label &&
            bottle.GetStatusBarText() == words.Format("bottle.relay", label), "bottle speed and relay text agree with the epoch");
        bottle.NativeTime = 8;
        Require(bottle.InteractionTime == 8 + 2 * grade, "the chosen weight multiplies the native difficulty duration");
        if (!bottle.IsServer)
            return;
        float duration = bottle.InteractionTime;
        bottle.StartInteract(Runner);
        bottle.Advance(duration * .25f);
        bottle.StopInteract(Runner);
        bottle.StartInteract(Fighter);
        bottle.Advance(duration * .5f);
        Require(bottle.InteractingPlayer == Fighter && bottle.FillAmountVar.Value == .75f,
            "a second rat continues the same weighted push without losing the first quarter");
        bottle.Advance(duration * .25f);
        Require(!bottle.IsTimingVar.Value && bottle.FillAmountVar.Value == 1, "the bottle finishes exactly at its weighted duration");
    }

    private static void CheckSafeNotes()
    {
        const string code = "3579";
        int slot = (int)(_epoch % 4);
        var safe = TaskScene.Safe = new SafeInteractable();
        safe.WantedCodeVar.Value = new(code);
        var key = new SafeButtonInteractable { GoalParent = safe };
        var notes = TaskScene.Notes = new[] { new PostIt(), new PostIt() };
        int[] all = { 0, 1, 2, 3 };
        Game.GoalDifficultyVar.Value = GoalDifficulty.Easy;
        notes[0].SetTextClientRpc(code, all);
        Require(notes[0].Texts.All(cell => cell.text != "?"), "one note arriving early cannot hide an unverified digit");
        notes[1].SetTextClientRpc(code, all);
        Require(notes.All(note => note.Texts[slot].text == "?" && note.Texts.Count(cell => cell.text == "?") == 1) &&
            key.GetText(Fighter).Contains("24") && key.GetText(Chef) == "Key" && safe.WantedCodeVar.Value.ToString() == code,
            "both easy notes mask the same digit while only rats see the sum and the actual code remains unchanged");
        Game.GoalDifficultyVar.Value = GoalDifficulty.Hard;
        notes[1].SetTextClientRpc(code, new[] { 0, 1 });
        notes[0].SetTextClientRpc(code, new[] { 2, 3 });
        Require(notes.SelectMany(note => note.Texts).Count(cell => cell.gameObject.activeSelf && cell.text == "?") == 1 &&
            key.GetText(Runner).Contains("24"), "split notes, even in reverse order, mask exactly one visible digit");
        safe.WasCrackedVar.Value = true;
        Require(key.GetText(Runner) == "Key", "a cracked safe loses the temporary sum hint");
        safe.WasCrackedVar.Value = false;
    }
}
