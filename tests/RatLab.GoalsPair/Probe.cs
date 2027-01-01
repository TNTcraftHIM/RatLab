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

// Keep the exact LocalPair and TrioIsolation patches. This is a separate, non-distributable probe.
[HarmonyPatch]
[BepInPlugin("test.expanded39.offline", "Expanded goals pair probe", ProbeBuild.Version)]
[BepInDependency("ratlab.api")]
[BepInDependency("ratlab.config")]
[BepInDependency("ratlab.qol")]
[BepInDependency("ratlab.advanced")]
public sealed partial class TrioProbe : BaseUnityPlugin
{
    internal static string Role { get; private set; }
    internal static bool Pressed(bool use) => false;
    internal static bool PressF => false;
    internal static Vector2 Look => Vector2.zero;
    internal static Vector2 Move => Vector2.zero;
    internal static void ObserveTaunt(RatController rat) { }

    private static string _token, _root, _stage, _gallery;
    private static bool _stopped, _book;
    private static readonly string Scenario = Environment.GetEnvironmentVariable("RATLAB_GOALS_SCENARIO");
    private static bool Native => Scenario == "Native";
    private static bool CandleScenario => Scenario == "Candles";
    private static bool RelightScenario => Scenario == "Relight";
    private static bool PourScenario => Scenario == "Pour";
    private static bool SinkScenario => Scenario == "Sinks";
    // Seven rats use the fixed base. With one rat, 30 × 54 / 60 = 27 seconds.
    private const int BaseLockSeconds = 30, OneRatLockSeconds = 27;
    private static int _round, _checks;
    private static float _deadline, _report;
    private static Type _task, _session, _local, _panel, _lobby, _restaurant, _goals;
    private static bool Host => Role == "host";
    private static string Peer => Host ? "one" : "host";
    private static bool IsChef => Host == (_round % 2 == 1);
    private static float Now => Time.realtimeSinceStartup;
    private static GameManager Game => GameManager.instance;
    private static GameCanvas Canvas => GameCanvas.instance;
    private static NetworkManager Net => Game.NetworkManagerReal;
    private static bool Busy => !Canvas || !Canvas.CurrentScreen || Canvas.ShowLoadingScreen ||
        (TransitionScreen.instance && TransitionScreen.instance.InTransition);
    private static RatController Rat => Game.RatControllers.Single();
    private static ChefController Chef => Game.ChefControllers.Single();
    private IEnumerator<Func<bool>> _plan;
    private Func<bool> _wait;

    private static void Log(string line) => Debug.Log($"[Expanded39] {Role} r={_round} {line}");
    private static void Require(bool ok, string what)
    {
        if (!ok)
            throw new InvalidOperationException(what);
        _checks++;
        Log("OK " + what);
    }

    private static string Marker(string id) => Path.Combine(_root, _token + "-" + id);
    private static bool Has(string id) => File.Exists(Marker(id));
    private static void Put(string key, string data = "ready")
    {
        string path = Marker(Role + "-" + key);
        File.WriteAllText(path + ".part", data);
        File.Move(path + ".part", path);
    }
    private static Func<bool> Until(string label, Func<bool> predicate, float duration = 35)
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
    private static Func<bool> Gate(string key, string data = "ok", float seconds = 45)
    {
        string item = _round + "-" + key;
        Put(item, data);
        return Until("peer " + item, () => Has(Peer + "-" + item), seconds);
    }
    private static string PeerData(string key) => File.ReadAllText(Marker(Peer + "-" + _round + "-" + key));
    private static object Read(object instance, string member)
    {
        var type = instance as Type ?? instance.GetType();
        object target = instance is Type ? null : instance;
        var prop = AccessTools.FindIncludingBaseTypes(type, t => t.GetProperty(member, AccessTools.all));
        return prop != null ? prop.GetValue(target) : AccessTools.Field(type, member).GetValue(target);
    }
    private static uint Epoch => (uint)Read(_session, "Epoch");
    private static bool Fresh => (bool)Read(_local, "InMatch");
    private static int Progress => (int)Read(_task, "Progress");
    private static object Frame => Read(_local, "_state");
    private static bool ReportsReady()
    {
        var reports = (IReadOnlyDictionary<ulong, string>)Read(_lobby, "Reports");
        return reports.Count == 2 && reports.Values.All(report =>
        {
            var modules = report.Split('|');
            return modules.Contains("ratlab.api=" + ProbeBuild.Version) && modules.Contains("ratlab.advanced=" + ProbeBuild.Version);
        }) && (!Host || AccessTools.Method(_panel, "MatchVersionIssue")
            .Invoke(null, new object[] { "ratlab.advanced", ProbeBuild.Version }) == null);
    }

    [HarmonyPostfix, HarmonyPatch(typeof(InputController), nameof(InputController.GetShowTodo))]
    private static void ShowBook(ref bool __result) => __result = _book;

    private void Awake()
    {
        var args = Environment.GetCommandLineArgs();
        int index = Array.IndexOf(args, "-local-probe");
        if (index < 0 || index + 1 >= args.Length)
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
            int display = Array.IndexOf(args, "-monitor");
            // The archived variant probes cannot be selected via the launcher or the environment.
            if (Scenario is not ("Expanded" or "Relight" or "Kick" or "Kitchen") ||
                !Application.isBatchMode || !args.Contains("-noaudio") || !args.Contains("-ratlab-silent") ||
                args.Contains("+connect_lobby") || args.Contains("-ratlab-practice") ||
                display < 0 || display + 1 >= args.Length || args[display + 1] != "2" ||
                !_token.StartsWith("pair17_", StringComparison.Ordinal) || !Guid.TryParseExact(_token.Substring(7), "N", out _) ||
                Role is not ("host" or "one") || folder.Name != Role ||
                !File.Exists(Path.Combine(_root, "pair.json")) || !File.Exists(Path.Combine(_root, "expanded.json")) ||
                !Has("permit") || Has(Role + "-start") || File.ReadAllText(Marker("permit")).Trim() != "Expanded39" ||
                File.Exists(Path.Combine(folder.FullName, ".ratlab-solo")) || Directory.Exists(Path.Combine(folder.FullName, ".trio-no-profile")))
                throw new InvalidOperationException("batch guard");
            if (args.Contains("-pair-pictures"))
            {
                if (Scenario != "Expanded")
                    throw new InvalidOperationException("Alert pictures require Expanded.");
                _gallery = HudCapture.Gallery(_root, _token);
            }
            _deadline = Now + (KickScenario ? 540 : 300);
            AudioListener.pause = true;
            AudioListener.volume = 0;
            Application.runInBackground = true;
            Application.targetFrameRate = 24;
            var harmony = new Harmony("test.expanded39.offline");
            harmony.PatchAll(typeof(TrioProbe).Assembly);
            var advanced = Chainloader.PluginInfos["ratlab.advanced"].Instance.GetType().Assembly;
            var api = Chainloader.PluginInfos["ratlab.api"].Instance.GetType().Assembly;
            _task = advanced.GetType("RatLab.Advanced.ServiceTask", true);
            _goals = advanced.GetType("RatLab.Advanced.ServiceGoals", true);
            _restaurant = advanced.GetType("RatLab.Advanced.Restaurant", true);
            _session = advanced.GetType("RatLab.Advanced.Session", true);
            _local = advanced.GetType("RatLab.Advanced.LocalView", true);
            _panel = api.GetType("RatLab.API.Panel", true);
            _lobby = api.GetType("RatLab.API.LobbySync", true);
            if (KickScenario)
                InstallKickProbe(harmony);
            else
            {
                if (Host)
                    InstallDraw(harmony);
                harmony.Patch(AccessTools.Method(_session, "Handle"),
                    prefix: new HarmonyMethod(typeof(TrioProbe), nameof(ObserveWire)));
            }
            if (Native)
                ObserveNative(harmony);
            if (CandleScenario || RelightScenario)
                ObserveCandles(harmony);
            if (SinkScenario && Host)
                harmony.Patch(AccessTools.Method(typeof(OpenFaucetInteractable), "__rpc_handler_1907421309"),
                    postfix: new HarmonyMethod(typeof(TrioProbe), nameof(ObserveFaucet)));
            Put("start");
            _plan = Run().GetEnumerator();
            Log($"boot token={_token} batch=True monitor=2 loopback=127.0.0.1:27841");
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
        if (_stopped || _plan == null)
            return;
        try
        {
            if (Now > _deadline || Has("abort") || Has(Peer + "-abort"))
                throw new TimeoutException("deadline or peer exit");
            if (Now >= _report && Game && Canvas && Net && Game.CurrentGameState != null)
            {
                _report = Now + 5;
                Log($"stage={_stage} scene={SceneManager.GetActiveScene().name} state={Game.CurrentGameState.Value} screen={Canvas.CurrentScreen?.GetType().Name} connected={Net.IsConnectedClient} epoch={Epoch} progress={Progress} stars={Game.RestaurantRatingVar.Value} count={Game.GoalCountVar.Value}");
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
        catch (Exception e)
        {
            _stopped = true;
            Log("FAIL " + _stage + " " + e);
            try
            { Dump(); }
            catch (Exception detail) { Log(detail.Message); }
            try
            { Put("abort", _stage); }
            catch (IOException error) { Log(error.Message); }
            Application.Quit(1);
        }
    }

    private static bool Menu() => Game && Game.CurrentGameState != null && Net && !Busy &&
        !Net.IsListening && !Net.ShutdownInProgress && Canvas.CurrentScreen is StartScreen;
    private static bool Lobby() => Net.IsConnectedClient && !Busy && Game.CurrentGameState.Value == GameState.InLobby &&
        SceneManager.GetActiveScene().name == Game.LobbyScene && Canvas.CurrentScreen is GameScreen &&
        Game.GetControlledPlayerController() && (!Host || (Net.ConnectedClientsIds.Count == 2 && Game.RatControllers.Count == 2));
    private static bool Playing() => Net.IsConnectedClient && !Busy && Game.CurrentGameState.Value == GameState.InGame &&
        Canvas.CurrentScreen is GameScreen && Game.RatCage && Game.ChefControllers.Count == 1 &&
        Game.RatControllers.Count == 1 && Game.GetControlledPlayerController();

    private static IEnumerable<Func<bool>> Run()
    {
        yield return Until("menu", Menu, 85);
        string priorLanguage = GameSettings.Current.LanguageName;
        const string chinese = "Chinese (Simplified)";
        if (SokLoc.instance.CurrentLanguage != chinese)
            SokLoc.instance.SetLanguage(chinese);
        Require(SokLoc.instance.CurrentLanguage == chinese && GameSettings.Current.LanguageName == priorLanguage, "in-memory Chinese labels");
        var plugins = Chainloader.PluginInfos;
        var actual = plugins.Where(p => p.Key.StartsWith("ratlab.", StringComparison.Ordinal)).OrderBy(p => p.Key).ToList();
        Require(typeof(TrioProbe).Assembly.GetName().Version == new Version(ProbeBuild.Version + ".0") &&
            string.Join(",", actual.Select(p => p.Key)) ==
            "ratlab.advanced,ratlab.api,ratlab.config,ratlab.qol" && actual.All(p => p.Value.Instance &&
            p.Value.Metadata.Version.ToString() == ProbeBuild.Version) &&
            (string)Read(_session, "Channel") == "ratlab.advanced." + ProbeBuild.Version,
            "runtime plugin set and protocol");
        Log($"channel={Read(_session, "Channel")} {Packet.Layout()}");
        string ids = string.Join(",", actual.Select(p => p.Value.Instance.GetType().Assembly.ManifestModule.ModuleVersionId.ToString("N")));
        Log($"version={ProbeBuild.Version} modules={ids}");
        yield return Gate("modules", ids, 85);
        Require(PeerData("modules") == ids, "matching release binaries");
        var advanced = plugins["ratlab.advanced"].Instance;
        var config = advanced.Config;
        var settings = Read(advanced, "_settings");
        Require(config.TryGetEntry<bool>("Match", "Enabled", out var enabled) && !enabled.Value &&
            config.TryGetEntry<bool>("Match", "GoalRelight", out var relight) && !relight.Value &&
            new[] { "Tasks", "ExpandedGoals" }
                .All(key => config.TryGetEntry<bool>("Match", key, out var option) && option.Value == Host),
            "host task settings only, roles disabled on both peers");
        Require(config.TryGetEntry<bool>("Match", "GoalLock", out var goalLock) &&
            (bool)goalLock.DefaultValue && goalLock.Value == Host &&
            !config.TryGetEntry<int>("Match", "GoalLockSeconds", out _) &&
            (int)Read(settings, "GoalLockSeconds") == (Host ? BaseLockSeconds : 0),
            $"goal lock defaults on and uses the fixed {BaseLockSeconds}s base");
        Require(config.TryGetEntry<bool>("Match", "CageCheck", out var timing) && (bool)timing.DefaultValue &&
            timing.Value && !(bool)Read(settings, "CageCheck"),
            "cage timing defaults on but remains inactive in tasks-only rounds");
        Require(config.TryGetEntry<bool>("tarot", "Enabled", out var tarot) && (bool)tarot.DefaultValue && tarot.Value == !Host &&
            config.TryGetEntry<bool>("gambler", "Enabled", out var gambler) && (bool)gambler.DefaultValue && gambler.Value == !Host,
            "Tarot and Gambler default on, disabled in the host preset");
        string[] retired = { "Puzzles", "ShuffleCables", "BottleWeight", "SafeSum", "GoalDoors", "GoalCandles", "GoalPour", "GoalSinks" };
        var preset = File.ReadAllLines(config.ConfigFilePath);
        Require(retired.All(key => !config.TryGetEntry<bool>("Match", key, out _) &&
            preset.Contains(key + " = " + Host, StringComparer.OrdinalIgnoreCase)), "eight legacy keys preserved and unbound");
        Log($"PRESET retired={(Host ? 8 : 0)} bound=0");
        Log($"scenario={Scenario}");
        AudioListener.pause = true;
        GameSettings.Current.MasterVolume = 0;
        GameSettings.Current.VoiceActivationMode = VoiceActivationMode.Disabled;
        FMODUnity.RuntimeManager.GetBus("bus:/").setMute(true);
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = 24;
        yield return Delay(.35f);
        FMODUnity.RuntimeManager.CoreSystem.getOutput(out var output);
        Require(output == FMOD.OUTPUTTYPE.NOSOUND && AudioListener.pause && !Game.UseSteamNetwork &&
            Game.VoiceBroadcastTrigger && Game.VoiceBroadcastTrigger.IsMuted && Game.VoiceBroadcastTrigger.Mode == Dissonance.CommActivationMode.None &&
            TrioIsolation.SettingsLookups > 0 && TrioIsolation.SaveLookups > 0 &&
            !Directory.Exists(Path.GetDirectoryName(TrioIsolation.Scratch("main.sav"))), "silent, local transport, isolated profile");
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
                Game.GetControlledPlayerController() && SceneManager.GetActiveScene().name == Game.LobbyScene);
            Put("ready");
        }
        uint previous = 0;
        for (_round = 1; _round <= (KickScenario ? 6 : Native ? 3 : 2); _round++)
        {
            yield return Until("both playable in lobby", Lobby, 70);
            yield return Until("both local module reports", ReportsReady, 18);
            ResetRound();
            if (KickScenario)
                ConfigureKick();
            else if (Native)
                ConfigureNative();
            else
                ConfigurePool();
            var difficulty = KickScenario || Native && _round == 2 ? GoalDifficulty.Medium : GoalDifficulty.Easy;
            if (Host)
            {
                Game.GameModeVar.Value = GameMode.Versus;
                Game.InTestModeVar.Value = false;
                Game.GameRulesVar.Value = GameRules.Custom;
                if (KitchenScenario)
                    Game.LevelThemeVar.Value = KitchenTheme;
                Game.GoalDifficultyVar.Value = difficulty;
                Game.GoalCountVar.Value = 3;
                Game.ChefClientIdVar.Value = IsChef ? Net.LocalClientId : Net.ConnectedClientsIds.Single(id => id != Net.LocalClientId);
            }
            yield return Until("native lobby rules synced", () => (!KitchenScenario || Game.LevelThemeVar.Value == KitchenTheme) &&
                Game.GoalCountVar.Value == 3 && Game.GoalDifficultyVar.Value == difficulty &&
                (Game.ChefClientIdVar.Value == Net.LocalClientId) == IsChef && Game.ChefClientIdVar.Value != GameManager.CHEF_RANDOM);
            yield return Delay(.45f);
            if (!KickScenario)
                foreach (var wait in Native ? CheckNativeLobby() : CheckPool())
                    yield return wait;
            Require(Net.NetworkConfig.NetworkTransport is LoopbackTransport && Host == Net.IsHost &&
                ReportsReady() && !Fresh && Epoch == 0 && Progress == 0, "clean lobby and both Advanced reports");
            yield return Gate("lobby");
            if (Host)
                Game.StartGameServerRpc();
            bool enhanced = !Native || _round != 3;
            yield return Until("playable versus game", () => Playing() && Fresh == enhanced && Game.ChosenGoals.Count == 4, 75);
            yield return Delay(.9f);
            bool Owned(PlayerController body, bool mine) => body.IsSpawned && body.IsOwner == mine && body.IsControlled == mine &&
                (body.OwnerClientId == Net.LocalClientId) == mine && body.ControllingClientIdVar.Value == body.OwnerClientId &&
                Game.GetControlledPlayerControllerForClient(body.OwnerClientId) == body;
            // A peer may lose its controlled body while the score screen is still visible.
            ulong actorId = IsChef ? Chef.NetworkObjectId : Rat.NetworkObjectId;
            Require(Game.CurrentLevel.Id == LevelId.Restaurant && Game.GameModeVar.Value == GameMode.Versus &&
                !Game.InTestModeVar.Value && Game.GoalCountVar.Value == 3 && Game.RestaurantRatingVar.Value == 3 &&
                Owned(Rat, !IsChef) && Owned(Chef, IsChef) && Fresh == enhanced &&
                Game.GetControlledPlayerController() == (IsChef ? (PlayerController)Chef : Rat) &&
                (enhanced ? Epoch != 0 && Epoch != previous &&
                    (ulong)Read(Frame, "Actor") == actorId : Epoch == 0) &&
                (int)Read(Frame, "Layout") == 0 && (int)Read(_restaurant, "Layout") == 0, "real actors and native restaurant");
            if (Host && !Native && !KickScenario && !KitchenScenario)
                Require(Game.RatControllers.Count == 1 && (int)Read(advanced.GetType(), "GoalLockSeconds") == OneRatLockSeconds,
                    $"one rat uses a {OneRatLockSeconds}-second lock");
            previous = Epoch;
            if (KitchenScenario)
                yield return Until("kitchen initial score and task frame", () => Points() >= 0 && Fresh && Game.GetCurrentGoals().Count() == 2, 6);
            string identity = KickScenario ? VerifyKickWorld() : KitchenScenario ? VerifyKitchenWorld() :
                Native ? VerifyNativeWorld(enhanced) : RelightScenario ? VerifyRelight() : CandleScenario ? VerifyCandles() :
                PourScenario ? VerifyPour() : SinkScenario ? VerifySinks() : VerifyWorld();
            Log($"identity={identity} chefHere={IsChef}");
            yield return Gate("identity", identity);
            Require(PeerData("identity") == identity, "same world and chosen goals");
            if (!KickScenario && !KitchenScenario && !Native && !ThirdCard && !SinkScenario)
                foreach (var wait in VerifySupply())
                    yield return wait;
            foreach (var wait in KickScenario ? ExerciseKick() : KitchenScenario ? ExerciseKitchen() :
                Native ? ExerciseNative(enhanced) : RelightScenario ? ExerciseRelight() : CandleScenario ? ExerciseCandles() :
                PourScenario ? ExercisePour() : SinkScenario ? ExerciseSinks() : Exercise())
                yield return wait;
            if (KickScenario)
                VerifyKickEnd();
            else if (KitchenScenario)
                VerifyKitchenEnd();
            else if (Native)
                VerifyNativeWire(enhanced, previous, actorId);
            else if (RelightScenario)
                VerifyRelightWire();
            else if (CandleScenario)
                VerifyCandleWire();
            else if (PourScenario)
                VerifyPourWire();
            else if (SinkScenario)
                VerifySinkWire();
            else
                VerifyWire();
            yield return Gate("done");
            if (Host)
                Game.ReturnToLobbyServerRpc();
            yield return Until("return to lobby", Lobby, 65);
            yield return Delay(.45f);
            Require(Epoch == 0 && !Fresh && Progress == 0 && Read(_task, "_goals") == null &&
                Read(_goals, "_current") == null && (int)Read(_restaurant, "Layout") == 0 &&
                !Directory.Exists(Path.GetDirectoryName(TrioIsolation.Scratch("main.sav"))), "cleared tasks and local session");
            Log($"RETURN epoch={previous} progress={Progress}");
            if (KickScenario)
                VerifyKickReset();
            if (KitchenScenario)
                Require(!GameObject.Find("RatLab Kitchen Interaction") && !GameObject.Find("RatLab · Flour") &&
                    (Keyboard.current == null || !Keyboard.current.eKey.isPressed) && Progress == 0, "kitchen props and progress cleared");
            if (Native)
                VerifyNativeReset();
            if (CandleScenario)
                VerifyCandleReset();
            if (RelightScenario)
                VerifyRelightReset();
            if (PourScenario)
                VerifyPourReset();
            if (SinkScenario)
                VerifySinkReset();
            yield return Gate("returned");
        }
        if (Host)
            Game.DisconnectAndRestart(false);
        yield return Until("native disconnect", Menu, 55);
        Require(Epoch == 0 && !Fresh && Progress == 0 && !Game.UseSteamNetwork && AudioListener.pause &&
            !Directory.Exists(Path.GetDirectoryName(TrioIsolation.Scratch("main.sav"))), "clean exit");
        yield return Gate("finished");
    }
}
