using System;
using System.Linq;
using System.Reflection;
using BepInEx;
using BepInEx.Bootstrap;
using HarmonyLib;
using RatLab.Advanced;
using RatLab.API;
using Unity.Netcode;
using UnityEngine;

internal static partial class Scenarios
{
    private static void CheckRoundEvents()
    {
        Game.CurrentGameState.Value = GameState.InLobby;
        Draw();
        SeatPlayers(4, 4);
        Require(Round.ControlledPlayer(Fighter.OwnerClientId) == null, "the lobby has no active match controllers");
        int previous = Round.Id;
        int starts = 0, ends = 0, taunts = 0;
        void Started(GameManager game)
        {
            starts++;
            Require(game == Game && Round.Active && Round.Id == previous + starts && starts == ends + 1,
                "only an initialized host world starts, after the previous end");
        }
        void Ended()
        {
            ends++;
            Require(!Round.Active && Round.Id == previous + ends && starts == ends &&
                Capture.BlockSecondsLeft(Chef.OwnerClientId) == 0, "end sees the old ID and cleared capture state once");
            if (_advanced != null && ends == 1)
            {
                // Both worlds are playable here. An old epoch would still dispatch to the local owner.
                int notices = UiProbe.SwapNotices;
                UiProbe.NotifySwap(Runner.NetworkObjectId, Net.LocalClientId);
                Require(UiProbe.SwapNotices == notices, "Advanced retires the old session before the next start");
            }
        }
        void Taunted(RatController rat) => taunts++;
        Round.Started += Started;
        Round.Ended += Ended;
        Round.Taunted += Taunted;

        Net.IsHost = false;
        Game.StartRound();
        Require(Round.ControlledPlayer(Fighter.OwnerClientId) == null, "a guest cannot authorize another player's actions");
        Net.IsHost = true;
        foreach (var mode in new[] { GameMode.Coop, GameMode.Party })
        {
            Game.GameModeVar.Value = mode;
            Game.StartRound();
            CheckOriginalQuestions();
            var sign = new StealInteractable { GameGoal = GameGoal.StealReservedSign };
            sign.PickupServerRpc(new(Fighter), Fighter.OwnerClientId);
            Require(Round.ControlledPlayer(Fighter.OwnerClientId) == Fighter && sign.HeldBy == Fighter &&
                Fighter.HeldObject == sign, $"valid {mode} sign pickups stay available");
            sign.DropServerRpc(new(Fighter));
        }
        Game.GameModeVar.Value = GameMode.Versus;
        Game.InTestModeVar.Value = true;
        Game.StartRound();
        Game.InTestModeVar.Value = false;
        Require(!Round.Active && Round.Id == previous && starts == 0, "excluded worlds never consume or revive a host ID");

        StartRound(Time.time + 1, OpeningDrill, ChefStyle.Listen);
        int thunder = UiProbe.Thunder;
        Net.Disconnect(Other.OwnerClientId);
        Other.PressTaunt();
        Require(Other.IsSpawned && taunts == 0 && UiProbe.Thunder == thunder,
            "a disconnected player's last taunt or skill press cannot fire a skill before despawn");
        Net.ConnectedClients.Add(Other.OwnerClientId, new object());
        Runner.Grab(Chef);
        Chef.IsSpawned = false;
        Require(Round.ControlledPlayer(Runner.OwnerClientId) == Runner && Round.ControlledPlayer(Chef.OwnerClientId) == null,
            "a held rat still controls its body but a despawned chef cannot act");
        Require(!Capture.TryEscape(Runner, 9, 2) && Runner.IsHeldByChef && Runner.pickup.drops == 0,
            "a missing holder cannot trigger a drop");
        Chef.IsSpawned = true;
        Require(Capture.TryEscape(Runner, 9, 2) && !Runner.IsHeldByChef, "a live holder can release the same rat");
        new RatController(Runner.OwnerClientId).TauntServerRpc();
        Runner.ControllingClientIdVar.Value = 999;
        Runner.TauntServerRpc();
        Runner.ControllingClientIdVar.Value = Runner.OwnerClientId;
        Require(taunts == 0, "a replaced or uncontrolled rat cannot spend the owner's taunt");
        Runner.PressTaunt();
        Runner.TauntClientRpc();
        Require(taunts == 1 && Capture.BlockSecondsLeft(Chef.OwnerClientId) == 9, "one valid taunt and a live grab ban");
        var toast = UiProbe.Toast;
        GameCanvas.instance.ShowLoadingScreen = true;
        int notices = UiProbe.ToastCount;
        Panel.Notify("task result");
        Panel.Notify("map result");
        Panel.Notify("task result");
        Draw();
        Time.time += 4.1f;
        Draw();
        Require(UiProbe.Toast == toast, "no opening result behind a loading screen");
        GameCanvas.instance.ShowLoadingScreen = false;
        Draw();
        toast = UiProbe.Toast;
        Require(UiProbe.ToastCount == notices + 2 && UiProbe.PreviousToast.MessageText.text == "task result" &&
            toast.MessageText.text == "map result", "two distinct opening results survive a long load exactly once");
        Panel.Notify("first");
        Panel.Notify("second");
        Draw();
        toast = UiProbe.Toast;
        Require(UiProbe.ToastCount == notices + 3 && toast.MessageText.text == "second",
            "ordinary notifications still replace each other");
        Panel.Notify("ordinary");
        Time.time += 4.1f;
        Draw();
        Require(UiProbe.Toast == toast, "ordinary notices still expire after four seconds");
        GameCanvas.instance.ShowLoadingScreen = true;
        Panel.Notify("old round");
        Panel.Notify("old map");
        Draw();
        Game.StartRound();
        GameCanvas.instance.ShowLoadingScreen = false;
        Draw();
        if (_advanced == null)
            Require(UiProbe.Toast == toast, "a notice queued during loading cannot appear in the next world");
        else
            Require(UiProbe.ToastCount == notices + 4 && UiProbe.PreviousToast == toast &&
                UiProbe.Toast.MessageText.text.Contains(new TextTable(_api.GetType(), "api")["lobby.missing"]),
                "a direct restart without reports shows only the new host notice, never either queued result");
        Runner.PressTaunt();
        Capture.GuardThisRound();
        Runner.Grab(Chef);
        Require(Runner.IsHeldByChef && Capture.BlockSecondsLeft(Chef.OwnerClientId) == 0,
            "neither side of a successful escape stays protected in the next world");
        Require(starts == 2 && ends == 1 && taunts == 2, "a direct restart accepts a new same-frame taunt");

        GameCanvas.instance.ShowLoadingScreen = true;
        Game.CurrentGameResult.Value = GameResult.Over;
        Require(Round.ControlledPlayer(Runner.OwnerClientId) == null, "a result closes authority before the next poll");
        Draw();
        Draw();
        Game.CurrentGameResult.Value = GameResult.None;
        GameCanvas.instance.ShowLoadingScreen = false;
        Require(ends == 2 && !Round.Active, "a result ends once during loading and clearing it cannot revive the world");
        Game.StartRound();
        Net.StopServer();
        Net.IsHost = true;
        Require(ends == 3 && !Round.Active, "rehosting before the next poll requires a new world");
        Game.StartRound();
        new GameManager().StartRound();
        Require(starts == 4 && ends == 3 && Round.Active, "a stale manager cannot replace the current world");
        NetworkManager.Singleton = new NetworkManager { IsHost = true };
        Draw();
        NetworkManager.Singleton = Net;
        Require(ends == 4 && !Round.Active, "another host manager cannot inherit the active world");
        Round.Started -= Started;
        Round.Ended -= Ended;
        Round.Taunted -= Taunted;
    }

    private static void ExpectRoundErrors(Action dispatch, params (string Event, Delegate Listener, Exception Cause)[] expected)
    {
        var logged = new System.Collections.Generic.List<Exception>();
        Debug.RoundError = logged.Add;
        try
        {
            dispatch();
        }
        finally
        {
            Debug.RoundError = null;
        }
        Require(logged.Count == expected.Length, $"expected {expected.Length} round errors, got {logged.Count}");
        for (int i = 0; i < expected.Length; i++)
        {
            var (name, listener, cause) = expected[i];
            var method = listener.Method;
            Require(logged[i] is InvalidOperationException error && ReferenceEquals(error.InnerException, cause) &&
                error.Message.Contains("Round." + name) && error.Message.Contains($"{method.DeclaringType?.FullName}.{method.Name}"),
                $"round log {i + 1} identifies {name}, the failing listener and its original exception");
        }
    }

    private static void CheckRoundDispatch()
    {
        var failure = new InvalidOperationException("round callback");
        var other = new InvalidOperationException("also failed");
        int prior = Round.Id, started = 0, ended = 0, taunted = 0;
        void FailStart(GameManager game) => throw failure;
        void FailEnd() => throw failure;
        void FailTaunt(RatController rat) => throw failure;
        void AnotherTaunt(RatController rat) => throw other;
        void Start(GameManager game) => started = Round.Active && game == Game ? Round.Id : -1;
        void End() => ended = !Round.Active && Capture.BlockSecondsLeft(Chef.OwnerClientId) == 0 ? Round.Id : -1;
        void Taunt(RatController rat) => taunted++;

        Round.Started += FailStart;
        Round.Started += Start;
        ExpectRoundErrors(Game.StartRound, (nameof(Round.Started), (Action<GameManager>)FailStart, failure));
        Require(started == prior + 1, "a failed start listener leaves the new world active for the next subscriber");
        Round.Started -= FailStart;
        Round.Taunted += FailTaunt;
        Round.Taunted += AnotherTaunt;
        Round.Taunted += Taunt;
        int native = Runner.TauntCalls;
        ExpectRoundErrors(Runner.PressTaunt,
            (nameof(Round.Taunted), (Action<RatController>)FailTaunt, failure),
            (nameof(Round.Taunted), (Action<RatController>)AnotherTaunt, other));
        Require(taunted == 1 && Runner.TauntCalls == native + 1, "both the next listener and the native taunt still run");
        Runner.TauntClientRpc();
        Require(taunted == 1 && Runner.TauntCalls == native + 2, "same-frame deduplication only suppresses the event");
        Round.Taunted -= FailTaunt;
        Round.Taunted -= AnotherTaunt;
        Round.Taunted -= Taunt;

        var fatal = new OutOfMemoryException("simulated listener exhaustion");
        void Exhausted(RatController rat) => throw fatal;
        Round.Taunted += Exhausted;
        Round.Taunted += Taunt;
        int original = Fighter.TauntCalls;
        try
        {
            Fighter.PressTaunt();
            throw new InvalidOperationException("a fatal callback was swallowed");
        }
        catch (OutOfMemoryException error) when (ReferenceEquals(error, fatal)) { }
        finally
        {
            Round.Taunted -= Exhausted;
            Round.Taunted -= Taunt;
        }
        Require(taunted == 1 && Fighter.TauntCalls == original, "out-of-memory escapes the prefix before further callbacks");

        Capture.GuardThisRound();
        Capture.BlockGrabs(Chef, 2);
        Round.Ended += FailEnd;
        Round.Ended += End;
        ExpectRoundErrors(Game.StartRound, (nameof(Round.Ended), (Action)FailEnd, failure));
        Require(ended == prior + 1 && started == prior + 2 && Round.Active,
            "a failed end listener still permits cleanup and announces the new world");

        void Another(GameManager game) => throw other;
        Round.Started += Another;
        ExpectRoundErrors(Game.StartRound, (nameof(Round.Ended), (Action)FailEnd, failure),
            (nameof(Round.Started), (Action<GameManager>)Another, other));
        Require(ended == prior + 2 && started == prior + 3, "direct restart logs both failures in call order");
        Round.Started -= Another;
        Round.Started -= Start;
        Round.Ended -= FailEnd;
        Round.Ended -= End;

        // These restarts use the very same GameManager and NetworkManager. Only the round changes.
        int calls = 0;
        void RestartOnStart(GameManager game)
        {
            Round.Started -= RestartOnStart;
            game.StartRound();
        }
        void CountStart(GameManager game) => calls++;
        Round.Started += RestartOnStart;
        Round.Started += CountStart;
        Game.StartRound();
        Require(calls == 1 && Round.Id == prior + 5, "a nested start cancels the old start's remaining callbacks");
        Round.Started -= CountStart;
        void RestartOnTaunt(RatController rat) => Game.StartRound();
        Round.Taunted += RestartOnTaunt;
        Round.Taunted += Taunt;
        Runner.PressTaunt();
        Require(taunted == 1 && Round.Id == prior + 6, "a taunt cannot cross a nested restart");
        Round.Taunted -= RestartOnTaunt;
        Runner.PressTaunt();
        Require(taunted == 2, "the new world accepts its own same-frame taunt");
        Round.Taunted -= Taunt;

        void RestartOnEnd()
        {
            Round.Ended -= RestartOnEnd;
            Game.StartRound();
        }
        ended = 0;
        Round.Ended += RestartOnEnd;
        Round.Ended += End;
        Game.StartRound();
        Require(ended == 0 && Round.Active && Round.Id == prior + 7, "nested end cannot clean up or double-start its successor");
        Round.Ended -= End;
        Net.StopServer();
        Net.IsHost = true;
        Require(!Round.Active, "the single nested world ends on server stop");
        RequireNoListeners(typeof(NetworkManager), Net);
        RequireNoListeners(typeof(Round));
    }

    private sealed class GoalPlugin : BaseUnityPlugin, IGoalOverride
    {
        public bool Selected { get; set; }
        public bool Active { get; set; }
    }

    private static void CheckGoalOverride()
    {
        const string id = "example.fixedgoals";
        var goals = new GoalPlugin { Selected = true };
        var roles = MatchOption("Enabled");
        var tasks = MatchOption("Tasks");
        var ritual = MatchOption("ShuffleRitual");
        var saved = (roles.Value, tasks.Value, ritual.Value);
        Chainloader.PluginInfos.Add(id, new PluginInfo { Instance = goals });
        try
        {
            CheckOpeningReports();
            SeatPlayers(1, 1);
            var rules = _advanced as IRestaurantRules;
            Require(rules != null, "Advanced declares the host's restaurant layout requirements");
            roles.Value = tasks.Value = false;
            ReportTaskVersions(null);
            Require(rules.AllowsLayoutChanges, "disabled presets allow maps without Advanced reports");
            Net.IsHost = false;
            Require(!rules.AllowsLayoutChanges, "guest presets cannot authorize a map");
            Net.IsHost = true;
            roles.Value = true;
            Require(!rules.AllowsLayoutChanges, "roles need matching reports before committing a layout");
            roles.Value = false;
            tasks.Value = true;
            ReportTaskVersions("0.0.16");
            Require(!rules.AllowsLayoutChanges, "tasks alone reject an older peer");
            roles.Value = tasks.Value = ritual.Value = true;
            ReportTaskVersions(Panel.Version);
            Require(rules.AllowsLayoutChanges, "both presets allow a map when every report matches");
            Game.CurrentGameState.Value = GameState.InitializingGame;
            Require(rules.AllowsLayoutChanges, "the same connections remain eligible while loading");
            Net.ConnectedClients[Chef.OwnerClientId] = new object();
            Require(!rules.AllowsLayoutChanges, "a replacement connection must not inherit map permission");
            ReportTaskVersions(Panel.Version);
            Require(Round.GoalsReplaced(preview: true) && !Round.GoalsReplaced(preview: false),
                "a selected goal override is only a preview in the lobby");
            // A missing acknowledgement keeps the ordinary role roster and task settings.
            var expectedFeatures = TaskFeatures.CageCheck | TaskFeatures.TaskKick;
            if (MatchOption("ExpandedGoals").Value && MatchOption("GoalPaper").Value)
                expectedFeatures |= TaskFeatures.Paper;
            StartSession(Time.time + 1, Phase.Match);
            Require(Last(Chef).Phase == Phase.Match && Last(Chef).Features == expectedFeatures,
                "unconfirmed goals keep role features");
            Require((Last(Chef).Layout & 7) != 0 && UiProbe.CableOrder == 0,
                "unconfirmed goals cannot suppress restaurant layout settings");

            ReportTaskVersions(null);
            goals.Active = true;
            int sent = Bus.Sent.Count;
            int notices = UiProbe.ToastCount;
            Game.StartRound();
            GameCanvas.instance.SetScreen<GameScreen>();
            Tick(Time.time + 1);
            Draw();
            Require(Round.GoalsReplaced(preview: false) && Bus.Sent.Count == sent && UiProbe.ToastCount == notices &&
                UiProbe.LocalFrame == null && UiProbe.CableOrder == 0 && roles.Value && tasks.Value && ritual.Value,
                "confirmed goals suspend both features for this round without changing the presets");
            goals.Active = goals.Selected = false;
            ReportTaskVersions(Panel.Version);
            StartSession(Time.time + 1, Phase.Match);
            Require(Last(Chef).Phase == Phase.Match && Last(Chef).Features == expectedFeatures &&
                (Last(Chef).Layout & 7) != 0 && UiProbe.CableOrder == 0,
                "returning to ordinary goals restores both presets");
        }
        finally
        {
            Chainloader.PluginInfos.Remove(id);
            (roles.Value, tasks.Value, ritual.Value) = saved;
        }
        Require(!Round.GoalsReplaced(preview: true) && !Round.GoalsReplaced(preview: false),
            "no persistent override after plugin removal");
    }

    private static void CheckOpeningReports()
    {
        var roles = MatchOption("Enabled");
        var tasks = MatchOption("Tasks");
        var language = SokLoc.instance.CurrentLanguage;
        var saved = (roles.Value, tasks.Value);
        try
        {
            SeatPlayers(1, 0);
            Runner.UserNameVar.Value = new("小麦");
            SokLoc.instance.CurrentLanguage = "Chinese (Simplified)";
            foreach (var mode in new[] { (true, false), (false, true), (true, true) })
            {
                (roles.Value, tasks.Value) = mode;
                ReportTaskVersions(null);
                StartRejectedRound(Time.time + 1, "小麦 · 未上报");
                ReportTaskVersions("");
                StartRejectedRound(Time.time + 1, "小麦 · 未上报 职业与任务");
                ReportTaskVersions("0.0.55");
                StartRejectedRound(Time.time + 1, "小麦 · 版本不同 职业与任务 0.0.55");
                ReportTaskVersions(Panel.Version, apiVersion: "0.0.55");
                StartRejectedRound(Time.time + 1, "小麦 · 版本不同 核心接口 0.0.55");
                Require((roles.Value, tasks.Value) == mode, "one incompatible round cannot edit either master");
            }

            // Only a missing report from the same connection may arrive during loading.
            ReportTaskVersions(null);
            Game.CurrentGameState.Value = GameState.InitializingGame;
            SendMatchReports(Panel.Version);
            StartSession(Time.time + 1, Phase.Match);
            Require(Last(Runner).Phase == Phase.Match && !Bus.Registered(TestProtocol.Lobby),
                "the original guest completes the reports before world initialization");
            ReportTaskVersions("");
            Game.CurrentGameState.Value = GameState.InitializingGame;
            SendMatchReports(Panel.Version);
            StartRejectedRound(Time.time + 1, "小麦 · 未上报 职业与任务");

            Runner.UserNameVar.Value = new("<b>guest</b>");
            SokLoc.instance.CurrentLanguage = "English";
            ReportTaskVersions(Panel.Version);
            Game.CurrentGameState.Value = GameState.InitializingGame;
            Net.ConnectedClients[Runner.OwnerClientId] = new object();
            SendMatchReports(Panel.Version);
            StartRejectedRound(Time.time + 1, "Player 2 · Not reported");

            roles.Value = tasks.Value = false;
            ReportTaskVersions(null);
            int sent = Bus.Sent.Count, notices = UiProbe.ToastCount;
            Game.StartRound();
            Tick(Time.time + 1);
            Draw();
            Require(Bus.Sent.Count == sent && UiProbe.LocalFrame == null && UiProbe.ToastCount == notices,
                "no version warning is needed when the host chose native rules");
        }
        finally
        {
            (roles.Value, tasks.Value) = saved;
            SokLoc.instance.CurrentLanguage = language;
        }
    }

    private static void CheckFailedOpening()
    {
        var roles = MatchOption("Enabled");
        var tasks = MatchOption("Tasks");
        var goalLock = MatchOption("GoalLock");
        var ritual = MatchOption("ShuffleRitual");
        var saved = (roles.Value, tasks.Value, goalLock.Value, ritual.Value);
        var started = (Action<GameManager>)Delegate.CreateDelegate(typeof(Action<GameManager>), _advanced,
            _advanced.GetType().GetMethod("StartMatch", BindingFlags.Instance | BindingFlags.NonPublic));
        var text = new TextTable(_advanced.GetType(), "settings");
        try
        {
            tasks.Value = goalLock.Value = ritual.Value = true;
            foreach (bool withRoles in new[] { false, true })
            {
                roles.Value = withRoles;
                SeatPlayers(3, 3);
                ReportTaskVersions(Panel.Version);
                var error = new InvalidOperationException("synthetic restaurant placement failure");
                int applied = 0, sent = Bus.Sent.Count, notices = UiProbe.ToastCount;
                UiProbe.NextLayout = layout => { applied = layout; throw error; };
                ExpectRoundErrors(Game.StartRound, (nameof(Round.Started), started, error));
                var state = UiProbe.Opening();
                Capture.BlockGrabs(Chef, 2);
                Require(applied != 0 && Round.Active && state == default && Game.CurrentGameState.Subscribers == 0 &&
                    Capture.BlockSecondsLeft(Chef.OwnerClientId) == 0,
                    $"the native round survives a failed layout without a session, map, timers or guard (roles={withRoles}, state={state})");
                GameCanvas.instance.SetScreen<GameScreen>();
                Tick(Time.time + 1);
                Draw();
                Draw();
                Require(Bus.Sent.Count == sent && UiProbe.Hud == null && UiProbe.LocalFrame == null &&
                    UiProbe.ToastCount == notices + 1 && UiProbe.Toast.MessageText.text == text["match.rules-failed"],
                    "the failed start gives one host notice and never publishes a partial frame");

                ReportTaskVersions(Panel.Version);
                StartSession(Time.time + 1, withRoles ? Phase.Match : Phase.Tasks);
                Require(Last(Chef).Layout != 0 && UiProbe.Opening().Roles == withRoles,
                    "the next matched round can start with the same preset after a layout failure");
            }
            // A replacement world may start inside the scene callback, before the first opening throws.
            ReportTaskVersions(Panel.Version);
            var stale = new InvalidOperationException("superseded layout");
            uint replacement = 0;
            int prior = Round.Id, toasts = UiProbe.ToastCount;
            UiProbe.NextLayout = _ =>
            {
                // The replacement must qualify on its own lobby reports.
                ReportTaskVersions(Panel.Version);
                StartSession(Time.time + 1, Phase.Match);
                replacement = _epoch;
                throw stale;
            };
            ExpectRoundErrors(Game.StartRound, (nameof(Round.Started), started, stale));
            GameCanvas.instance.SetScreen<GameScreen>();
            Tick(Time.time + 1);
            Draw();
            Require(Round.Id == prior + 2 && replacement != 0 && UiProbe.Opening().Epoch == replacement &&
                UiProbe.Opening().Roles && Last(Chef).Phase == Phase.Match && Last(Chef).Layout != 0 &&
                UiProbe.ToastCount == toasts, $"a replacement opening must survive a stale failure " +
                $"(prior={prior}, current={Round.Id}, replacement={replacement}, state={UiProbe.Opening()}, " +
                $"notices={UiProbe.ToastCount - toasts}, text={UiProbe.Toast?.MessageText.text})");
        }
        finally
        {
            UiProbe.NextLayout = null;
            (roles.Value, tasks.Value, goalLock.Value, ritual.Value) = saved;
        }
    }

    private static void CheckGuestOccupations()
    {
        SeatPlayers(4, 4);
        StartRound(Time.time + 1, OpeningDrill, ChefStyle.Listen);
        int sent = Bus.Sent.Count;
        using (Round.Occupy(Fighter))
        {
            Round.Occupy(Fighter).Dispose();
            Require((Round.SituationOf(Fighter) & Situation.Away) != 0,
                "the host keeps a body away until its last occupation ends");
        }
        var packets = Bus.Sent.Skip(sent).Where(m => m.Id == Fighter.OwnerClientId && m.Channel == TestProtocol.Channel &&
            m.Bytes[4] == (byte)Message.Away).Select(m => m.Bytes).ToArray();
        Require(packets.Length == 2, "the host sends one departure and one return for overlapping occupations");

        AsGuest(Fighter, messages =>
        {
            messages.Inject(0, packets[0]);
            Require((Round.SituationOf(Fighter) & Situation.Away) != 0, "the guest receives the host's occupation");
            messages.Inject(0, packets[1]);
            Require((Round.SituationOf(Fighter) & Situation.Away) == 0, "the guest receives an ordinary return");
            messages.Inject(0, packets[0]);
            Game.CurrentGameState.Value = GameState.InLobby;
            Game.CurrentGameState.Value = GameState.InGame;
            Require((Round.SituationOf(Fighter) & Situation.Away) == 0,
                "leaving for the lobby clears guest occupations even without a return packet");
        });

        var previous = Fighter;
        SeatPlayers(4, 4);
        AsGuest(Fighter, messages =>
        {
            Require(Fighter != previous && Fighter.NetworkObjectId == previous.NetworkObjectId &&
                (Round.SituationOf(Fighter) & Situation.Away) == 0, "a replacement body may reuse the same network ID");
            messages.Inject(0, packets[0]);
            Require((Round.SituationOf(Fighter) & Situation.Away) != 0, "the replacement can be occupied again");
            NetworkManager.Singleton.Disconnect(NetworkManager.ServerClientId);
            Require((Round.SituationOf(Fighter) & Situation.Away) == 0,
                "a guest disconnect clears the new occupation without waiting for a return packet");
        });
    }

    // Run last, after the original Config has been removed. The API must still see world changes.
    private static void CheckLifecycle()
    {
        if (_advanced != null)
        {
            CheckFailedOpening();
            CheckGoalOverride();
            CheckGuestOccupations();
        }
        CheckRoundEvents();
        SeatPlayers(4, 4);
        StartRound(Time.time + 1, TugDrill, ChefStyle.Listen);
        if (_advanced != null)
        {
            StartHeldTug();
            Require(Last(Fighter).Struggle == 1 && Bus.Handler != null && Net.DisconnectSubscribers == 1 &&
                Game.CurrentGameState.Subscribers == 1 && Fighter.HeldByVar.Subscribers == 1,
                "one live struggle and session remain after repeated manager replacements and direct restarts");
            new Mousetrap().Hit(Scout);
            Tick(Time.time + .5f);
            Scout.RatStateVar.Value = RatController.RatState.Normal;
            Scout.Revive.StartInteract(Runner);
            CareStep(Scout.Revive, 4);
            Require(!UiProbe.Held(Scout) && UiProbe.TrapRemaining(Scout) == 12,
                "disarming the trap preserves the injury before the next interaction");
            Scout.Revive.StartInteract(Runner);
            CareStep(Scout.Revive, .5f);
            Require(Scout.Revive.IsTimingVar.Value && Scout.Revive.GetText(Runner) == "治疗队友（4 秒）",
                "unload while a teammate is helping an awake rat");
        }
        if (_advanced != null)
        {
            int effects = UiProbe.FieldClears, outlines = UiProbe.OutlineClears;
            // Keep the normal unload in the two combinations without Config.
            if (_config == null)
                Invoke(_advanced, "OnDestroy");
            else
            {
                var hudError = new InvalidOperationException("HUD reset during unload");
                UiProbe.HudResetFailure = hudError;
                ExpectCallbackFailure(() => Invoke(_advanced, "OnDestroy"), hudError);
            }
            Require(UiProbe.HudResetFailure == null && UiProbe.FieldClears == effects + 1 && UiProbe.OutlineClears == outlines + 1,
                "even a failed HUD reset releases field effects and owned outline materials exactly once");
        }
        Invoke(_qol, "OnDestroy");
        _advanced = _qol = null;
        Scout.Revive.Advance(1);
        Require(!Scout.Revive.IsTimingVar.Value && Scout.Revive.Revives == 0 && Net.DisconnectSubscribers == 0 &&
            Bus.Handler == null && !Harmony.HasAnyPatches("ratlab.advanced") && !Harmony.HasAnyPatches("ratlab.qol")
            && Harmony.HasAnyPatches(Panel.Id), "unloading gameplay releases its transport and only its own patches");
        CheckOriginalQuestions();
        RequireNoListeners(typeof(Round));
        RequireNoListeners(Game.CurrentGameState.GetType(), Game.CurrentGameState);
        RequireNoListeners(Fighter.HeldByVar.GetType(), Fighter.HeldByVar);
        RequireNoListeners(Scout.RatStateVar.GetType(), Scout.RatStateVar);
        RequireNoListeners(Scout.Revive.IsTimingVar.GetType(), Scout.Revive.IsTimingVar);
        if (_config != null)
            CheckPanelRelease();

        SeatPlayers(4, 4);
        Game.StartRound();
        CheckRoundDispatch();
        Game.StartRound();
        Runner.Grab(Chef);
        Runner.Grab(Chef);
        Require(Runner.pickup.grabs == 2, "an unguarded API leaves both native calls alone");
        // The native drop synchronously notifies listeners before TryEscape resumes.
        void Restart(NetworkBehaviourReference before, NetworkBehaviourReference after) => Game.StartRound();
        int oldId = Round.Id;
        Runner.HeldByVar.OnValueChanged += Restart;
        bool escaped = Capture.TryEscape(Runner, 9, 2);
        Runner.HeldByVar.OnValueChanged -= Restart;
        Capture.GuardThisRound();
        Runner.Grab(Chef);
        Require(!escaped && Round.Id == oldId + 1 && Runner.IsHeldByChef && Capture.BlockSecondsLeft(Chef.OwnerClientId) == 0,
            "restarting inside a drop cannot award an escape or protection in the new world");

        var failure = new InvalidOperationException("round shutdown");
        void FailShutdown() => throw failure;
        Round.Ended += FailShutdown;
        int cleaned = 0;
        Round.Ended += () => cleaned++;
        ExpectRoundErrors(() => Invoke(_api, "OnDestroy"), (nameof(Round.Ended), (Action)FailShutdown, failure));
        Game.StartRound();
        Require(cleaned == 1 && !Round.Active && !Harmony.HasAnyPatches(Panel.Id),
            "a failing listener cannot prevent a later cleanup or API shutdown");
        RequireNoListeners(typeof(Round));
        RequireNoListeners(typeof(NetworkManager), Net);

        _api = Load("API");
        Game.StartRound();
        int activeId = Round.Id;
        Round.Ended += () => Invoke(_api, "OnDestroy");
        Round.Ended += () => cleaned++;
        Game.StartRound();
        Require(cleaned == 1 && !Round.Active && Round.Id == activeId && !Harmony.HasAnyPatches(Panel.Id),
            "unloading during end cancels the pending start and remaining callbacks");
        RequireNoListeners(typeof(Round));
        RequireNoListeners(typeof(NetworkManager), Net);
    }

    private static void ExpectCallbackFailure(Action invoke, Exception failure)
    {
        try
        {
            invoke();
        }
        catch (TargetInvocationException error) when (ReferenceEquals(error.InnerException, failure))
        {
            return;
        }
        throw new InvalidOperationException($"callback failure swallowed during {failure.Message}");
    }

    // These are field-like events. A leaked listener can remain silent while its feature is disabled.
    private static void RequireNoListeners(Type type, object source = null)
    {
        var scope = source == null ? BindingFlags.Static : BindingFlags.Instance;
        foreach (var signal in type.GetEvents())
        {
            var field = type.GetField(signal.Name, BindingFlags.NonPublic | scope);
            Require(field != null && field.GetValue(source) == null, $"no stale {type}.{signal.Name} listeners after unload");
        }
    }

    private static void CheckPanelRelease()
    {
        Game.CurrentGameState.Value = GameState.InLobby;
        GameCanvas.instance.SetScreen<GameScreen>();
        var old = Load("Config");
        Require(Panel.OpenSettings(), "the lobby still offers module status after gameplay plugins unload");
        Draw();
        Require(UiProbe.Toggles.Count == 0 && UiProbe.Steps.Count == 0,
            "unloading the gameplay plugins removes their editable settings");
        PressF8();
        int cleared = UiProbe.LobbyNoteClears;
        var current = Load("Config");
        Invoke(current, "Awake");
        Invoke(old, "OnDestroy");
        int clicks = 0;
        bool failNow = false;
        var failure = new InvalidOperationException("option drawing");
        void Home(Panel panel)
        {
            panel.Note("home");
            if (panel.Button("tap"))
                clicks++;
            if (failNow && clicks == 1)
                throw failure;
        }
        void Owner(Panel panel) => panel.Page("probe", p => p.Note("child"));
        var home = Panel.RegisterOptions("custom.example.home", "Host settings", Home, false);
        var owner = Panel.RegisterOptions("custom.example.owner", "Test mod", Owner);
        var other = Panel.RegisterOptions("custom.example.other", "Another mod", p => p.Note("other"));
        Require(UiProbe.LobbyNoteClears == cleared + 1 && Panel.OpenSettings(),
            "late disposal of the old Config preserves its replacement");
        OpenTab("more");
        Pick("Test mod");
        Require(UiProbe.PageRows.Contains("probe") && UiProbe.Notes.Contains("child"),
            "a loose module draws its child page inside the details pane");
        other.Dispose();
        Draw();
        Require(UiProbe.Pane == "Test mod" && UiProbe.Notes.Contains("child") && !UiProbe.Items.Contains("Another mod"),
            "an unrelated removal preserves the selected entry");
        owner.Dispose();
        Draw();
        Require(UiProbe.Items.SequenceEqual(new[] { "Host settings" }) && UiProbe.Pane == "Host settings" &&
            UiProbe.Notes.Contains("home") && !UiProbe.Notes.Contains("child"),
            "removing the selected owner immediately clears the stale pane and falls back to the first remaining entry");

        Game.GameModeVar.Value = GameMode.Coop;
        var common = Panel.RegisterOptions("custom.example.owner", "Test mod", Owner, false);
        owner.Dispose();
        Draw();
        Pick("Test mod");
        Require(UiProbe.PageRows.Contains("probe") && UiProbe.Notes.Contains("child"),
            "a common child page stays open in co-op");
        common.Dispose();
        Game.GameModeVar.Value = GameMode.Versus;
        Draw();
        Require(!UiProbe.Notes.Contains("child") && !UiProbe.Items.Contains("Test mod"),
            "an unsubscribed co-op page cannot leak into versus");
        Pick("Host settings");
        int ends = UiProbe.PanelEnds;
        failNow = true;
        ExpectCallbackFailure(() => Draw("tap"), failure);
        failNow = false;
        Require(UiProbe.PanelEnds == ends + 1 && clicks == 1, "a failing draw still calls End exactly once");
        Draw();
        Require(clicks == 1, "a failed draw cannot replay an already handled click");
        home.Dispose();
        CheckSettingsModules();
        CheckSettingsCapture();
        CheckLocalReportLimit();
        Invoke(current, "OnDestroy");
        Require(UiProbe.LobbyNoteClears == cleared + 2 && !UiProbe.Visible, "the replacement is released exactly once");
        CheckCaptureViewChanges();
    }

    private static void CheckCaptureViewChanges()
    {
        // Each provider runs once during host capture, before the frame selects its view.
        void Capture(object config, string method)
        {
            using var page = Panel.RegisterOptions("sample.view", "View", _ => Invoke(config, method));
            Time.time += 1;
            Draw();
        }

        var first = Activator.CreateInstance(_config.GetType());
        var next = (BaseUnityPlugin)Activator.CreateInstance(_config.GetType());
        // Chainloader lists a plugin before its Awake runs.
        Chainloader.PluginInfos["ratlab.config"] = new PluginInfo
        {
            Instance = next,
            Metadata = next.GetType().GetCustomAttribute<BepInPlugin>()
        };
        int cleared = UiProbe.LobbyNoteClears, ends = UiProbe.PanelEnds;
        GameCanvas.instance.SetScreen<GameScreen>();
        Capture(first, "Awake");
        Require(UiProbe.LobbyNote && !UiProbe.Visible && UiProbe.PanelEnds == ends,
            "first registration during capture shows the shortcut without opening settings");
        PressF8();
        Require(UiProbe.Expanded && UiProbe.PanelEnds == ends + 1, "the first view handles F8");
        Capture(next, "Awake");
        Invoke(first, "OnDestroy");
        Require(UiProbe.Visible && UiProbe.LobbyNoteClears == cleared + 1 && UiProbe.PanelEnds == ends + 2,
            "only the replacement draws when capture retires the previous view");
        Capture(next, "OnDestroy");
        Require(!UiProbe.Visible && UiProbe.LobbyNoteClears == cleared + 2 && UiProbe.PanelEnds == ends + 2,
            "unregistering during capture releases the last view once and skips drawing");
    }

    private static void CheckLocalReportLimit()
    {
        var ids = new System.Collections.Generic.List<string>();
        void Reenter()
        {
            Game.CurrentGameState.Value = GameState.InitializingGame;
            Game.CurrentGameState.Value = GameState.InLobby;
            GameCanvas.instance.SetScreen<GameScreen>();
            Draw();
            PressF8();
            OpenTab("players");
            Pick(UiProbe.Items[0]);
        }
        try
        {
            for (int i = 0; i < 30; i++)
            {
                string id = ("ratlab.0check" + i.ToString("00")).PadRight(64, 'x');
                Chainloader.PluginInfos.Add(id, new PluginInfo
                {
                    Metadata = new BepInPlugin(id, id, "1.0.0"),
                    Instance = new TestObject()
                });
                ids.Add(id);
            }
            Reenter();
            Require(UiProbe.Notes.Contains("本机清单过长，已略去 2 项") &&
                UiProbe.Notes.Any(note => note.Contains("已报项一致")), "the host sees the limit of its own report");
        }
        finally
        {
            foreach (string id in ids)
                Chainloader.PluginInfos.Remove(id);
        }
        Reenter();
        Require(!UiProbe.Notes.Any(note => note.Contains("本机清单过长")), "the report limit clears on reentry");
    }

    // At this point the gameplay modules have been unloaded. Fold the board so
    // only background host capture runs the faulty test providers.
    private static void CheckSettingsCapture()
    {
        if (UiProbe.Expanded)
            Require(Draw("panel") && !UiProbe.Expanded, "fold the board before testing background capture");
        var snapshot = typeof(Panel).Assembly.GetType("RatLab.API.LobbySync").GetProperty("Snapshot");
        string Capture()
        {
            Time.time += 1;
            Draw();
            return (string)snapshot.GetValue(null);
        }
        int warnings = 0, count = 1;
        string text = "";
        Action<Panel> action = null;
        void Probe(Panel p)
        {
            p.Note(text);
            action?.Invoke(p);
        }
        Debug.SettingsWarning = message =>
        {
            Require(message.Contains("sample.first"), "capture warning names the faulty module");
            warnings++;
        };
        try
        {
            using var first = Panel.RegisterOptions("sample.first", "First", Probe);
            using var other = Panel.RegisterOptions("sample.other", "Other", p => p.Step("Stored", count, 1, 9));
            int header = System.Text.Encoding.UTF8.GetByteCount(Capture());
            text = new string('x', 32768 - header);
            Require(System.Text.Encoding.UTF8.GetByteCount(Capture()) == 32768, "exactly 32 KiB still fits");
            text = new string('界', 11000);
            string small = Capture();
            Require(!small.Contains("sample.first") && small.Contains("sample.other") && small.Contains("D\t"),
                "a module over the UTF-8 limit is omitted atomically with a notice");
            text = "restored";
            Require(Capture().Contains("restored"), "a smaller module can return on the next snapshot");
            var failure = new InvalidOperationException("missing optional dependency");
            action = p => p.Page("Details", _ => throw failure);
            count = 2;
            string missing = Capture();
            Require(!missing.Contains("sample.first") && missing.Contains("N\tStored\t2\t1") &&
                Capture() == missing && warnings == 1, "one failed provider cannot freeze unrelated settings or flood logs");
            action = null;
            Require(Capture().Contains("restored"), "successful capture clears the warning interval");
            action = p => p.Step("Invalid scale", 0, 0, 1, 1001);
            Require(Capture() == missing && warnings == 2, "invalid numeric rows cannot invalidate the whole guest tree");
        }
        finally { Debug.SettingsWarning = null; }
    }

    // Third-party entries have independent ownership. The order and UI language are not keys.
    private static void CheckSettingsModules()
    {
        var handles = new System.Collections.Generic.List<IDisposable>();
        string[] styles = { "Sun", "Moon", "Stars" };
        int style = 1;
        try
        {
            for (int i = 0; i < 10; i++)
            {
                int n = i;
                handles.Add(Panel.RegisterOptions("sample.mod" + n, "Sample " + n,
                    p => p.Page("Page " + n, details => style = details.Choice("Sky", style, styles))));
            }
            OpenTab("more");
            Require(UiProbe.Listing && UiProbe.Items.SequenceEqual(Enumerable.Range(0, 10).Select(i => "Sample " + i)) &&
                !UiProbe.Buttons.Contains("下一页") && !UiProbe.Buttons.Contains("上一页"),
                "the More tab lists all ten loose modules without pagination");
            Pick("Sample 9");
            Require(UiProbe.PageRows.Contains("Page 9") && UiProbe.Notes.Contains("Moon") &&
                Draw("Sky+") && style == 2 && UiProbe.Notes.Contains("Stars") && !Draw("Sky+") &&
                Draw("Sky-") && style == 1 && UiProbe.Notes.Contains("Moon") &&
                Draw("Sky-") && style == 0 && UiProbe.Notes.Contains("Sun") && !Draw("Sky-") &&
                Draw("Sky+") && style == 1, "named choices and boundaries use the registered provider");
            handles[9].Dispose();
            handles[8].Dispose();
            Draw();
            Require(UiProbe.Items.SequenceEqual(Enumerable.Range(0, 8).Select(i => "Sample " + i)) &&
                UiProbe.Pane == "Sample 0" && UiProbe.PageRows.Contains("Page 0") && !UiProbe.PageRows.Contains("Page 9"),
                "removing the selected provider immediately clears the stale selection and falls back to the first remaining entry");
            bool duplicate = false;
            try
            { Panel.RegisterOptions("sample.mod0", "Duplicate", _ => { }); }
            catch (InvalidOperationException) { duplicate = true; }
            Require(duplicate, "duplicate module IDs never replace a live owner");
        }
        finally
        {
            foreach (var handle in handles)
                handle.Dispose();
        }
    }
}
