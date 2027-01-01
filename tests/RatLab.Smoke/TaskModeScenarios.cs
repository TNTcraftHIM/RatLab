using System;
using System.Linq;
using System.Reflection;
using BepInEx.Configuration;
using RatLab.Advanced;
using RatLab.API;
using UnityEngine;

internal static partial class Scenarios
{
    private const TaskFeatures RetiredFeatures = TaskFeatures.Cables | TaskFeatures.Bottle | TaskFeatures.Notes;
    private const TaskFeatures RoleOnly = TaskFeatures.CageCheck | TaskFeatures.FastPoison | TaskFeatures.PoisonTraps;
    // Task kicks default on in either mode. Phone and paper require task variants.
    private const TaskFeatures RoleSwitches = RoleOnly | TaskFeatures.TaskKick;

    // This path uses real lobby reports, host presets, opening draws and private frames.
    private static void CheckIndependentTasks()
    {
        CheckTaskMigration();
        var roles = MatchOption("Enabled");
        var tasks = MatchOption("Tasks");
        var phone = new PhoneInteractable();
        TaskScene.Phones = new[] { phone };
        MatchOption("Traps").Value = true;
        MatchOption("CageCheck").Value = true;
        MatchOption("PoisonAlarm").Value = true;
        MatchOption("FastPoison").Value = true;
        MatchOption("PoisonTraps").Value = true;
        int shows = TaskScene.PhoneShows;
        Require(roles.Value && tasks.Value && MatchOption("RandomPhone").Value &&
            RetiredTasks.All(key => !_advanced.Config.Items.ContainsKey(("Match", key))),
            "both systems can run without registering retired task settings");
        var original = new[] { GameGoal.PlayTape, GameGoal.RingBell, GameGoal.OpenSafe, GameGoal.PrankCall };
        roles.Value = false;
        foreach (string version in new[] { null, "", "0.0.24", "0.0.25", "0.0.26", "0.0.27", "0.0.30", "0.0.31", "0.0.32",
            "0.0.33", "0.0.34", "0.0.35", "0.0.36", "0.0.37", "0.0.38", "0.0.39", "0.0.40", "0.0.41", "0.0.49" })
        {
            ReportTaskVersions(version);
            Game.SetGoals(original);
            StartRejectedRound(Time.time + 1);
            Require(StockPhone(phone) && TaskScene.PhoneShows == shows &&
                Game.ChosenGoals.SequenceEqual(original.Select(goal => (int)goal)) && UiProbe.CableOrder == 0,
                "missing, API-only and older peers all leave a tasks-only room completely vanilla");
            CheckOriginalQuestions();
            CheckBottle(false);
        }

        roles.Value = true;
        OpenServiceRound(original, "0.0.24");
        Require(UiProbe.LocalFrame == null && StockPhone(phone) && TaskScene.PhoneShows == shows &&
            UiProbe.CableOrder == 0 && Game.ChosenGoals.SequenceEqual(original.Select(g => (int)g)) &&
            roles.Value && tasks.Value, "an older peer disables both systems for one round and preserves the presets");
        CheckOriginalQuestions();
        CheckBottle(false);

        tasks.Value = false;
        BeginServiceRound(original);
        Require(Last(Runner).Features == RoleSwitches,
            "a roles-only round enables the role switches and task kicks");
        Require(Last(Chef).Layout == 0 && Last(Chef).Job == Job.Chef, "roles-only keeps the chef role and layout");
        Require(StockPhone(phone) && TaskScene.PhoneShows == shows, "roles-only keeps the original phone");
        Require(Last(Chef).TrapMeters == 0, "roles-only keeps the trap setting");
        Require(Game.ChosenGoals.SequenceEqual(original.Select(g => (int)g)), "roles-only keeps original goals");
        var cage = MatchOption("CageCheck");
        cage.Value = false;
        Require(Last(Runner).Features == RoleSwitches,
            "mid-round edits do not remove a live role switch");
        BeginServiceRound(original);
        Require(Last(Chef).Features == (RoleSwitches & ~TaskFeatures.CageCheck) && Last(Runner).Features == Last(Chef).Features,
            "the next same-version role match honors the disabled cage check");
        cage.Value = true;
        MatchOption("Traps").Value = false;
        BeginServiceRound(original);
        Require(Last(Chef).Features == (RoleSwitches & ~TaskFeatures.PoisonTraps) && Last(Runner).TrapMeters == -1,
            "turning traps off takes trap poison with it and leaves the other role switches alone");
        MatchOption("Traps").Value = true;
        var roleFrame = (byte[])Snapshot(Chef).Clone();
        CheckOriginalQuestions();
        CheckBottle(false);

        tasks.Value = true;
        foreach (bool withRoles in new[] { false, true })
        {
            roles.Value = withRoles;
            int start = Bus.Sent.Count;
            int attempts = UiProbe.CableAttempts;
            BeginServiceRound(original);
            Tick(Time.time + 1);
            var packets = StatePackets(start, withRoles);
            var active = TaskFeatures.Phone | TaskFeatures.Paper | (withRoles ? RoleSwitches : TaskFeatures.TaskKick);
            Require(packets.All(packet => DecodeSnapshot(packet).Features == active) &&
                Last(Runner).Features == active && UiProbe.CableOrder == 0 && UiProbe.CableAttempts == attempts &&
                Game.ChosenGoals.SequenceEqual(new[] { (int)GameGoal.PlayTape, (int)Toilets, (int)GameGoal.OpenSafe, (int)GameGoal.PrankCall }),
                "random dialing is independent of roles, while cage timing requires a same-version role match");
            CheckOriginalQuestions();
            CheckBottle(false);
            CheckPhoneReplay(phone, late: !withRoles);
        }
        CheckPhoneOptions(phone);
        roles.Value = false;
        MatchOption("GoalLock").Value = true;
        UiProbe.KitchenRunning = UiProbe.StorageRunning = false;
        MatchOption("GoalToilets").Value = false;
        MatchOption("GoalHeist").Value = false;
        MatchOption("GoalRelight").Value = false;
        MatchOption("GoalPaper").Value = MatchOption("GoalFlour").Value = MatchOption("GoalNapkins").Value = false;
        UnityEngine.Random.PickLast = false;
        BeginServiceRound(GameGoal.RingBell, GameGoal.OpenSafe, GameGoal.PushBottle, GameGoal.PlayTape);
        MatchOption("GoalToilets").Value = true;
        MatchOption("GoalHeist").Value = true;
        MatchOption("GoalRelight").Value = true;
        MatchOption("GoalPaper").Value = MatchOption("GoalFlour").Value = MatchOption("GoalNapkins").Value = true;
        Require(Game.GetCurrentGoals().SequenceEqual(new[] { Ovens, GameGoal.OpenSafe }),
            "a tasks-only host draws the only enabled card in the first slot and keeps the native safe");
        foreach (var actor in Game.AllPlayerControllers)
        {
            var state = Last(actor);
            Require(state.Phase == Phase.Tasks && state.Actor == actor.NetworkObjectId && state.Features == TaskFeatures.TaskKick &&
                state.Job == Job.None && state.Style == ChefStyle.None && state.TrapMeters == -1 &&
                state.WispActorPlusOne == 0 && state.Duel.Empty && state.GunRecallUntil == 0 && state.CageMultiplier == 0 &&
                state.Layout != 0 && state.Layout == Last(Chef).Layout,
                "every body, including the chef, receives the same tasks-only layout with no role or trap powers");
        }
        int sent = Bus.Sent.Count;
        Request(Chef.OwnerClientId, 0);
        Request(Chef.OwnerClientId, 4);
        Bus.Inject(Fighter.OwnerClientId, AimedRequest(45));
        Runner.PressTaunt();
        Require(Bus.Sent.Count == sent && UiProbe.Hud == $"tasks/{Runner.NetworkObjectId}",
            "a tasks-only room cannot use a taunt, local ability, chef choice or aimed request");
        Fighter.Grab(Chef);
        Fighter.PressTaunt();
        Tick(Time.time + .125f);
        Fighter.PressTaunt();
        Require(Bus.Sent.Count == sent && Fighter.IsHeldByChef && Fighter.HeldByVar.Subscribers == 0 &&
            Last(Fighter).Struggle == 0, "two held presses cannot activate a tug in a tasks-only room");
        Fighter.pickup.DropRatServerRpc(new(Fighter), new(Chef));
        CheckOriginalQuestions();
        CheckBottle(false);
        CheckNativeSafe();
        TaskScene.Kitchen.Toggle(Runner.OwnerClientId);
        SettleService();
        Require(TaskProgress.Ovens(Last(Runner).TaskProgress) == (int)OvenProgress.Kitchen &&
            Last(Chef).TaskProgress == Last(Runner).TaskProgress && Last(Chef).Features == TaskFeatures.TaskKick,
            "both teams receive live oven progress with no experimental flags or role roster");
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
        // Compare against the host's local state, independent of the compact encoder and decoder.
        var expected = Last(Runner);
        expected.Actor = Chef.NetworkObjectId;
        BitConverter.GetBytes(_epoch).CopyTo(roleFrame, 0);
        AsGuest(Chef, messages =>
        {
            CheckBottle(false);
            Require(UiProbe.Hud == $"tasks/{Chef.NetworkObjectId}" && UiProbe.CableOrder == 0 &&
                snapshot.Length == TaskFrameBytes && Decode<Frame>(UiProbe.LocalFrame).Equals(expected),
                "the guest restores the host's task state and neutral role defaults");
            var mixed = (byte[])UiProbe.LocalFrame.Clone();
            BitConverter.GetBytes(0d).CopyTo(mixed, At<Frame>(nameof(Frame.GoalLockUntil)));
            messages.Inject(0, mixed);
            messages.Inject(0, roleFrame);
            Draw();
            Require(Decode<Frame>(UiProbe.LocalFrame).Equals(expected),
                "neither a personal state naming the tasks phase nor a same-epoch chef frame can change a tasks-only round");
            messages.Inject(0, WithFeatures(snapshot, TaskFeatures.All));
            messages.Inject(0, WithFeatures(snapshot, expected.Features | TaskFeatures.Paper));
            InputController.instance.sprint = true;
            Tick(Time.time + .125f);
            InputController.instance.sprint = false;
            Draw();
            key.StartInteract(Chef);
            Require(messages.Sent.Count == 0 && key.Starts == 0 && Decode<Frame>(UiProbe.LocalFrame).Equals(expected) &&
                UiProbe.CableOrder == 0, "a changed feature mask cannot unlock tasks or activate chef input");
            Tick(Time.time + 1.375f);
            Draw();
            Require(UiProbe.LocalFrame != null, "a task frame still draws after 1.5 seconds");
            messages.Inject(0, roleFrame);
            Tick(Time.time + .125f);
            Draw();
            key.StartInteract(Chef);
            Require(UiProbe.LocalFrame == null && UiProbe.Hud == null && key.Starts == 0,
                "a rejected role frame cannot refresh the 1.6-second task HUD or shorten the server lock");
            messages.Inject(0, snapshot);
            Draw();
            Require(Decode<Frame>(UiProbe.LocalFrame).Equals(expected), "a fresh task frame restores the original deadline");
            Game.CurrentGameState.Value = GameState.InLobby;
            Draw();
            Require(UiProbe.LocalFrame == null && TaskScene.ReceivedProgress() == 0 && UiProbe.CableOrder == 0 &&
                TaskScene.Notes.All(note => note.Texts.All(cell => cell.text != "?")),
                "returning to the lobby clears task state and restores the original wires and both papers");
            CheckBottle(false);
        }, snapshot, messages =>
        {
            messages.Inject(0, snapshot, TestProtocol.PreviousChannel);
            messages.Inject(0, snapshot, OtherPatchChannel);
            Draw();
            Require(UiProbe.LocalFrame == null && UiProbe.Hud == null,
                "a valid tasks-only frame cannot open a guest session on a retired channel or a different patch");
            foreach (var flag in Enumerable.Range(0, 16).Select(bit => (TaskFeatures)(1 << bit))
                .Where(bit => (bit & (RoleOnly | ~TaskFeatures.All)) != 0))
            {
                messages.Inject(0, WithFeatures(snapshot, flag));
                Draw();
                Require(UiProbe.LocalFrame == null && !RatLab.API.Round.Active,
                    $"a role-only or reserved bit ({flag}) cannot open a task session");
            }
        });
        Game.CurrentGameState.Value = GameState.InGame;
        var stale = WithFeatures(snapshot, RetiredFeatures);
        int live = TaskProgress.PackMatch((int)OvenProgress.Kitchen, TaskProgress.ToiletCode(2, 3), 5, 0, 7, 3);
        BitConverter.GetBytes(live).CopyTo(stale, At<TaskFrame>(nameof(TaskFrame.TaskProgress)));
        AsGuest(Chef, messages =>
        {
            Require(UiProbe.CableOrder == 0 && TaskScene.ReceivedProgress() == live,
                "retired feature flags preserve live oven, relight, toilet, flour and paper progress without changing wire colors");
            // 0x5a in the third byte now means flour mask 10 and five burned napkins.
            foreach (int valid in new[] { 5 << 4, 10 << 4, 90 << 16, 6 << 20 })
            {
                var accepted = (byte[])stale.Clone();
                BitConverter.GetBytes(valid).CopyTo(accepted, At<TaskFrame>(nameof(TaskFrame.TaskProgress)));
                messages.Inject(0, accepted);
                Require(TaskScene.ReceivedProgress() == valid, "expanded relight and napkin progress reaches the guest");
            }
            messages.Inject(0, stale);
            foreach (int invalid in new[] { 7 << 20, 11 << 4, 21 << 24, 1 << 20 | 1 << 4 })
            {
                var rejected = (byte[])stale.Clone();
                BitConverter.GetBytes(invalid).CopyTo(rejected, At<TaskFrame>(nameof(TaskFrame.TaskProgress)));
                messages.Inject(0, rejected);
                Require(TaskScene.ReceivedProgress() == live, "retired flags cannot admit invalid live task progress");
            }
            messages.Inject(0, stale);
            CheckNativeSafe();
            CheckBottle(false);
            Require(UiProbe.CableOrder == 0 && TaskScene.ReceivedProgress() == live && messages.Sent.Count == 0,
                "repeating stale task flags cannot enable experimental mechanics on a live guest");
        }, stale);
        MatchOption("GoalLock").Value = false;
        UiProbe.KitchenRunning = UiProbe.StorageRunning = false;
        CheckExperimentalVariants();
        TaskScene.Notes = Array.Empty<PostIt>();
        TaskScene.Safe = null;
        Game.GoalDifficultyVar.Value = GoalDifficulty.Easy;
        roles.Value = true;
        BeginServiceRound(original);
        Require(Last(Chef).Phase == Phase.Match && Last(Chef).Features == (RoleSwitches | TaskFeatures.Paper) &&
            Last(Chef).GoalLockUntil == 0 && UiProbe.CableOrder == 0, "a later role match keeps the cage check without inheriting archived flags or locks");
        var taskFrame = (byte[])snapshot.Clone();
        BitConverter.GetBytes(_epoch).CopyTo(taskFrame, 0);
        AsGuest(Chef, messages =>
        {
            messages.Inject(0, taskFrame);
            Draw();
            Require(Decode<Frame>(UiProbe.LocalFrame) is { Phase: Phase.Match, Job: Job.Chef, GoalLockUntil: 0 },
                "a same-epoch task frame cannot disable a guest chef or restore the old lock");
        });
    }

    private static void CheckNativeSafe()
    {
        const string code = "3579";
        var safe = TaskScene.Safe = new SafeInteractable();
        safe.WantedCodeVar.Value = new(code);
        var key = new SafeButtonInteractable { GoalParent = safe };
        Game.GoalDifficultyVar.Value = GoalDifficulty.Easy;
        TaskScene.Notes = new[] { new PostIt(), new PostIt() };
        foreach (var note in TaskScene.Notes)
            note.SetTextClientRpc(code, new[] { 0, 1, 2, 3 });
        Require(TaskScene.Notes.All(note => string.Concat(note.Texts.Select(cell => cell.text)) == code) &&
            key.GetText(Runner) == "Key" && key.GetText(Chef) == "Key",
            "both native safe papers and the keypad remain unchanged");
    }

    // Exercise archived mechanics directly in the fixture, with no live options or host draw enabling them.
    private static void CheckExperimentalVariants()
    {
        BeginServiceRound(GameGoal.OpenSafe, GameGoal.PlayTape, GameGoal.RingBell);
        void Begin(bool roles, ushort mask)
        {
            Require(TaskScene.BeginExperimental(roles, mask), "the isolated feature session starts");
            if (roles)
                AssignDrill(new[] { Job.Trickster, Job.Fighter, Job.Scout }, ChefStyle.Listen);
            Tick(Time.time + 1);
            _epoch = BitConverter.ToUInt32(Snapshot(Chef), 0);
        }

        foreach (bool roles in new[] { false, true })
        {
            int start = Bus.Sent.Count;
            int attempts = UiProbe.CableAttempts;
            UiProbe.RejectNextCableOrder = true;
            Begin(roles, (ushort)RetiredFeatures);
            Tick(Time.time + 1);
            var packets = StatePackets(start, roles);
            const TaskFeatures remaining = TaskFeatures.Bottle | TaskFeatures.Notes;
            Require(packets.All(packet => DecodeSnapshot(packet).Features == remaining) &&
                Last(Runner).Features == remaining && UiProbe.CableOrder == 0 && UiProbe.CableAttempts == attempts + 1,
                "an isolated failed shuffle suppresses cables for the entire round without retrying");
        }
        int applied = UiProbe.CableAttempts;
        Begin(true, (ushort)RetiredFeatures);
        Require(UiProbe.CableAttempts == applied + 1 && Last(Chef).Phase == Phase.Match &&
            Last(Chef).Features == RetiredFeatures && Last(Fighter).Features == RetiredFeatures &&
            UiProbe.CableOrder == 1 + _epoch % 23, "the next isolated role session can apply the wire order once");
        CheckBottle(true);
        for (ushort mask = 0; mask <= (ushort)RetiredFeatures; mask++)
        {
            Begin(false, mask);
            var snapshotAtChef = Snapshot(Chef);
            bool cables = (mask & (ushort)TaskFeatures.Cables) != 0;
            Require(Last(Runner).Features == (TaskFeatures)mask &&
                BitConverter.ToUInt16(snapshotAtChef, FeaturesOffset(snapshotAtChef)) == mask &&
                UiProbe.CableOrder == (cables ? 1 + _epoch % 23 : 0),
                $"isolated feature mask {mask} reaches both teams");
            CheckBottle((mask & (ushort)TaskFeatures.Bottle) != 0);
        }
        var puzzles = _advanced.GetType().GetProperty("PuzzleVariants", BindingFlags.NonPublic | BindingFlags.Static);
        try
        {
            puzzles.SetValue(null, true);
            CheckMixedQuestions();
        }
        finally
        {
            puzzles.SetValue(null, false);
        }
        CheckSafeNotes();
        var snapshot = Snapshot(Chef);
        AsExperimentalGuest(Chef, messages =>
        {
            CheckBottle(true);
            Require(UiProbe.CableOrder == 0, "an early experiment snapshot cannot color a missing cable");
            messages.Inject(0, snapshot);
            Require(UiProbe.CableOrder == 1 + _epoch % 23 && messages.Sent.Count == 0,
                "a late experiment snapshot applies the host order without a new request");
            Game.CurrentGameState.Value = GameState.InLobby;
            Require(UiProbe.CableOrder == 0 && TaskScene.Notes.All(note => note.Texts.All(cell => cell.text != "?")),
                "leaving the isolated session restores native wires and papers");
            CheckBottle(false);
        }, snapshot, _ => UiProbe.RejectNextCableOrder = true);
        CheckGuestBottleGrades(snapshot);
    }

    private static void CheckTaskMigration()
    {
        foreach (bool? savedRoles in new bool?[] { null, false, true })
            foreach (bool? saved in new bool?[] { null, false, true })
            {
                var config = new ConfigFile();
                bool roles = savedRoles ?? true;
                if (savedRoles.HasValue)
                    config.Saved[("Match", "Enabled")] = roles;
                config.Saved[("Match", "ScaleRitualUses")] = true;
                foreach (var key in RetiredTasks)
                    config.Saved[("Match", key)] = true;
                if (saved.HasValue)
                {
                    config.Saved[("Match", "FillRoles")] = saved.Value;
                    config.Saved[("Match", "Tasks")] = saved.Value;
                    config.Saved[("Match", "MoveEmptyCage")] = saved.Value;
                    config.Saved[("Match", "RandomPhone")] = saved.Value;
                    config.Saved[("Match", "CageCheck")] = saved.Value;
                    config.Saved[("Match", "FastPoison")] = saved.Value;
                    config.Saved[("Match", "GoalHeist")] = saved.Value;
                    config.Saved[("Match", "GoalRelight")] = saved.Value;
                    config.Saved[("Match", "GoalFlour")] = saved.Value;
                    config.Saved[("Match", "GoalNapkins")] = saved.Value;
                    config.Saved[("Match", "GoalLock")] = saved.Value;
                }
                object options = null;
                config.BindOptions(file => options = OpenOptions(file));
                Require(RetiredTasks.All(key => !config.Items.ContainsKey(("Match", key)) &&
                    config.Saved.TryGetValue(("Match", key), out var value) && value is true),
                    "the simulated preset retains all legacy task values without binding or rewriting them");
                var enabled = (ConfigEntry<bool>)config.Items[("Match", "Enabled")];
                var tasks = (ConfigEntry<bool>)config.Items[("Match", "Tasks")];
                Require(config.Saves == 1 && enabled.DefaultValue && tasks.DefaultValue &&
                    enabled.Value == roles && tasks.Value == (saved ?? true) &&
                    (bool)config.Saved[("Match", "Enabled")] == roles &&
                        (bool)config.Saved[("Match", "Tasks")] == tasks.Value,
                    $"a missing master switch defaults on without changing explicit roles={savedRoles}, tasks={saved}");
                var fill = (ConfigEntry<bool>)config.Items[("Match", "FillRoles")];
                Require(!config.Items.ContainsKey(("Match", "ScaleRitualUses")) &&
                    !config.Items.ContainsKey(("Match", "SkillSlots")) &&
                    !config.Items.ContainsKey(("Match", "GoalLockSeconds")) &&
                    fill.DefaultValue && fill.Value == (saved ?? true) && (bool)config.Saved[("Match", "FillRoles")] == fill.Value,
                    "retired keys stay unbound and roles for all defaults on while preserving an explicit preset");
                Require(((ConfigEntry<bool>)config.Items[("Match", "RandomPhone")]).Value == (saved ?? true),
                    "the phone defaults on and keeps an explicit saved choice");
                var cage = (ConfigEntry<bool>)config.Items[("Match", "CageCheck")];
                Require(cage.DefaultValue && cage.Value == (saved ?? true),
                    "cage timing defaults on and preserves either explicit setting independently of the role switch");
                var quick = (ConfigEntry<bool>)config.Items[("Match", "FastPoison")];
                bool QuickEnabled() => (bool)options.GetType().GetProperty("FastPoison").GetValue(options);
                Require(quick.DefaultValue && quick.Value == (saved ?? true) && QuickEnabled() == (roles && quick.Value) &&
                    (bool)config.Saved[("Match", "FastPoison")] == quick.Value,
                    "quick poisoning defaults on and its saved preference only applies with roles enabled");
                var moveCage = (ConfigEntry<bool>)config.Items[("Match", "MoveEmptyCage")];
                Require(moveCage.DefaultValue && moveCage.Value == (saved ?? true),
                    "cage movement defaults on and preserves an explicit saved choice");
                Require(((ConfigEntry<bool>)config.Items[("Match", "GoalOvens")]).Value &&
                    ((ConfigEntry<bool>)config.Items[("Match", "GoalToilets")]).Value &&
                    ((ConfigEntry<bool>)config.Items[("Match", "GoalHeist")]).Value == (saved ?? true) &&
                    ((ConfigEntry<bool>)config.Items[("Match", "GoalPaper")]).Value &&
                    ((ConfigEntry<bool>)config.Items[("Match", "GoalRelight")]).Value == (saved ?? true) &&
                    ((ConfigEntry<bool>)config.Items[("Match", "GoalFlour")]).Value == (saved ?? true) &&
                    ((ConfigEntry<bool>)config.Items[("Match", "GoalNapkins")]).Value == (saved ?? true) &&
                    ((ConfigEntry<bool>)config.Items[("Match", "GoalLock")]).Value == (saved ?? true) &&
                    ((ConfigEntry<bool>)config.Items[("Match", "PoisonAlarm")]).Value,
                    "upgrades default all seven goals, goal lock and poison aids on, preserving explicit choices");
                enabled.Value = !roles;
                Require(quick.Value == (saved ?? true) && QuickEnabled() == (!roles && quick.Value),
                    "switching roles changes availability without rewriting the poison preset");
                Require(tasks.Value == (saved ?? true), "changing roles after binding cannot edit the imported task setting");
            }
    }

    // Replay one actual task packet at each possible remainder instead of hoping to roll all three bottle grades.
    private static void CheckGuestBottleGrades(byte[] snapshot)
    {
        var sample = WithFeatures(snapshot, TaskFeatures.Bottle);
        for (uint grade = 0; grade < 3; grade++)
        {
            _epoch = 300 + grade;
            BitConverter.GetBytes(_epoch).CopyTo(sample, 0);
            Game.CurrentGameState.Value = GameState.InGame;
            AsExperimentalGuest(Chef, messages =>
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
