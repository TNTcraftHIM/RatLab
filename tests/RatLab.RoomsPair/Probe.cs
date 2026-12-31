using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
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
    private static bool RequestBranch => Interrupt ? !PassageInterrupt && _round == 1 :
        !Capture && !Trial && (GuestMap || Drawings || _round == 1 || (!_missing && _round == 2));
    private static bool Branch => Combo ? MixDrawing : GuestMap ? GuestMapActive : !_missing && RequestBranch;
    private static int RequestRoom => PassageInterrupt && _round == 1 ? 5 :
        Trial || Drawings || GuestMap ? 0 : _missing ? (_round == 2 ? 1 : 0) : _round switch { 3 => 1, 4 => 2, _ => 0 };
    private static int Annex => _missing ? 0 : Combo || Terrain ? ComboRoom : RequestRoom;
    private static bool IsChef => Host == ((_round % 2 == 1) ^ (_scenario == "capture-e"));
    private static float Now => Time.realtimeSinceStartup;
    private static GameManager Game => GameManager.instance;
    private static GameCanvas Canvas => GameCanvas.instance;
    private static NetworkManager Net => Game.NetworkManagerReal;
    private static bool Busy => !Canvas || !Canvas.CurrentScreen || Canvas.ShowLoadingScreen ||
        (TransitionScreen.instance && TransitionScreen.instance.InTransition);
    private static RatController Rat => Game.RatControllers.Single();
    private static ChefController Chef => Game.ChefControllers.Single();
    private static BellInteractable _bell;
    private static SinkOverflow _sink;
    private static OpenFaucetInteractable _tap;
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

    private static bool _readAlarmAfterUpdate;

    private void Update()
    {
        if (!_readAlarmAfterUpdate)
            Advance();
    }

    private void LateUpdate()
    {
        // 仅警报读数要等原版 Update 写完。同一帧直接比较显示与网时并按下。
        if (_readAlarmAfterUpdate)
            Advance();
    }

    private void Advance()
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
        // A role with its own class has its own section.
        bool On(string section, string role) => (settings.TryGetEntry<bool>(section, role, out var flag) ||
            settings.TryGetEntry(role.ToLowerInvariant(), "Enabled", out flag)) && (bool)flag.DefaultValue && flag.Value;
        Require(settings.TryGetEntry<bool>("Match", "Enabled", out var roles) && (bool)roles.DefaultValue && !roles.Value &&
            settings.TryGetEntry<bool>("Match", "Tasks", out var tasks) && (bool)tasks.DefaultValue && !tasks.Value,
            "map fixture explicitly disables both default gameplay switches");
        Require(settings.TryGetEntry<bool>("Match", "MoveEmptyCage", out var moveCage) &&
            (bool)moveCage.DefaultValue && moveCage.Value, "fresh room allows moving an empty cage");
        Require(rats.Length == 11 && new HashSet<string>(rats).SetEquals(new[] {
            "Trickster", "Fighter", "Puppeteer", "Scout", "Glider", "Wildcard", "Medium", "Shaman", "Magician", "Wisp", "Tarot" }) &&
            Code("Job", "Wisp") == 13 && Code("Job", "Tarot") == 14 &&
            rats.All(job => On("Rats", job)) &&
            chefs.Length == 8 && new HashSet<string>(chefs).SetEquals(new[] {
                "Listen", "Scarecrow", "Cloak", "Shepherd", "Hunter", "Gunslinger", "Exile", "Gambler" }) &&
            Code("ChefStyle", "Gunslinger") == 6 && Code("ChefStyle", "Exile") == 7 && Code("ChefStyle", "Gambler") == 8 &&
            chefs.All(style => On("Chef", style)),
            "eleven mouse jobs and eight chef styles enabled by default, tarot 14 and gambler 8");
        var frame = AdvancedType("Frame");
        var tuning = AdvancedType("Tuning");
        int bytes = (int)Advanced("Session", "FrameBytes");
        int taskBytes = (int)Advanced("Session", "TaskFrameBytes");
        Require(taskBytes == 33 && Marshal.SizeOf(AdvancedType("TaskFrame")) == taskBytes - sizeof(uint),
            "33-byte Advanced task state");
        var care = AdvancedType("CareRequest");
        var snare = AdvancedType("SnareRequest");
        var report = AdvancedType("CageReport");
        Require(settings.TryGetEntry<bool>("Match", "CageCheck", out var cageCheck) &&
            (bool)cageCheck.DefaultValue && cageCheck.Value && Code("TaskFeatures", "CageCheck") == 16 &&
            settings.TryGetEntry<bool>("Match", "FastPoison", out var poison) && !(bool)poison.DefaultValue && !poison.Value &&
            Code("TaskFeatures", "FastPoison") == 32 &&
            Code("TaskFeatures", "All") == 63 && Marshal.OffsetOf(AdvancedType("TaskFrame"), "Features").ToInt32() == 28 &&
            (int)Advanced("Session", "CageReportBytes") == 21 && Marshal.SizeOf(report) == 17 &&
            Marshal.OffsetOf(report, "Actor").ToInt32() == 0 && Marshal.OffsetOf(report, "Door").ToInt32() == 8 &&
            Marshal.OffsetOf(report, "Result").ToInt32() == 16 &&
            (int)Advanced("Session", "CareBytes") == 30 && Marshal.SizeOf(care) == 26 &&
            Marshal.OffsetOf(care, "Actor").ToInt32() == 0 && Marshal.OffsetOf(care, "Target").ToInt32() == 8 &&
            Marshal.OffsetOf(care, "Start").ToInt32() == 16 && Marshal.OffsetOf(care, "Action").ToInt32() == 24 &&
            Marshal.OffsetOf(care, "Detail").ToInt32() == 25 &&
            (int)Advanced("Session", "SnareBytes") == 17 && Marshal.SizeOf(snare) == 13 &&
            Marshal.OffsetOf(snare, "Actor").ToInt32() == 0 && Marshal.OffsetOf(snare, "Turn").ToInt32() == 8 &&
            Marshal.OffsetOf(snare, "Direction").ToInt32() == 12,
            "cage check default 16, cage report 21, care 30, snare 17");
        var tarot = AdvancedType("TarotResult");
        Require((int)Advanced("Session", "TarotResultBytes") == 39 && Marshal.SizeOf(tarot) == 35 &&
            Marshal.OffsetOf(tarot, "Partner").ToInt32() == 26 && Marshal.OffsetOf(tarot, "ShareDelta").ToInt32() == 34 &&
            tarot.GetField("ShareDelta")?.FieldType == typeof(sbyte), "39-byte tarot result");
        Require((int)Advanced("Session", "PuppetBytes") == 52 && Marshal.SizeOf(AdvancedType("PuppetRequest")) == 48 &&
            Code("EffectKind", "Bowl") == 23, "puppet request 52 and bowl effect 23");
        Require((int)Advanced("Session", "ActionBytes") == 5 && (byte)Advanced("Session", "Afterlife") == 5,
            "action packet 5 bytes, medium afterlife command 5");
        var ready = AdvancedType("GambleReady");
        var notice = AdvancedType("GambleNotice");
        Require((int)Advanced("Session", "ReadyBytes") == 16 && Marshal.SizeOf(ready) == 12 &&
            Marshal.OffsetOf(ready, "Turn").ToInt32() == 0 && Marshal.OffsetOf(ready, "Actor").ToInt32() == 4 &&
            (int)Advanced("Session", "GambleNoticeBytes") == 54 && Marshal.SizeOf(notice) == 50 &&
            Marshal.OffsetOf(notice, "Bowl").ToInt32() == 21 && Marshal.OffsetOf(notice, "Result").ToInt32() == 22 &&
            Marshal.OffsetOf(notice, "Left").ToInt32() == 26 && Marshal.OffsetOf(notice, "Middle").ToInt32() == 34 &&
            Marshal.OffsetOf(notice, "Right").ToInt32() == 42, "gamble ready 16 and notice 54");
        Require(bytes == 382 && Marshal.SizeOf(frame) == bytes - sizeof(uint) && Marshal.SizeOf(tuning) == 66 &&
            tuning.GetFields(BindingFlags.Instance | BindingFlags.Public).Length == 66 &&
            Marshal.OffsetOf(frame, "Tuning").ToInt32() == 145 && Marshal.OffsetOf(tuning, "GunRecallCd").ToInt32() == 61 &&
            Marshal.OffsetOf(tuning, "TarotCooldown").ToInt32() == 62 && Marshal.OffsetOf(tuning, "GambleRange").ToInt32() == 63 &&
            Marshal.OffsetOf(tuning, "GambleSeconds").ToInt32() == 64 && Marshal.OffsetOf(tuning, "GambleCooldown").ToInt32() == 65 &&
            Marshal.OffsetOf(frame, "GunRecallUntil").ToInt32() == 369 && Marshal.OffsetOf(frame, "CageMultiplier").ToInt32() == 377 &&
            Marshal.OffsetOf(frame, "Features").ToInt32() == 257 && Marshal.OffsetOf(frame, "Duel").ToInt32() == 258 &&
            Marshal.SizeOf(AdvancedType("DuelState")) == 66 && Marshal.OffsetOf(frame, "Exile").ToInt32() == 324 &&
            Marshal.SizeOf(AdvancedType("ExileState")) == 45 && (int)Advanced("Session", "ExileBytes") == 22 &&
            Code("Job", "Mole") == 11 && Code("EffectKind", "Patrol") == 19 &&
            Code("EffectKind", "Tug") == 12 && Code("EffectKind", "ShepherdJump") == 16 && Code("EffectKind", "MoleMark") == 17,
            "382-byte Advanced state, 66 settings and current action numbers");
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
        Require(PeerData("modules") == ids, "matching release and MapLoader binaries");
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
        if (Combo || Terrain)
        {
            foreach (var wait in RunCombo())
                yield return wait;
            yield break;
        }
        InstallSeedProbe();
        if (PlayerMaps)
            InstallPlayerMapProbe();
        object previousBus = null;
        for (_round = 1; _round <= Rounds; _round++)
        {
            if (_round == 1 || _reconnect || InterruptDrop)
                foreach (var wait in ConnectPair())
                    yield return wait;
            yield return Until("both playable in lobby", Lobby, 70);
            if (_reconnect || InterruptDrop)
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
            _draws = 0;
            if (Capture && _round == 2)
            {
                _remix = false;
                SelectTrial(true);
            }
            if (Trial)
                SelectTrial();
            else if (!Host && !_missing)
                SetMap(0, 0, 0);
            if (Host)
            {
                if (!Trial)
                    SelectMode(RequestBranch, RequestRoom);
                Game.GameModeVar.Value = GameMode.Versus;
                Game.InTestModeVar.Value = false;
                Game.GameRulesVar.Value = GameRules.Custom;
                Game.GoalDifficultyVar.Value = GoalDifficulty.Easy;
                Game.GoalCountVar.Value = 4;
                if (Trial)
                    Game.LevelThemeVar.Value = TrialTheme;
                else if (Drawings || GuestMap)
                    Game.LevelThemeVar.Value = DrawingTheme;
                Game.ChefClientIdVar.Value = IsChef ? Net.LocalClientId : Net.ConnectedClientsIds.Single(id => id != Net.LocalClientId);
            }
            yield return Until("native lobby rules synced", () => (!Trial || Game.LevelThemeVar.Value == TrialTheme) &&
                (!(Drawings || GuestMap) || Game.LevelThemeVar.Value == DrawingTheme) &&
                Game.GoalCountVar.Value == 4 && Game.GoalDifficultyVar.Value == GoalDifficulty.Easy &&
                (Game.ChefClientIdVar.Value == Net.LocalClientId) == IsChef && Game.ChefClientIdVar.Value != GameManager.CHEF_RANDOM);
            yield return Delay(.6f);
            Require(!Active && ActualRoom == 0 && Net.NetworkConfig.NetworkTransport is LoopbackTransport && Host == Net.IsHost, "clean lobby");
            if (GuestMap)
                PrepareGuestMap();
            if (Interrupt && _round == 1)
            {
                Require(NoGuestMaps, "clean isolated layout folder");
                if (BadDrawing && Host)
                    WriteGuestFixture("RatLab.Rooms/1\nBAD\n");
            }
            yield return Gate("lobby");
            if (Host)
            {
                Game.StartGameServerRpc();
                if (Trial)
                    VerifyOffer();
                else if (Drawings)
                    VerifyDrawingOffer();
                else if (GuestMap)
                    VerifyGuestOffer();
            }
            if (Interrupt && _round == 1)
            {
                if (Host && BadDrawing)
                    ArchiveGuestFixture();
                foreach (var wait in InterruptBeforeBuild())
                    yield return wait;
                continue;
            }
            yield return WaitForPlay(_remix || GuestMapActive || (Drawings && !_missing) || Annex != 0);
            yield return Delay(1.2f);
            Require(Game.CurrentLevel.Id == LevelId.Restaurant && !Game.InTestModeVar.Value && Active == (Branch || Annex != 0 || _remix) &&
                ActualRoom == (_remix ? 3 : ComboCode) &&
                Game.GameModeVar.Value == GameMode.Versus && Rat.IsOwner != IsChef && Chef.IsOwner == IsChef, "expected game, roles and activation");
            if (Interrupt)
                VerifyStockAfterInterruption();
            _bell = Object.FindObjectsByType<BellInteractable>(FindObjectsSortMode.None).Single();
            _sink = Object.FindObjectsByType<SinkOverflow>(FindObjectsSortMode.None).Single(s => s.GameGoal == GameGoal.OverflowSinkKitchen);
            _tap = _sink.GetComponentInChildren<OpenFaucetInteractable>();
            string identity = _remix ? VerifyRemix() : VerifyWorld();
            if (GuestMap)
                VerifyGuestState();
            if (_declined)
                VerifyDeclined();
            Log("identity=" + identity);
            yield return Gate("identity", identity);
            Require(PeerData("identity") == identity, "both peers agree on map, stations, players, cards");
            if (_remix)
                foreach (var wait in CheckMeals(false))
                    yield return wait;
            if (_reconnect && _round == 1)
            {
                foreach (var wait in DropSession())
                    yield return wait;
                continue;
            }
            if (Capture && _remix)
                foreach (var wait in CaptureRound())
                    yield return wait;
            else if (Capture)
                VerifyRestoredRestaurant();
            else if (_remix)
                foreach (var wait in CompleteRemix())
                    yield return wait;
            else if (Branch)
                foreach (var wait in Complete())
                    yield return wait;
            else if (Annex != 0)
                foreach (var wait in RingAnnex())
                    yield return wait;
            yield return Gate("done");
            if (Host)
                Game.ReturnToLobbyServerRpc();
            yield return Until("return to lobby", Lobby, 75);
            yield return Until("restore lobby count", () => !Active && Game.GoalCountVar.Value == 4);
            if (Trial || Capture)
                VerifyReleased();
            Require(ActualRoom == 0 && !GameObject.Find("RatLab · Annex") && !GameObject.Find("RatLab · Native doorways") &&
                (_rooms == null || (Rooms("RoomsGeometry", "Root") == null && Rooms("RoomStations", "Bell") == null &&
                Rooms("RoomStations", "Sink") == null && Rooms("RoomProps", "_cage") == null &&
                Rooms("NativeAnnex", "_root") == null && Rooms("NativeAnnex", "_supply") == null &&
                Rooms("RoomsPlugin", "_sync") == null)), "world and fixtures released");
            Log("RETURN count=4 enabled=False shortcut=0");
            if (GuestMap)
                CheckGuestFiles();
            yield return Gate("returned");
        }
        if (Trial)
        {
            SelectTrial(true);
            yield return Gate("trial-off");
        }
        if (Host)
        {
            if (!Trial)
                SelectMode(false, 0);
            Game.DisconnectAndRestart(false);
        }
        yield return Until("native disconnect", Menu, 55);
        Require(!Active && !Directory.Exists(Path.GetDirectoryName(TrioIsolation.Scratch("main.sav"))), "clean exit");
        yield return Gate("finished");
    }

    private static bool Inside(Vector3 p) => Mathf.Abs(p.x - 48f) < 10.8f && Mathf.Abs(p.z - 48f) < 7.2f &&
        p.y > .65f && p.y < 4.2f;
    private static string Position(Vector3 p) => $"{Mathf.RoundToInt(100 * p.x)},{Mathf.RoundToInt(100 * p.y)},{Mathf.RoundToInt(100 * p.z)}";
    private static string VerifyWorld()
    {
        var cards = Enumerable.Range(0, Game.ChosenGoals.Count).Select(i => (GameGoal)Game.ChosenGoals[i]).ToArray();
        int expected = Branch ? 2 : 4;
        Require(cards.Length == (Branch ? 2 : 5) && Game.GoalCountVar.Value == expected && Game.RestaurantRatingVar.Value == expected &&
            Game.GetCurrentGoals().SequenceEqual(cards.Take(2)), "native deck and active cards");
        var plans = Canvas.GetScreen<GameScreen>().PlanParent.GetComponentsInChildren<PlanElement>(true);
        Require(plans.Length == cards.Length && plans.Select(p => p.MyGoal).SequenceEqual(cards), "cards on native game screen");
        CheckLabels(plans);
        Vector3 cage = Game.RatCage.transform.position;
        Require(Inside(cage) == Branch && Inside(_bell.transform.position) == Branch && Inside(_tap.transform.position) == Branch &&
            Inside(Rat.CharacterController.transform.position) == Branch && Inside(Chef.CharacterController.transform.position) == Branch,
            "both bodies, cage, bell and tap in expected scene");
        Require(_draws == (Annex != 0 && Host ? 1 : 0), "test draw confined to annex host");
        string layout = VerifyAnnex();
        if (Branch)
        {
            var p = Rooms("BranchRound", "_plan");
            var edges = ((IEnumerable)Read(p, "Edges")).Cast<object>();
            string route = string.Concat(edges.Select(e => Convert.ToInt32(Read(e, "Kind"))));
            if (Drawings || MixDrawing)
                VerifyDrawing(p, edges);
            layout = $"{Read(p, "Seed")}/{Read(p, "Bell")}/{Read(p, "Valve")}/{string.Concat((int[])Read(p, "Rooms"))}/{route}";
            Require(route.Length == 38 && _bell == (BellInteractable)Rooms("RoomStations", "Bell") &&
                _sink == (SinkOverflow)Rooms("RoomStations", "Sink") && _tap == (OpenFaucetInteractable)Rooms("RoomStations", "Tap") &&
                cards.Contains(GameGoal.RingBell) && cards.Contains(GameGoal.OverflowSinkKitchen), "two original stations and no reserve card");
            var meals = Object.FindObjectsByType<PickUpInteractable>(FindObjectsSortMode.None).Where(i => i.IsSpawned &&
                i.GetComponent<RatEatable>() && Inside(i.transform.position)).Select(i => i.NetworkObjectId).OrderBy(id => id).ToArray();
            Require(meals.Length > 0, "food within branch");
            layout += "/" + string.Join(",", meals);
        }
        return $"{layout}|{Chef.OwnerClientId}:{Chef.NetworkObjectId}|{Rat.OwnerClientId}:{Rat.NetworkObjectId}|{string.Join(",", cards)}|{Position(cage)}|{Position(_bell.transform.position)}|{Position(_sink.transform.position)}";
    }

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
    private static IEnumerable<Func<bool>> RingBranchBell(bool walked)
    {
        if (!walked)
            Rat.TeleportTo(_bell.transform.position + new Vector3(0, .07f, -.23f), Quaternion.identity);
        yield return Delay(.35f);
        int target = GameDifficultySettings.Current.BellRingAmount;
        Require(target > 0 && _bell.RingTimesVar.Value == 0, "fresh native bell");
        for (int i = 0; i < target; i++)
        {
            yield return Until("bell cooldown", () => _bell.CanBeInteractedBy(Rat), 6);
            _bell.StartInteract(Rat);
            yield return Until("native ring RPC", () => _bell.RingTimesVar.Value == i + 1, 6);
        }
    }

    private static IEnumerable<Func<bool>> Complete()
    {
        bool walked = PlayerMaps && _round == 1;
        if (!walked && !IsChef)
            Rat.Unstuck();
        yield return Delay(.4f);
        Require(Inside(Rat.CharacterController.transform.position) && Inside(Chef.CharacterController.transform.position) && Points() == 0,
            walked ? "natural spawn inside, no free points" : "native unstuck stays inside, no free points");
        yield return Gate("spawn");
        if (walked)
            foreach (var step in WalkPlayerMap())
                yield return step;
        var goals = new[] { GameGoal.RingBell, GameGoal.OverflowSinkKitchen };
        if (_round == 2)
            Array.Reverse(goals);
        for (int index = 0; index < goals.Length; index++)
        {
            var goal = goals[index];
            if (!IsChef)
            {
                if (goal == GameGoal.RingBell)
                {
                    foreach (var wait in RingBranchBell(walked))
                        yield return wait;
                }
                else
                {
                    var sink = _sink.transform.position;
                    Rat.TeleportTo(new Vector3(sink.x - .75f, 2.46f, sink.z + .21f), Quaternion.identity);
                    yield return Delay(.35f);
                    Require(_tap.CanBeInteractedBy(Rat) && !_sink.IsOpenVar.Value && !_sink.IsOverflownVar.Value,
                        "fresh kitchen tap available to rat");
                    _tap.StartInteract(Rat);
                }
            }
            if (goal == GameGoal.OverflowSinkKitchen)
            {
                yield return Until("opening kitchen tap", () => _sink.IsOpenVar.Value && _sink.FillAmountVar.Value > 0, 12);
                Require(_sink.FillAmountVar.Value < 1f, "native sink fills over time");
            }
            yield return Until("score " + goal, () => Game.GoalCompleted(goal) && Game.RestaurantRatingVar.Value == 1 - index &&
                Points() == 1 + index, Mathf.Max(38, GameDifficultySettings.Current.SinkOverflowTime + 12));
            CheckNotice(goal);
            if (index == 0)
                Require(Game.CurrentGameState.Value == GameState.InGame && Game.GetCurrentGoals().SequenceEqual(goals.Skip(1)),
                    "only remaining native card is active");
            Log($"SCORE goal={goal} points={Points()} remaining={Game.RestaurantRatingVar.Value}");
            yield return Gate("score-" + index);
        }
        yield return Until("native score screen", () => Game.CurrentGameState.Value == GameState.ScoreScreen && !Busy && Canvas.CurrentScreen is ScoreScreen, 35);
        Require(Active && Game.CurrentGameResult.Value == GameResult.RatsCompletedGoals && Points() == 2 && _sink.IsOverflownVar.Value &&
            _bell.RingTimesVar.Value == GameDifficultySettings.Current.BellRingAmount && SharedGameSettings.Current.UnlockedHats.Count == 0,
            "native two-goal victory and no profile rewards");
        Log("END result=RatsCompletedGoals points=2");
    }
}
