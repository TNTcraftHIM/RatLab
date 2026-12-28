using System;
using System.Reflection;
using BepInEx.Configuration;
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
        Other.TauntServerRpc();
        Require(Other.IsSpawned && taunts == 0 && UiProbe.Thunder == thunder,
            "a disconnected player's last taunt cannot fire a skill before despawn");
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
        Runner.TauntServerRpc();
        Runner.TauntClientRpc();
        Require(taunts == 1 && Capture.BlockSecondsLeft(Chef.OwnerClientId) == 9, "one valid taunt and a live grab ban");
        var toast = UiProbe.Toast;
        GameCanvas.instance.ShowLoadingScreen = true;
        Panel.Notify("old round");
        Draw();
        Game.StartRound();
        GameCanvas.instance.ShowLoadingScreen = false;
        Draw();
        Require(UiProbe.Toast == toast, "a notice queued during loading cannot appear in the next world");
        Runner.TauntServerRpc();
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

    // Run last, after the original Config has been removed. The API must still see world changes.
    private static void CheckLifecycle()
    {
        CheckRoundEvents();
        SeatPlayers(4, 4);
        if (_qol != null)
        {
            ((ConfigEntry<bool>)_qol.Config.Items[("Room", "ChefRotation")]).Value = true;
            Game.SelectChefs();
        }
        StartRound(Time.time + 1, OpeningDrill, ChefStyle.Listen);
        if (_advanced != null)
        {
            Fighter.Grab(Chef);
            Fighter.TauntServerRpc();
            Require(Last(Fighter).Struggle == 1 && Bus.Handler != null && Net.DisconnectSubscribers == 1 &&
                Game.CurrentGameState.Subscribers == 1 && Fighter.HeldByVar.Subscribers == 1,
                "one live struggle and session remain after repeated manager replacements and direct restarts");
            new Mousetrap().Hit(Scout);
            Scout.RatStateVar.Value = RatController.RatState.Normal;
            Scout.Revive.StartInteract(Runner);
            Scout.Revive.Advance(.5f);
            Require(Scout.Revive.IsTimingVar.Value && Scout.Revive.GetText(Runner) == "处理夹伤",
                "unload while a teammate is helping an awake rat");
        }
        Invoke(_advanced, "OnDestroy");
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
        Round.Ended += () => throw failure;
        ExpectCallbackFailure(() => Invoke(_api, "OnDestroy"), failure);
        Game.StartRound();
        Require(!Round.Active && !Harmony.HasAnyPatches(Panel.Id), "a failing listener cannot prevent API shutdown");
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
        Action<Panel> page = panel => panel.Note("child");
        void Owner(Panel panel) => panel.Page("probe", page);
        void Home(Panel panel)
        {
            panel.Note("home");
            if (panel.Button("tap"))
                clicks++;
        }
        void Other(Panel panel) => panel.Note("other");
        Panel.RoomOptions += Home;
        Panel.GameOptions += Owner;
        Panel.GameOptions += Other;
        Require(UiProbe.LobbyNoteClears == cleared + 1 && Panel.OpenSettings() && Draw("probe"),
            "late disposal of the old Config preserves its replacement");
        Panel.GameOptions -= Other;
        Draw();
        Require(UiProbe.Notes.Contains("child"), "an unrelated removal preserves the selected page");
        Panel.GameOptions -= Owner;
        Draw();
        Require(UiProbe.Notes.Contains("home") && !UiProbe.Notes.Contains("child"), "removing the page owner returns home");

        Game.GameModeVar.Value = GameMode.Coop;
        Panel.RoomOptions += Owner;
        Require(Draw("probe"), "a common room page is reachable without a versus section");
        Draw();
        Require(UiProbe.Notes.Contains("child"), "a common child page stays open in co-op");
        Panel.RoomOptions -= Owner;
        Game.GameModeVar.Value = GameMode.Versus;
        Draw();
        Require(!UiProbe.Notes.Contains("child"), "an unsubscribed co-op page cannot leak into versus");

        var failure = new InvalidOperationException("option drawing");
        void Fail(Panel panel) => throw failure;
        Panel.GameOptions += Fail;
        int ends = UiProbe.PanelEnds;
        ExpectCallbackFailure(() => Draw("tap"), failure);
        Panel.GameOptions -= Fail;
        Require(UiProbe.PanelEnds == ends + 1 && clicks == 1, "a failing draw still calls End exactly once");
        Draw();
        Require(clicks == 1, "a failed draw cannot replay an already handled click");
        Panel.RoomOptions -= Home;
        Invoke(current, "OnDestroy");
        Require(UiProbe.LobbyNoteClears == cleared + 2 && !UiProbe.Visible, "the replacement is released exactly once");
    }
}
