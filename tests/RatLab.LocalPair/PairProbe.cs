using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using BepInEx;
using BepInEx.Bootstrap;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;
using Clock = UnityEngine.Time;

namespace RatLab.LocalPair;

[BepInPlugin("test.pair17.offline", "Local pair probe", ProbeBuild.Version)]
[BepInDependency("ratlab.advanced")]
[BepInDependency("ratlab.qol")]
[BepInDependency("ratlab.config")]
[BepInDependency("ratlab.api")]
public sealed partial class PairProbe : BaseUnityPlugin
{
    internal static string Role { get; private set; }
    private static bool Host => Role == "host";
    private static string Peer => Host ? "one" : "host";
    private static string _root, _token, _stage, _modules;
    private static int _round, _checks, _errors, _pressAt = -1;
    private static bool _use, _stopped, _scoutPerf;
    private static float _deadline, _nextReport;
    private static Type _session, _local, _module, _api;
    private static Assembly _advanced;
    private static GameManager Game => GameManager.instance;
    private static GameCanvas Canvas => GameCanvas.instance;
    private static NetworkManager Net => Game.NetworkManagerReal;
    private static float Now => Clock.realtimeSinceStartup;
    private static bool Busy => !Canvas || !Canvas.CurrentScreen || Canvas.ShowLoadingScreen ||
        (TransitionScreen.instance && TransitionScreen.instance.InTransition);
    private static Type Advanced(string name) => _advanced.GetType("RatLab.Advanced." + name, true);
    private static object Read(object instance, string name)
    {
        var type = instance as Type ?? instance.GetType();
        object target = instance is Type ? null : instance;
        var property = type.GetProperty(name, BindingFlags.Public | BindingFlags.NonPublic |
            BindingFlags.Static | BindingFlags.Instance);
        return property != null ? property.GetValue(target) : AccessTools.Field(type, name).GetValue(target);
    }
    private static uint Epoch => (uint)Read(_session, "Epoch");
    private static object State => Read(_local, "_state");
    private static string Phase => Read(State, "Cloak").ToString();
    private static bool Fresh => (bool)Read(_local, "InMatch");
    private static bool OwnChef => Host == (_round == 2);
    private static IEnumerator<Func<bool>> _plan;
    private Func<bool> _wait;
    private static void Log(string message) =>
        Debug.Log($"[Pair17] role={Role} round={_round} t={Now:F3} {message}");
    private static void Check(string label, bool ok)
    {
        _checks++;
        if (!ok)
            _errors++;
        Log((ok ? "OK " : "FAIL ") + label);
    }
    private static void Require(string label, bool ok)
    {
        if (!ok)
            throw new InvalidOperationException(label);
        Check(label, true);
    }
    private static string Sync(string item) => Path.Combine(_root, _token + "-" + item);
    private static bool Has(string item) => File.Exists(Sync(item));
    private static void Put(string key, string contents = "ready")
    {
        var dest = Sync(Role + "-" + key);
        File.WriteAllText(dest + ".tmp", contents);
        File.Move(dest + ".tmp", dest);
    }
    private static Func<bool> Until(string name, Func<bool> ready, float seconds = 55)
    {
        _stage = name;
        float end = Now + seconds;
        return () => ready() || (Now > end ? throw new TimeoutException(name) : false);
    }
    private static Func<bool> Delay(float seconds)
    {
        float end = Now + seconds;
        return Until("settle", () => Now >= end, seconds + 3);
    }
    private static Func<bool> Gate(string key, string contents = "ok")
    {
        key = _round + "-" + key;
        Put(key, contents);
        return Until("peer-" + key, () => Has(Peer + "-" + key));
    }
    private static string PeerData(string key) => File.ReadAllText(Sync(Peer + "-" + _round + "-" + key));
    internal static bool Pressed(bool use) => !_stopped && use == _use && Clock.frameCount == _pressAt;
    private static void Pulse(bool use = false)
    {
        _use = use;
        _pressAt = Clock.frameCount + 1;
        Log($"input edge={(_use ? "Use" : "Sprint")} scheduledFrame={_pressAt} localChef={OwnChef}");
    }

    private void Awake()
    {
        var args = Environment.GetCommandLineArgs();
        int index = Array.IndexOf(args, "-local-probe");
        var file = Path.Combine(Paths.GameRootPath, ".probe");
        if (index < 0 || index + 1 >= args.Length || !File.Exists(file))
        {
            enabled = false;
            return;
        }
        _token = args[index + 1];
        Role = File.ReadAllText(file).Trim();
        _root = Directory.GetParent(Paths.GameRootPath).FullName;
        if (!Application.isBatchMode || Role is not ("host" or "one") ||
            !_token.StartsWith("pair17_", StringComparison.Ordinal) || _token.Length is < 8 or > 56 ||
            _token.Any(c => !(c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '_' or '-')) ||
            args.Contains("+connect_lobby") || args.Contains("-ratlab-practice") || Has(Role + "-start") ||
            !File.Exists(Path.Combine(_root, "pair.json")) || File.Exists(Path.Combine(Paths.GameRootPath, ".ratlab-solo")))
        {
            Debug.LogError("[Pair17] Invalid batch role, startup flags or reused run ID");
            enabled = false;
            Application.Quit(2);
            return;
        }
        try
        {
            _deadline = Now + 240;
            AudioListener.pause = true;
            AudioListener.volume = 0;
            Application.runInBackground = true;
            Application.targetFrameRate = 30;
            var harmony = new Harmony("test.pair17.offline");
            harmony.PatchAll(typeof(PairProbe).Assembly);
            Put("start");
            var plugins = Chainloader.PluginInfos;
            _advanced = plugins["ratlab.advanced"].Instance.GetType().Assembly;
            _api = plugins["ratlab.api"].Instance.GetType().Assembly.GetType("RatLab.API.Round", true);
            _module = Advanced("Plugin");
            _session = Advanced("Session");
            _local = Advanced("LocalView");
            InstallObservers(harmony);
            _scoutPerf = args.Contains("-pair-scout-perf");
            if (_scoutPerf || args.Contains("-pair-pictures"))
                IsolateProfile(harmony);
            if (args.Contains("-pair-pictures"))
                InstallPictures(harmony);
            _plan = Run().GetEnumerator();
            Log($"boot token={_token} batch={Application.isBatchMode} timeout=240 transport=127.0.0.1:27841");
        }
        catch (Exception e) { Fail(e); }
    }

    private void Update()
    {
        if (_stopped || _plan == null)
            return;
        try
        {
            if (Now > _deadline || Has("abort") || Has(Peer + "-abort"))
                throw new TimeoutException("deadline or abort at " + _stage);
            if (Now > _nextReport && Game && Game.CurrentGameState != null && Canvas && Net)
            {
                _nextReport = Now + 5;
                Log($"stage={_stage} scene={SceneManager.GetActiveScene().name} game={Game.CurrentGameState.Value} screen={Canvas.CurrentScreen?.GetType().Name} busy={Busy} connected={Net.IsConnectedClient} rats={Game.RatControllers.Count} chefs={Game.ChefControllers.Count} epoch={Epoch} cloak={Phase}");
            }
            if (_wait != null && !_wait())
                return;
            if (!_plan.MoveNext())
            {
                Finish("completed");
                return;
            }
            _wait = _plan.Current;
        }
        catch (Exception e) { Fail(e); }
    }

    private static void Fail(Exception e)
    {
        _errors++;
        Log($"FAIL at {_stage} {e}");
        try
        { Put("abort", e.ToString()); }
        catch (IOException io) { Log("abort marker unavailable " + io.Message); }
        Finish("aborted");
    }

    private static void Finish(string reason)
    {
        _stopped = true;
        // A timeout inside a wait predicate also needs to unwind the render target and frame cap.
        if (_scoutPerf)
            _plan?.Dispose();
        Log($"CHECKS count={_checks} errors={_errors} exit={reason}");
        Application.Quit(_errors == 0 ? 0 : 1);
    }

    private static bool AtMenu() => Game && Game.CurrentGameState != null && Net && !Busy &&
        !Net.IsListening && !Net.ShutdownInProgress && Canvas.CurrentScreen is StartScreen;
    private static bool AtLobby() => Game && Net && Net.IsConnectedClient && !Busy &&
        Game.CurrentGameState.Value == GameState.InLobby && SceneManager.GetActiveScene().name == Game.LobbyScene &&
        Canvas.CurrentScreen is GameScreen && Game.GetControlledPlayerController() &&
        (!Host || (Net.ConnectedClientsIds.Count == 2 && Game.RatControllers.Count == 2));
    private static bool InRound() => Net.IsConnectedClient && !Busy && Game.CurrentGameState.Value == GameState.InGame &&
        Canvas.CurrentScreen is GameScreen && Game.RatCage && Game.ChefControllers.Count == 1 &&
        Game.RatControllers.Count == 1 && Game.GetControlledPlayerController() && Fresh;

    private static IEnumerable<Func<bool>> Run()
    {
        yield return Until("start menu", AtMenu, 80);
        VerifyBuild();
        if (_scoutPerf || _gallery != null)
            VerifyProfile();
        if (_gallery != null)
            PreparePictures();
        var matchVersionIssue = AccessTools.Method(
            _api.Assembly.GetType("RatLab.API.Panel", true), "MatchVersionIssue");
        uint previous = 0;
        object previousMessages = null;
        int apiId = (int)Read(_api, "Id");
        for (_round = 1; _round <= (_scoutPerf ? 2 : 3); _round++)
        {
            if (_round != 2)
            {
                if (!Host)
                    yield return Until("loopback host ready", () => Has("host-ready-" + _round), 75);
                AudioListener.pause = true;
                GameSettings.Current.MasterVolume = 0;
                GameSettings.Current.VoiceActivationMode = VoiceActivationMode.Disabled;
                FMODUnity.RuntimeManager.GetBus("bus:/").setMute(true);
                FMODUnity.RuntimeManager.CoreSystem.getOutput(out var output);
                Require("batch only, silent and Steam lobby disabled", Application.isBatchMode &&
                    AudioListener.pause && output == FMOD.OUTPUTTYPE.NOSOUND && !Game.UseSteamNetwork &&
                    GameSettings.Current.MasterVolume == 0 && GameSettings.Current.VoiceActivationMode == VoiceActivationMode.Disabled);
                Log($"FMOD={output} paused={AudioListener.pause} gfx={SystemInfo.graphicsDeviceType}");
                if (Net.NetworkConfig.NetworkTransport is not LoopbackTransport)
                    LoopbackTransport.Attach(Net);
                if (!Host)
                {
                    Game.JoinLobbyEvent = new JoinLobbyEvent();
                    Canvas.SetScreen<GameScreen>();
                }
                Require("NGO loopback start", Host ? Net.StartHost() : Net.StartClient());
                if (Host)
                {
                    yield return Until("local host lobby", () => Net.IsConnectedClient && !Busy &&
                        Game.CurrentGameState.Value == GameState.InLobby && Game.GetControlledPlayerController() &&
                        SceneManager.GetActiveScene().name == Game.LobbyScene);
                    Put("ready-" + _round);
                }
            }
            yield return Until("two playable lobby peers", AtLobby, 70);
            yield return Delay(.7f);
            if (Host)
                yield return Until("matching API and Advanced on both lobby peers", () =>
                    matchVersionIssue.Invoke(null, new object[] { "ratlab.advanced", ProbeBuild.Version }) == null, 10);
            VerifyClean(false);
            Require("correct lobby host and transport", Game.IsHost == Host && Net.IsHost == Host &&
                Net.NetworkConfig.NetworkTransport is LoopbackTransport);
            var currentMessages = Net.CustomMessagingManager;
            Check("session attached to correct NGO manager", currentMessages != null &&
                ReferenceEquals(currentMessages, Read(_session, "_messages")) &&
                ReferenceEquals(Net, Read(_session, "_network")) &&
                (_round == 2) == ReferenceEquals(currentMessages, previousMessages));
            previousMessages = currentMessages;
            ResetObservers();
            yield return Gate("lobby");
            if (Host)
            {
                Game.GameModeVar.Value = GameMode.Versus;
                Game.InTestModeVar.Value = false;
                Game.ChefClientIdVar.Value = OwnChef ? Net.LocalClientId : Net.ConnectedClientsIds.Single(id => id != Net.LocalClientId);
                Log($"native start clients={Net.ConnectedClientsIds.Count} chefClient={Game.ChefClientIdVar.Value}");
                Game.StartGameServerRpc();
            }
            yield return Until("live game and fresh personal frame", InRound, 75);
            yield return Delay(.8f);
            if (_gallery != null && _round == 1)
                foreach (var frame in OpeningPictures())
                    yield return frame;
            VerifyRound(previous, apiId);
            previous = Epoch;
            apiId = (int)Read(_api, "Id");
            string number = VerifyPhone();
            string match = $"{Epoch}|{_chef.NetworkObjectId}|{_rat.NetworkObjectId}|{_chef.OwnerClientId}|{_rat.OwnerClientId}|{Read(State, "Layout")}|{number}|{RoleBook.Tuning()}|{RoleBook.Sheets()}|{_modules}";
            yield return Gate("identity", match);
            Require("identical peer epoch, bodies, owners, layout, phone number, skill settings and binaries", PeerData("identity") == match);
            foreach (var wait in _scoutPerf ? MeasureScout() : Exercise())
                yield return wait;
            _returning = (previous, _chef.OwnerClientId, _chef.NetworkObjectId, _rat.NetworkObjectId);
            yield return Gate("done", _errors.ToString());
            Log($"ROUND END epoch={Epoch} localErrors={_errors} peerErrors={PeerData("done")}");
            _observing = false;
            if (Host)
                Game.ReturnToLobbyServerRpc();
            yield return Until("native lobby return", AtLobby);
            _returning = default;
            yield return Delay(.5f);
            VerifyClean(false);
            Check("retired epoch remembered until disconnect", (uint)Read(_session, "_previous") == previous);
            string sights = string.Join(",", Sights);
            yield return Gate("returned", sights);
            Check($"returned epoch={previous} gameSends={_gameSends} pairedSight={Sights.Count} lobbyArrivals={_lobbyTraffic}",
                _gameSends > 0 && _wireErrors == 0 && PeerData("returned") == sights);
            if (_round == 1)
                continue;
            if (Host)
                Game.DisconnectAndRestart(false);
            yield return Until("native disconnect to menu", AtMenu);
            if (Canvas.ModalScreen.gameObject.activeSelf)
                Canvas.CloseModal();
            yield return Delay(.65f);
            VerifyClean(true);
            yield return Gate("detached");
            if (_round == 3)
                break;
        }
        yield return Gate("result", _errors.ToString());
        Check("peer reported zero errors", PeerData("result") == "0");
    }

    private static void VerifyClean(bool disconnected)
    {
        Check("API and advanced round inactive", !(bool)Read(_api, "Active") && !(bool)Read(_module, "Active") &&
            Epoch == 0 && (uint)Read(_session, "_epoch") == 0 && (uint)Read(_local, "_epoch") == 0 && !Fresh &&
            Read(State, "Phase").ToString() == "Off" && Phase == "None");
        Check("game, cloak, render copies and chime counter cleared", Read(_session, "_game") == null &&
            Read(Advanced("Cloak"), "_chef") == null && Read(Advanced("CloakVisual"), "_chef") == null &&
            (int)Read(Read(Advanced("CloakVisual"), "Copies"), "Count") == 0 &&
            (int)Read(Advanced("CloakSound"), "_played") == 0);
        if (disconnected)
            Check("closed connection drops NGO bindings and previous epoch", Read(_session, "_network") == null &&
                Read(_session, "_messages") == null && (uint)Read(_session, "_previous") == 0);
    }
}
