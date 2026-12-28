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
[BepInDependency("ratlab.advanced")]
[BepInDependency("ratlab.maploader")]
[BepInDependency("ratlab.rooms", BepInDependency.DependencyFlags.SoftDependency)]
public sealed partial class TrioProbe : BaseUnityPlugin
{
    internal static string Role { get; private set; }
    internal static bool Pressed(bool use) => false;
    internal static bool PressF => false;
    internal static Vector2 Look => Vector2.zero;
    internal static Vector2 Move => Vector2.zero;
    internal static void ObserveTaunt(RatController rat) { }

    private static string _token, _root, _stage;
    private static bool _missing, _stopped;
    private static int _round, _checks;
    private static float _deadline, _report;
    private static Assembly _rooms;
    private static bool Host => Role == "host";
    private static string Peer => Host ? "one" : "host";
    private static bool RequestBranch => _round == 1 || (!_missing && _round == 2);
    private static bool Branch => !_missing && RequestBranch;
    private static int RequestRoom => _missing ? (_round == 2 ? 1 : 0) : _round switch { 3 => 1, 4 => 2, _ => 0 };
    private static int Annex => _missing ? 0 : RequestRoom;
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
        var prop = AccessTools.Property(type, member);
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
            _missing = args.Contains("-rooms-missing");
            if (!Application.isBatchMode || !args.Contains("-noaudio") || !args.Contains("-ratlab-silent") ||
                args.Contains("+connect_lobby") || args.Contains("-ratlab-practice") ||
                !_token.StartsWith("rooms17_", StringComparison.Ordinal) || !Guid.TryParseExact(_token.Substring(8), "N", out _) ||
                Role is not ("host" or "one") || folder.Name != (Host ? "host" : _missing ? "missing" : "one") ||
                !File.Exists(Path.Combine(_root, "rooms-pair.json")) || !Has("permit") || Has(Role + "-start") ||
                File.ReadAllText(Marker("permit")).Trim() != (_missing ? "missing" : "both") ||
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
            Require(channel == "ratlab.rooms.3." + ProbeBuild.Version, "compatible geometry channel");
            Log("channel=" + channel);
        }
        var actual = plugins.Where(p => p.Key.StartsWith("ratlab.", StringComparison.Ordinal)).OrderBy(p => p.Key).ToList();
        Require(actual.Count == (_rooms == null ? 5 : 6) && actual.All(p => p.Value.Instance &&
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
        for (_round = 1; _round <= (_missing ? 2 : 5); _round++)
        {
            yield return Until("both playable in lobby", Lobby, 70);
            _draws = 0;
            if (Host)
            {
                SelectMode(RequestBranch, RequestRoom);
                Game.GameModeVar.Value = GameMode.Versus;
                Game.InTestModeVar.Value = false;
                Game.GameRulesVar.Value = GameRules.Custom;
                Game.GoalDifficultyVar.Value = GoalDifficulty.Easy;
                Game.GoalCountVar.Value = 4;
                Game.ChefClientIdVar.Value = IsChef ? Net.LocalClientId : Net.ConnectedClientsIds.Single(id => id != Net.LocalClientId);
            }
            yield return Until("native lobby rules synced", () => Game.GoalCountVar.Value == 4 && Game.GoalDifficultyVar.Value == GoalDifficulty.Easy &&
                (Game.ChefClientIdVar.Value == Net.LocalClientId) == IsChef && Game.ChefClientIdVar.Value != GameManager.CHEF_RANDOM);
            yield return Delay(.6f);
            Require(!Active && ActualRoom == 0 && Net.NetworkConfig.NetworkTransport is LoopbackTransport && Host == Net.IsHost, "clean lobby");
            yield return Gate("lobby");
            if (Host)
                Game.StartGameServerRpc();
            yield return Until("playable versus game", Playing, 75);
            yield return Delay(1.2f);
            Require(Game.CurrentLevel.Id == LevelId.Restaurant && !Game.InTestModeVar.Value && Active == (Branch || Annex != 0) && ActualRoom == Annex &&
                Game.GameModeVar.Value == GameMode.Versus && Rat.IsOwner != IsChef && Chef.IsOwner == IsChef, "expected game, roles and activation");
            _bell = Object.FindObjectsByType<BellInteractable>(FindObjectsSortMode.None).Single();
            _sink = Object.FindObjectsByType<SinkOverflow>(FindObjectsSortMode.None).Single(s => s.GameGoal == GameGoal.OverflowSinkKitchen);
            _tap = _sink.GetComponentInChildren<OpenFaucetInteractable>();
            string identity = VerifyWorld();
            Log("identity=" + identity);
            yield return Gate("identity", identity);
            Require(PeerData("identity") == identity, "both peers agree on map, stations, players, cards");
            if (Branch)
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
            Require(ActualRoom == 0 && !GameObject.Find("RatLab · Annex") && !GameObject.Find("RatLab · Native doorways") &&
                (_rooms == null || (Rooms("RoomsGeometry", "Root") == null && Rooms("RoomStations", "Bell") == null &&
                Rooms("RoomStations", "Sink") == null && Rooms("RoomProps", "_cage") == null)), "world and fixtures released");
            Log("RETURN count=4 enabled=False shortcut=0");
            yield return Gate("returned");
        }
        if (Host)
        {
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
    private static IEnumerable<Func<bool>> Complete()
    {
        if (!IsChef)
            Rat.Unstuck();
        yield return Delay(.4f);
        Require(Inside(Rat.CharacterController.transform.position) && Inside(Chef.CharacterController.transform.position) && Points() == 0,
            "native unstuck stays inside, no free points");
        yield return Gate("spawn");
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
