using System;
using System.Collections;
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
using Object = UnityEngine.Object;

namespace RatLab.LocalTrio;

// Keep the exact LocalPair and TrioIsolation patches. This is a separate, non-distributable probe.
[HarmonyPatch]
[BepInPlugin("test.rooms17.offline", "Rooms pair probe", ProbeBuild.Version)]
[BepInDependency("ratlab.api")]
[BepInDependency("ratlab.config")]
[BepInDependency("ratlab.qol")]
[BepInDependency("ratlab.advanced", BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency("ratlab.maploader")]
[BepInDependency("ratlab.rooms", BepInDependency.DependencyFlags.SoftDependency)]
public sealed partial class TrioProbe : BaseUnityPlugin
{
    internal static string Role { get; private set; }
    internal static bool Pressed(bool use) => use && CaptureUse();
    internal static bool PressF => false;
    internal static Vector2 Look => CaptureLook();
    internal static Vector2 Move => _walkInput;
    internal static void ObserveTaunt(RatController rat) { }

    private static string _token, _root, _stage;
    private static bool _missing, _stopped;
    private static int _round, _checks;
    private static float _deadline, _report;
    private static Assembly _rooms;
    private static bool Host => Role == "host";
    private static string Peer => Host ? "one" : "host";
    private static int Annex => _missing ? 0 : ComboRoom;
    private static bool IsChef => Host == (_round % 2 == 1);
    private static float Now => Time.realtimeSinceStartup;
    private static GameManager Game => GameManager.instance;
    private static GameCanvas Canvas => GameCanvas.instance;
    private static NetworkManager Net => Game.NetworkManagerReal;
    private static bool Busy => !Canvas || !Canvas.CurrentScreen || Canvas.ShowLoadingScreen ||
        (TransitionScreen.instance && TransitionScreen.instance.InTransition);
    private static RatController Rat => Game.RatControllers.Single();
    private static ChefController Chef => Game.ChefControllers.Single();
    private static BellInteractable _bell;
    private IEnumerator<Func<bool>> _plan;
    private Func<bool> _wait;

    private static void Log(string line) => Debug.Log($"[Rooms17] {Role} r={_round} {line}");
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
    private static object Rooms(string type, string name) => Read(_rooms.GetType("RatLab.Rooms." + type, true), name);
    private static bool Active => _rooms != null && (bool)Rooms("BranchRound", "Enabled");

    private void Awake()
    {
        var args = Environment.GetCommandLineArgs();
        int index = Array.IndexOf(args, "-rooms-probe");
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
            ConfigureScenario(args);
            if (!Application.isBatchMode || !args.Contains("-noaudio") || !args.Contains("-ratlab-silent") ||
                args.Contains("+connect_lobby") || args.Contains("-ratlab-practice") ||
                !_token.StartsWith("rooms17_", StringComparison.Ordinal) || !Guid.TryParseExact(_token.Substring(8), "N", out _) ||
                Role is not ("host" or "one") || folder.Name != (Host ? "host" : _missing ? "missing" : "one") ||
                !File.Exists(Path.Combine(_root, "rooms-pair.json")) || !Has("permit") || Has(Role + "-start") ||
                File.ReadAllText(Marker("permit")).Trim() != _scenario ||
                File.Exists(Path.Combine(folder.FullName, ".ratlab-solo")) || Directory.Exists(Path.Combine(folder.FullName, ".trio-no-profile")))
                throw new InvalidOperationException("batch guard");
            _deadline = Now + 420;
            AudioListener.pause = true;
            AudioListener.volume = 0;
            Application.runInBackground = true;
            Application.targetFrameRate = 24;
            new Harmony("test.rooms17.offline").PatchAll(typeof(TrioProbe).Assembly);
            Put("start");
            _plan = Run().GetEnumerator();
            Log($"boot token={_token} missing={_missing} batch=True loopback=127.0.0.1:27841");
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
                Log($"stage={_stage} scene={SceneManager.GetActiveScene().name} state={Game.CurrentGameState.Value} screen={Canvas.CurrentScreen?.GetType().Name} connected={Net.IsConnectedClient} enabled={Active} stars={Game.RestaurantRatingVar.Value} count={Game.GoalCountVar.Value}");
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
            _walkInput = Vector2.zero;
            _stopped = true;
            Log("FAIL " + _stage + " " + e);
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

    private static Func<bool> WaitForPlay(bool needsBuild)
    {
        if (!needsBuild)
            return Until("playable versus game", Playing, 75);
        bool blocked = false;
        return Until("map control after loading screen", () =>
        {
            if (!Active || Game.CurrentGameState.Value != GameState.InGame || Canvas.CurrentScreen is not GameScreen)
                return false;
            var player = Game.GetControlledPlayerController();
            if (!player || !player.IsOwner || !player.IsControlled || (player is ChefController) != IsChef)
                return false;
            // 原生 RPC 先允许退场，再等过场动画撤罩。两端都要实际经过此窗口。
            if (Canvas.ShowLoadingScreen)
            {
                if (player.CanControlCharacter())
                    throw new InvalidOperationException("Control enabled behind the map loading screen.");
                if (ScreenCase && !blocked && (bool)Rooms("RoomsPlugin", "Released"))
                    ObserveDiningHud("mask");
                blocked |= (bool)Rooms("RoomsPlugin", "Released");
                return false;
            }
            if (!Playing() || !player.CanControlCharacter())
                return false;
            Require(blocked, "control blocked under loading mask after map release and restored on play");
            return true;
        }, 75);
    }

    private static void CheckAdvancedBuild()
    {
        static int Code(string type, string name) => Convert.ToInt32(Enum.Parse(AdvancedType(type), name));
        static string[] Pool(string name) => ((IEnumerable)Advanced("JobDraw", name)).Cast<object>()
            .Select(value => value.ToString()).ToArray();
        var rats = Pool("Roles");
        var chefs = Pool("Styles");
        var settings = Chainloader.PluginInfos["ratlab.advanced"].Instance.Config;
        // All 19 draw-pool roles bind [role] Enabled via the Role API.
        bool On(string role) =>
            settings.TryGetEntry<bool>(role.ToLowerInvariant(), "Enabled", out var flag) && (bool)flag.DefaultValue && flag.Value;
        Require(settings.TryGetEntry<bool>("Match", "Enabled", out var roles) && (bool)roles.DefaultValue && !roles.Value &&
            settings.TryGetEntry<bool>("Match", "Tasks", out var tasks) && (bool)tasks.DefaultValue && !tasks.Value,
            "map fixture explicitly disables both default gameplay switches");
        Require(settings.TryGetEntry<bool>("Match", "MoveEmptyCage", out var moveCage) &&
            (bool)moveCage.DefaultValue && moveCage.Value, "fresh room allows moving an empty cage");
        Require(settings.TryGetEntry<bool>("Match", "FillRoles", out var fill) && (bool)fill.DefaultValue && fill.Value &&
            rats.Length == 11 && new HashSet<string>(rats).SetEquals(new[] {
            "Trickster", "Fighter", "Puppeteer", "Scout", "Glider", "Wildcard", "Medium", "Shaman", "Magician", "Wisp", "Tarot" }) &&
            Code("Job", "Wisp") == 13 && Code("Job", "Tarot") == 14 &&
            rats.All(On) &&
            chefs.Length == 8 && new HashSet<string>(chefs).SetEquals(new[] {
                "Listen", "Scarecrow", "Cloak", "Shepherd", "Hunter", "Gunslinger", "Exile", "Gambler" }) &&
            Code("ChefStyle", "Gunslinger") == 6 && Code("ChefStyle", "Exile") == 7 && Code("ChefStyle", "Gambler") == 8 &&
            chefs.All(On),
            "eleven mouse jobs and eight chef styles enabled by default, tarot 14 and gambler 8");
        Log(Packet.Layout());
        Require(settings.TryGetEntry<bool>("Match", "CageCheck", out var cageCheck) &&
            (bool)cageCheck.DefaultValue && cageCheck.Value && Code("TaskFeatures", "CageCheck") == 16 &&
            settings.TryGetEntry<bool>("Match", "FastPoison", out var poison) && (bool)poison.DefaultValue && poison.Value &&
            Code("TaskFeatures", "FastPoison") == 32 && Code("TaskFeatures", "PoisonTraps") == 64, "cage check default 16");
        Require(settings.TryGetEntry<bool>("Chef", "TaskKick", out var kick) && (bool)kick.DefaultValue && kick.Value &&
            Code("TaskFeatures", "TaskKick") == 128 && Code("TaskFeatures", "Paper") == 256 && Code("TaskFeatures", "All") == 511 &&
            Code("Message", "Kick") == 22 && Code("Message", "KickCounts") == 23, "task kick wire contract");
        Require(AccessTools.Field(AdvancedType("Session"), "Afterlife") == null &&
            !Enum.IsDefined(AdvancedType("Message"), "Action") &&
            Enum.IsDefined(AdvancedType("Message"), "Choice") &&
            Enum.IsDefined(AdvancedType("Message"), "Refuse"),
            "choice wire replaces legacy afterlife command");
        Require(Code("EffectKind", "Bowl") == 23 && Code("Job", "Mole") == 11 && Code("EffectKind", "Patrol") == 19 &&
            Code("EffectKind", "Tug") == 12 && Code("EffectKind", "ShepherdJump") == 16 && Code("EffectKind", "MoleMark") == 17,
            "current action numbers");
    }

    private static IEnumerable<Func<bool>> Run()
    {
        yield return Until("menu", Menu, 85);
        string priorLanguage = GameSettings.Current.LanguageName;
        const string chinese = "Chinese (Simplified)";
        if (SokLoc.instance.CurrentLanguage != chinese)
            SokLoc.instance.SetLanguage(chinese);
        Require(SokLoc.instance.CurrentLanguage == chinese && GameSettings.Current.LanguageName == priorLanguage, "in-memory Chinese labels");
        var plugins = Chainloader.PluginInfos;
        if (plugins.TryGetValue("ratlab.rooms", out var loaded))
            _rooms = loaded.Instance.GetType().Assembly;
        Require((_rooms != null) == (Host || !_missing), "Rooms installed on expected endpoints");
        if (_rooms != null)
        {
            var channel = (string)Rooms("RoomSync", "Channel");
            Require(channel == "ratlab.rooms.7." + ProbeBuild.Version, "compatible geometry channel");
            Log("channel=" + channel);
            VerifyManualRooms();
        }
        Require(plugins.ContainsKey("ratlab.advanced") == !MapsOnly, "expected Advanced installation");
        if (!MapsOnly)
        {
            var advancedChannel = (string)Advanced("Session", "Channel");
            Require(advancedChannel == "ratlab.advanced." + ProbeBuild.Version, "compatible advanced channel");
            Log("advancedChannel=" + advancedChannel);
            CheckAdvancedBuild();
        }
        var actual = plugins.Where(p => p.Key.StartsWith("ratlab.", StringComparison.Ordinal)).OrderBy(p => p.Key).ToList();
        Require(actual.Count == (_rooms == null || MapsOnly ? 5 : 6) && actual.All(p => p.Value.Instance &&
            p.Value.Metadata.Version.ToString() == ProbeBuild.Version), "runtime plugin version and set");
        string ids = string.Join(",", actual.Where(p => p.Key != "ratlab.rooms").Select(p => p.Value.Instance.GetType().Assembly.ManifestModule.ModuleVersionId.ToString("N")));
        Log($"version={ProbeBuild.Version} modules={ids} rooms={(_rooms == null ? "absent" : _rooms.ManifestModule.ModuleVersionId.ToString("N"))}");
        yield return Gate("modules", ids, 85);
        Require(PeerData("modules") == ids, "matching core plugins and MapLoader binaries");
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
        foreach (var wait in Interrupt ? RunInterrupt() : RunCombo())
            yield return wait;
    }

    private static string Position(Vector3 p) => $"{Mathf.RoundToInt(100 * p.x)},{Mathf.RoundToInt(100 * p.y)},{Mathf.RoundToInt(100 * p.z)}";

    private static int Points()
    {
        for (int i = 0; i < Game.ScoreDatas.Count; i++)
        {
            var row = Game.ScoreDatas[i];
            if (!row.IsChefData && row.ClientId == Rat.OwnerClientId)
                return row.GetValue(ScoreDataField_Rat.GoalsCompleted);
        }
        return -1;
    }
}
