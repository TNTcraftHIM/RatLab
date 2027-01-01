using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using BepInEx;
using BepInEx.Bootstrap;
using HarmonyLib;
using RatLab.LocalPair;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace RatLab.LocalTrio;

[BepInPlugin("test.localtrio17.offline", "Local trio probe", ProbeBuild.Version)]
[BepInDependency("ratlab.advanced")]
[BepInDependency("ratlab.qol")]
[BepInDependency("ratlab.api")]
[BepInDependency("ratlab.config")]
public sealed partial class TrioProbe : BaseUnityPlugin
{
    private const string MatchChannel = "ratlab.advanced." + ProbeBuild.Version;

    // Each build links one exercise. Only the puppet scenario checks samples after disconnect.
    static partial void FinishScenario();

    internal static string Role { get; private set; }
    private static readonly string[] Roles = { "host", "one", "two" };
    private static bool Host => Role == "host";
    private static string _root, _token, _stage, _modules;
    private static int _checks;
    private static bool _stopped, _badPacket, _maps;
    private static ChefController _chef;
    private static RatController _actor, _shell;
    private static Type _local, _session, _puppet;
    private static Assembly _advanced;
    private static float Now => Time.realtimeSinceStartup;
    private static GameManager Game => GameManager.instance;
    private static GameCanvas Canvas => GameCanvas.instance;
    private static NetworkManager Net => Game.NetworkManagerReal;
    private static bool Busy => !Canvas || !Canvas.CurrentScreen || Canvas.ShowLoadingScreen ||
        (TransitionScreen.instance && TransitionScreen.instance.InTransition);
    private static Type Advanced(string name) => _advanced.GetType("RatLab.Advanced." + name, true);
    private static object Read(object instance, string name)
    {
        var type = instance as Type ?? instance.GetType();
        object target = instance is Type ? null : instance;
        var p = type.GetProperty(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance);
        return p != null ? p.GetValue(target) : AccessTools.Field(type, name).GetValue(target);
    }
    private static uint Epoch => (uint)Read(_session, "Epoch");
    private static bool Fresh => (bool)Read(_local, "InMatch");
    private static object State => Read(_local, "_state");
    private static ulong Id(string field) => (ulong)Read(State, field);
    private static string Job => Read(State, "Job").ToString();
    private static bool Paired => (bool)Read(_puppet, "Active");
    private static float _deadline, _progress, _quitAt;
    private IEnumerator<Func<bool>> _plan;
    private Func<bool> _wait;
    private static void Log(string text) => Debug.Log($"[Trio17] {Role} t={Now:F3} {text}");
    private static void Require(string name, bool condition)
    {
        if (!condition)
            throw new InvalidOperationException(name);
        _checks++;
        Log("OK " + name);
    }

    private static string PathFor(string item) => Path.Combine(_root, _token + "-" + item);
    private static bool Has(string item) => File.Exists(PathFor(item));
    private static string Data(string role, string key) => File.ReadAllText(PathFor(role + "-" + key));
    private static void Put(string key, string value = "ready")
    {
        string path = PathFor(Role + "-" + key);
        File.WriteAllText(path + ".part", value);
        File.Move(path + ".part", path);
    }
    private static Func<bool> Until(string name, Func<bool> ready, float seconds = 14)
    {
        _stage = name;
        float end = Now + seconds;
        return () => ready() || (Now > end ? throw new TimeoutException(name) : false);
    }
    private static Func<bool> Delay(float seconds)
    {
        float end = Now + seconds;
        return Until("settle", () => Now >= end, seconds + 5);
    }
    private static Func<bool> Gate(string key, string value = "ok", float limit = 35)
    {
        Put(key, value);
        return Until("gate-" + key, () => Roles.All(r => Has(r + "-" + key)), limit);
    }
    private static void Fail(Exception error)
    {
        if (_stopped)
            return;
        _stopped = true;
        Log("FAIL " + _stage + " " + error);
        try
        { Put("abort", _stage ?? "boot"); }
        catch (IOException io) { Log("abort marker unavailable " + io.Message); }
        try
        {
            if (Host && Game && Net && Net.IsListening && !Net.ShutdownInProgress)
                Game.DisconnectAndRestart(false);
        }
        catch (Exception stop) { Log("native teardown " + stop); }
        _quitAt = Now + (Host ? 2.2f : 3.5f);
    }

    private void Awake()
    {
        var args = Environment.GetCommandLineArgs();
        int at = Array.IndexOf(args, "-trio-probe");
        if (at < 0)
        {
            enabled = false;
            return;
        }
        try
        {
            _stage = "guard";
            _token = args[at + 1];
            var folder = new DirectoryInfo(Paths.GameRootPath);
            _root = folder.Parent.FullName;
            Role = File.ReadAllText(Path.Combine(folder.FullName, ".probe")).Trim();
            if (!Application.isBatchMode || !args.Contains("-ratlab-silent") || !args.Contains("-noaudio") ||
                !Roles.Contains(Role) || folder.Name != Role ||
                !_token.StartsWith("trio17_", StringComparison.Ordinal) || !Guid.TryParseExact(_token[7..], "N", out _) ||
                !File.Exists(Path.Combine(_root, "trio.json")) || !Has("permit") || Has(Role + "-start") ||
                args.Contains("+connect_lobby") || args.Contains("-ratlab-practice") ||
                Directory.Exists(Path.Combine(folder.FullName, ".trio-no-profile")) ||
                File.Exists(Path.Combine(folder.FullName, ".ratlab-solo")))
                throw new InvalidOperationException("private batch guard");
            string permit = File.ReadAllText(PathFor("permit")).Trim();
            if (!args.Contains("-trio-case-" + Scenario) || !ValidPermit(permit) ||
                (args.Contains("-trio-marks") && Scenario != "Local") ||
                (args.Contains("-trio-miss") && !args.Contains("-trio-marks")))
                throw new InvalidOperationException("unexpected scenario or arguments");
            _maps = permit != "plain";
            _deadline = Now + (Scenario == "Duel" ? 350 : 230);
            AudioListener.pause = true;
            AudioListener.volume = 0;
            Application.runInBackground = true;
            Application.targetFrameRate = 24;
            var harmony = new Harmony("test.localtrio17.offline");
            harmony.PatchAll(typeof(TrioProbe).Assembly);
            Put("start");
            _advanced = Chainloader.PluginInfos["ratlab.advanced"].Instance.GetType().Assembly;
            _local = Advanced("LocalView");
            _session = Advanced("Session");
            _puppet = Advanced("Puppet");
            InstallScenario(harmony, args);
            _plan = Run().GetEnumerator();
            Log($"boot token={_token} batch=True loopback=127.0.0.1:27841");
        }
        catch (Exception e)
        {
            _stopped = true;
            Log("FAIL startup " + e);
            Application.Quit(2);
        }
    }

    private void Update()
    {
        if (_stopped && _quitAt != 0 && Now >= _quitAt)
        {
            _quitAt = 0;
            Application.Quit(1);
        }
        if (_stopped || _plan == null)
            return;
        try
        {
            if (Now > _deadline || Has("abort") || Roles.Any(r => Has(r + "-abort")))
                throw new TimeoutException("deadline or peer exit");
            TickScenario();
            if (Now > _progress && Game && Net && Canvas && Game.CurrentGameState != null)
            {
                _progress = Now + 4;
                Log($"stage={_stage} state={Game.CurrentGameState.Value} ready={!Busy} connected={Net.IsConnectedClient} rats={Game.RatControllers.Count} chefs={Game.ChefControllers.Count} {Progress}");
            }
            if (_wait != null && !_wait())
                return;
            if (!_plan.MoveNext())
            {
                _stopped = true;
                Log($"PASS checks={_checks} {Outcome} voice=Disabled");
                Application.Quit(0);
                return;
            }
            _wait = _plan.Current;
        }
        catch (Exception e) { Fail(e); }
    }

    private static bool AtMenu() => Game && Game.CurrentGameState != null && Net && !Busy &&
        !Net.IsListening && !Net.ShutdownInProgress && Canvas.CurrentScreen is StartScreen;
    private static bool AtLobby() => InLobby(3);
    private static bool InLobby(int count) => Game && Net && Net.IsConnectedClient && !Busy &&
        Game.CurrentGameState.Value == GameState.InLobby && SceneManager.GetActiveScene().name == Game.LobbyScene &&
        Canvas.CurrentScreen is GameScreen && Game.GetControlledPlayerController() &&
        Game.RatControllers.Count == count && (!Host || Net.ConnectedClientsIds.Count == count);
    private static bool InRound() => Net.IsConnectedClient && !Busy && Game.CurrentGameState.Value == GameState.InGame &&
        Canvas.CurrentScreen is GameScreen && Game.RatCage && Game.ChefControllers.Count == 1 &&
        Game.RatControllers.Count == (Scenario == "LateJoin" ? 1 : 2) && Game.GetControlledPlayerController() && ReadyForRound;

    private static void VerifyBuild()
    {
        var all = Chainloader.PluginInfos;
        string[] names = all.Keys.Where(n => n.StartsWith("ratlab.", StringComparison.OrdinalIgnoreCase))
            .OrderBy(n => n, StringComparer.Ordinal).ToArray();
        string expected = Scenario is "Rooms" or "LateJoin" ? "ratlab.advanced,ratlab.api,ratlab.config,ratlab.maploader,ratlab.qol,ratlab.rooms" :
            _maps ? "ratlab.advanced,ratlab.api,ratlab.config,ratlab.maploader,ratlab.mapnotes,ratlab.qol" :
            "ratlab.advanced,ratlab.api,ratlab.config,ratlab.qol";
        Require("exact plugin set and version", string.Join(",", names) == expected &&
            names.All(n => all[n].Instance && all[n].Metadata.Version.ToString() == ProbeBuild.Version));
        var settings = all["ratlab.advanced"].Instance.Config;
        Require("FillRoles defaults on and follows the scenario preset",
            settings.TryGetEntry<bool>("Match", "FillRoles", out var fill) && (bool)fill.DefaultValue &&
            fill.Value == (!Host || Scenario is "Props" or "Rooms"));
        Require("TaskKick defaults on and only the host opts out",
            settings.TryGetEntry<bool>("Chef", "TaskKick", out var kick) && (bool)kick.DefaultValue && kick.Value == !Host);
        Require("task kick wire contract", Code("TaskFeatures", "TaskKick") == 128 &&
            Code("TaskFeatures", "Paper") == 256 && Code("TaskFeatures", "All") == 511 &&
            Code("Message", "Kick") == 22 && Code("Message", "KickCounts") == 23 &&
            Code("Message", "Kitchen") == 24 && Code("Message", "SabotageSound") == 25);
        _modules = string.Join(",", names.Select(n => all[n].Instance.GetType().Assembly.ManifestModule.ModuleVersionId.ToString("N")));
        VerifyProtocol();
        Log($"plugins={ProbeBuild.Version} maps={_maps} MVID={_modules}");
    }
    private static int Code(string type, string name) => Convert.ToInt32(Enum.Parse(Advanced(type), name));
    private static void Voice(string phase)
    {
        FMODUnity.RuntimeManager.CoreSystem.getOutput(out var output);
        var voice = Game.VoiceBroadcastTrigger;
        bool muted = voice && voice.IsMuted && voice.Mode == Dissonance.CommActivationMode.None;
        Log($"voice stage={phase} mode={GameSettings.Current.VoiceActivationMode} triggerMuted={muted} output={output} actorMuted={_actor && _actor.IsLocallyMuted} shellMuted={_shell && _shell.IsLocallyMuted}");
        Require(phase + " silent native voice and no extra character mute", output == FMOD.OUTPUTTYPE.NOSOUND &&
            AudioListener.pause && muted && GameSettings.Current.MasterVolume == 0 &&
            GameSettings.Current.VoiceActivationMode == VoiceActivationMode.Disabled &&
            (!_actor || !_actor.IsLocallyMuted) && (!_shell || !_shell.IsLocallyMuted));
    }

    private static void StartLoopback()
    {
        if (Net.NetworkConfig.NetworkTransport is not LoopbackTransport)
            LoopbackTransport.Attach(Net);
        if (!Host)
        {
            Game.JoinLobbyEvent = new JoinLobbyEvent();
            Canvas.SetScreen<GameScreen>();
        }
        Require("NGO loopback start", Host ? Net.StartHost() : Net.StartClient());
    }

    private static IEnumerable<Func<bool>> Run()
    {
        yield return Until("start", AtMenu, 78);
        VerifyBuild();
        SelectLanguage(false);
        AudioListener.pause = true;
        AudioListener.volume = 0;
        GameSettings.Current.MasterVolume = GameSettings.Current.VoiceChatVolume = 0;
        GameSettings.Current.VoiceActivationMode = VoiceActivationMode.Disabled;
        FMODUnity.RuntimeManager.GetBus("bus:/").setMute(true);
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = 24;
        yield return Delay(.35f);
        Voice("boot");
        Require("Steam disabled", !Game.UseSteamNetwork);
#if TRIO_LATE_JOIN
        foreach (var step in CheckLateJoin())
            yield return step;
#else
        if (!Host)
            yield return Until("loopback host", () => Has("host-ready"), 80);
        if (Role == "two")
            yield return Until("first guest connected", () => Has("one-ready"), 55);
        StartLoopback();
        yield return Until("own lobby", () => Net.IsConnectedClient && !Busy &&
            Game.CurrentGameState.Value == GameState.InLobby && Game.GetControlledPlayerController() &&
            SceneManager.GetActiveScene().name == Game.LobbyScene, 62);
        Put("ready");
        yield return Until("three lobby peers", AtLobby, 70);
        yield return Delay(.55f);
        Require("correct lobby role", Game.IsHost == Host && Net.IsHost == Host && Net.NetworkConfig.NetworkTransport is LoopbackTransport &&
            Epoch == 0 && !Fresh && !Game.UseSteamNetwork);
        foreach (var step in StartRound())
            yield return step;
        yield return Until("fresh match", InRound, 70);
        yield return Delay(.85f);
        foreach (var step in Exercise())
            yield return step;
        yield return Gate("done");
        if (Host)
            Game.ReturnToLobbyServerRpc();
        yield return Until("back in lobby", AtLobby, 45);
        yield return Delay(.55f);
        foreach (var step in ReleaseRound())
            yield return step;
#endif
        yield return Gate("returned");
        if (Host)
            Game.DisconnectAndRestart(false);
        yield return Until("native disconnect", AtMenu, 45);
        yield return Delay(.35f);
        Require("no NGO bindings after disconnect", Read(_session, "_network") == null && Read(_session, "_messages") == null &&
            Epoch == 0 && RoundDetached);
        yield return Gate("detached");
        CheckIsolation("exit");
        FinishScenario();
    }
}
