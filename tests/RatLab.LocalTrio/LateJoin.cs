using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx;
using BepInEx.Bootstrap;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.LocalTrio;

// Only the first two clients join the lobby. The third stays at the title screen until
// both players have independently observed the same live game and the expected locks.
[BepInDependency("ratlab.maploader")]
[BepInDependency("ratlab.rooms")]
public sealed partial class TrioProbe
{
    private static string Scenario => "LateJoin";
    private static string _mode;
    private static bool Stock => _mode == "Stock";
    private static bool AdvancedMatch => _mode is "Roles" or "Tasks";
    private static bool Visitor => Role == "two";
    private static bool _watch, _approved;
    private static int _responses;
    private static ulong _visitorId;
    private static string _reason;
    private static Type _branch;
    private static string Progress => $"mode={_mode} epoch={Epoch} replies={_responses}";
    private static string Outcome => $"join={_mode} lobby=3";
    internal static bool Pressed(bool use) => false;
    internal static bool PressF => false;
    internal static void ObserveTaunt(RatController rat) { }
    internal static Vector2 Look => Vector2.zero;
    internal static Vector2 Move { get; private set; }

    private static bool ValidPermit(string value)
    {
        if (value is not ("late-join-Roles" or "late-join-Tasks" or "late-join-Map" or "late-join-Stock"))
            return false;
        _mode = value["late-join-".Length..];
        return true;
    }

    private static BaseUnityPlugin Module(string id) => Chainloader.PluginInfos["ratlab." + id].Instance;
    private static bool Locked(string id)
    {
        var plugin = Module(id);
        var roster = plugin.GetType().GetInterface("RatLab.API.IOpeningRoster");
        return (bool)roster.GetProperty("Locked").GetValue(plugin);
    }

    private static void InstallScenario(Harmony harmony, string[] args)
    {
        _shell = null; // This match has only one living rat.
        _branch = Module("rooms").GetType().Assembly.GetType("RatLab.Rooms.BranchRound", true);
        if (Host)
            harmony.Patch(AccessTools.Method(typeof(NetworkConnectionManager), "HandleConnectionApproval"),
                postfix: new HarmonyMethod(typeof(TrioProbe), nameof(ObserveApproval)) { priority = Priority.Last });
    }

    // Observe the real response. Never supply an approval, error, disconnect or roster entry.
    private static void ObserveApproval(ulong ownerClientId, NetworkManager.ConnectionApprovalResponse response)
    {
        if (!_watch)
            return;
        _responses++;
        _visitorId = ownerClientId;
        _approved = response.Approved;
        _reason = response.Reason;
        _badPacket |= _approved != Stock;
        Log($"JOIN approval id={_visitorId} approved={_approved} reason=[{_reason}]");
    }

    private static void TickScenario()
    {
        if (_responses > 1)
            throw new InvalidOperationException("More than one visitor approval in the match");
    }

    private static bool Unlocked => Epoch == 0 && !Fresh && !Locked("advanced") && !Locked("rooms");
    private static bool RoundDetached => Unlocked && !_badPacket;
    private static void VerifyProtocol()
    {
        string channel = (string)Read(_session, "Channel");
        Require($"fresh six-module lobby channel={channel}", Unlocked && channel == MatchChannel);
    }

    private static void SetRules(bool restore)
    {
        var advanced = Module("advanced").Config;
        var rooms = Module("rooms").Config;
        if (!advanced.TryGetEntry<bool>("Match", "Enabled", out var roles) ||
            !advanced.TryGetEntry<bool>("Match", "Tasks", out var tasks) ||
            !rooms.TryGetEntry<int>("Match", "Mode", out var mode) ||
            !rooms.TryGetEntry<int>("Match", "Room", out var room))
            throw new InvalidOperationException("Missing lobby settings");
        advanced.SaveOnConfigSet = rooms.SaveOnConfigSet = false;
        roles.Value = restore || _mode == "Roles";
        tasks.Value = restore || _mode == "Tasks";
        mode.Value = !restore && _mode == "Map" ? 1 : 0;
        room.Value = mode.Value == 1 ? 16 : 0;
    }

    // Manual open kitchen (16) is transmitted as shortcut 25.
    private static bool ReadyForRound => Game.CurrentGameResult.Value == GameResult.None &&
        Game.GetControlledPlayerController().CanControlCharacter() && (Epoch != 0) == AdvancedMatch &&
        Fresh == AdvancedMatch && (!AdvancedMatch || Read(State, "Phase").ToString() == (_mode == "Roles" ? "Match" : "Tasks")) &&
        (int)Read(_branch, "Shortcut") == (_mode == "Map" ? 25 : 0) &&
        Locked("advanced") == AdvancedMatch && Locked("rooms") == (_mode == "Map");

    private static string PairIdentity => $"mode={_mode} epoch={Epoch} map={Read(_branch, "Shortcut")} " +
        $"chef={_chef.OwnerClientId}/{_chef.NetworkObjectId} rat={_actor.OwnerClientId}/{_actor.NetworkObjectId}";

    private static IEnumerable<Func<bool>> OpenPair()
    {
        if (!Host)
            yield return Until("host at lobby", () => Has("host-ready"), 80);
        StartLoopback();
        if (Host)
        {
            yield return Until("host in lobby", () => InLobby(1), 60);
            Put("ready");
        }
        yield return Until("two original players", () => InLobby(2) && Unlocked, 70);
        if (!Host)
            Put("ready");
        else
        {
            SetRules(false);
            var issue = AccessTools.Method(Module("api").GetType(), "MatchVersionIssue");
            yield return Until("both version reports", () => Has("one-ready") &&
                issue.Invoke(null, new object[] { "ratlab.advanced", ProbeBuild.Version }) == null, 25);
            Game.GameModeVar.Value = GameMode.Versus;
            Game.InTestModeVar.Value = false;
            Game.LevelThemeVar.Value = LevelTheme.Regular;
            Game.ChefClientIdVar.Value = Net.LocalClientId;
            Game.StartGameServerRpc();
        }
        yield return Until("original pair in play", InRound, 75);
        _chef = Game.ChefControllers.Single();
        _actor = Game.RatControllers.Single();
        Require("two original owners", _chef.IsOwner == Host && _actor.IsOwner != Host &&
            _chef.OwnerClientId != _actor.OwnerClientId && (!Host || Net.ConnectedClients.Count == 2));
        _watch = Host;
        Log("JOIN ready " + PairIdentity);
        Put("live", PairIdentity);
        if (Host)
        {
            yield return Until("real visitor approval", () => _responses == 1, 65);
            _watch = false;
            Require("approval agrees with committed rules", !_badPacket &&
                _visitorId != _chef.OwnerClientId && _visitorId != _actor.OwnerClientId &&
                (Stock || _reason == "Rat Lab · Match in progress. Please join in the lobby."));
        }
    }

    private static IEnumerable<Func<bool>> AttemptJoin()
    {
        yield return Until("both players in game", () => Has("host-live") && Has("one-live"), 145);
        string game = Data("host", "live");
        Require("third client still offline before attempt", AtMenu() && game == Data("one", "live"));
        Log("JOIN attempt " + game);
        StartLoopback();
        if (Stock)
        {
            yield return Until("stock guest owns ghost", () => Net.IsConnectedClient && !Busy &&
                Game.CurrentGameState.Value == GameState.InGame && Game.GetControlledPlayerController() is GhostController ghost &&
                ghost.IsOwner && ghost.IsControlled, 60);
            Require("stock match admits spectator", Unlocked);
            Log($"JOIN ghost id={Net.LocalClientId}");
            yield break;
        }

        yield return Until("native refusal modal", () => AtMenu() && Canvas.ModalScreen.gameObject.activeInHierarchy, 30);
        var label = Canvas.ModalScreen.LabelText;
        Log($"JOIN refused reason=[{Net.DisconnectReason}] label=[{Clean(label.text)}]");
        Require("native disconnect and localized wait instruction",
            Net.DisconnectReason == "Rat Lab · Match in progress. Please join in the lobby." &&
            Visible(label) && label.text == (string)Read(Module("api").GetType(), "LateJoinNotice"));
        Canvas.CloseModal();
    }

    private static float Travel(PlayerController player, Vector3 start) =>
        Vector3.ProjectOnPlane(player.CharacterController.transform.position - start, Vector3.up).magnitude;

    private static IEnumerable<Func<bool>> KeepPlaying()
    {
        string before = Data(Role, "live");
        var chef = _chef.CharacterController.transform.position;
        var rat = _actor.CharacterController.transform.position;
        Put("moving");
        yield return Until("both players ready to move", () => Has("host-moving") && Has("one-moving"));
        // Drive only each owner's normal input. Both peers must observe both bodies move.
        float start = Now, chefTravel = 0, ratTravel = 0;
        yield return Until("both original players move", () =>
        {
            float elapsed = Now - start;
            Move = elapsed < 1 ? Vector2.up : elapsed < 3 ? Vector2.down : Vector2.right;
            chefTravel = Mathf.Max(chefTravel, Travel(_chef, chef));
            ratTravel = Mathf.Max(ratTravel, Travel(_actor, rat));
            return chefTravel >= .12f && ratTravel >= .12f;
        }, 6);
        Move = Vector2.zero;
        var player = Game.GetControlledPlayerController();
        Require("original pair remains playable", InRound() && Net.IsApproved && player.IsOwner && player.IsControlled &&
            ReferenceEquals(player, Host ? (PlayerController)_chef : _actor) && before == PairIdentity &&
            (!Host || Net.ConnectedClients.Count == (Stock ? 3 : 2) && Net.ConnectedClients.ContainsKey(_visitorId) == Stock));
        Log($"JOIN continued {PairIdentity} approved=True movedMm={Mathf.RoundToInt(chefTravel * 1000)}/{Mathf.RoundToInt(ratTravel * 1000)}");
    }

    private static IEnumerable<Func<bool>> CheckLateJoin()
    {
        foreach (var step in Visitor ? AttemptJoin() : OpenPair())
            yield return step;
        yield return Gate("result", limit: 90);
        if (!Visitor)
            foreach (var step in KeepPlaying())
                yield return step;
        yield return Gate("done");
        if (Host)
            Game.ReturnToLobbyServerRpc();
        if (!Visitor || Stock)
            yield return Until("unlocked lobby", () => InLobby(Stock ? 3 : 2) && Unlocked, 50);
        if (Host)
            SetRules(true);
        yield return Gate("released", limit: 60);
        if (Visitor && !Stock)
        {
            Require("retry from title", AtMenu());
            StartLoopback();
        }
        yield return Until("three admitted in lobby", () => AtLobby() && Unlocked, 50);
        Log($"JOIN lobby mode={_mode} id={Net.LocalClientId} players=3");
    }
}
