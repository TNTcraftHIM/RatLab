using System;
using System.Collections.Generic;
using UnityEngine.SceneManagement;

namespace RatLab.LocalTrio;

// Run only from the isolated RoomsPair runner. Use the native RPCs and the real transition clock.
public sealed partial class TrioProbe
{
    private static bool PassageInterrupt => _scenario is "interrupt-terrain" or "interrupt-terraindrop";
    private static bool Interrupt => PassageInterrupt || _scenario is "interrupt-return" or "interrupt-drop" or "interrupt-bad" or "interrupt-baddrop";
    private static bool BadDrawing => _scenario is "interrupt-bad" or "interrupt-baddrop";
    private static bool InterruptDrop => _scenario is "interrupt-drop" or "interrupt-baddrop" or "interrupt-terraindrop";
    private static bool MaskVisible => Canvas && Canvas.ShowLoadingScreen && Canvas.LoadingScreen &&
        Canvas.LoadingScreen.gameObject.activeInHierarchy;
    private static bool NoMapObjects => !Active && Rooms("BranchRound", "_plan") == null &&
        !(bool)Rooms("BranchRound", "_placed") && Rooms("RoomsGeometry", "Root") == null &&
        Rooms("RoomStations", "Bell") == null && Rooms("RoomStations", "Sink") == null &&
        Rooms("RoomProps", "_cage") == null && Rooms("NativeAnnex", "_root") == null;

    private static IEnumerable<Func<bool>> InterruptBeforeBuild()
    {
        var lobby = SceneManager.GetActiveScene();
        var manager = Net.CustomMessagingManager;
        var waiter = Game.WaitingForClientsEvent;
        if (Host)
            Require(waiter != null, "host waiting for native load readiness");
        yield return Until("native loading mask in lobby", () => MaskVisible &&
            Game.CurrentGameState.Value == GameState.InitializingGame && Rooms("RoomsPlugin", "_sync") != null, 20);
        var sync = Rooms("RoomsPlugin", "_sync");
        int code = BadDrawing ? 0 : (int)Read(sync, "Seed");
        int wire = (byte)Read(sync, "_shortcut");
        int theme = (int)Game.LevelThemeVar.Value;
        bool offered = (bool)Read(sync, "Offered");
        bool invalid = (bool)Read(sync, "InvalidHostMap");
        Require(lobby.name == Game.LobbyScene && SceneManager.GetActiveScene().handle == lobby.handle &&
            ReferenceEquals(Rooms("RoomsPlugin", "_loadingCanvas"), Canvas) && NoMapObjects &&
            !(bool)Read(sync, "Building") && !(bool)Read(sync, "Released") && (int)Read(sync, "BuiltCount") == 0 &&
            offered == !BadDrawing && invalid == (Host && BadDrawing) &&
            (int)Read(sync, "OfferBytes") == (BadDrawing ? 0 : 6) &&
            (PassageInterrupt ? wire == 8 && code is >= 0 and < 999984 && (code & 1) == theme - 1 :
                wire == 0 && code == (BadDrawing ? 0 : 1000001)),
            "real mask, original lobby, expected offer and no build");
        Log($"MASK mode={_scenario} visible=True offered={offered} invalid={invalid} code={code} built=0 active=False lobby=True");
        if (PassageInterrupt)
            Log($"PASSAGE_WAIT room=5 wire={wire} seed={code} theme={theme}");
        string observation = $"{wire}/{code}/{theme}";
        yield return Gate("masked", observation, 8);
        Require(PeerData("masked") == observation, "matching prebuild offer observations");
        if (Host)
        {
            // Both stock transition callbacks already ran. No pause, replacement callback or timer adjustment.
            yield return Until("both native loading replies", () => waiter.LoadingClients.Count == 0, 3);
            Require(ReferenceEquals(waiter, Game.WaitingForClientsEvent) && waiter.AdditionalWait > 0 &&
                ReferenceEquals(sync, Rooms("RoomsPlugin", "_sync")) && MaskVisible && NoMapObjects &&
                Game.CurrentGameState.Value == GameState.InitializingGame && SceneManager.GetActiveScene().handle == lobby.handle,
                "interrupted during original native waiting interval");
            Log($"INTERRUPT api={(InterruptDrop ? "DisconnectAndRestart" : "ReturnToLobbyServerRpc")} ready=2 pending=True built=0");
            if (InterruptDrop)
                Game.DisconnectAndRestart(false);
            else
                Game.ReturnToLobbyServerRpc();
        }

        if (InterruptDrop)
            yield return Until("native menu after interrupted connection", () => Canvas && Canvas.CurrentScreen is StartScreen &&
                !Net.IsListening && !Net.ShutdownInProgress, 55);
        else
            yield return Until("native lobby reloaded after interruption", () => Game.CurrentGameState.Value == GameState.InLobby &&
                SceneManager.GetActiveScene().name == Game.LobbyScene && SceneManager.GetActiveScene().handle != lobby.handle &&
                Canvas && Canvas.CurrentScreen is GameScreen && Game.GetControlledPlayerController(), 55);
        // Wait past the original extra second. No stale readiness or scene-change callback may survive.
        yield return Delay(1.45f);
        Log($"OBSERVED screen={Canvas.CurrentScreen?.GetType().Name} mask={Canvas.ShowLoadingScreen} visible={MaskVisible} waiting={Game.WaitingForClientsEvent != null} sync={Rooms("RoomsPlugin", "_sync") != null} active={Active}");
        Require(!Canvas.ShowLoadingScreen && !MaskVisible && Game.WaitingForClientsEvent == null,
            "no residual loading mask or stale waiting event");
        yield return Until("playable after native interruption", () => InterruptDrop ? Menu() : Lobby(), 30);
        var destination = InterruptDrop ? Menu() : Lobby() && ReferenceEquals(manager, Net.CustomMessagingManager);
        Require(destination && !Canvas.ShowLoadingScreen && !Canvas.LoadingScreen.gameObject.activeInHierarchy &&
            Game.WaitingForClientsEvent == null && Rooms("RoomsPlugin", "_sync") == null &&
            Rooms("RoomsPlugin", "_loadingCanvas") == null && NoMapObjects, "old waiting event and loading mask cleared");
        Log($"CLEAN to={(InterruptDrop ? "menu" : "lobby")} mask=False waiting=False sync=False active=False sameConnection={!InterruptDrop}");
        if (InterruptDrop && Canvas.ModalScreen.gameObject.activeSelf)
            Canvas.CloseModal();
        yield return Gate("interrupted");
    }

    private static void VerifyStockAfterInterruption()
    {
        var actor = Game.GetControlledPlayerController();
        Require(Playing() && actor && actor.IsOwner && actor.IsControlled && actor.CanControlCharacter() &&
            !Canvas.ShowLoadingScreen && Game.WaitingForClientsEvent == null &&
            Rooms("RoomsPlugin", "_sync") == null && NoMapObjects && Game.GoalCountVar.Value == 4 &&
            Game.RestaurantRatingVar.Value == 4 && AdvancedEpoch == 0, "next native match is playable without stale map state");
        Log($"STOCK role={(IsChef ? "chef" : "rat")} control=True mask=False waiting=False active=False goals=4");
    }
}
