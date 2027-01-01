using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx;
using BepInEx.Bootstrap;
using HarmonyLib;
using RatLab.LocalPair;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace RatLab.LocalTrio;

// Links the unmodified LocalPair and LocalTrio guards, including both redirected profile paths.
[BepInPlugin(Id, "Offline lobby pair", ProbeBuild.Version)]
[BepInDependency("ratlab.api", BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency("ratlab.config", BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency("ratlab.advanced", BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency("ratlab.qol", BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency("ratlab.maploader", BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency("ratlab.rooms", BepInDependency.DependencyFlags.SoftDependency)]
public sealed partial class TrioProbe : BaseUnityPlugin
{
    private const string Id = "test.lobby17.offline";
    internal static string Role { get; private set; }
    internal static bool Pressed(bool use) => use && _placingEye && Time.frameCount == _useFrame;
    internal static bool PressF => false;
    internal static Vector2 Look => Vector2.zero;
    internal static Vector2 Move => Vector2.zero;
    internal static void ObserveTaunt(RatController rat) { }

    private static int _f8 = -1;
    private static bool _missing, _maps, _pictures, _stopped;
    private static float _deadline, _report;
    private static int _checks;
    private static string _token, _root, _stage;
    private static bool Host => Role == "host";
    private static string Peer => Host ? "one" : "host";
    private static string Mode => _maps ? "maps" : _missing ? "missing" : "both";
    private static float Now => Time.realtimeSinceStartup;
    private static GameManager Game => GameManager.instance;
    private static GameCanvas Canvas => GameCanvas.instance;
    private static NetworkManager Net => Game.NetworkManagerReal;
    private static bool Busy => !Canvas || !Canvas.CurrentScreen || Canvas.ShowLoadingScreen ||
        (TransitionScreen.instance && TransitionScreen.instance.InTransition);
    private static bool Menu() => Game && Game.CurrentGameState != null && Net && !Busy &&
        !Net.IsListening && !Net.ShutdownInProgress && Canvas.CurrentScreen is StartScreen;
    private static bool Lobby() => Net.IsConnectedClient && !Busy && Game.CurrentGameState.Value == GameState.InLobby &&
        SceneManager.GetActiveScene().name == Game.LobbyScene && Canvas.CurrentScreen is GameScreen &&
        Game.GetControlledPlayerController() && Game.RatControllers.Count == 2 && (!Host || Net.ConnectedClientsIds.Count == 2);

    [HarmonyPatch]
    private static class Keyboard
    {
        // Supply only the physical edge for the API to consume in its own LateUpdate.
        [HarmonyPostfix, HarmonyPatch(typeof(InputController), nameof(InputController.GetKeyDown))]
        private static void KeyDown(Key __0, ref bool __result)
        {
            if (__0 == Key.F8)
                __result = Time.frameCount == _f8;
        }
    }

    private IEnumerator<Func<bool>> _plan;
    private Func<bool> _wait;
    private static void Log(string line) => Debug.Log($"[Lobby17] {Role} {line}");
    private static void Require(bool ok, string what)
    {
        if (!ok)
            throw new InvalidOperationException(what);
        _checks++;
        Log("OK " + what);
    }

    private static string Marker(string key) => Path.Combine(_root, _token + "-" + key);
    private static bool Has(string key) => File.Exists(Marker(key));
    private static string PeerData(string key) => File.ReadAllText(Marker(Peer + "-" + key));
    private static void Put(string id, string data = "ok")
    {
        string path = Marker(Role + "-" + id);
        File.WriteAllText(path + ".part", data);
        File.Move(path + ".part", path);
    }
    private static Func<bool> Until(string label, Func<bool> predicate, float duration = 10)
    {
        _stage = label;
        float end = Now + duration;
        return () => predicate() || (Now > end ? throw new TimeoutException(label) : false);
    }
    private static Func<bool> Delay(float seconds)
    {
        float end = Now + seconds;
        return Until("settle", () => Now >= end, seconds + 5);
    }
    private static Func<bool> Gate(string key, string data = "ok", float seconds = 40)
    {
        Put(key, data);
        return Until("peer " + key, () => Has(Peer + "-" + key), seconds);
    }

    private void Awake()
    {
        string[] args = Environment.GetCommandLineArgs();
        int index = Array.IndexOf(args, "-lobby-probe");
        if (index < 0)
        {
            enabled = false;
            return;
        }
        try
        {
            _token = args[index + 1];
            var folder = new DirectoryInfo(Paths.GameRootPath);
            _root = folder.Parent.FullName;
            Role = File.ReadAllText(Path.Combine(folder.FullName, ".probe")).Trim();
            _missing = args.Contains("-lobby-missing");
            _maps = args.Contains("-lobby-maps");
            _pictures = args.Contains("-lobby-pictures");
            int monitor = Array.IndexOf(args, "-monitor");
            if (!Application.isBatchMode || !args.Contains("-noaudio") || !args.Contains("-ratlab-silent") ||
                monitor < 0 || args[monitor + 1] != "2" || args.Contains("+connect_lobby") || args.Contains("-ratlab-practice") ||
                !_token.StartsWith("lobby17_", StringComparison.Ordinal) || !Guid.TryParseExact(_token.Substring(8), "N", out _) ||
                Role is not ("host" or "one") || (_maps && _missing) ||
                folder.Name != (_maps ? "maps-" + Role : _missing && !Host ? "missing" : Role) ||
                !File.Exists(Path.Combine(_root, "lobby-pair.json")) || !Has("permit") || Has(Role + "-start") ||
                File.ReadAllText(Marker("permit")).Trim() != Mode || File.Exists(Path.Combine(folder.FullName, ".ratlab-solo")) ||
                Directory.Exists(Path.Combine(folder.FullName, ".trio-no-profile")))
                throw new InvalidOperationException("batch guard");
            _deadline = Now + 200;
            AudioListener.pause = true;
            AudioListener.volume = 0;
            Application.runInBackground = true;
            Application.targetFrameRate = 24;
            new Harmony(Id).PatchAll(typeof(TrioProbe).Assembly);
            Put("start");
            _plan = Run().GetEnumerator();
            Log($"boot token={_token} mode={Mode} batch=True loopback=127.0.0.1:27841");
        }
        catch (Exception error)
        {
            _stopped = true;
            Log("FAIL startup " + error);
            Application.Quit(2);
        }
    }

    private void Update()
    {
        if (_stopped || _plan == null)
            return;
        try
        {
            if (Now > _deadline || Has("abort") || Has(Peer + "-abort"))
                throw new TimeoutException("deadline or peer exit");
            if (Now >= _report && Game && Canvas && Net && Game.CurrentGameState != null)
            {
                _report = Now + 5;
                Log($"stage={_stage} scene={SceneManager.GetActiveScene().name} state={Game.CurrentGameState.Value} screen={Canvas.CurrentScreen?.GetType().Name} connected={Net.IsConnectedClient}");
                if (Body)
                    Dump("progress");
            }
            if (_wait != null && !_wait())
                return;
            if (_plan.MoveNext())
                _wait = _plan.Current;
            else
            {
                _stopped = true;
                Log($"PASS checks={_checks} token={_token}");
                Application.Quit(0);
            }
        }
        catch (Exception error)
        {
            _stopped = true;
            Log("FAIL " + _stage + " " + error);
            try
            {
                Put("abort", _stage);
                if (Body)
                    Dump("failure");
                if (_sync != null)
                    Put("failure.txt", Snapshot ?? "");
            }
            catch (Exception diagnostic) { Log(diagnostic.Message); }
            Application.Quit(1);
        }
    }

    private static bool ProfileSafe()
    {
        var save = Harmony.GetPatchInfo(AccessTools.Method(typeof(SettingsScreen), nameof(SettingsScreen.SaveSettings)));
        return save?.Prefixes.Any(p => p.owner == Id && p.PatchMethod.DeclaringType == typeof(Isolation) &&
            p.PatchMethod.ReturnType == typeof(bool)) == true && TrioIsolation.SettingsLookups > 0 && TrioIsolation.SaveLookups > 0 &&
            !Directory.Exists(Path.GetDirectoryName(TrioIsolation.Scratch("main.sav")));
    }

    // Keep the supported release's GUID, section and key even when the enum or its label changes.
    // Only bound entries count. BepInEx also saves unbound keys from previous installations.
    private static void CheckReleaseConfigKeys()
    {
        var bound = new HashSet<string>(StringComparer.Ordinal);
        foreach (var module in MapModules)
        {
            string id = "ratlab." + module;
            foreach (var key in Chainloader.PluginInfos[id].Instance.Config.Keys)
                bound.Add($"{id}\t{key.Section}\t{key.Key}");
        }
        using var reader = new StreamReader(typeof(TrioProbe).Assembly.GetManifestResourceStream("LobbyPair.ReleaseConfigKeys.txt"));
        string previous = null;
        while (reader.ReadLine() is string key)
        {
            if (string.CompareOrdinal(previous, key) >= 0)
                throw new InvalidDataException("Unsorted or duplicate release key: " + key);
            if (!bound.Remove(key))
                throw new InvalidOperationException("Missing release config key: " + key);
            previous = key;
        }
        Require(previous != null && bound.Count == 0, "configuration keys match the release inventory");
    }

    private static IEnumerable<Func<bool>> Run()
    {
        yield return Until("main menu", Menu, 85);
        InspectPlugins();
        yield return Gate("modules", LocalModules, 85);
        Require(PeerData("modules") == Expected(!Host), "peer modules");
        AudioListener.pause = true;
        GameSettings.Current.MasterVolume = 0;
        GameSettings.Current.VoiceActivationMode = VoiceActivationMode.Disabled;
        FMODUnity.RuntimeManager.GetBus("bus:/").setMute(true);
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = 24;
        string original = GameSettings.Current.LanguageName;
        string language = Host ? "Chinese (Simplified)" : "English";
        if (SokLoc.instance.CurrentLanguage != language)
            SokLoc.instance.SetLanguage(language);
        yield return Delay(.4f);
        Require(SokLoc.instance.CurrentLanguage == language && GameSettings.Current.LanguageName == original, "temporary language");
        FMODUnity.RuntimeManager.CoreSystem.getOutput(out var output);
        Require(output == FMOD.OUTPUTTYPE.NOSOUND && AudioListener.pause && !Game.UseSteamNetwork &&
            Game.VoiceBroadcastTrigger && Game.VoiceBroadcastTrigger.IsMuted && Game.VoiceBroadcastTrigger.Mode == Dissonance.CommActivationMode.None &&
            ProfileSafe(), "offline silent isolated");
        if (_maps)
            CheckReleaseConfigKeys();
        GuardConfig();
        LoopbackTransport.Attach(Net);
        if (!Host)
        {
            yield return Until("host ready", () => Has("host-ready"), 70);
            Game.JoinLobbyEvent = new JoinLobbyEvent();
            Canvas.SetScreen<GameScreen>();
        }
        Require(Host ? Net.StartHost() : Net.StartClient(), "NGO start");
        if (Host)
        {
            yield return Until("host lobby", () => Net.IsConnectedClient && !Busy && Game.CurrentGameState.Value == GameState.InLobby &&
                Game.GetControlledPlayerController() && SceneManager.GetActiveScene().name == Game.LobbyScene, 45);
            Game.GameModeVar.Value = GameMode.Versus;
            Game.InTestModeVar.Value = false;
            Game.GameRulesVar.Value = GameRules.Custom;
            Put("ready");
        }
        yield return Until("both in native lobby", () => Lobby() && Game.GameModeVar.Value == GameMode.Versus, 70);
        Require(Net.NetworkConfig.NetworkTransport is LoopbackTransport && Host == Net.IsHost, "loopback roles");
        yield return Gate("connected", Net.LocalClientId.ToString());
        ulong other = ulong.Parse(PeerData("connected"));
        ulong hostId = Host ? Net.LocalClientId : other;
        ulong guestId = Host ? other : Net.LocalClientId;
        yield return Until("remote reports", () => Reports.Count == 2 && Reports.ContainsKey(hostId) && Reports.ContainsKey(guestId));
        yield return Until("native player names", () => Game.AllPlayerControllers.Any(p => p && p.IsSpawned &&
            p.OwnerClientId == hostId && p.UserNameVar.Value.ToString() == "host") &&
            Game.AllPlayerControllers.Any(p => p && p.IsSpawned && p.OwnerClientId == guestId && p.UserNameVar.Value.ToString() == "one"));
        Require(Game.AllPlayerControllers.Count(p => p && p.IsSpawned) == 2, "native names host and one");
        Require(hostId == NetworkManager.ServerClientId && guestId != hostId && Local == LocalModules &&
            Reports[hostId] == Expected(true) && Reports[guestId] == Expected(false), "reports match actual plugins");
        Log($"reports local={Local} host={Reports[hostId]} one={Reports[guestId]}");
        yield return Until("host rules before F8", () => HasRules(false));
        yield return Until("lobby note", Wall);
        Require(Wall(), "visible lobby note");
        yield return Gate("before", RecordSnapshot("before"));
        Require(PeerData("before") == Digest(Snapshot), "initial snapshot agreed before opening");
        _f8 = Time.frameCount;
        yield return Until("F8 opens correct screen", () => !Busy && (Host ? Canvas.CurrentScreen is LobbySettingsScreen :
            Canvas.CurrentScreen is PauseScreen) && Body && Body.gameObject.activeInHierarchy);
        Require(ReadOnly != Host && !Wall(), "panel permissions and note hidden");
        Log($"f8 screen={Canvas.CurrentScreen.GetType().Name} readonly={ReadOnly}");
        foreach (var wait in ExerciseView())
            yield return wait;
        yield return Gate("checks");
        _f8 = Time.frameCount;
        yield return Until("F8 closes", () => Lobby() && Wall());
        Require(!Body && Wall(), "f8 closed and note restored");
        foreach (var wait in ExerciseNote())
            yield return wait;
        yield return Gate("closed");
        if (Host)
            Game.DisconnectAndRestart(false);
        yield return Until("native disconnect", Menu, 55);
        yield return Until("clear lobby", () => Reports.Count == 0 && string.IsNullOrEmpty(Snapshot) && !ReadOnly);
        Require(!Wall() && Reports.Count == 0 && string.IsNullOrEmpty(Snapshot) && string.IsNullOrEmpty(Local) && !ReadOnly,
            "lobby state released");
        Require(ProfileSafe() && GameSettings.Current.LanguageName == original, "profile still isolated");
        VerifyConfig();
        yield return Gate("finished");
    }
}
