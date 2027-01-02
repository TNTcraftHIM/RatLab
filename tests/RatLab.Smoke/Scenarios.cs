using System;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using RatLab.Advanced;
using Steamworks.Data;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

// Each combination runs in a new process. Real HarmonyX patches simulated methods and no game is launched.
internal static partial class Scenarios
{
    private static readonly GameManager Game = GameManager.instance;
    private static readonly NetworkManager Net = new() { IsHost = true };
    private static CustomMessagingManager Bus => Net.CustomMessagingManager;
    private static BaseUnityPlugin _api, _config, _qol, _advanced;
    private static int _checks;
    private static uint _epoch;
    private static readonly string OtherPatchChannel = DifferentPatch(new Version(RatLab.API.Panel.Version));

    private static string DifferentPatch(Version version) =>
        "ratlab.advanced." + new Version(version.Major, version.Minor, version.Build == 0 ? 1 : version.Build - 1);

    private static RatController Runner => Game.RatControllers[0];
    private static RatController Fighter => Game.RatControllers[1];
    private static RatController Scout => Game.RatControllers[2];
    private static RatController Other => Game.RatControllers[3];
    private static ChefController Chef => Game.ChefControllers[0];
    private static readonly Job[] OpeningDrill = { Job.Trickster, Job.Fighter, Job.Scout, Job.Shaman };

    public static int Main(string[] args)
    {
        int mask = int.Parse(args[0]);
        try
        {
            LoadCombination(mask);
            CheckConfigBinding();
            CheckOptions();
            CheckLanguage();
            EnterLobby();
            if (_config != null)
                CheckBoardRules();
            if (_qol != null && _config != null)
                CheckCapacity();
            SteamNetworkManager.instance.CurrentLobby = null;
            StartRound(1, OpeningDrill, ChefStyle.Listen);
            CheckCage();
            CheckReservedSign();
            if (_advanced != null)
            {
                CheckTargetedSwap();
                CheckRemoteListen();
                CheckTrick();
                CheckEscape();
                CheckLateJoin();
                CheckFighterSprint();
                CheckScout();
                CheckFlight();
                CheckLocalSpirit();
                CheckSceneEffects();
                CheckTeamDraw();
                CheckLocalListen();
                CheckProneAudio();
                CheckEscapeSprint();
                CheckSpiritRecharge();
                CheckFullDeck();
                CheckPersonalTimers();
                CheckChefStyle();
                Net.Disconnect(90);
                if (_config != null)
                    CheckFilteredRoles();
                CheckRoomLimits();
                CheckSkillSettings();
                CheckScarecrowReturn();
                CheckRotatingJobs();
                CheckDirectRestart();
                CheckProjectedWildcard();
                CheckPuppetRotation();
                CheckKitchenSkills();
                CheckQuickCarry();
                CheckGameplay();
                CheckGoalLock();
                CheckShepherdDraw();
                CheckShepherd();
                CheckReportPace();
                CheckTaskVariants();
                CheckExternalTasks();
                CheckTaskKicks();
                CheckGuestItemAlignment();
                CheckEnhancedTraps();
                CheckTug();
                CheckCoveredSwap();
                CheckHunter();
                CheckListenFollow();
                CheckSentry();
                CheckChefChoice();
                CheckPoisonAlarm();
                CheckWisp();
                CheckCageHunger();
                CheckCageSlip();
                CheckCageTiming();
                CheckSpiritVessels();
                CheckNativeRitual();
                CheckScoutSignals();
                CheckDuel();
                CheckExile();
                CheckCards();
                CheckRatFeedback();
                CheckRoundSummary();
            }
            else
                CheckVanilla();
            CheckDoorPassage();
            if (_qol != null)
                CheckRescueScope();
            if (_config != null)
            {
                Invoke(_config, "OnDestroy");
                Game.CurrentGameState.Value = GameState.InLobby;
                GameCanvas.instance.SetScreen<GameScreen>();
                PressF8();
                Require(!UiProbe.Visible && !UiProbe.LobbyNote && UiProbe.LobbyNoteClears == 1 && !RatLab.API.Panel.OpenSettings(),
                    "removing Config also unregisters its entry points");
            }
            CheckLifecycle();
            Console.WriteLine($"PASS mask {mask} (Config=1, QoL=2, Advanced=4), {_checks} checks");
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error);
            return 1;
        }
    }

    private static void Require(bool ok, string name)
    {
        if (!ok)
            throw new InvalidOperationException($"{name} at t={Time.time}");
        _checks++;
    }

    private static void Invoke(object plugin, string method)
    {
        if (plugin == null)
            return;
        var type = plugin.GetType();
        try
        {
            type.GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(plugin, null);
        }
        finally
        {
            if (method == "OnDestroy")
            {
                var modules = BepInEx.Bootstrap.Chainloader.PluginInfos;
                string id = type.GetCustomAttribute<BepInPlugin>().GUID;
                if (modules.TryGetValue(id, out var entry) && ReferenceEquals(entry.Instance, plugin))
                    modules.Remove(id);
            }
        }
    }

    // One switch per role, chef style and card, one number per tuning byte, quick carry, task kicks,
    // and 26 match rules. Nothing in the source lists the match rules, so a new one is counted here.
    // A registered role brings its own numbers.
    private static int AdvancedKeys => JobDraw.Roles.Count() + JobDraw.Styles.Count() + Cards.Length + TuningSettings.Length + 2 + 26 +
        RatLab.API.Roles.All.Sum(role => role.Numbers.Count);

    // A ported role keeps its old name and number but lives only in the registry.
    private static RatLab.API.Role Registered(string number) =>
        RatLab.API.Roles.All.SingleOrDefault(role => role.Name.Equals(number, StringComparison.OrdinalIgnoreCase));

    // The fixture compiles its own JobDraw, so fill it the way RoleRuntime.Refresh fills the plugin's.
    private static void DealRegistered()
    {
        T Number<T>(RatLab.API.Role role) => (T)Enum.Parse(typeof(T), role.Name, ignoreCase: true);
        JobDraw.Register(
            RatLab.API.Roles.All.Where(role => role.Side == RatLab.API.RoleSide.Rats && !role.Recruited)
                .Select(role => new RoleCard(Number<Job>(role), role.Duty, role.MinRats, role.Repeatable)),
            RatLab.API.Roles.All.Where(role => role.Side == RatLab.API.RoleSide.Chef && !role.Recruited)
                .Select(role => (Number<ChefStyle>(role), role.MinRats)));
    }

    // The plugin binds these before any role registers, so take the registered ones out while a second copy opens.
    private static object OpenOptions(ConfigFile file)
    {
        var assembly = _advanced.GetType().Assembly;
        const BindingFlags hidden = BindingFlags.Static | BindingFlags.NonPublic;
        var register = assembly.GetType("RatLab.Advanced.JobDraw", throwOnError: true).GetMethod("Register", hidden);
        register.Invoke(null, register.GetParameters()
            .Select(p => (object)Array.CreateInstance(p.ParameterType.GetGenericArguments()[0], 0)).ToArray());
        var options = Activator.CreateInstance(assembly.GetType("RatLab.Advanced.HostOptions", throwOnError: true), file);
        assembly.GetType("RatLab.Advanced.RoleRuntime", throwOnError: true).GetMethod("Refresh", hidden).Invoke(null, null);
        return options;
    }

    private static BaseUnityPlugin Load(string name, bool legacyTasks = false)
    {
        var assembly = Assembly.LoadFrom("RatLab." + name + ".dll");
        var entry = assembly.GetTypes().Single(t => t.BaseType == typeof(BaseUnityPlugin));
        var manifest = entry.CustomAttributes.Single(a => a.AttributeType == typeof(BepInPlugin));
        Require((string)manifest.ConstructorArguments[2].Value == RatLab.API.Panel.Version &&
            TestProtocol.Channel == "ratlab.advanced." + RatLab.API.Panel.Version, $"{name} matches the API and transport release");
        var plugin = (BaseUnityPlugin)Activator.CreateInstance(entry);
        if (legacyTasks)
            foreach (string key in RetiredTasks)
                plugin.Config.Saved[("Match", key)] = true;
        if (legacyTasks)
        {
            plugin.Config.Saved[("Skills", "WispFullTenths")] = 15;
            plugin.Config.Saved[("scarecrow", "watch")] = 20;
        }
        var metadata = entry.GetCustomAttribute<BepInPlugin>();
        // BepInEx fills in Info before Awake. Role registration reads the plugin id from it.
        plugin.Info = new PluginInfo { Instance = plugin, Metadata = metadata };
        BepInEx.Bootstrap.Chainloader.PluginInfos[metadata.GUID] = plugin.Info;
        Invoke(plugin, "Awake");
        DealRegistered();
        int expectedKeys = name switch { "Advanced" => AdvancedKeys, "QoL" => 3, _ => 0 };
        int roleSaves = RatLab.API.Roles.All.Count(role => !role.Recruited || role.Numbers.Count > 0);
        Require(plugin.Config.Count == expectedKeys && plugin.Config.SaveOnConfigSet &&
            plugin.Config.Saves == (expectedKeys == 0 ? 0 : name == "Advanced" ? 1 + roleSaves : 1) &&
            plugin.Config.Items.Keys.All(plugin.Config.Saved.ContainsKey),
            $"{name} saves its own options once, each registered role once, and restores autosave, observed {plugin.Config.Saves} saves");
        return plugin;
    }

    private static void LoadCombination(int mask)
    {
        NetworkManager.Singleton = Net;
        _api = Load("API");
        // Exercise settings registration both before and after gameplay plugins load.
        if ((mask & 1) != 0 && mask != 7)
            _config = Load("Config");
        if ((mask & 2) != 0)
            _qol = Load("QoL");
        if ((mask & 4) != 0)
        {
            // Cover both fresh and upgraded presets with and without the Config renderer.
            bool legacy = mask is 4 or 7;
            _advanced = Load("Advanced", legacy);
            Require(MatchOption("Enabled").DefaultValue && MatchOption("Enabled").Value &&
                MatchOption("Tasks").DefaultValue && MatchOption("Tasks").Value &&
                MatchOption("GoalLock").DefaultValue && MatchOption("GoalLock").Value &&
                MatchOption("GoalRelight").DefaultValue && MatchOption("GoalRelight").Value &&
                MatchOption("GoalFlour").DefaultValue && MatchOption("GoalFlour").Value &&
                MatchOption("GoalNapkins").DefaultValue && MatchOption("GoalNapkins").Value &&
                MatchOption("FillRoles").DefaultValue && MatchOption("FillRoles").Value && MatchOption("FastPoison").Value &&
                !_advanced.Config.Items.ContainsKey(("Match", "SkillSlots")) &&
                !_advanced.Config.Items.ContainsKey(("Match", "GoalLockSeconds")) &&
                !_advanced.Config.Items.ContainsKey(("Match", "ScaleRitualUses")),
                "both master switches, roles for all, goal lock, relight, flour and napkins default on while retired keys stay unbound");
            Require(_advanced.Config.Items.Count == AdvancedKeys && RetiredTasks.All(key =>
                !_advanced.Config.Items.ContainsKey(("Match", key)) &&
                _advanced.Config.Saved.ContainsKey(("Match", key)) == legacy) &&
                !_advanced.Config.Items.ContainsKey(("Skills", "WispFullTenths")) &&
                _advanced.Config.Saved.ContainsKey(("Skills", "WispFullTenths")) == legacy &&
                !_advanced.Config.Items.ContainsKey(("scarecrow", "watch")) &&
                _advanced.Config.Saved.ContainsKey(("scarecrow", "watch")) == legacy,
                "Advanced binds only current settings and leaves retired entries untouched");
            Require(_advanced.Config.Items.Keys.Count(key => key.Section == "Tarot") == 15 &&
                Cards.All(card => Chance(card).DefaultValue == -1 && Chance(card).Value == -1),
                "each card binds exactly one automatic percentage outside the skill frame");
        }
        if (mask == 7)
            _config = Load("Config");

        // Every declared patch must land on a stand-in exactly once. A missing one means the game method was not found.
        var kinds = new[] { typeof(HarmonyPrefix), typeof(HarmonyPostfix), typeof(HarmonyTranspiler), typeof(HarmonyFinalizer) };
        var declared = new[] { _api, _config, _qol, _advanced }.Where(plugin => plugin != null)
            .SelectMany(plugin => plugin.GetType().Assembly.GetTypes())
            .SelectMany(type => type.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            .Where(method => kinds.Any(kind => method.IsDefined(kind, false))).ToArray();
        var registrations = Harmony.GetAllPatchedMethods()
            .Where(m => m.DeclaringType.Assembly == typeof(GameManager).Assembly)
            .Select(Harmony.GetPatchInfo)
            .SelectMany(p => p.Prefixes.Concat(p.Postfixes).Concat(p.Transpilers).Concat(p.Finalizers)).ToArray();
        int apiHooks = registrations.Count(p => p.owner == RatLab.API.Panel.Id);
        var missed = declared.Where(method => registrations.Count(p => p.PatchMethod == method) != 1).Select(method => $"{method.DeclaringType.Name}.{method.Name}");
        Require(apiHooks > 0 && registrations.Length == declared.Length && !missed.Any(),
            $"{registrations.Length} registered patches for {declared.Length} declared, {apiHooks} from the API, wrong: {string.Join(", ", missed)}");
        if (_advanced != null)
        {
            Require((ushort)TaskFeatures.Cables == 1 && (ushort)TaskFeatures.Bottle == 2 && (ushort)TaskFeatures.Notes == 4 &&
                (ushort)TaskFeatures.Phone == 8 && (ushort)TaskFeatures.CageCheck == 16 &&
                (ushort)TaskFeatures.FastPoison == 32 && (ushort)TaskFeatures.PoisonTraps == 64 &&
                (ushort)TaskFeatures.TaskKick == 128 && (ushort)TaskFeatures.Paper == 256 && (ushort)TaskFeatures.All == 511 &&
                (int)Phase.Tasks == 2,
                "feature flags and match phases keep their codes");
            Require(FrameBytes == 310 && TaskFrameBytes == 35 &&
                At<Frame>(nameof(Frame.Features)) + sizeof(ushort) == At<Frame>(nameof(Frame.Duel)) &&
                At<TaskFrame>(nameof(TaskFrame.Features)) + sizeof(ushort) == TaskFrameBytes,
                "both wire formats carry the full feature mask before the duel or end of frame");
            Require(Enum.GetValues(typeof(TarotCard)).Cast<TarotCard>().SequenceEqual(new[]
            {
                TarotCard.None, TarotCard.Sun, TarotCard.Moon, TarotCard.WheelUp, TarotCard.WheelDown,
                TarotCard.Tower, TarotCard.HangedMan, TarotCard.Fool, TarotCard.Lovers, TarotCard.Death,
                TarotCard.Devil, TarotCard.World, TarotCard.Magician, TarotCard.Star, TarotCard.Hierophant, TarotCard.Angel
            }) && (byte)TarotRules.Last == 15, "all fifteen card codes preserve their wire order");
            Require((byte)DuelPhase.None == 0 && (byte)DuelPhase.Active == 1 && (byte)DuelPhase.Won == 2 &&
                (byte)DuelPhase.Lost == 3 && (byte)DuelPhase.Cancelled == 4 && (byte)DuelPhase.Hit == 5,
                "duel phases keep their codes");
            Require((int)OvenProgress.Done == 4 && TaskProgress.Valid(9) &&
                Enumerable.Range(5, 4).All(n => !TaskProgress.Valid(n) && TaskProgress.Valid(n << 8)),
                "the four reserved oven codes stay invalid as ovens and valid as independent toilet counts");
            Require(TaskProgress.PerToilet == 4 && TaskProgress.ToiletsDone == 25 &&
                TaskProgress.ToiletCode(0, 0) == 1 && TaskProgress.ToiletCode(4, 4) == 25,
                "the multiplayer progress byte tracks four papers independently in each toilet");
            int packed = TaskProgress.Pack(9, 25, 90, MeteredPour.Complete);
            Require(packed == (9 | 25 << 8 | 90 << 16 | 117 << 24) &&
                TaskProgress.Pour(packed) == 117 && TaskProgress.Valid(packed) && !TaskProgress.Valid(118 << 24),
                "the high progress byte accepts a completed pour without changing ovens, toilets or doors");
            foreach (int step in Enumerable.Range(0, 11))
            {
                int relit = TaskProgress.Pack(9, 25, 90, MeteredPour.Complete, step);
                int match = TaskProgress.PackMatch(9, 25, 15, 0, 20, step);
                Require(relit == (packed | step << 4) && TaskProgress.Valid(relit) && TaskProgress.Ovens(relit) == 9 &&
                    TaskProgress.Relight(relit) == step && TaskProgress.ValidMatch(match) && TaskProgress.Relight(match) == step &&
                    TaskProgress.Ovens(match) == 9 && TaskProgress.Toilets(match) == 25 && TaskProgress.Flour(match) == 15 &&
                    TaskProgress.Paper(match) == 20, $"relight step {step} shares the first byte in both layouts");
            }
            Require(!TaskProgress.Valid(packed | 11 << 4) && !TaskProgress.ValidMatch(11 << 4),
                "a sixth relight after five blows cannot fit either progress layout");
            int live = TaskProgress.PackMatch(9, 25, 15, 6, 20);
            Require(live == (9 | 25 << 8 | 15 << 16 | 6 << 20 | 20 << 24) && TaskProgress.ValidMatch(live) &&
                TaskProgress.Flour(live) == 15 && TaskProgress.Napkins(live) == 6 && TaskProgress.Paper(live) == 20 &&
                !TaskProgress.ValidMatch(7 << 20) && !TaskProgress.ValidMatch(live | 1 << 4) && !TaskProgress.ValidMatch(packed),
                "live progress packs distinct sacks, napkins and towels while keeping the retired layout isolated");
            Require((byte)Message.Kitchen == 24 && Size<KitchenRequest>() == 30,
                "the kitchen request carries an action, an actor, a target and the held item");
            Require((int)CloakPhase.None == 0 && (int)CloakPhase.Entering == 1 && (int)CloakPhase.Hidden == 2 &&
                (int)CloakPhase.Leaving == 3, "cloak transition codes remain stable");
            Require((int)Cue.None == 0 && (int)Cue.Windup == 1 && (int)Cue.Heard == 2 && (int)Cue.Miss == 3 &&
                (int)Cue.Detected == 4 && (int)Cue.Quiet == 5 && (int)Cue.FollowWindup == 6 && (int)Cue.Rooted == 7 &&
                (int)Cue.Watched == 8 && (int)Cue.MoleDown == 9 && (int)Cue.Listening == 10,
                "the listening window adds one cue and preserves all previous codes");
            Require((int)Job.Puppeteer == 10 && (int)Job.Mole == 11 && (int)Job.Wildcard == 12 &&
                (int)Job.Wisp == 13 && (int)Job.Tarot == 14 &&
                Enum.GetValues(typeof(Job)).Length == 15 && JobDraw.Roles.Count() == 11 &&
                (int)ChefStyle.Listen == 0 && (int)ChefStyle.Scarecrow == 1 && (int)ChefStyle.Cloak == 2 &&
                (int)ChefStyle.Shepherd == 3 && (int)ChefStyle.Hunter == 4 && (int)ChefStyle.None == 5 &&
                (int)ChefStyle.Gunslinger == 6 && (int)ChefStyle.Exile == 7 &&
                (int)ChefStyle.Gambler == 8 && Enum.GetValues(typeof(ChefStyle)).Length == 9 && JobDraw.Styles.SequenceEqual(new[]
                {
                    ChefStyle.Listen, ChefStyle.Scarecrow, ChefStyle.Cloak, ChefStyle.Shepherd, ChefStyle.Hunter,
                    ChefStyle.Gunslinger, ChefStyle.Exile, ChefStyle.Gambler
                }) &&
                (int)Phase.Off == 0 && (int)Phase.Match == 1 &&
                (int)EffectKind.Rat == 1 && (int)EffectKind.Scarecrow == 2 &&
                (int)EffectKind.Swapped == 3 && (int)EffectKind.Swapping == 4 && (int)EffectKind.NoSwap == 5 &&
                (int)EffectKind.ThunderDrop == 6 && !Enum.IsDefined(typeof(EffectKind), 7) && (int)EffectKind.Echo == 8 &&
                (int)EffectKind.RecallStart == 9 &&
                (int)EffectKind.RecallLand == 10 && (int)EffectKind.RecallBlocked == 11 &&
                (int)EffectKind.Tug == 12 && (int)EffectKind.Trap == 13 && (int)EffectKind.Alert == 14 &&
                (int)EffectKind.ChefChoice == 15 && (int)EffectKind.ShepherdJump == 16 && (int)EffectKind.MoleMark == 17 &&
                (int)EffectKind.PoisonAlarm == 18 && (int)EffectKind.Patrol == 19 && (int)EffectKind.ExileFailed == 20 &&
                (int)EffectKind.NoCageSite == 21 && (int)EffectKind.ExileReturned == 22 &&
                (int)EffectKind.Bowl == 23 && (int)EffectKind.SnarePrompt == 24 && (int)EffectKind.WardenEnd == 25 &&
                (int)EffectKind.WardenHold == 26 && (int)EffectKind.Away == 27 && (int)EffectKind.ExileRing == 28 &&
                (int)EffectKind.FighterStun == 29 && (int)EffectKind.ExileFine == 30 &&
                (int)EffectKind.DuelWarning == 31 && (int)EffectKind.GambleRing == 32 &&
                (int)EffectKind.LuckyEscape == 33 && (int)EffectKind.LuckySlip == 34 &&
                Enum.GetValues(typeof(EffectKind)).Length == 33,
                "the two lucky escapes follow the existing effect codes without renumbering them");
        }
        SeatPlayers(4, 4);
        CheckPanelAccess(_config != null && (_qol != null || _advanced != null));
    }

    private static void SeatPlayers(ulong ratCount, ulong chefId)
    {
        foreach (ulong id in Net.ConnectedClientsIds.Where(id => id > ratCount).ToArray())
            Net.Disconnect(id);
        Game.Ghosts.Clear();
        Game.RatControllers.Clear();
        Game.ChefControllers.Clear();
        for (ulong id = 0; id <= ratCount; id++)
        {
            if (!Net.ConnectedClients.ContainsKey(id))
                Net.ConnectedClients.Add(id, new object());
            if (id != chefId)
                Game.RatControllers.Add(new RatController(id));
        }
        Game.ChefControllers.Add(new ChefController
        {
            OwnerClientId = chefId,
            NetworkObjectId = chefId == 0 ? 500UL : 200UL,
            IsOwner = chefId == Net.LocalClientId,
            ControllingClientIdVar = new(chefId)
        });
        // The host finds the player a press selected through the list of spawned objects.
        var spawned = Net.SpawnManager.SpawnedObjects;
        foreach (var player in Game.RatControllers.Cast<PlayerController>().Concat(Game.ChefControllers))
            spawned[player.NetworkObjectId] = player.NetworkObject;
    }

    private static void PressF8()
    {
        InputController.instance.f8 = true;
        Draw();
        InputController.instance.f8 = false;
    }

    private static void CheckPanelAccess(bool hasOptions)
    {
        var canvas = GameCanvas.instance;
        PressF8();
        Require(canvas.CurrentScreen is StartScreen && UiProbe.Visible == hasOptions && !UiProbe.Expanded,
            "title screen offers folded rules when settings are available");
        Require(Draw("panel") == hasOptions && UiProbe.Expanded == hasOptions, "title controls follow installed options");
        if (hasOptions)
            CheckTabs(lobby: false);

        var steam = SteamNetworkManager.instance;
        steam.StartHost(10);
        Require(steam.accepted == (_qol != null ? 16 : 10), "initial max");
        Game.CurrentGameState.Value = GameState.InLobby;
        canvas.SetScreen<GameScreen>();
        CheckGuestPanel();
        canvas.SetScreen<LobbySettingsScreen>();
        Draw();
        bool menu = _config != null;
        Require(UiProbe.Visible == menu && !UiProbe.Expanded && UiProbe.Toggles.Count == 0 && !RatLab.API.Panel.ReadOnly,
            "a host returning from guest mode opens the editable lobby menu folded");
        canvas.SetScreen<GameScreen>();
        Draw();
        Require(!UiProbe.Visible && UiProbe.LobbyNote == menu, "a host with Config gets the lobby shortcut");
        canvas.TransitionScreen.InTransition = true;
        PressF8();
        Require(canvas.CurrentScreen is GameScreen, "F8 respects an active screen transition");
        canvas.TransitionScreen.InTransition = false;
        PressF8();
        if (!menu)
        {
            if (_advanced != null)
            {
                MatchOption("PoisonAlarm").Value = true;
                MatchOption("FastPoison").Value = true;
                MatchOption("GoalLock").Value = true;
            }
            Require(canvas.CurrentScreen is GameScreen && !UiProbe.Visible && !RatLab.API.Panel.OpenSettings(),
                "no shortcut without a settings menu");
            return;
        }
        Require(canvas.CurrentScreen is LobbySettingsScreen && UiProbe.Visible && UiProbe.Expanded && !UiProbe.LobbyNote,
            "F8 opens expanded host rules");
        CheckTabs(lobby: true);
        PressF8();
        Require(canvas.CurrentScreen is GameScreen && !UiProbe.Visible && !UiProbe.Expanded, "F8 closes host rules");
        Require(Draw("lobby note") && canvas.CurrentScreen is LobbySettingsScreen && !UiProbe.Visible,
            "the room shortcut opens host settings during the draw callback");
        Draw();
        Require(UiProbe.Visible && UiProbe.Expanded, "the shortcut still expands rules on the next frame");
    }

    private static void Tick(float seconds)
    {
        Time.time = seconds;
        Time.frameCount++;
        Invoke(_advanced, "Update");
    }

    private static bool Draw(string click = null)
    {
        UiProbe.LocalFrame = null;
        UiProbe.Click = click;
        Invoke(_api, "LateUpdate");
        Invoke(_advanced, "LateUpdate");
        bool pressed = click != null && UiProbe.Click == null;
        UiProbe.Click = null;
        return pressed;
    }

    private static byte[][] StatePackets(int start, bool roles)
    {
        var packets = Bus.Sent.Skip(start).Where(m => m.Channel != TestProtocol.Lobby &&
            (!roles || IsState(m.Bytes))).ToArray();
        int size = roles ? FrameBytes : TaskFrameBytes;
        Require(packets.Length > 0 && packets.All(m => m.Channel == TestProtocol.Channel &&
            m.Bytes.Length == size && m.Delivery == NetworkDelivery.ReliableSequenced),
            $"every state packet on the gameplay channel uses the expected {size}-byte layout");
        return packets.Select(m => m.Bytes).ToArray();
    }

    private static Frame Last(ulong id)
    {
        if (id != Net.LocalClientId)
            return DecodeSnapshot(Bus.Sent.Last(m => m.Id == id && m.Channel == TestProtocol.Channel && IsState(m.Bytes)).Bytes);
        Draw();
        return Decode<Frame>(UiProbe.LocalFrame ?? throw new InvalidOperationException("No local match frame."));
    }
    private static Frame Last(PlayerController actor) => Last(actor.OwnerClientId);

    private static byte[] Snapshot(PlayerController player) =>
        Bus.Sent.Last(m => m.Id == player.OwnerClientId && m.Channel == TestProtocol.Channel &&
            IsState(m.Bytes)).Bytes;

    private static void DropAsGuest(PickUpInteractable item, PlayerController actor)
    {
        item.Drop(actor);
        Require(item.Sends == 1 && item.Drops == 0 && actor.HeldObject == item && item.HeldBy == actor,
            "a guest drop only sends the request until the host replicates the release");
        item.HeldByVar.Value = default;
        actor.HeldObject = null;
        item.OwnerClientId = NetworkManager.ServerClientId;
        item.IsOwner = false;
    }

    private static PickUpInteractable CarryForMove(RatController rat, ulong id, bool sign = false)
    {
        PickUpInteractable item = sign ? new StealInteractable { GameGoal = GameGoal.StealReservedSign } : new();
        item.NetworkObjectId = id;
        item.holdOffset = new Vector3(.25f, .12f);
        item.transform.position = rat.CharacterController.transform.position + item.holdOffset;
        item.PickupServerRpc(new(rat), rat.OwnerClientId);
        item.Update();
        Require(item.Pickups == 1 && item.HeldBy == rat && rat.HeldObject == item && item.OwnerClientId == rat.OwnerClientId,
            "the native pickup gave the rat both the item and its network ownership");
        return item;
    }

    private static void RequireLeftBehind(PickUpInteractable item, RatController rat, Vector3 origin)
    {
        Require(item.IsSpawned && item.IsOwner && item.OwnerClientId == NetworkManager.ServerClientId &&
            item.HeldByVar.Value.Equals(default) && rat.HeldObjectVar.Value.Equals(default) && item.LastHeldBy == rat &&
            item.Drops == 1 && item.Alignments == 0 && item.DroppedFrom == origin && item.transform.position == origin + item.holdOffset,
            $"item {item.NetworkObjectId} was released once at departure and never aligned to the arrival");
    }

    // One CLR has one Session. Finish the host assertions first, then connect a fresh recipient
    // and replay that player's actual server packet. Restoring Net does not reopen the host round.
    private static void AsGuest(PlayerController player, Action<CustomMessagingManager> replay,
        byte[] snapshot = null, Action<CustomMessagingManager> beforeFrame = null)
    {
        snapshot ??= Snapshot(player);
        var guest = new NetworkManager { LocalClientId = player.OwnerClientId };
        var messages = guest.CustomMessagingManager;
        DeliverNumbers(messages);
        NetworkManager.Singleton = guest;
        foreach (var actor in Game.AllPlayerControllers)
            actor.IsOwner = actor.OwnerClientId == guest.LocalClientId;
        Tick(Time.time);
        Draw();
        Require(!RatLab.API.Round.Active && Bus.Handler == null && messages.Handler != null && UiProbe.Hud == null &&
            Net.DisconnectSubscribers == 0 && guest.DisconnectSubscribers == 1 && Game.CurrentGameState.Subscribers == 0,
            "a new guest connection receives no state or handlers from the previous world");
        beforeFrame?.Invoke(messages);
        messages.Inject(NetworkManager.ServerClientId, snapshot);
        Draw();
        Require(UiProbe.LocalFrame != null && Decode<Frame>(UiProbe.LocalFrame).Actor == player.NetworkObjectId &&
            messages.Sent.Count == 0 && Game.CurrentGameState.Subscribers == 1,
            "the first server frame opens one guest session without a reply");
        // Separate the opening request from the unrelated action under test in replay.
        if (player is ChefController chef && !chef.IsBotVar.Value && chef.CanControlCharacter() &&
            DecodeSnapshot(snapshot).Style != ChefStyle.None)
        {
            Tick(Time.time);
            var ready = messages.Sent.Single();
            Require(ready.Channel == TestProtocol.Channel && ready.Id == NetworkManager.ServerClientId &&
                ready.Bytes.SequenceEqual(Command(4)),
                "a playable guest chef asks only the server for the opening offer on the first input tick");
            messages.Sent.RemoveAt(0);
        }
        replay(messages);
        NetworkManager.Singleton = Net;
        foreach (var actor in Game.AllPlayerControllers)
            actor.IsOwner = actor.OwnerClientId == Net.LocalClientId;
        Tick(Time.time);
        Draw();
        bool lobby = Game.CurrentGameState.Value == GameState.InLobby;
        Require(!RatLab.API.Round.Active && messages.Handler == null && !messages.Registered(TestProtocol.Lobby) &&
            guest.DisconnectSubscribers == 0 && Bus.Handler != null && Bus.Registered(TestProtocol.Lobby) == lobby &&
            Net.DisconnectSubscribers == (lobby ? 2 : 1) && Game.CurrentGameState.Subscribers == (lobby ? 1 : 0) && UiProbe.Hud == null,
            "returning to the old manager closes the guest session and cannot resume a retired host round");
    }

    private static byte[] CheckWindow(int start, EffectKind kind, ulong actor, double until)
    {
        var casts = Effects(start, kind).Where(m => m.Cast.Actor == actor).ToArray();
        Require(casts.Select(m => m.Id).OrderBy(id => id).SequenceEqual(Net.ConnectedClientsIds
            .Where(id => id != Net.LocalClientId).OrderBy(id => id)) && casts.All(m => m.Cast.Start == until),
            $"every client receives exactly one {kind} deadline for object {actor}");
        return casts.Single(message => message.Id == 4).Bytes;
    }

    private static void CheckCast(int start, EffectKind kind, PlayerController actor, float yaw = 0)
    {
        var casts = Bus.Sent.Skip(start).Where(m => m.Channel == TestProtocol.Channel && Is<Cast>(m.Bytes)).ToArray();
        Require(casts.Select(m => m.Id).OrderBy(x => x).SequenceEqual(Net.ConnectedClientsIds
            .Where(id => id != Net.LocalClientId).OrderBy(x => x)), "one cast per remote, none looped to host");
        Require(casts.All(m =>
        {
            var cast = Decode<Cast>(m.Bytes);
            var point = actor is RatController rat ? rat.AllVisuals.position : actor.CharacterController.transform.position;
            return cast.Kind == kind && cast.Actor == actor.NetworkObjectId && cast.Start == Net.ServerTime.Time &&
                cast.Yaw == yaw && Almost(cast.X, point.x) && Almost(cast.Z, point.z) && cast.Y == (kind == EffectKind.Rat ? 0 : point.y);
        }), "every remote receives the same host cast");
        if (kind == EffectKind.Rat)
            CheckFormation((RatController)actor, Decode<Cast>(casts.First().Bytes));
    }

    private static void CheckFormation(RatController rat, Cast cast)
    {
        // Compare the local scene to a recipient's packet. A jump turns 35 degrees from the camera heading.
        Vector3 Forward(float yaw) => Quaternion.Euler(0, yaw, 0) * Vector3.forward;
        var anchors = UiProbe.DecoyAnchors;
        Require(anchors.Length == 5, "the caster and five decoys start on an open floor");
        var initial = anchors.Select(a => a.position).ToArray();
        var body = rat.AllVisuals;
        var origin = body.position;
        var facing = body.forward;
        var center = origin - Forward(cast.Yaw) * .30f;
        rat.IsGroundedOrClimbing = false;
        body.forward = Forward(cast.Yaw + 35);
        var jump = Vector3.up * .45f;
        body.position += body.forward + jump;
        Require(UiProbe.DecoyActive(cast.Start + .25), "jumping keeps the formation alive");
        for (int i = 0; i < anchors.Length; i++)
        {
            float heading = cast.Yaw + 60f * (i + 1);
            Require(initial[i] == center + Forward(heading) * .30f,
                $"decoy {i} starts at its own point around the caster");
            var anchor = anchors[i];
            // The real rat turns with the two odd routes. Both neighbours and the opposite rat mirror it.
            var expected = Forward(heading + (i % 2 == 0 ? -35 : 35));
            Require(anchor.forward == expected && anchor.position == initial[i] + expected + jump,
                $"decoy {i} turns in the alternating direction and rises with the jumping rat");
        }
        Physics.LandingObstacle = new Bounds { center = anchors[0].position, extents = new Vector3(.01f, .01f, .01f) };
        Require(UiProbe.DecoyActive(cast.Start + .5) && !anchors[0].gameObject.activeInHierarchy &&
            anchors.Skip(1).All(a => a.gameObject.activeInHierarchy), "one blocked decoy leaves the other four moving");
        Physics.LandingObstacle = null;
        rat.IsGroundedOrClimbing = true;
        body.position = origin;
        body.forward = facing;
        Require(UiProbe.DecoyActive(cast.Start + .75) && anchors[0].position != initial[0] &&
            anchors.Skip(1).All(a => Almost(a.position.y, origin.y)), "only the four surviving routes return to the ground");
    }

    private static void CheckOptions()
    {
        Require(!Harmony.GetAllPatchedMethods().Any(method =>
            method.DeclaringType == typeof(GameManager) && method.Name == "GetChefStartClientIds"),
            "chef selection belongs entirely to the game");
        Require(Game.SelectChefs().Single() == 4 && Game.SelectChefs().Single() == 4, "native random picks may repeat");
        Game.ChefClientIdVar.Value = 0;
        Require(Game.SelectChefs().Single() == 0, "a manual pick keeps the selected chef");
        Game.ChefClientIdVar.Value = GameManager.CHEF_RANDOM;
        if (_qol != null)
            Require(_qol.Config.Items.Keys.Single(item => item.Section == "Room").Key == "Players",
                "QoL only configures capacity in the room section");
        if (_config == null)
        {
            // Without a menu the gameplay plugins still honor their own BepInEx settings.
            Tick(0);
            Require(!Draw("panel") && Bus.Sent.All(packet => packet.Channel == TestProtocol.Lobby),
                "without Config only lobby status can travel before the match");
            if (_qol != null)
            {
                ((ConfigEntry<bool>)_qol.Config.Items[("Cage", "Rescue")]).Value = true;
                ((ConfigEntry<bool>)_qol.Config.Items[("Cage", "Sudoku")]).Value = true;
            }
            if (_advanced != null)
            {
                Require(MatchOption("Enabled").Value && MatchOption("Tasks").Value, "both systems start enabled without Config");
                MatchOption("Tasks").Value = false;
                Require(MatchOption("Enabled").Value, "disabling tasks leaves roles enabled without Config");
                MatchOption("Tasks").Value = true;
                Require(MatchOption("MoveEmptyCage").Value, "a new role preset permits cage movement without Config");
            }
            return;
        }
        if (_qol != null)
        {
            if (_advanced != null)
                CheckExtraModuleTab();
            OpenTab("match");
            Require(!Draw("厨师数+") && !UiProbe.Steps.ContainsKey("厨师数") && Game.SelectChefs().Single() == 4,
                "QoL retains the original single chef with no extra seats");
            Require(UiProbe.Steps.ContainsKey("总人数") && UiProbe.Toggles["逆风开笼"] && UiProbe.Toggles["数独开笼"] &&
                UiProbe.PageRows.IndexOf("总人数") < UiProbe.PageRows.IndexOf("逆风开笼") &&
                (_advanced != null || UiProbe.Steps.Count == 1 && UiProbe.Toggles.Count == 2),
                "the room module puts the seat limit and both default-on rescue switches on the Match tab");
            Game.GameModeVar.Value = GameMode.Coop;
            Draw();
            CheckTabs(lobby: true, coop: true);
            Require(Game.SelectChefs().Count == 1 && UiProbe.Steps.Count == 1 && UiProbe.Steps.ContainsKey("总人数") &&
                UiProbe.Toggles.Count == 0 && !Draw("逆风开笼") && !Draw("数独开笼"),
                "co-op retains a single chef and offers only room capacity");
            Game.GameModeVar.Value = GameMode.Versus;
            Draw();
        }
        if (_advanced != null)
        {
            var settings = new RatLab.API.TextTable(_advanced.GetType(), "settings");
            var enabled = MatchOption("Enabled");
            var tasks = MatchOption("Tasks");
            string match = BoardText["tab.match"], rats = BoardText["tab.rats"], chef = BoardText["tab.chef"];
            string reset = BoardText["board.reset-tab"], confirm = BoardText["board.confirm"];
            OpenTab("match");
            string[] own = { "职业对抗", "全员职业", "任务异化", "开笼时机判定", "笼内饥饿加速", "鼠夹与受伤", "鼠夹抹药", "毒饵警报", "快速下药" };
            Require(!UiProbe.Listing && UiProbe.PageRows.Where(UiProbe.Toggles.ContainsKey)
                    .Where(row => row is not ("逆风开笼" or "数独开笼")).SequenceEqual(own) &&
                UiProbe.Toggles["职业对抗"] && UiProbe.Toggles["任务异化"] && UiProbe.Toggles["全员职业"] &&
                UiProbe.Toggles["鼠夹与受伤"] && UiProbe.Toggles["开笼时机判定"] && !UiProbe.Toggles["毒饵警报"] &&
                !UiProbe.Toggles["快速下药"] && UiProbe.Toggles["鼠夹抹药"] && !UiProbe.Steps.ContainsKey("技能鼠上限") &&
                UiProbe.Steps["药夹毒发（秒）"] == 45 &&
                UiProbe.PageRows.IndexOf("鼠夹抹药") < UiProbe.PageRows.IndexOf("药夹毒发（秒）") &&
                UiProbe.PageRows.IndexOf("药夹毒发（秒）") < UiProbe.PageRows.IndexOf("毒饵警报") &&
                UiProbe.PageRows.Count(row => row == BoardText["group.cage"]) == 1 && UiProbe.PageRows.Contains(BoardText["group.harm"]),
                "the Match tab lays both masters, roles for all, one cage card and the injury rules on a single sheet");
            // CheckGuestPanel left three host edits behind: both poison aids off and goal lock off.
            Recount();
            string off = BoardText["value.off"], on = BoardText["value.on"];
            Require(UiProbe.Footer == BoardText.Format("board.changed", 3) && UiProbe.FooterPin &&
                UiProbe.ChangedTabs.SetEquals(new[] { match, BoardText["tab.tasks"] }) &&
                UiProbe.Pins.Count == 2 && UiProbe.Pins["毒饵警报"] == 1 && UiProbe.Pins["快速下药"] == 1 &&
                UiProbe.Changes.SequenceEqual(new[]
                {
                    BoardText.Format("board.was", "本局 · 受伤和下药 · 毒饵警报", off, on),
                    BoardText.Format("board.was", "本局 · 受伤和下药 · 快速下药", off, on),
                    BoardText.Format("board.was", "任务 · 任务锁定", off, on)
                }) && UiProbe.Buttons.Contains(BoardText["board.reset-all"]) && UiProbe.Buttons.Contains(reset),
                "the footer, the tab pins, the row pins and the note of changes agree on the three edits left by the earlier lobby");
            Require(Draw("职业对抗") && !enabled.Value && tasks.Value && Draw("任务异化") && !tasks.Value,
                "the host can disable both defaults before preparing the next role preset");
            OpenTab("rats");
            Require(Draw("傀儡师") && !JobSwitch(Job.Puppeteer).Value && !enabled.Value,
                "preparing role switches does not enable the module");
            OpenTab("match");
            Require(Draw("快速下药") && MatchOption("FastPoison").Value && !MatchOption("PoisonAlarm").Value &&
                !enabled.Value && !tasks.Value, "preparing quick poisoning leaves both modes and the bait alert off");
            Require(Draw("职业对抗") && enabled.Value && !tasks.Value && !Draw("厨师可搬空笼") &&
                !JobSwitch(Job.Puppeteer).Value, "enabling roles keeps prepared switches intact and leaves tasks off");
            Require(Draw("任务异化") && tasks.Value && enabled.Value, "enabling tasks keeps roles on");
            Require(Draw("鼠夹与受伤") && !MatchOption("Traps").Value && Draw("毒饵警报") && MatchOption("PoisonAlarm").Value &&
                Draw("开笼时机判定") && !MatchOption("CageCheck").Value, "traps and cage timing switch off while the bait alert returns");
            Recount();
            Require(Draw(reset) && !MatchOption("Traps").Value && !MatchOption("CageCheck").Value,
                "the first press on the tab reset changes nothing");
            Draw();
            Require(UiProbe.Buttons.Contains(confirm) && !UiProbe.Buttons.Contains(reset) && !MatchOption("Traps").Value,
                "the armed key asks for a second press");
            Require(Draw(confirm), "the second press confirms the tab reset");
            Draw();
            Require(MatchOption("Traps").Value && MatchOption("CageCheck").Value && MatchOption("PoisonAlarm").Value &&
                MatchOption("FastPoison").Value && enabled.Value && tasks.Value && !JobSwitch(Job.Puppeteer).Value &&
                !MatchOption("GoalLock").Value && !UiProbe.ChangedTabs.Contains(match) &&
                UiProbe.ChangedTabs.Contains(rats),
                "resetting the Match tab restores traps and cage timing and leaves the edits on the Rats and Tasks tabs alone");
            OpenTab("rats");
            Require(Draw("傀儡师") && JobSwitch(Job.Puppeteer).Value, "restore the prepared role");
            OpenTab("tasks");
            CheckTaskOrder();
            Require(!UiProbe.Listing && UiProbe.Toggles["随机任务点"] && UiProbe.Toggles["随机复活法阵"] &&
                UiProbe.Toggles["随机电话号码"] && UiProbe.Toggles["扩展任务池"] && !UiProbe.Toggles["任务锁定"] &&
                !UiProbe.Buttons.Contains("任务内容"), "the Tasks tab includes the phone with its own switch");
            Require(Draw("随机电话号码") && !MatchOption("RandomPhone").Value && MatchOption("ShuffleGoals").Value &&
                Draw("扩展任务池") && !UiProbe.Toggles["扩展任务池"], "the phone and the expanded pool switch off independently");
            ResetTab();
            Require(UiProbe.Toggles["随机电话号码"] && UiProbe.Toggles["扩展任务池"] && MatchOption("GoalRelight").Value &&
                MatchOption("GoalLock").Value && UiProbe.Footer == null && !UiProbe.FooterPin,
                "resetting the Tasks tab restores the phone, the expanded pool and task lock, which was the last edit");
            CheckGoalPage();
            Require(UiProbe.Toggles["警报器和接线盒"] && UiProbe.Toggles["咖啡机、电视、酒瓶和微波炉"] &&
                UiProbe.Toggles["保险箱和便利贴"], "all three curated site groups start enabled");
            Require(Draw("警报器和接线盒") && !MatchOption("ShuffleWalls").Value, "the wall group is independently selectable");
            Require(Draw("咖啡机、电视、酒瓶和微波炉") && !MatchOption("ShuffleEquipment").Value, "two linked groups can be fixed together");
            Draw();
            Require(!UiProbe.Toggles.ContainsKey("保险箱和便利贴") && MatchOption("ShuffleSafe").Value &&
                UiProbe.Notes.Contains(settings["map.safe-fixed"]), "the saved safe preference survives hiding it behind a note");
            ResetTab();
            Require(MatchOption("ShuffleWalls").Value && MatchOption("ShuffleEquipment").Value && MatchOption("ShuffleSafe").Value &&
                UiProbe.Toggles["保险箱和便利贴"], "the tab reset restores the site groups and shows the safe again");
            Require(!Draw("任务内容") && !Draw("咬线换位") && !Draw("酒瓶重量变化") &&
                !Draw("保险箱缺位提示") && !Draw("电脑题型混排"), "retired controls cannot edit the preset");
            Require(UiProbe.Toggles["任务锁定"] && UiProbe.Steps.Count == 0 &&
                !_advanced.Config.Items.ContainsKey(("Match", "GoalLockSeconds")),
                "goal locking defaults on without a manual duration stepper");
            Require(Draw("任务锁定") && !UiProbe.Toggles["任务锁定"] && !MatchOption("GoalLock").Value &&
                UiProbe.Pins["任务锁定"] == 1,
                "disabling goal locking flips the toggle and pins the default");
            ResetTab();
            Require(UiProbe.Toggles["任务锁定"] && MatchOption("GoalLock").Value && UiProbe.Pins.Count == 0,
                "the tab reset restores goal locking to default on");
            Draw("panel");
            Require(!UiProbe.Expanded && UiProbe.Tabs.Count == 0, "the folded board draws no tabs");
            Draw("panel");
            Require(UiProbe.Expanded && UiProbe.Tab == BoardText["tab.tasks"], "unfolding returns to the tab that was open");
            CheckTabs(lobby: true);
            OpenTab("chef");
            var styles = RolePages(rats: false).Select(style => style.Page).ToArray();
            string common = settings["page.common"];
            Require(UiProbe.Listing && UiProbe.Items.SequenceEqual(new[] { common }.Concat(styles)) && styles.Length == 8 &&
                styles.All(style => UiProbe.Toggles[style]) && !UiProbe.Toggles.ContainsKey(common) && UiProbe.Pane == common,
                "the Chef tab lists the shared utilities, opened first, and then all eight enabled styles");
            Require(Draw("枪手") && !UiProbe.Toggles["枪手"] && UiProbe.Toggles["放逐者"] && Draw("放逐者") &&
                !UiProbe.Toggles["放逐者"] && Draw("赌徒") && !StyleOption(ChefStyle.Gambler).Value,
                "three styles switch off on the list one at a time");
            Recount();
            Require(UiProbe.Marks.Count == 3 && new[] { "枪手", "放逐者", "赌徒" }.All(style => UiProbe.Marks[style] == "Changed") &&
                UiProbe.ChangedTabs.SetEquals(new[] { chef }) && UiProbe.Footer == BoardText.Format("board.changed", 3),
                "the list marks exactly the three changed styles and the footer counts them");
            ResetTab();
            Require(styles.All(style => UiProbe.Toggles[style]) && UiProbe.Marks.Count == 0 && UiProbe.Footer == null,
                "resetting the Chef tab restores all eight styles and clears the marks");
            var board = new RatLab.API.TextTable(_config.GetType(), "config");
            string allOn = board["board.all-on"], allOff = board["board.all-off"];
            Require(UiProbe.Buttons.Contains(allOn) && UiProbe.Buttons.Contains(allOff) && Draw(allOff),
                "a list with several switches offers the two bulk keys");
            Draw();
            Require(styles.All(style => !UiProbe.Toggles[style]) && UiProbe.Toggles["大房抱鼠加速"] &&
                UiProbe.Toggles["厨师可搬空笼"], "all-off flips the eight switches on the list and none of the rows in the details");
            Require(Draw(allOn), "all-on is offered while every style is off");
            Draw();
            Require(styles.All(style => UiProbe.Toggles[style]), "all-on brings the eight styles back");
            CheckSentryOptions();
            Require(Draw("牧羊人") && !UiProbe.Toggles["牧羊人"] && UiProbe.Toggles["追猎者"] &&
                Draw("追猎者") && !UiProbe.Toggles["追猎者"] && !UiProbe.Toggles["牧羊人"],
                "shepherd and hunter have independent switches");
            ResetTab();
            Require(UiProbe.Toggles["牧羊人"] && UiProbe.Toggles["追猎者"], "shepherd and hunter reset together with their tab");
            Pick(common);
            Require(UiProbe.Toggles["大房抱鼠加速"] && UiProbe.Toggles["厨师可搬空笼"] &&
                !UiProbe.Toggles.ContainsKey("屏息") && !UiProbe.Toggles.ContainsKey("笼内饥饿加速") &&
                UiProbe.PageRows.Contains(settings["page.cooldowns"]) &&
                UiProbe.Steps.Count == 2 && Draw("厨师可搬空笼") && !MatchOption("MoveEmptyCage").Value &&
                Draw("厨师可搬空笼") && MatchOption("MoveEmptyCage").Value,
                "a new role room enables moving an empty cage and the host can disable and restore it");
            OpenTab("rats");
            var jobs = RolePages(rats: true).Select(job => job.Page).ToArray();
            Require(UiProbe.Items.SequenceEqual(jobs) && jobs.Length == 11 && UiProbe.Toggles.Count == 11 &&
                UiProbe.Toggles["傀儡师"] && UiProbe.Toggles["格斗家"] && UiProbe.Toggles["幽影"] && UiProbe.Toggles["塔罗师"] &&
                UiProbe.Toggles.Values.All(on => on), "all eleven rat switches include Tarot by default");
            Pick("萨满");
            Game.GameModeVar.Value = GameMode.Coop;
            Require(!Draw("落雷冷却（秒）+") && !Draw("萨满") && !UiProbe.Tabs.Contains(rats) &&
                Skill("shaman.cooldown").Value == 90, "co-op cannot edit a stale versus detail or list");
            Game.GameModeVar.Value = GameMode.Versus;
            Draw();
            CheckTabs(lobby: true);
        }
        if (_qol != null)
        {
            OpenTab("match");
            Require(Draw("逆风开笼") && Draw("数独开笼") && !UiProbe.Toggles["逆风开笼"] && !UiProbe.Toggles["数独开笼"] &&
                Draw("逆风开笼") && Draw("数独开笼") && UiProbe.Toggles["逆风开笼"] && UiProbe.Toggles["数独开笼"],
                "both rescue switches remain editable on the Match tab");
        }
    }

    private static RatLab.API.TextTable _boardText;
    private static RatLab.API.TextTable BoardText => _boardText ??= new(typeof(RatLab.API.Panel), "api");

    // The board has tabs across the top, then either a sheet of cards or a list with the details of one entry,
    // and a footer. Which tabs appear depends on the loaded modules and on the mode.
    private static void CheckTabs(bool lobby, bool coop = false)
    {
        bool roles = _advanced != null && !coop;
        var expected = new System.Collections.Generic.List<string>();
        if (_qol != null || roles)
            expected.Add("match");
        if (roles)
            expected.AddRange(new[] { "rats", "chef", "tasks" });
        if (lobby)
            expected.Add("players");
        Require(UiProbe.Tabs.SequenceEqual(expected.Select(key => BoardText["tab." + key])),
            $"tabs for lobby={lobby}, coop={coop}: expected {string.Join("/", expected)}, found {string.Join("/", UiProbe.Tabs)}");
    }

    private static void CheckExtraModuleTab()
    {
        // The standard eight combinations omit the Rooms assembly. Exercise how a
        // third versus-only module is registered and filtered without loading a map.
        string more = BoardText["tab.more"];
        using (RatLab.API.Panel.RegisterOptions("test.rooms", "地图与房间", panel => panel.Note("map settings")))
        {
            Draw();
            Require(UiProbe.Tabs.Last() == more && UiProbe.Tabs.Count(tab => tab == more) == 1,
                "a module that names no tab is filed under More, after the players");
            OpenTab("more");
            Require(UiProbe.Listing && UiProbe.Items.SequenceEqual(new[] { "地图与房间" }) && UiProbe.Pane == "地图与房间" &&
                UiProbe.PageRows.SequenceEqual(new[] { "map settings" }) && UiProbe.Steps.Count == 0 && UiProbe.Toggles.Count == 0,
                "the optional settings callback is isolated from the other modules");
            Game.GameModeVar.Value = GameMode.Coop;
            Draw();
            CheckTabs(lobby: true, coop: true);
            Require(!UiProbe.Notes.Contains("map settings"), "co-op closes the optional versus page");
            Game.GameModeVar.Value = GameMode.Versus;
            Draw();
            Require(UiProbe.Tabs.Contains(more), "returning to versus keeps the module registered");
        }
        Draw();
        CheckTabs(lobby: true);
    }

    // A pressed tab is drawn in the same frame. Keys are match, rats, chef, tasks, maps, players and more.
    private static void OpenTab(string key)
    {
        string title = BoardText["tab." + key];
        Require(Draw("tab:" + title) && UiProbe.Tab == title, $"the {title} tab opens in the frame it is pressed");
    }

    // The details of a list entry follow one frame after its name is pressed.
    private static void Pick(string title)
    {
        Require(Draw(title + " ›"), $"{title} is on the list of {UiProbe.Tab}");
        Draw();
        Require(UiProbe.Pane == title, $"{title} shows its details on the next frame, found {UiProbe.Pane}");
    }

    // Tab pins, list marks, the footer and the reset keys follow a recount that the board runs four times a second
    // on a clock that never runs backwards. Scenarios revisit earlier times, so ask for the recount directly.
    private static void Recount()
    {
        typeof(RatLab.API.Panel).GetField("_nextAudit", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(_api, 0f);
        Draw();
    }

    // A changed list entry returns to its defaults with one press. The board sweeps at the start of the next frame.
    private static void ResetEntry()
    {
        Recount();
        Require(Draw(BoardText["board.reset"]), $"the changed entry {UiProbe.Pane} offers its own reset");
        Draw();
    }

    // The keys that erase a whole tab or everything ask for a second press.
    private static void ResetTab() => ConfirmReset(BoardText["board.reset-tab"]);

    private static void ResetAll()
    {
        OpenTab("match");
        ConfirmReset(BoardText["board.reset-all"]);
    }

    private static void ConfirmReset(string key)
    {
        Recount();
        Require(Draw(key) && Draw(BoardText["board.confirm"]), $"{key} on {UiProbe.Tab} takes effect on the second press");
        Draw();
    }

    private static void EnterLobby(float seconds = 0)
    {
        int sent = Bus.Sent.Count;
        Game.CurrentGameState.Value = GameState.InLobby;
        GameCanvas.instance.CurrentScreen = new LobbySettingsScreen();
        Tick(seconds);
        if (_advanced == null)
            return;
        Draw();
        if (_config != null && !UiProbe.Expanded)
            Draw("panel");
        Require(Bus.Sent.Skip(sent).All(packet => packet.Channel == TestProtocol.Lobby) && UiProbe.Hud == null,
            "lobby synchronization cannot start the gameplay channel or draw an in-match HUD");
    }

    private static void AssignDrill(Job[] rats, params ChefStyle[] chefs) =>
        UiProbe.AssignDrill(Array.ConvertAll(rats, job => (int)job), Array.ConvertAll(chefs, style => (int)style));

    private static void StartRound(float time, Job[] drill = null, params ChefStyle[] chefs)
    {
        // Ordinary gameplay scenarios use a matched lobby. Admission tests stage the reports themselves.
        if (_advanced != null)
        {
            if (!Bus.Registered(TestProtocol.Lobby))
                EnterLobby(Time.time);
            SendMatchReports(RatLab.API.Panel.Version);
        }
        StartSession(time, Phase.Match, drill, chefs);
    }

    private static void StartSession(float time, Phase phase, Job[] drill = null, params ChefStyle[] chefs)
    {
        int sent = Bus.Sent.Count;
        // The host only reads the numbers of enabled roles, so a drilled role is on while the round opens.
        var off = drill == null ? Array.Empty<RatLab.API.Role>() : drill.Select(job => job.ToString())
            .Concat(chefs.Select(style => style.ToString())).Select(Registered).Where(role => role?.Enabled?.Value == false).Distinct().ToArray();
        foreach (var role in off)
            role.Enabled.Value = true;
        Game.StartRound();
        GameCanvas.instance.CurrentScreen = new GameScreen();
        if (_advanced != null && drill != null)
            AssignDrill(drill, chefs);
        Tick(time);
        foreach (var role in off)
            role.Enabled.Value = false;
        if (_advanced == null)
            return;
        var packets = StatePackets(sent, phase == Phase.Match);
        Require(Bus.Registered(TestProtocol.Channel) && TestProtocol.PreviousChannel == "ratlab.advanced.v53" &&
            !Bus.Registered("ratlab.advanced.v52") && !Bus.Registered(TestProtocol.PreviousChannel) &&
            !Bus.Registered(OtherPatchChannel), "the host registers the full release channel and no legacy or other patch handler");
        _epoch = BitConverter.ToUInt32(packets[0], 0);
        Require(_epoch != 0 && packets.All(packet => DecodeSnapshot(packet).Phase == phase),
            $"every opening snapshot carries the host's nonzero epoch and {phase} mode");
    }

    // Do not replace a missing or wrong report. Verify the actual host opening and the first two draws.
    private static void StartRejectedRound(float time, string reason = null)
    {
        int sent = Bus.Sent.Count, notices = UiProbe.ToastCount;
        Game.StartRound();
        GameCanvas.instance.SetScreen<GameScreen>();
        Tick(time);
        Draw();
        string message = UiProbe.Toast?.MessageText.text;
        var text = new RatLab.API.TextTable(_advanced.GetType(), "settings");
        Require(Bus.Sent.Count == sent && UiProbe.Hud == null && UiProbe.LocalFrame == null &&
            UiProbe.ToastCount == notices + 1 && message != null &&
            (reason == null ? message.StartsWith(text.Format("match.incompatible", ""), StringComparison.Ordinal) :
                message == text.Format("match.incompatible", reason)),
            $"an incompatible opening has no role or task traffic and shows one local notice, got {message}");
        Draw();
        Require(UiProbe.ToastCount == notices + 1 && Bus.Sent.Count == sent && UiProbe.LocalFrame == null,
            "drawing the vanilla world again cannot resend a warning or resume the previous session");
    }

    private static void CheckCapacity()
    {
        OpenTab("match");
        Lobby.SeatLimit = 16;
        Draw("总人数-");
        Require(Lobby.SeatLimit == 15, "shrink");
        Lobby.SeatLimit = 5;
        Draw("总人数-");
        Require(Lobby.SeatLimit == 5, "do not go below attendance");
    }

    private static void CheckCageTiming()
    {
        var enabled = MatchOption("CageCheck");
        var tasks = MatchOption("Tasks");
        var cage = Game.RatCage;
        var door = cage.CageDoorInteractable;
        var saved = (enabled.Value, tasks.Value, cage.transform.position, door.NetworkObjectId, door.IsOpenVar.Value);
        try
        {
            SeatPlayers(3, 3);
            tasks.Value = false;
            enabled.Value = true;
            ReportTaskVersions(RatLab.API.Panel.Version);
            StartSession(Time.time + 1, Phase.Match);
            Require(Last(Runner).Features == RoleSwitches && enabled.DefaultValue,
                "a matched role room starts cage timing independently of task variants");
            cage.transform.position = new Vector3(50, 0, 2);
            door.NetworkObjectId = 5010;
            door.IsOpenVar.Value = false;
            Scout.caged = true;
            Runner.CurrentInteractable = door;
            door.StartInteract(Runner);
            int calls = UiProbe.TimingCalls, alerts = Game.alerts.Count;
            float duration = door.InteractionTime;
            door.Advance(duration * .3f);
            Draw();
            Require(UiProbe.TimingCalls == calls, "the cage cue cannot open before forty percent");
            door.Advance(duration * .1f + .2f);
            Draw();
            UiProbe.TimingResult = false;
            float fill = door.FillAmountVar.Value;
            Draw();
            Draw();
            Require(UiProbe.TimingResult == null && Game.alerts.Count == alerts + 1 && Game.alerts.Last() == 50 &&
                door.IsTimingVar.Value && !door.IsOpenVar.Value && door.FillAmountVar.Value == fill,
                "a missed opening alerts once at the cage without advancing or cancelling the native timer");
            door.StopInteract(Runner);
            door.StartInteract(Runner);
            door.Advance(duration * .4f + 1);
            UiProbe.TimingResult = true;
            Draw();
            Require(UiProbe.TimingResult == null && Game.alerts.Count == alerts + 1 && !door.IsOpenVar.Value,
                "release and re-press in one frame allows a new successful cue without opening the door");
            door.StopInteract(Runner);
            Runner.CurrentInteractable = null;

            Fighter.CurrentInteractable = door;
            door.StartInteract(Fighter);
            var report = new CageReport
            {
                Actor = Fighter.NetworkObjectId,
                Door = door.NetworkObjectId,
                Result = (byte)TimingWindow.Cue.Miss
            };
            var message = ActionPacket(report);
            Bus.Inject(Fighter.OwnerClientId, message);
            door.Advance(door.InteractionTime * .4f + .2f);
            Bus.Inject(Scout.OwnerClientId, message);
            Bus.Inject(Fighter.OwnerClientId, message, TestProtocol.PreviousChannel);
            Bus.Inject(Fighter.OwnerClientId, message, OtherPatchChannel);
            Require(Game.alerts.Count == alerts + 1, "early, foreign and mismatched release cage reports cannot alert");
            Bus.Inject(Fighter.OwnerClientId, message);
            Bus.Inject(Fighter.OwnerClientId, message);
            Require(Game.alerts.Count == alerts + 2 && door.IsTimingVar.Value && door.InteractingPlayer == Fighter,
                "the host accepts a matching guest's failed check only once per native attempt");
            AsGuest(Fighter, messages =>
            {
                UiProbe.TimingResult = false;
                Draw();
                var outgoing = messages.Sent.Single();
                Require(outgoing.Id == 0 && outgoing.Bytes.SequenceEqual(message) && Game.alerts.Count == alerts + 2,
                    "the guest submits a 21-byte cage report without triggering a local alarm");
            });
            door.StopInteract(Fighter);
            Fighter.CurrentInteractable = null;
            enabled.Value = false;
            MatchOption("FastPoison").Value = MatchOption("PoisonTraps").Value = false;
            ReportTaskVersions(RatLab.API.Panel.Version);
            StartSession(Time.time + 1, Phase.Match);
            Require(Last(Runner).Features == TaskFeatures.TaskKick, "opting out of cage timing leaves only task kicks enabled");
        }
        finally
        {
            UiProbe.TimingResult = null;
            (enabled.Value, tasks.Value, cage.transform.position, door.NetworkObjectId, door.IsOpenVar.Value) = saved;
        }
    }

    private static void CheckCage()
    {
        var canvas = GameCanvas.instance;
        RatLab.API.Panel.Notify("one notice");
        PressF8();
        Require(canvas.CurrentScreen is GameScreen && !UiProbe.Visible && !UiProbe.LobbyNote && !RatLab.API.Panel.OpenSettings(),
            "no rules during a match");
        var toast = UiProbe.Toast;
        Require(toast?.MessageText.text == "one notice" && !toast.MessageText.richText && !toast.PlaySoundOnDestroy && toast.Timer == 6,
            "API notifications work with or without Config");
        canvas.SetScreen<PauseScreen>();
        PressF8();
        Require(canvas.CurrentScreen is PauseScreen && !UiProbe.Visible && UiProbe.Toast == toast,
            "pause neither changes rules nor replays a notice");
        canvas.SetScreen<GameScreen>();
        var door = Game.RatCage.CageDoorInteractable;
        Runner.caged = Other.caged = true;
        Require(door.CanBeInteractedBy(Fighter) && !door.CanBeInteractedBy(Runner) && door.GetText(Fighter) == "Open cage",
            "an uncaged rat retains the original rescue prompt");
        door.StartInteract(Fighter);
        Require(door.GetStatusBarText() == "Opening cage", "rat rescue keeps the ordinary progress label");
        Require(door.InteractionTime == (_qol != null ? 3.75f : 5f), "door timing");
        var puzzle = new SudokuObject();
        puzzle.CompleteSudokuClientRpc();
        puzzle.CompleteSudokuClientRpc();
        Require(door.opens == (_qol != null ? 1 : 0), "sudoku idempotent");
        if (_qol != null)
        {
            Require(!door.IsTimingVar.Value && door.IsOpenVar.Value, "cancel timing");
            for (int i = 0; i < 48; i++)
                door.Update();
            Require(door.IsOpenVar.Value, "4.8s still open");
            for (int i = 0; i < 4; i++)
                door.Update();
            Require(!door.IsOpenVar.Value, "5.2s closed");
            puzzle.CompleteSudokuClientRpc();
            Require(!door.IsOpenVar.Value && door.opens == 1, "a replay after closing cannot reopen the cage");
        }
        door.StopInteract(Fighter);
        door.StartInteract(Fighter);
        int opens = door.opens;
        door.Advance(door.InteractionTime);
        Require(door.IsOpenVar.Value && door.opens == opens + 1 && !door.IsTimingVar.Value && UiProbe.Moves == 0,
            "rat rescue completes through the original door handler");
        door.IsOpenVar.Value = false;
        Runner.caged = Other.caged = false;
        if (_advanced != null)
        {
            Scout.PressTaunt();
            Scout.TauntClientRpc();
            Require(Scout.TauntCalls == 2 && Last(2).BoostUntil == 5, "the original taunt stages cannot toggle the scan off");
            Require(Last(2).BoostUntil > Time.time && Last(1).BoostUntil == 0 && Last(4).BoostUntil == 0,
                "no trapped rats required and no scan grant to other players");
            Require(Last(1).Job == Job.Fighter && Last(2).Job == Job.Scout && Last(3).Job == Job.Shaman
                && Last(4).Job == Job.Chef, "each actor receives its own role");
            Require(Last(1).Layout != 0 && Last(1).Layout == Last(4).Layout, "all players receive one layout");
            Tick(1.25f);
            Scout.PressTaunt();
            Require(Last(2) is { Energy: 2.5f, Wait: 0, Cooldown: 6, BoostUntil: 0 },
                "after the minimum spend the scout can restart immediately while refilling waits six seconds");
            Tick(1.3f);
            Scout.PressTaunt();
            Require(Last(2) is { Energy: 2.5f, Cooldown: 0 } && Almost((float)Last(2).BoostUntil, 3.8f),
                "a remote scout can spend the remaining time without waiting for refill");
            Tick(1.5f);
            Scout.PressTaunt();
            Scout.TauntClientRpc();
            Require(Last(2) is { Energy: 1, Wait: 9, Cooldown: 6, BoostUntil: 0 },
                "the original taunt cannot restart the scan or spend another tap");
            Tick(1.625f);
            int sentBefore = Bus.Sent.Count;
            Scout.PressTaunt();
            Require(Bus.Sent.Count == sentBefore && Last(2) is { Energy: 1, Wait: 9, Cooldown: 6 },
                "a third short tap cannot pay, restart, or publish a fresh deadline");
        }
    }

    private static void CheckReservedSign()
    {
        var first = Fighter;
        var second = Scout;
        var ring = new StealInteractable { GameGoal = GameGoal.StealRing };
        ring.PickupServerRpc(new(first), 1);
        ring.PickupServerRpc(new(second), 2);
        ring.HardSetPosition();
        ring.DropServerRpc(new(first));
        Require(ring.Pickups == 2 && ring.Alignments == 1 && ring.Drops == 1, "other stolen objects retain vanilla behavior");
        second.HeldObject = null;
        var sign = new StealInteractable { GameGoal = GameGoal.StealReservedSign };
        sign.PickupServerRpc(new(first), 1);
        sign.PickupServerRpc(new(second), 2);
        if (_qol == null)
        {
            Require(sign.Pickups == 2 && sign.HeldBy == second, "without QoL the original pickup still runs");
            first.HeldObject = second.HeldObject = null;
            return;
        }
        Require(sign.Pickups == 1 && sign.HeldBy == first && first.HeldObject == sign && !second.HeldObject &&
            sign.OwnerClientId == 1, "only one player wins a simultaneous reserved sign pickup");
        sign.Drop(second);
        first.AlignDuringTeleport();
        Require(sign.Drops == 0 && first.ControllerEnabled && sign.Alignments == 1, "a foreign drop cannot break teleport alignment");
        sign.DropServerRpc(new(first));
        first.Grab(Chef);
        sign.PickupServerRpc(new(first), 1);
        Require(first.IsHeldByChef && !first.HeldObject && !sign.HeldBy && sign.Pickups == 1,
            "a pickup sent before capture cannot put the sign back in the carried rat's hands");
        first.pickup.DropRatServerRpc(new(first), new(Chef));
        first.ControllingClientIdVar.Value = 999;
        sign.PickupServerRpc(new(first), 1);
        first.ControllingClientIdVar.Value = 1;
        sign.PickupServerRpc(new(new RatController(1)), 1);
        first.RatStateVar.Value = RatController.RatState.Stunned;
        sign.PickupServerRpc(new(first), 1);
        first.RatStateVar.Value = RatController.RatState.Normal;
        first.EnteredObject = new RatEnterable();
        sign.PickupServerRpc(new(first), 1);
        first.EnteredObject = null;
        Require(!sign.HeldBy && !first.HeldObject && sign.Pickups == 1,
            "a parked, replaced, stunned or hidden body cannot take the sign");
        sign.PickupServerRpc(new(second), 1);
        Require(!sign.HeldBy && !second.HeldObject, "a mismatched owner cannot claim the sign");
        sign.PickupServerRpc(new(second), 2);
        sign.DropServerRpc(new(first));
        Require(sign.Drops == 1 && sign.HeldBy == second && second.HeldObject == sign && sign.OwnerClientId == 2,
            "a stale drop cannot clear a newly acquired sign");
        second.HeldObject = ring;
        sign.DropServerRpc(new(second));
        sign.HardSetPosition();
        Require(second.HeldObject == ring && sign.Drops == 1 && sign.Alignments == 1,
            "a one-sided link cannot drop a different object or align the sign");
        sign.HeldByVar.Value = default;
        sign.PickupServerRpc(new(second), 2);
        Require(second.HeldObject == ring && !sign.HeldBy, "occupied hands cannot acquire the sign");
        first.HeldObject = sign;
        first.AlignDuringTeleport();
        Net.IsHost = false;
        second.HeldObject = sign;
        second.AlignDuringTeleport();
        sign.PickupServerRpc(new(first), 1);
        sign.DropServerRpc(new(first));
        Net.IsHost = true;
        Require(first.ControllerEnabled && second.ControllerEnabled && sign.Alignments == 1 && sign.Sends == 2,
            "both endpoints finish a teleport without a synced holder and client RPCs still reach the transport");
        ring.PickupServerRpc(new(first), 1);
        Require(first.HeldObject == ring && ring.HeldBy == first, "a stale one-sided sign link cannot block other pickups");
        ring.Drop(first);
        second.HeldObject = null;

        // 拿牌回执未到时，客机仍能对散物或另一只鼠叼着的戒指按交互。房主按发送次序处理。
        Game.SetGoals(GameGoal.StealReservedSign, GameGoal.StealRing);
        foreach (bool drop in new[] { true, false })
        {
            var card = new StealInteractable { GameGoal = GameGoal.StealReservedSign };
            var other = drop ? new StealInteractable { GameGoal = GameGoal.StealRing } : new PickUpInteractable();
            if (drop)
            {
                Require(other.CanBeInteractedBy(second), "the second rat can take the revealed ring");
                other.PickupServerRpc(new(second), 2);
            }
            Net.IsHost = false;
            Require(card.CanBeInteractedBy(first), "the first rat can take the revealed sign");
            card.CompleteInstantInteraction(first);
            Require(other.CanBeInteractedBy(first), "the guest still sees the second interaction before pickup confirmation");
            other.CompleteInstantInteraction(first);
            Net.IsHost = true;
            Require(card.Sends == 1 && other.Sends == 1 && !first.HeldObject, "both requests go to the host");

            card.PickupServerRpc(new(first), 1);
            if (drop)
                other.DropServerRpc(new(first));
            else
                other.PickupServerRpc(new(first), 1);
            Require(first.HeldObject == card && card.HeldBy == first && card.OwnerClientId == 1 &&
                other.Drops == 0 && (drop ? other.HeldBy == second && second.HeldObject == other && other.OwnerClientId == 2 :
                    !other.HeldBy && other.Pickups == 0),
                drop ? "a foreign ring drop cannot clear the sign or the ring" : "a late pickup cannot replace a held sign");
            card.Drop(first);
            Require(!first.HeldObject && !card.HeldBy && card.Drops == 1, "the sign can still be released");
            if (drop)
                other.Drop(second);
            other.PickupServerRpc(new(first), 1);
            Require(first.HeldObject == other && other.HeldBy == first, "other pickups resume after releasing the sign");
            other.Drop(first);
        }
        Game.SetGoals();
    }

    private static void CheckQuickCarry()
    {
        var enabled = (ConfigEntry<bool>)_advanced.Config.Items[("Chef", "QuickCarry")];
        enabled.Value = true;
        SeatPlayers(12, 4);
        EnterLobby(910);
        StartRound(911);
        Require(Last(Chef).CarryBoost == 35 && Last(Fighter).CarryBoost == 0, "only the chef receives the carry bonus");
        enabled.Value = false;
        Net.Disconnect(12);
        Game.RatControllers.RemoveAll(r => r.OwnerClientId == 12);
        Tick(912);
        Require(Last(Chef).CarryBoost == 35, "a setting edit and departure cannot change the opening bonus");
        EnterLobby(913);
        StartRound(914);
        Require(Last(Chef).CarryBoost == 0, "the host can disable faster carrying without disabling other skills");
        enabled.Value = true;
        SeatPlayers(7, 0);
        EnterLobby(915);
        StartRound(916);
        Require(Last(Chef).CarryBoost == 20, "the local chef receives the seven-rat bonus after changing seats");
        Chef.PhysicsTick();
        Require(Chef.WalkDuringStep == 1 && Chef.CrouchDuringStep == .5f, "empty hands keep native acceleration");
        Runner.Grab(Chef);
        Chef.PhysicsTick();
        Require(Chef.HeldRat == Runner && Almost(Chef.WalkDuringStep, 1.2f) && Almost(Chef.CrouchDuringStep, .6f) &&
            Chef.Acceleration == 1 && Chef.CrouchAcceleration == .5f,
            "seven rats give twenty percent walking and crouching acceleration only during a carry step");
        Runner.pickup.DropRatServerRpc(new(Runner), new(Chef));
    }

    private static void CheckDirectRestart()
    {
        // InitializeWorld can precede the next Update. No lobby poll to clear the previous epoch.
        var enabled = (ConfigEntry<bool>)_advanced.Config.Items[("Match", "Enabled")];
        enabled.Value = false;
        MatchOption("Tasks").Value = false;
        uint previous = _epoch;
        int sent = Bus.Sent.Count;
        Game.StartRound();
        Tick(801);
        CheckOriginalQuestions();
        Request(Chef.OwnerClientId, 0);
        Draw();
        Require(Bus.Sent.Count == sent && UiProbe.Hud == null,
            "a new vanilla round cannot retain the previous advanced HUD, commands or broadcasts");
        enabled.Value = true;
        MatchOption("Tasks").Value = true;
        StartRound(802, new[] { Job.Scout, Job.Fighter }, ChefStyle.Listen);
        sent = Bus.Sent.Count;
        Bus.Inject(Chef.OwnerClientId, BitConverter.GetBytes(previous).Concat(new byte[] { (byte)Message.Choice, 0 }).ToArray());
        Require(_epoch != previous && Bus.Sent.Count == sent, "re-enabling advanced rejects the old chef command");
        PressListen(Chef.OwnerClientId);
        Require(Last(Chef).Cue == Cue.Windup, "the new chef command is accepted");
    }

    private static void CheckRescueScope()
    {
        SeatPlayers(4, 4);
        Runner.caged = Other.caged = true;
        var door = Game.RatCage.CageDoorInteractable;
        foreach (bool guest in new[] { true, false })
        {
            Net.IsHost = !guest;
            Game.GameModeVar.Value = guest ? GameMode.Versus : GameMode.Coop;
            Game.StartRound();
            door.StartInteract(Fighter);
            Require(door.InteractionTime == 5, "previous host rescue timing cannot leak into guest or co-op rounds");
            new SudokuObject().CompleteSudokuClientRpc();
            Require(!door.IsOpenVar.Value && door.IsTimingVar.Value, "previous host Sudoku cannot open a later guest or co-op cage");
            door.StopInteract(Fighter);
        }
        Game.GameModeVar.Value = GameMode.Versus;
        Runner.caged = Other.caged = false;
    }

    private static void CheckVanilla()
    {
        CheckOriginalQuestions();
        InputController.instance.sprint = true;
        Tick(2);
        Runner.PressTaunt();
        Runner.PhysicsTick();
        Require(Runner.TauntCalls == 1, "the original taunt still runs without Advanced");
        Require(Runner.Velocity.x == 0 && Bus.Handler == null && Bus.Sent.All(packet => packet.Channel == TestProtocol.Lobby),
            "lobby messages cannot enable the advanced match protocol or actions");
    }

    private static bool NoMark(Frame frame) => frame.X == 0 && frame.Y == 0 && frame.Z == 0;

    private static (ulong Id, byte[] Bytes, Cast Cast)[] Effects(int start, EffectKind kind) =>
        Bus.Sent.Skip(start).Where(m => m.Channel == TestProtocol.Channel && Is<Cast>(m.Bytes))
            .Select(m => (m.Id, m.Bytes, Cast: Decode<Cast>(m.Bytes))).Where(m => m.Cast.Kind == kind).ToArray();

    private static byte[] CheckLuckyNotice(int before, EffectKind kind, RatController rat, params PlayerController[] teammates)
    {
        var notices = Effects(before, kind);
        bool slip = kind == EffectKind.LuckySlip;
        var recipients = new PlayerController[] { rat }.Concat(teammates).Select(p => p.OwnerClientId)
            .Where(id => id != Net.LocalClientId);
        Require(notices.Select(m => m.Id).OrderBy(id => id).SequenceEqual(recipients.OrderBy(id => id)) &&
            notices.All(m => m.Cast.Actor == rat.NetworkObjectId && m.Cast.Start == Net.ServerTime.Time &&
                m.Cast is { X: 0, Y: 0, Z: 0, Yaw: 0 }) &&
            !Effects(before, slip ? EffectKind.LuckyEscape : EffectKind.LuckySlip).Any(),
            slip ? "only rats and ghosts receive the successful slip once with the rat body and server time" :
                "only the released rat receives the lucky escape once with the rat body and server time");
        return notices.SingleOrDefault(m => m.Id == rat.OwnerClientId).Bytes;
    }

    private static void CheckTargetedSwap()
    {
        int before = Bus.Sent.Count;
        UiProbe.NotifySwap(Runner.NetworkObjectId, Fighter.OwnerClientId);
        Require(Bus.Sent.Count == before + 1 && Bus.Sent[before].Id == Fighter.OwnerClientId && UiProbe.SwapNotices == 0,
            "only the selected remote sees the swap notice");
        var cast = Decode<Cast>(Bus.Sent[before].Bytes);
        Require(cast.Kind == EffectKind.Swapped && cast.Actor == Runner.NetworkObjectId, "swap notice retains the source actor");
        UiProbe.NotifySwap(Fighter.NetworkObjectId, Net.LocalClientId);
        Require(UiProbe.SwapNotices == 1 && UiProbe.LastActor == Fighter.NetworkObjectId
            && Bus.Sent.Count == before + 1, "host swap notice plays once without any remote traffic");
    }

    private static void CheckRemoteListen()
    {
        int before = Bus.Sent.Count;
        Chef.transform.position = new Vector3(20);
        Chef.CharacterController.transform.position = new Vector3(1);
        PressListen(2);
        Chef.OwnerClientId = 22;
        PressListen(4);
        Require(Bus.Sent.Count == before, "rats and mismatched chef owners cannot listen");
        Tick(2);
        Require(Bus.Sent.Skip(before).All(m => m.Id != 4) && Bus.Sent.Skip(before).Any(m => m.Id == 1),
            "a mismatched owner gets neither the chef's command nor the periodic private frame");
        Chef.OwnerClientId = 4;
        Tick(2.5f);
        Require(Last(4).Job == Job.Chef && Last(4).Wait == 0 && Last(4).Cue == Cue.None,
            "restored ownership permits the next snapshot without a stale skill");
        before = Bus.Sent.Count;
        Other.Grab(Chef);
        PressListen(4);
        Other.pickup.DropRatServerRpc(new(Other), new(Chef));
        Require(Bus.Sent.Count == before, "a chef with occupied hands cannot start listening");

        // A new rat is not in the opening roster, but still participates in the global scan.
        var guest = new RatController(90);
        Net.ConnectedClients.Add(90, new object());
        Game.RatControllers.Add(guest);
        Runner.CharacterController.transform.position = new Vector3(102);
        Runner.SyncedVelocity.Value = new Vector3(2);
        Fighter.CharacterController.transform.position = new Vector3(12, 1, 1);
        Scout.CharacterController.transform.position = new Vector3(11);
        Other.CharacterController.transform.position = new Vector3(-100, 2, -3);
        Fighter.SyncedVelocity.Value = Scout.SyncedVelocity.Value = Other.SyncedVelocity.Value = new Vector3(2);
        PressListen(4);
        Require(Last(4).Cue == Cue.Windup && Last(4).Sequence == 1 && Last(4).Wait == 30f,
            "an empty-handed remote chef can listen beside the cage");
        Draw();
        Require(Last(1).Cue == Cue.Windup && Last(2).Cue == Cue.Windup && Last(3).Cue == Cue.Windup &&
            UiProbe.Hud == "match/Trickster/Windup/100", "all free rats receive the warning across the map");
        Require(Last(guest).Job == Job.None && Last(guest).Cue == Cue.Windup && Last(guest).CueUntil == Last(4).CueUntil,
            "an unassigned late arrival receives the same warning without gaining a skill");
        Require(NoMark(Last(4)) && Last(1).CueUntil == 3, "the half-second warning discloses no position");

        Chef.CharacterController.transform.position = new Vector3(30);
        Scout.SyncedVelocity.Value = new Vector3(0, 8);
        Tick(2.99f);
        Require(Last(4).Cue == Cue.Windup && Last(4).Sequence == 1 && Effects(before, EffectKind.Echo).Length == 0,
            "no early reveal in either packet type");
        Tick(3);
        Draw();
        Require(Last(4).Cue == Cue.Heard && NoMark(Last(4)) && Last(4).CueUntil == 11.5,
            "the first hit enables follow-up without a position in the private frame");
        Require(UiProbe.Hud == "match/Trickster/Detected/100" && Last(1).Cue == Cue.Detected &&
            Last(2).Cue == Cue.Listening && Last(3).Cue == Cue.Detected && Last(1).CueUntil == 11.5 &&
            Last(2).CueUntil == 5.5, "only grounded horizontal movement triggers an immediate warning");
        Require(NoMark(Last(1)) && NoMark(Last(2)) && NoMark(Last(3)), "rat messages omit detection coordinates");
        var echoes = Effects(before, EffectKind.Echo);
        Require(echoes.Length == 3 && echoes.All(e => e.Id == 4 && e.Cast.Start == 4.5) && UiProbe.Echoes == 0,
            "only the listening chef gets the three markers, each lasting 1.5 seconds");
        Require(echoes.Any(e => e.Cast.Actor == Runner.NetworkObjectId && e.Cast.X == 102) &&
            echoes.Any(e => e.Cast.Actor == Fighter.NetworkObjectId && e.Cast.X == 12 && e.Cast.Y == 1 && e.Cast.Z == 1) &&
            echoes.Any(e => e.Cast.Actor == Other.NetworkObjectId && e.Cast.X == -100 && e.Cast.Y == 2 && e.Cast.Z == -3),
            "markers retain each target's identity and fixed coordinates");
        Runner.CharacterController.transform.position = new Vector3(0);
        Runner.SyncedVelocity.Value = default;
        Fighter.CharacterController.transform.position = new Vector3(50);
        Tick(4.5f);
        Require(Last(4).Cue == Cue.Heard && Last(2).Cue == Cue.Listening,
            "the initial markers can expire while the chef still listens for the other rats");
        Tick(5.49f);
        Require(Last(4).Cue == Cue.Heard && Last(4).CueUntil == 11.5 && Effects(before, EffectKind.Echo).Length == 3,
            "moving after the reveal does not refresh markers or extend the follow-up");
        Tick(5.5f);
        Require(Last(4).Cue == Cue.Heard && NoMark(Last(4)) && Last(4).CueUntil == 11.5 &&
            Last(1).Cue == Cue.Detected && Last(2).Cue == Cue.Quiet && Last(guest).Cue == Cue.Quiet && NoMark(Last(guest)),
            "six seconds remain after the scan and stationary rats get only personal feedback");
        Game.RatControllers.Remove(guest);
        Net.Disconnect(90);
        Tick(7.5f);
        Require(Last(4).Cue == Cue.Heard && NoMark(Last(4)) && Last(1).Cue == Cue.Detected &&
            Last(2).Cue == Cue.None && Effects(before, EffectKind.Echo).Length == 3,
            "a follow-up stays available after the markers and quiet feedback expire without resampling positions");
        Tick(11.5f);
        Require(Last(4).Cue == Cue.None && NoMark(Last(4)) && Last(1).Cue == Cue.None,
            "an unused follow-up expires for the chef and all detected rats");
        Tick(15);
    }

    private static void CheckTrick()
    {
        Runner.CharacterController.transform.position = new Vector3(14);
        Runner.AllVisuals.position = new Vector3(14.01f, .11f, -.02f);
        Fighter.CharacterController.transform.position = new Vector3(25);
        int before = Bus.Sent.Count, beforeDenials = UiProbe.Denials;
        UiProbe.Message = null;
        UiProbe.AllowSceneEffect = false;
        Runner.PressTaunt();
        Require(UiProbe.Decoys == 0 && Bus.Sent.Count == before && UiProbe.Denials == beforeDenials + 1 &&
            UiProbe.Message == Registered("Trickster").Words["trickster.no-room"],
            "obstructed decoy is rejected with host denial reason and feedback");
        Tick(15.1f);
        UiProbe.AllowSceneEffect = true;
        Runner.IsSprinting = false;
        Runner.HeldObject = new PickUpInteractable();
        Runner.PressTaunt();
        Require(UiProbe.Decoys == 0 && Bus.Sent.Count == before, "cannot cast while carrying");
        Runner.HeldObject = null;
        Tick(15.2f);
        Runner.caged = true;
        Runner.PressTaunt();
        Require(UiProbe.Decoys == 0 && Bus.Sent.Count == before && Last(Runner).Wait == 0,
            "a caged trickster spends nothing even when placement is clear");
        Runner.caged = false;
        Tick(15.25f);
        Runner.PressTaunt();
        Runner.PressTaunt();
        CheckCast(before, EffectKind.Rat, Runner);
        Require(UiProbe.Decoys == 5 && UiProbe.LastActor == Runner.NetworkObjectId && Game.alerts.Count == 0,
            "two rapid taunts create one six-rat formation without a public alert");
        // The fixture skips the native Update that sets IsSprinting on a fresh press.
        InputController.instance.sprintHeld = Runner.IsSprinting = true;
        Runner.SprintAmountVar.Value = .3f;
        // The role reads the sprint once a frame, and the next physics step uses it.
        Draw();
        Runner.PhysicsTick();
        Require(Math.Abs(Runner.Velocity.x - .42f * .35f * .02f) < .00001, "extra acceleration");
        Require(Almost(Runner.SprintAmountVar.Value, .296f), "trickster pays normal sprint cost during acceleration");
        Draw();
        Require(Almost(UiProbe.Wait, 30) && UiProbe.BoostUntil == 18.25, "a three-second boost starts with the cast");
        Require(UiProbe.Hud == "match/Trickster/None/100" && Last(3).Wait == 0, "decoy leaves the shaman ready");
        Runner.NetworkObjectId += 1000;
        Draw();
        Require(UiProbe.Hud == null, "old actor does not inherit HUD");
        Runner.NetworkObjectId -= 1000;
        // The fixture skips the one-second exhaustion delay. Keep the key down into recovery.
        float old = Runner.Velocity.x;
        Runner.SprintAmountVar.Value = 0;
        Draw();
        Runner.PhysicsTick();
        float recovered = Runner.SprintAmountVar.Value;
        Runner.PhysicsTick();
        Require(!Runner.IsSprinting && Runner.SprintAmountVar.Value > recovered && Runner.Velocity.x == old,
            "holding sprint through exhaustion cannot restart a trickster's sprint or add thrust");
        Tick(15.4f);
        InputController.instance.sprintHeld = false;
        Runner.IsSprinting = false;
        Runner.PhysicsTick();
        InputController.instance.sprintHeld = Runner.IsSprinting = true;
        old = Runner.Velocity.x;
        Tick(16.6f);
        Draw();
        Runner.PhysicsTick();
        Require(Runner.IsSprinting && Runner.Velocity.x > old, "sprint can resume inside the boost window");
        old = Runner.Velocity.x;
        Tick(18.234375f);
        Runner.PhysicsTick();
        Require(Runner.Velocity.x > old && UiProbe.DecoyActive(Net.ServerTime.Time),
            "sprint and decoys remain active in the last physics step before three seconds");
        old = Runner.Velocity.x;
        Tick(18.25f);
        Draw();
        Runner.PhysicsTick();
        Require(Runner.Velocity.x == old && !UiProbe.DecoyActive(Net.ServerTime.Time),
            "both effects end at exactly three seconds despite the interrupted sprint");
        InputController.instance.sprintHeld = false;
    }

    private static void CheckGuestDecoy(RatController rat, RatController ordinary)
    {
        void PressTaunt()
        {
            InputController.instance.taunt = true;
            Draw();
            InputController.instance.taunt = false;
        }
        AsGuest(ordinary, messages =>
        {
            PressTaunt();
            Require(messages.Sent.Count == 0, "ordinary rats cannot request a decoy");
        });
        AsGuest(rat, messages =>
        {
            rat.IsOwner = false;
            PressTaunt();
            rat.IsOwner = true;
            rat.NetworkObjectId++;
            PressTaunt();
            rat.NetworkObjectId--;
            rat.caged = true;
            PressTaunt();
            rat.caged = false;
            Require(messages.Sent.Count == 0, "non-owners, replacement actors and caged rats cannot request a decoy");
            var lens = GameCamera.instance.Cam.transform;
            var ahead = lens.forward;
            lens.forward = Quaternion.Euler(23, 90, -8) * Vector3.forward;
            PressTaunt();
            lens.forward = ahead;
            var request = messages.Sent.Single();
            Require(request.Id == NetworkManager.ServerClientId && Almost(Heading(request.Bytes), 90),
                "the owner sends only a press with the camera's heading at activation");
        });
    }

    private static void CheckRemoteDecoy(RatController rat, RatController ordinary)
    {
        ulong sender = rat.OwnerClientId;
        int before = Bus.Sent.Count;
        int decoys = UiProbe.Decoys;
        rat.TauntServerRpc();
        Require(Bus.Sent.Count == before && UiProbe.Decoys == decoys && Last(rat).Wait == 0,
            "the stock taunt alone cannot create a decoy");

        byte[] request = AimedRequest(90);
        rat.InFirstPersonVar.Value = true;
        rat.FirstPersonCameraPosition.eulerAngles = new Vector3(0, 215);
        rat.AllVisuals.position = rat.CharacterController.transform.position + new Vector3(.03f, .11f, -.02f);
        Bus.Inject(ordinary.OwnerClientId, request);
        Bus.Inject(sender, AimedRequest(float.NaN));
        byte[] stale = (byte[])request.Clone();
        stale[0] ^= 1;
        Bus.Inject(sender, stale);
        rat.OwnerClientId = 99;
        Bus.Inject(sender, request);
        rat.OwnerClientId = sender;
        rat.HeldObject = new PickUpInteractable();
        Bus.Inject(sender, request);
        rat.HeldObject = null;
        rat.caged = true;
        Bus.Inject(sender, request);
        rat.caged = false;
        Require(Bus.Sent.Count == before && UiProbe.Decoys == decoys && Last(rat).Wait == 0,
            "the host rejects wrong roles, invalid angles, stale epochs, mismatched ownership, occupied hands and caged rats");

        Bus.Inject(sender, request);
        Bus.Inject(sender, request);
        rat.PressTaunt();
        CheckCast(before, EffectKind.Rat, rat, 90);
        Require(UiProbe.Decoys == decoys + 5,
            "the five paths use the owner's requested yaw once even if the host sees a later rotation");
        rat.InFirstPersonVar.Value = false;
    }

    private static void EscapeAfterPresses(RatController rat, float finish, int required = 8)
    {
        int before = Bus.Sent.Count;
        for (int press = 1; press <= required; press++)
        {
            Tick(finish - (required - press) * .125f);
            rat.PressTaunt();
            if (press < required)
                Require(rat.IsHeldByChef && Last(rat).Struggle == press && Last(rat).Wait == 0 &&
                    rat.HeldByVar.Subscribers == (Chef.IsOwner && press >= 2 ? 2 : 1),
                    $"press {press} of {required} tracks the grip and any local chef motion without freeing the fighter");
        }
        Require(!rat.IsHeldByChef && Last(rat).Struggle == 0 && rat.HeldByVar.Subscribers == 0,
            "escape releases the passenger and its progress listener");
        if (!Chef.IsOwner)
            Require(Effects(before, EffectKind.Tug).Length == required / 2,
                "each pair, including the one that frees the fighter, sends a single tug to the remote chef");
    }

    private static void CheckEscape()
    {
        Fighter.CharacterController.transform.position = Chef.CharacterController.transform.position = Game.RatCage.transform.position;
        int drops = Fighter.pickup.drops;
        Fighter.Grab(Chef);
        Fighter.caged = true;
        Fighter.pickup.CanDropVar.Value = false;
        Tick(18.26f);
        Chef.IsBotVar.Value = true;
        Fighter.PressTaunt();
        Require(Fighter.IsHeldByChef && !Fighter.IsInCage() && Last(1).Struggle == 0 && Last(1).Wait == 0 &&
            Last(4).EscapeLock == 0, "a bot holder cannot start a fighter escape or trigger immunity");
        Chef.IsBotVar.Value = false;
        Fighter.caged = false;
        EscapeAfterPresses(Fighter, 20.5f);
        Require(Last(1) is { Wait: 0, BoostUntil: 0, Cooldown: 45 } && Last(4).EscapeLock == 10,
            "escape protects the chef and leaves the burst ready");
        Fighter.pickup.CanDropVar.Value = true;
        Tick(20.625f);
        Fighter.PressTaunt();
        Require(!Chef.HeldRat && Fighter.pickup.drops == drops + 1, "a repeated press cannot drop the cage-side fighter twice");
        Require(Last(1) is { Wait: 45, BoostUntil: 24.625 }, "the next press starts the four-second burst and its own cooldown");
        Fighter.pickup.DropRatAndTeleportServerRpc(new(Fighter), new(Chef));
        Require(Fighter.pickup.boxes == 0, "stale delivery");
        Other.Grab(Chef);
        Require(!Other.IsHeldByChef, "chef lockout");
        Tick(21.75f);
        Other.Grab(Chef);
        Require(Other.IsHeldByChef, "chef released on time");
    }

    private static void CheckLateJoin()
    {
        var manager = new NetworkConnectionManager(Net);
        NetworkManager.ConnectionApprovalResponse Join(ulong id)
        {
            var response = new NetworkManager.ConnectionApprovalResponse { Approved = true };
            manager.HandleConnectionApproval(id, response);
            return response;
        }

        Other.pickup.DropRatServerRpc(new(Other), new(Chef));
        Tick(39);
        // A connection approved before the roster closed can finish loading after the opening frame.
        var loading = new object();
        Net.ConnectedClients.Add(90, loading);
        Require(Join(Net.LocalClientId).Approved && Join(90).Approved && Net.ConnectedClients[90] == loading,
            "host and previously approved connections are unaffected by a locked roster");
        int seats = Net.ConnectedClients.Count;
        var denied = Join(91);
        Require(!denied.Approved && !string.IsNullOrEmpty(denied.Reason) && Net.IsApproved &&
            Net.ConnectedClients.Count == seats && !Net.ConnectedClients.ContainsKey(91),
            "a late request is denied before spawning and leaves host approval intact");
        Scout.PressTaunt();
        Require(Last(2).BoostUntil > Time.time && Last(4).Phase == Phase.Match,
            "a new connection does not stop an existing player's same-frame action");
        Tick(40);
        Require(Last(2).Job == Job.Scout && Last(2).BoostUntil > Time.time && Last(1).Job == Job.Fighter,
            "finishing an earlier connection and rejecting a new one do not reroll or cancel ongoing skills");
        Net.Disconnect(90);

        // A fresh guest has neither the host's local settings nor an existing session.
        var settings = (ConfigEntry<bool>)_advanced.Config.Items[("Match", "Enabled")];
        settings.Value = false;
        var cast = Effects(0, EffectKind.Rat).First(m => m.Id == 1).Bytes;
        var snapshot = Bus.Sent.SkipWhile(m => m.Bytes != cast).First(m => m.Id == 1 && Is<StateMessage>(m.Bytes)).Bytes;
        var echo = Effects(0, EffectKind.Echo).First();
        var heard = Bus.Sent.First(m => m.Id == Chef.OwnerClientId && Is<StateMessage>(m.Bytes) &&
            Decode<Frame>(m.Bytes).Cue == Cue.Heard).Bytes;
        Time.time = 3;
        AsGuest(Chef, messages =>
        {
            var guest = NetworkManager.Singleton;
            guest.DisconnectReason = denied.Reason;
            GameCanvas.instance.ShowDisconnectedModal();
            Require(GameCanvas.instance.ModalScreen.Label == new RatLab.API.TextTable(typeof(RatLab.API.Panel), "api")["match.late"],
                "the guest receives the local instruction to wait for the lobby");
            guest.DisconnectReason = null;
            GameCanvas.instance.ShowDisconnectedModal();
            Require(GameCanvas.instance.ModalScreen.Label == "label_client_disconnected",
                "an unrelated disconnect keeps its original message");
            messages.Inject(1, echo.Bytes);
            Require(UiProbe.Echoes == 0, "a peer cannot send a listen marker");
            messages.Inject(NetworkManager.ServerClientId, echo.Bytes);
            Require(UiProbe.Echoes == 1 && UiProbe.EchoActor == echo.Cast.Actor &&
                UiProbe.EchoUntil == echo.Cast.Start && UiProbe.EchoUntil == 4.5,
                "the server's marker reaches the chef with its own display deadline");
        }, heard);
        // Keep the original cast within its lifetime, so expiry cannot hide an invalid session.
        double created = Decode<Cast>(cast).Start;
        CheckDecoyInterruptions(snapshot, cast, created);
        int decoys = UiProbe.Decoys;
        Time.time = (float)created + .125f;
        AsGuest(Fighter, messages =>
        {
            Require(UiProbe.Hud == $"match/Fighter/None/{Fighter.NetworkObjectId}" && Decode<Frame>(UiProbe.LocalFrame).Job == Job.Fighter,
                "a valid guest snapshot works with the local match option off");
            messages.Inject(0, cast);
            Require(UiProbe.Decoys == decoys + 5 && UiProbe.DecoyActive(created + 2.999) && !UiProbe.DecoyActive(created + 3),
                "a delayed server cast gives a guest five decoys with the original expiry");
            decoys = UiProbe.Decoys;
            Game.CurrentGameState.Value = GameState.InLobby;
            Game.CurrentGameState.Value = GameState.InGame;
            messages.Inject(0, snapshot);
            messages.Inject(0, cast);
            Draw();
            Require(UiProbe.Hud == null && UiProbe.Decoys == decoys,
                "a same-frame restart refuses the retired guest snapshot and its effects before the next update");
        }, snapshot, messages =>
        {
            messages.Inject(0, cast);
            messages.Inject(2, snapshot);
            messages.Inject(0, snapshot, "ratlab.advanced.v11");
            messages.Inject(0, snapshot, "ratlab.advanced.v12");
            messages.Inject(0, snapshot, "ratlab.advanced.v13");
            messages.Inject(0, snapshot, "ratlab.advanced.v14");
            messages.Inject(0, snapshot, TestProtocol.PreviousChannel);
            Draw();
            Require(UiProbe.Decoys == decoys && UiProbe.Hud == null,
                "a cast, peer or obsolete channel cannot start a guest session");
        });
        settings.Value = true;
        EnterLobby(45f);
        Require(Join(91).Approved && Net.ConnectedClients.ContainsKey(91) && Net.IsApproved,
            "the host accepts a fresh join from the same player back in the lobby");
        Net.Disconnect(91);
        Skill("trickster.decoy").Value = 17;
        Skill("trickster.boost").Value = 4;
        StartRound(45.1f, OpeningDrill, ChefStyle.Listen);
        Skill("trickster.decoy").Value = 30;
        Skill("trickster.boost").Value = 3;
        Runner.FirstPersonCameraPosition.eulerAngles = new Vector3(12, 135, 3);
        int before = Bus.Sent.Count;
        Runner.PressTaunt();
        CheckCast(before, EffectKind.Rat, Runner, 135);
        Require(UiProbe.Decoys == decoys + 5 && Last(Runner).BoostUntil == Net.ServerTime.Time + 4 &&
            UiProbe.DecoyActive(Net.ServerTime.Time + 1.699) && !UiProbe.DecoyActive(Net.ServerTime.Time + 1.7) &&
            Locked("trickster.decoy") == 17 && Locked("trickster.boost") == 4,
            "the host and peers keep the opening 1.7-second formation and four-second sprint despite later edits");
    }

    private static void CheckDecoyInterruptions(byte[] snapshot, byte[] cast, double created)
    {
        // Replay the same host event with the body change arriving before or after it.
        foreach (var state in new[] { RatController.RatState.Stunned, RatController.RatState.Dead })
            Check(state.ToString(), active => Runner.RatStateVar.Value = active ? state : RatController.RatState.Normal);
        Check("bowl", active => Runner.EnteredObject = active ? new RatEnterable() : null);
        Check("tube", active => Runner.Teleport = active ? new TeleportTube() : null);

        void Check(string cause, Action<bool> interrupt)
        {
            Time.time = (float)created + .125f;
            int before = UiProbe.Decoys;
            AsGuest(Fighter, messages =>
            {
                interrupt(true);
                messages.Inject(0, cast);
                Require(UiProbe.Decoys == before && UiProbe.DecoyActive == null,
                    $"a delayed cast cannot create a formation after interruption ({cause})");
                interrupt(false);
            }, snapshot);

            AsGuest(Fighter, messages =>
            {
                messages.Inject(0, cast);
                Require(UiProbe.Decoys == before + 5 && UiProbe.DecoyActive(created + .25),
                    "the same cast creates five active routes while the original body is healthy");
                interrupt(true);
                Require(!UiProbe.DecoyActive(created + .5) && messages.Sent.Count == 0,
                    $"the active formation stops following before normal expiry ({cause})");
                interrupt(false);
            }, snapshot);
        }
    }

    private static void CheckTeamDraw()
    {
        SeatPlayers(7, 0);
        EnterLobby(59.25f);
        var fill = MatchOption("FillRoles");
        Require(fill.Value, "a fresh room keeps roles for all enabled through the first draws");
        StartRound(59.375f);
        Require(Game.RatControllers.All(rat => Last(rat).Job != Job.None), "all seven rats receive skills by default");
        EnterLobby(59.4375f);
        fill.Value = false;
        StartRound(59.5f);
        Draw();
        var seven = Game.RatControllers.Select(rat => Last(rat)).ToArray();
        Require(seven.Count(frame => frame.Job != Job.None) == 3 && seven.Count(frame => frame.Job == Job.None) == 4 &&
            seven.Any(frame => frame.RotationAt == 0 && frame.Job is Job.Trickster or Job.Fighter or Job.Puppeteer) &&
            seven.Any(frame => frame.RotationAt > 0 || frame.Job is Job.Scout or Job.Glider or Job.Wisp) &&
            seven.Any(frame => frame.RotationAt == 0 && frame.Job is Job.Medium or Job.Shaman or Job.Magician or Job.Tarot),
            "seven rats auto-scale to three skilled rats across all three groups alongside four ordinary rats");

        SeatPlayers(4, 0);
        EnterLobby(60);
        StartRound(60.5f);
        Draw();
        var four = Game.RatControllers.Select(rat => Last(rat)).ToArray();
        Require(four.Count(frame => frame.Job != Job.None) == 2 && four.Count(frame => frame.Job == Job.None) == 2 &&
            four.Any(frame => frame.RotationAt > 0 || frame.Job is Job.Scout or Job.Glider or Job.Wisp) &&
            four.Any(frame => frame.RotationAt == 0 && frame.Job is Job.Trickster or Job.Fighter or Job.Puppeteer
                or Job.Medium or Job.Shaman or Job.Magician or Job.Tarot),
            "four rats auto-scale to two skilled rats alongside two ordinary rats");
        Require(UiProbe.Hud == "match/Chef/None/500" && UiProbe.Style != (int)ChefStyle.None,
            "the host chef receives a style");
        AssignDrill(new[] { Job.Trickster, Job.Medium, Job.Scout, Job.None }, ChefStyle.Listen);
        Tick(61);
    }

    private static void CheckLocalListen()
    {
        var host = Game.ChefControllers.Single(c => c.OwnerClientId == 0);
        var near = Game.RatControllers[0];
        var hidden = Game.RatControllers[1];
        var captive = Game.RatControllers[2];
        host.CharacterController.transform.position = new Vector3(0);
        var held = host.HoldCheese(722);
        int denialsBefore = UiProbe.Denials;
        Time.time = 61.1f;
        PressShift();
        Require(UiProbe.Denials == denialsBefore + 1 && Last(host).Wait == 0, "local Shift denied while holding cheese");
        held.Drop(host);

        near.CharacterController.transform.position = new Vector3(36);
        near.SyncedVelocity.Value = new Vector3(0, 9);
        hidden.CharacterController.transform.position = captive.CharacterController.transform.position = new Vector3(31);
        hidden.EnteredObject = new RatEnterable();
        captive.caged = true;
        Time.time = 61.2f;
        PressShift();
        Draw();
        Require(Almost(UiProbe.Wait, 30) && UiProbe.Sequence == 1 && UiProbe.Hud == "match/Chef/Windup/500" &&
            Last(4).Cue == Cue.Windup, "the host can listen at the cage and ordinary rats also receive a warning");
        Require(Last(1).Cue == Cue.Windup && Last(2).Cue == Cue.None && Last(3).Cue == Cue.None, "hidden and caged rats excluded");
        Tick(61.75f);
        Draw();
        Require(UiProbe.Hud == "match/Chef/Listening/500" && Last(1).Cue == Cue.Listening,
            "the local chef and eligible rats transition from warning to listening");
        Tick(64.25f);
        Draw();
        Require(UiProbe.Hud == "match/Chef/Miss/500" && Last(1).Cue == Cue.Quiet && NoMark(Last(4)) &&
            Almost((float)Last(host).CueUntil, 65.7f) && Last(1).CueUntil == Last(host).CueUntil,
            "stationary or vertical movement can foil listening for the whole scan");
        Require(Almost(Last(host).Wait, 26.95f), "a miss spends the full primary cooldown from the warning");
        Tick(91);
        Time.time = 91.1f;
        PressShift();
        Require(Last(host).Wait > 0 && UiProbe.Denials == denialsBefore + 2, "the chef cannot bypass the thirty-second cooldown");
        Tick(91.5f);
        Time.time = 91.6f;
        PressShift();
        Draw();
        Require(Almost(UiProbe.Wait, 30) && UiProbe.Sequence == 2, "the listener can spend again after thirty seconds");
        near.NetworkObjectId += 1000;
        near.SyncedVelocity.Value = new Vector3(2);
        Tick(92.25f);
        Require(Last(host).Cue == Cue.Listening && Last(1).Cue == Cue.None,
            "a new body cannot enter a scan which warned a different rat");
        Tick(94.75f);
        Draw();
        Require(UiProbe.Hud == "match/Chef/Miss/500" && Last(1).Cue == Cue.None, "new rat object did not receive the warning");

        Tick(122);
        hidden.EnteredObject = null;
        hidden.CharacterController.transform.position = new Vector3(33);
        hidden.SyncedVelocity.Value = new Vector3(2);
        captive.caged = false;
        captive.SyncedVelocity.Value = new Vector3(2);
        captive.PressTaunt();
        int before = Bus.Sent.Count;
        int echoes = UiProbe.Echoes;
        Time.time = 122.1f;
        PressShift();
        Require(Last(3).Job == Job.Scout && Last(3).BoostUntil > Time.time && Last(3).Cue == Cue.Windup,
            "a scanning scout receives the same warning as other rats");
        Tick(122.75f);
        Draw();
        Require(UiProbe.Hud == "match/Chef/Heard/500" && UiProbe.Sequence == 3 && UiProbe.Wait > 0 &&
            UiProbe.MarkX == 0 && Last(1).Cue == Cue.Detected && Last(2).Cue == Cue.Detected &&
            Last(3).Cue == Cue.Detected && Last(3).BoostUntil > Time.time && NoMark(Last(4)) && Last(4).Cue == Cue.Listening,
            "listening detects all three moving rats including the active scout");
        Require(UiProbe.Echoes == echoes + 3 && UiProbe.EchoActor == captive.NetworkObjectId && UiProbe.EchoX == 31 &&
            Effects(before, EffectKind.Echo).Length == 0, "a host-only echo never goes to rats");
        Tick(125.25f);
        Require(Last(host).Cue == Cue.Heard && Last(4).Cue == Cue.Quiet && UiProbe.Echoes == echoes + 3,
            "the follow-up stays available after listening without creating another marker");
        Tick(155);
        Time.time = 155.1f;
        PressShift();
        Draw();
        Require(UiProbe.Sequence == 4 && UiProbe.Hud == "match/Chef/Windup/500", "fourth listen is available");
    }

    private static string CageReason()
    {
        var hint = _advanced.GetType().Assembly.GetType("RatLab.Advanced.CageHint", throwOnError: true);
        var reason = hint.GetMethod("Reason", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
        return (string)reason.Invoke(null, new object[] { Chef });
    }

    private static void CheckChefStyle()
    {
        SeatPlayers(11, 0);
        EnterLobby(400);
        StartRound(400.5f);
        AssignDrill(Game.RatControllers.Select(rat => Last(rat).Job).ToArray(), ChefStyle.Scarecrow);
        Tick(401);
        Chef.CharacterController.transform.position = Game.RatCage.transform.position;
        int before = Bus.Sent.Count;
        PressShift(402);
        CheckCast(before, EffectKind.Scarecrow, Chef);
        var host = Last(Chef);
        Require(UiProbe.Doubles == 1 && host.Wait == 25 && host.Cooldown == 25 && host.Cue == Cue.None,
            "a host with eleven rats can deploy the robot at the cage with a 25-second cooldown");
        var door = Game.RatCage.CageDoorInteractable;
        int opens = door.opens;
        InputController.instance.g = true;
        Tick(402.5f);
        InputController.instance.g = false;
        Request(1, 64);
        Require(UiProbe.Moves == 0 && Last(Chef).MoveWait == 0, "G and the old command no longer move the cage");
        Chef.NetworkObjectId++;
        Require(!door.CanBeInteractedBy(Chef), "a replacement chef needs a matching frame");
        Tick(403);
        var food = Chef.HoldCheese(701);
        Require(!door.CanBeInteractedBy(Chef) && food.HeldBy == Chef && CageReason() == null,
            "holding an item blocks moving the cage without duplicating the move-cage bar hint");
        Tick(Time.time);
        Tick(Time.time);
        Require(CageReason() == null && food.HeldBy == Chef, "looking away clears the hint even while the item remains held");
        food.Drop(Chef);
        Runner.Grab(Chef);
        Require(Runner.IsHeldByChef && Game.RatCage.CanBeInteractedBy(Chef) && !door.CanBeInteractedBy(Chef),
            "a chef carrying a rat keeps the original capture action");
        Runner.pickup.DropRatServerRpc(new(Runner), new(Chef));
        Runner.caged = true;
        Require(!door.CanBeInteractedBy(Chef) && CageReason() == "cage.occupied", "an occupied cage cannot move");
        Runner.caged = false;
        door.IsOpenVar.Value = true;
        Require(!door.CanBeInteractedBy(Chef) && CageReason() == "cage.open", "an open cage cannot move");
        door.IsOpenVar.Value = false;
        Chef.CharacterController.transform.position = Game.RatCage.transform.position + new Vector3(2.515625f);
        Require(!door.CanBeInteractedBy(Chef) && CageReason() == "cage.closer",
            "a closed empty cage just outside reach asks the chef to move closer");
        Chef.CharacterController.transform.position = Game.RatCage.transform.position + new Vector3(2.5f);
        Require(door.CanBeInteractedBy(Chef) && door.GetText(Chef) == "搬空笼子（0.8 秒）" && CageReason() == null,
            "the exact reach boundary displays the hold duration and no stale denial");
        Chef.CharacterController.transform.position = Game.RatCage.transform.position;
        CheckCageBodyPrompt(door);
        door.StartInteract(Runner);
        Require(!door.CanBeInteractedBy(Chef) && door.GetStatusBarText() == "Opening cage" && CageReason() == "cage.busy",
            "the chef cannot take over a rat's in-progress rescue");
        door.StopInteract(Runner);
        door.StartInteract(Chef);
        Require(door.CanBeInteractedBy(Chef) && door.InteractionTime == .8f && door.GetStatusBarText() == "正在搬笼子……",
            "the current chef keeps the native interaction and progress label");
        door.Advance(.75f);
        Require(door.IsTimingVar.Value && UiProbe.Moves == 0 && door.FillAmountVar.Value > .9f,
            "a partial hold does not move or open the cage");
        door.StopInteract(Chef);
        door.Advance(.1f);
        door.CompleteStatusInteraction(Chef);
        Require(UiProbe.Moves == 0 && door.opens == opens && Last(Chef).MoveWait == 0, "releasing cancels without cooldown");
        door.StartInteract(Chef);
        Chef.CharacterController.transform.position = Game.RatCage.transform.position + new Vector3(10);
        door.Advance(.8f);
        Require(UiProbe.Moves == 0 && !door.IsTimingVar.Value && !door.IsOpenVar.Value, "walking away invalidates the hold");
        Chef.CharacterController.transform.position = Game.RatCage.transform.position;
        door.StartInteract(Chef);
        Runner.caged = true;
        door.Advance(.8f);
        Require(UiProbe.Moves == 0 && !door.IsTimingVar.Value && !door.IsOpenVar.Value,
            "a rat entering the cage before completion prevents the move");
        Runner.caged = false;
        var oldDoor = new CageDoorInteractable();
        oldDoor.StartInteract(Chef);
        oldDoor.Advance(.8f);
        Require(UiProbe.Moves == 0 && !oldDoor.IsOpenVar.Value && !door.IsOpenVar.Value,
            "completing a stale door cannot move the live cage");
        int notices = UiProbe.CageNotices;
        int mapUpdates = MinimapCamera.instance.Updates;
        int blocked = Bus.Sent.Count;
        BlockCageSites(door);
        Require(door.CanBeInteractedBy(Chef) && CageReason() == "cage.no-site" && Last(Chef).MoveWait == 0 &&
            Effects(blocked, EffectKind.NoCageSite).Length == 0 && UiProbe.Moves == 0 &&
            UiProbe.CageNotices == notices && MinimapCamera.instance.Updates == mapUpdates,
            "only the host chef sees the reason, with another hold available and no cooldown or map change");
        door.IsOpenVar.Value = true;
        Require(!door.CanBeInteractedBy(Chef) && CageReason() == "cage.open", "live conditions take priority over a failed move");
        door.IsOpenVar.Value = false;
        door.StartInteract(Chef);
        Require(door.CanBeInteractedBy(Chef) && CageReason() == null, "starting the next hold clears the previous failure");
        Tick(404);
        door.Advance(.8f);
        Tick(404.5f);
        host = Last(Chef);
        Require(UiProbe.Moves == 1 && host.MoveWait == 59.5f && host.Wait == 22.5f && !door.IsTimingVar.Value &&
            !door.IsOpenVar.Value && door.opens == opens, "a full door hold moves the cage without opening it or spending Shift");
        Require(UiProbe.CageNotices == notices + 1 && UiProbe.LastCageSite == host.CageSite &&
            host.CageSite == (int)Game.RatCage.LocationVar.Value && MinimapCamera.instance.Updates == mapUpdates + 1,
            "the new cage site reaches the host HUD and refreshes the minimap");
        Chef.CharacterController.transform.position = Game.RatCage.transform.position;
        Require(!door.CanBeInteractedBy(Chef) && CageReason() == null,
            "the relocated closed cage blocks another move during cooldown without duplicating the move-cage bar");
        Tick(405);
        Require(UiProbe.CageNotices == notices + 1 && MinimapCamera.instance.Updates == mapUpdates + 1,
            "a periodic frame at the same cage site does not repeat the notice");
        CheckRemoteCageMove();
    }

    private static void BlockCageSites(CageDoorInteractable door)
    {
        var runner = Runner.CharacterController.transform;
        var fighter = Fighter.CharacterController.transform;
        var saved = (Runner: runner.position, Fighter: fighter.position);
        var cage = Game.RatCage;
        var site = cage.LocationVar.Value;
        var position = cage.transform.position;
        door.StartInteract(Chef);
        if (Chef.IsControlled)
            Tick(Time.time + .8125f);
        // Occupancy changes during the hold. Both rats are inside the 1.8 m exclusion radius.
        runner.position = CageSpawn.Spots[0].transform.position + new Vector3(1.75f);
        fighter.position = CageSpawn.Spots[1].transform.position + new Vector3(1.75f);
        door.Advance(.8f);
        (runner.position, fighter.position) = saved;
        Require(!door.IsTimingVar.Value && door.FillAmountVar.Value == 0 && !door.IsOpenVar.Value &&
            cage.LocationVar.Value == site && cage.transform.position == position,
            "a rejected hold ends without opening the door or moving the cage");
    }

    private static void CheckCageBodyPrompt(CageDoorInteractable door)
    {
        var targets = Chef.PossibleInteractables;
        targets.Clear();
        Require(!Game.RatCage.CanBeInteractedBy(Chef), "aiming at an empty cage never enables a capture");
        Chef.Interact();
        Require(targets.Single() == door, "the body offers the same door hold when there is no native target");
        var screen = GameCanvas.instance.GetScreen<GameScreen>();
        const InteractionType hold = InteractionType.Status_RequireInteraction;
        Require(screen.UseKey(hold) == "长按 E" && door.GetText(Chef) == "搬空笼子（0.8 秒）",
            "the cage hold puts the duration on the action and keeps the local key label");
        InputController.instance.Binding = "X";
        Require(screen.UseKey(hold) == "长按 X" && screen.UseKey(InteractionType.Instant) == "X",
            "the cage prompt follows a rebound key without changing instant actions");
        SokLoc.instance.CurrentLanguage = "English";
        Require(screen.UseKey(hold) == "Hold X" && door.GetText(Chef) == "Move empty cage (0.8s)",
            "the hold and cage action switch to English together");
        SokLoc.instance.CurrentLanguage = "Chinese (Traditional)";
        Require(screen.UseKey(hold) == "长按 X", "the cage hold follows the Chinese fallback");
        SokLoc.instance.CurrentLanguage = "Chinese (Simplified)";
        InputController.instance.Binding = "E";
        Game.RatCage.CanBeInteractedBy(Chef);
        Chef.Interact();
        Require(targets.Single() == door, "hitting both the door and the cage body never duplicates the hold");
        targets.Clear();
        Chef.Interact();
        Require(targets.Count == 0, "the body hit is consumed once");
        Game.RatCage.CanBeInteractedBy(Chef);
        Tick(Time.time);
        Chef.Interact();
        Require(targets.Count == 0, "looking away drops the previous frame's cage hint");
        var pickup = new PickUpInteractable();
        targets.Add(pickup);
        Game.RatCage.CanBeInteractedBy(Chef);
        Chef.Interact();
        Require(targets.Single() == pickup, "the cage body never displaces an existing interaction");
        Require(screen.UseKey(hold) == "Hold E", "unrelated holds retain the native label");
        targets.Clear();
        door.enabled = false;
        Game.RatCage.CanBeInteractedBy(Chef);
        Chef.Interact();
        door.enabled = true;
        Require(targets.Count == 0, "an inactive door cannot gain a body shortcut");
        Runner.caged = true;
        Game.RatCage.CanBeInteractedBy(Chef);
        Chef.Interact();
        Require(CageReason() == "cage.occupied", "aiming at the cage body explains occupancy just like aiming at the door");
        Runner.caged = false;
        Require(targets.Count == 0, "an occupied cage cannot offer a move through its body");
    }

    private static void CheckRemoteCageMove()
    {
        SeatPlayers(11, 4);
        EnterLobby(410);
        StartRound(410.5f);
        AssignDrill(Game.RatControllers.Select(rat => Last(rat).Job).ToArray(), ChefStyle.Listen);
        Tick(411);
        Chef.CharacterController.transform.position = Game.RatCage.transform.position;
        Require(Last(Chef).MoveWait == 0, "the next round clears the cage timer");
        var opening = Snapshot(Chef);
        var door = Game.RatCage.CageDoorInteractable;
        int before = Bus.Sent.Count;
        Request(4, 64);
        Require(Bus.Sent.Count == before && UiProbe.Moves == 1 && Last(Chef).MoveWait == 0,
            "the retired remote command cannot bypass the native hold");
        door.StartInteract(Chef);
        var food = Chef.HoldCheese(702);
        door.Advance(.8f);
        Require(food.HeldBy == Chef && !door.IsOpenVar.Value && !door.IsTimingVar.Value && UiProbe.Moves == 1,
            "the host rechecks occupied hands at completion");
        food.Drop(Chef);
        var oldChef = Chef;
        door.StartInteract(oldChef);
        Game.ChefControllers[0] = new ChefController
        {
            OwnerClientId = oldChef.OwnerClientId,
            ControllingClientIdVar = new(oldChef.OwnerClientId),
            NetworkObjectId = oldChef.NetworkObjectId + 1,
            IsOwner = false
        };
        door.Advance(.8f);
        Require(!door.IsOpenVar.Value && !door.IsTimingVar.Value && UiProbe.Moves == 1,
            "a replaced chef cannot finish an old cage hold under the same client ID");
        Game.ChefControllers[0] = oldChef;
        Require(Effects(before, EffectKind.NoCageSite).Length == 0, "invalid holds never report a missing site");
        BlockCageSites(door);
        var denial = Effects(before, EffectKind.NoCageSite).Single();
        Require(denial.Id == Chef.OwnerClientId && denial.Cast.Actor == Chef.NetworkObjectId &&
            denial.Cast.Start == Net.ServerTime.Time && denial.Cast.X == 0 && denial.Cast.Y == 0 &&
            denial.Cast.Z == 0 && denial.Cast.Yaw == 0 && UiProbe.Moves == 1,
            "only the remote chef receives the denial, without a location or a rat identity");
        door.StartInteract(Chef);
        PressListen(4);
        before = Bus.Sent.Count;
        PressListen(4);
        Require(Bus.Sent.Count == before && Last(Chef).Sequence == 1,
            "a duplicate remote action cannot restart an active warning");
        door.Advance(.8f);
        Require(UiProbe.Moves == 2 && Last(Chef).Wait == 25 && Last(Chef).Cue == Cue.Windup,
            "moving the cage leaves listening intact");
        Tick(411.5f);
        Require(UiProbe.LastCageSite == Last(Runner).CageSite && Last(Runner).CageSite == Last(Chef).CageSite &&
            UiProbe.CageNotices == 2, "a remote chef's move sends the same site to the rat host");
        Require(Last(Chef).Wait == 24.5f && Last(Chef).MoveWait == 59.5f,
            "eleven rats set a 25-second cooldown independent of cage movement");
        Tick(435.9f);
        before = Bus.Sent.Count;
        PressListen(4);
        Require(Bus.Sent.Count == before && Last(Chef).Cue == Cue.None && Last(Chef).Sequence == 0,
            "a missed scan cannot reveal late movement or start another listen early");
        Tick(436);
        PressListen(4);
        Require(Last(Chef).Sequence == 2 && Last(Chef).Wait == 25 && Last(Chef).MoveWait == 35,
            "the chef can listen again at 25 seconds during the cage cooldown");
        Chef.CharacterController.transform.position = Game.RatCage.transform.position;
        Tick(470.9f);
        door.StartInteract(Chef);
        door.Advance(.8f);
        Require(UiProbe.Moves == 2, "the cage cannot move early");
        Tick(471);
        var previous = Snapshot(Chef);
        door.StartInteract(Chef);
        Net.ConnectedClients.Add(90, new object());
        door.Advance(.8f);
        PressListen(4);
        Require(Last(4).Sequence == 3 && Last(4).Cue == Cue.Windup && Last(4).Phase == Phase.Match,
            "a late connection leaves remote skills available");
        Tick(471.5f);
        Require(UiProbe.Moves == 3 && !door.IsOpenVar.Value && Last(Chef).MoveWait == 59.5f && Last(4).Phase == Phase.Match,
            "the cage recovers after sixty seconds and a late connection cannot cancel the move");

        Chef.CharacterController.transform.position = Game.RatCage.transform.position;
        AsGuest(Chef, messages =>
        {
            int moves = UiProbe.Moves;
            // The HUD counts down between host frames. Aim and hold must become available on the same tick.
            var cooling = (byte[])opening.Clone();
            BitConverter.GetBytes(.25f).CopyTo(cooling, At<Frame>(nameof(Frame.MoveWait)));
            messages.Inject(0, cooling);
            Tick(Time.time + .125f);
            Require(!door.CanBeInteractedBy(Chef) && CageReason() == null,
                "the guest cannot start moving the cage while the last quarter-second is still counting down");
            Tick(Time.time + .125f);
            Require(door.CanBeInteractedBy(Chef) && door.GetText(Chef) == "搬空笼子（0.8 秒）" && CageReason() == null,
                "the guest gets the cage prompt at the cooldown boundary without another host frame");
            CheckCageBodyPrompt(door);
            Require(door.CanBeInteractedBy(Chef) && CageReason() == null, "aiming at the empty cage clears the occupancy hint");
            var clock = NetworkManager.Singleton.ServerTime;
            clock.Offset = denial.Cast.Start + .5 - Time.time;
            var wrongBody = (byte[])denial.Bytes.Clone();
            BitConverter.GetBytes(Chef.NetworkObjectId + 1).CopyTo(wrongBody, At<Cast>(nameof(Cast.Actor)));
            messages.Inject(0, wrongBody);
            Require(CageReason() == null, "a different chef body cannot receive the denial");
            messages.Inject(0, denial.Bytes);
            Require(door.CanBeInteractedBy(Chef) && CageReason() == "cage.no-site" && messages.Sent.Count == 0,
                "the guest can retry immediately without acknowledging the denial");
            clock.Offset += 1.25;
            Require(door.CanBeInteractedBy(Chef) && CageReason() == "cage.no-site",
                "the denial is still readable at 1.75 seconds and does not block another hold");
            clock.Offset += .25;
            messages.Inject(0, denial.Bytes);
            Require(CageReason() == null, "a replay cannot renew the denial at the 2 second boundary");
            // The guest's estimate of server time may trail the next denial slightly.
            var next = (byte[])denial.Bytes.Clone();
            BitConverter.GetBytes(clock.Time + .25).CopyTo(next, At<Cast>(nameof(Cast.Start)));
            messages.Inject(0, next);
            Require(CageReason() == "cage.no-site", "a newer decision can report another blocked attempt");
            door.StartInteract(Chef);
            messages.Inject(0, next);
            Require(CageReason() == null, "repeating that decision during a retry cannot restore the hint");
            door.StopInteract(Chef);
            clock.Offset = 0;
            SokLoc.instance.CurrentLanguage = "English";
            Require(door.GetText(Chef) == "Move empty cage (0.8s)" && door.GetText(Runner) == "Open cage",
                "the existing guest frame uses the local language for the chef prompt and preserves native rat text");
            door.IsOpenVar.Value = true;
            Require(!door.CanBeInteractedBy(Chef) && CageReason() == "cage.open" && messages.Sent.Count == 0,
                "a guest can explain a locally open cage without sending an action");
            door.IsOpenVar.Value = false;
            InputController.instance.g = true;
            Tick(Time.time);
            InputController.instance.g = false;
            Require(messages.Sent.Count == 0 && UiProbe.Moves == moves, "a guest pressing G sends no command");
            door.StartInteract(Chef);
            door.Advance(.8f);
            Require(door.IsTimingVar.Value && UiProbe.Moves == moves, "the client cannot complete a host-owned timer");
            Require(door.GetStatusBarText() == "Moving cage...", "the guest's native progress label follows its language");
            SokLoc.instance.CurrentLanguage = "Chinese (Simplified)";
            Require(door.GetStatusBarText() == "正在搬笼子……" && messages.Sent.Count == 0,
                "switching language during a hold changes the label without sending another command");
            door.StopInteract(Chef);
            CheckGuestCageMap(messages, previous, Snapshot(Chef));
        }, opening);
    }

    private static void CheckGuestCageMap(CustomMessagingManager messages, byte[] previous, byte[] moved)
    {
        var cage = Game.RatCage;
        var destination = cage.transform.position;
        var site = cage.LocationVar.Value;
        var map = MinimapCamera.instance;
        int updates = map.Updates, notices = UiProbe.CageNotices;
        void Check(int refreshes, int announcements, string reason) =>
            Require(map.Updates == updates + refreshes && UiProbe.CageNotices == notices + announcements &&
                UiProbe.LastCageSite == (int)cage.LocationVar.Value && messages.Sent.Count == 0, reason);

        cage.LocationVar.Value = (Location)Decode<Frame>(previous).CageSite;
        cage.transform.position = CageSpawn.Spots.Single(s => s.Location == cage.LocationVar.Value).transform.position;
        messages.Inject(0, previous);
        Check(1, 1, "the guest receives the first move with the cage already in place");

        // On the next move, LocationVar and the host frame arrive before the network transform.
        cage.LocationVar.Value = site;
        messages.Inject(0, moved);
        Check(2, 2, "a new site still requests a capture before the cage arrives");
        messages.Inject(0, moved);
        Check(2, 2, "a repeated frame leaves the pending minimap capture alone");
        cage.transform.position = destination;
        messages.Inject(0, moved);
        Check(3, 2, "the late cage position refreshes the guest map without repeating the notice");
        messages.Inject(0, moved);
        Check(3, 2, "the settled cage needs no more refreshes");

        Game.CurrentGameState.Value = GameState.InLobby;
        Game.CurrentGameState.Value = GameState.InGame;
        messages.Inject(0, moved);
        Check(3, 2, "the previous round cannot refresh the guest map");
        var rematch = (byte[])moved.Clone();
        BitConverter.GetBytes(_epoch == 1 ? 2u : 1u).CopyTo(rematch, 0);
        Game.RatCage = null;
        messages.Inject(0, rematch);
        Game.RatCage = cage;
        Check(3, 2, "a new round waits for its own cage");
        MinimapCamera.instance = null;
        messages.Inject(0, rematch);
        MinimapCamera.instance = map;
        Check(3, 3, "a new round announces the same site even before the map camera is ready");
        messages.Inject(0, rematch);
        Check(4, 3, "the new round refreshes the same point once the camera is ready");
    }
}
