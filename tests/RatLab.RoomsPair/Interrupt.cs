using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Unity.Netcode;
using UnityEngine;
using Object = UnityEngine.Object;
using UnityEngine.SceneManagement;

namespace RatLab.LocalTrio;

// Run only from the isolated RoomsPair runner. Use the native RPCs and the real transition clock.
public sealed partial class TrioProbe
{
    private static bool Interrupt => _scenario is "interrupt-terrain" or "interrupt-terraindrop";
    private static bool InterruptDrop => _scenario == "interrupt-terraindrop";
    private static bool MaskVisible => Canvas && Canvas.ShowLoadingScreen && Canvas.LoadingScreen &&
        Canvas.LoadingScreen.gameObject.activeInHierarchy;
    private static bool NoMapObjects => !Active && !(bool)Rooms("BranchRound", "_placed") &&
        Rooms("NativeAnnex", "_root") == null && Rooms("NativeDoorways", "_trim") == null;

    private static IEnumerable<Func<bool>> RunInterrupt()
    {
        object previousBus = null;
        for (_round = 1; _round <= 2; _round++)
        {
            if (_round == 1 || InterruptDrop)
                foreach (var wait in ConnectPair())
                    yield return wait;
            yield return Until("both playable in lobby", Lobby, 70);
            if (InterruptDrop)
            {
                Require(Net.CustomMessagingManager != null && !ReferenceEquals(Net.CustomMessagingManager, previousBus),
                    "new network session after restart");
                previousBus = Net.CustomMessagingManager;
                // NGO 在同一进程重开房间后可能继续分配 ID。分别从服务器名单和客机本地取证。
                ulong guest = Host ? Net.ConnectedClientsIds.Single(id => id != Net.LocalClientId) : Net.LocalClientId;
                Require(guest != NetworkManager.ServerClientId && (Net.LocalClientId == NetworkManager.ServerClientId) == Host,
                    "current session client roles");
                Log($"SESSION index={_round} fresh=True guest={guest}");
            }
            bool passage = Host && _round == 1;
            SetMap(passage ? 1 : 0, passage ? 5 : 0);
            if (Host)
            {
                Game.GameModeVar.Value = GameMode.Versus;
                Game.InTestModeVar.Value = false;
                Game.GameRulesVar.Value = GameRules.Custom;
                Game.GoalDifficultyVar.Value = GoalDifficulty.Easy;
                Game.GoalCountVar.Value = 4;
                Game.ChefClientIdVar.Value = IsChef ? Net.LocalClientId : Net.ConnectedClientsIds.Single(id => id != Net.LocalClientId);
            }
            yield return Until("native lobby rules synced", () => Game.GoalCountVar.Value == 4 &&
                Game.GoalDifficultyVar.Value == GoalDifficulty.Easy &&
                (Game.ChefClientIdVar.Value == Net.LocalClientId) == IsChef && Game.ChefClientIdVar.Value != GameManager.CHEF_RANDOM);
            yield return Delay(.6f);
            yield return Gate("lobby");
            if (Host)
                Game.StartGameServerRpc();
            if (_round == 1)
            {
                foreach (var wait in InterruptBeforeBuild())
                    yield return wait;
                continue;
            }
            yield return WaitForPlay(false);
            yield return Delay(1.2f);
            VerifyStockAfterInterruption();
            var cards = Enumerable.Range(0, Game.ChosenGoals.Count).Select(i => (GameGoal)Game.ChosenGoals[i]).ToArray();
            var plans = Canvas.GetScreen<GameScreen>().PlanParent.GetComponentsInChildren<PlanElement>(true);
            var bell = Object.FindObjectsByType<BellInteractable>(FindObjectsSortMode.None).Single();
            var sink = Object.FindObjectsByType<SinkOverflow>(FindObjectsSortMode.None).Single(s => s.GameGoal == GameGoal.OverflowSinkKitchen);
            Require(cards.Length == 5 && Game.GetCurrentGoals().SequenceEqual(cards.Take(2)) &&
                plans.Select(p => p.MyGoal).SequenceEqual(cards) && bell.IsSpawned && sink.IsSpawned && Points() == 0 &&
                Vector3.Distance(bell.transform.position, NativeBell) < .012f && Vector3.Distance(sink.transform.position, NativeSink) < .012f &&
                Chef.IsOwner == IsChef && Rat.IsOwner != IsChef && Game.CurrentLevel.Id == LevelId.Restaurant,
                "original actors, stations and cards after interruption");
            CheckNativeSpawns();
            var identity = $"native|{Chef.OwnerClientId}:{Chef.NetworkObjectId}|{Rat.OwnerClientId}:{Rat.NetworkObjectId}|" +
                $"{string.Join(",", cards)}|{Position(Game.RatCage.transform.position)}|{Position(bell.transform.position)}|{Position(sink.transform.position)}";
            Log("identity=" + identity);
            yield return Gate("identity", identity);
            Require(PeerData("identity") == identity, "both peers agree on map, stations, players, cards");
            yield return Gate("done");
            if (Host)
                Game.ReturnToLobbyServerRpc();
            yield return Until("return to lobby", () => Lobby() && NoMapObjects && Rooms("RoomsPlugin", "_sync") == null &&
                Game.GoalCountVar.Value == 4, 75);
            Log("RETURN count=4 enabled=False shortcut=0");
            yield return Gate("returned");
        }
        if (Host)
            Game.DisconnectAndRestart(false);
        yield return Until("native disconnect", Menu, 55);
        Require(!Active && !Directory.Exists(Path.GetDirectoryName(TrioIsolation.Scratch("main.sav"))), "clean exit");
        yield return Gate("finished");
    }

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
        int code = (int)Read(sync, "Seed");
        int wire = (byte)Read(sync, "_shortcut");
        int theme = (int)Game.LevelThemeVar.Value;
        bool offered = (bool)Read(sync, "Offered");
        Require(lobby.name == Game.LobbyScene && SceneManager.GetActiveScene().handle == lobby.handle &&
            ReferenceEquals(Rooms("RoomsPlugin", "_loadingCanvas"), Canvas) && NoMapObjects &&
            !(bool)Read(sync, "Building") && !(bool)Read(sync, "Released") && (int)Read(sync, "BuiltCount") == 0 &&
            offered && (int)Read(sync, "OfferBytes") == 6 && wire == 8 && code is >= 0 and < 999984 && (code & 1) == theme - 1,
            "real mask, original lobby, expected offer and no build");
        Log($"MASK mode={_scenario} visible=True offered={offered} code={code} built=0 active=False lobby=True");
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
