using System;
using System.Collections.Generic;
using System.IO;
using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using RatLab.Advanced;
using RatLab.API;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace RatLab.Practice;

#if !RATLAB_TEST_ROOM
[BepInPlugin(Id, "Rat Lab Solo Practice", BuildInfo.Version)]
#endif
[HarmonyPatch]
public sealed partial class Room : BaseUnityPlugin
{
#if !RATLAB_TEST_ROOM
    private const string Id = "ratlab.practice";
    private const string LaunchFlag = "-ratlab-practice", Marker = ".ratlab-solo", CheckFlag = "-ratlab-verify";
    internal static readonly bool Hub = TrainingRules.SelectHub(Environment.GetCommandLineArgs());
#endif
    internal static readonly TextTable Lessons = new(typeof(Room), "lessons");
    private static ManualLogSource _log;
    private string _phase;
    private bool _hosting, _loading, _checksStarted;
    private static bool _checking, _ready;
    private static (PracticeEntry Entry, bool KitchenRing) _pending;
    internal static bool Changing => _pending.Entry != null;
    internal static bool Ready => _ready && !Changing && Round.Active;
    private float _nextReport, _nextStart;
    private float _lastFrame;
    private static int _tauntFrame;
    internal static bool Quick = true;
    internal static bool Silent { get; private set; }
    internal static bool Enabled { get; private set; }
    internal static Course Current { get; private set; } = Course.Sprint;
    internal static bool LegacyChecks => _checking && !Hub;
    private static readonly bool AfterlifeCheck = HasArg("-ratlab-afterlife-check");
    private static readonly bool TarotCheck = HasArg("-ratlab-tarot-check");
    internal static readonly ChefTrial EntryTrial = Hub ? ChefTrial.None : TrainingRules.SelectTrial(Environment.GetCommandLineArgs());
#if !RATLAB_TEST_ROOM
    internal static readonly bool NorthSouth = !Hub && TrainingRules.SelectNorthSouth(Environment.GetCommandLineArgs());
    internal static readonly bool EntryDive = !Hub && TrainingRules.SelectDive(Environment.GetCommandLineArgs());
    internal static readonly bool EntryPhoneRelay = TrainingRules.SelectPhoneRelay(Environment.GetCommandLineArgs());
#endif
    internal static bool Dive => FlightPitchCourse.Root != null;
    internal static bool PropLesson => Current == Course.PuppetProp;
    internal static ChefTrial Trial { get; private set; }
    internal static bool RandomExile { get; private set; }
    internal static bool MoleLesson => Current == Course.Listening && Session.Style == ChefStyle.Shepherd;
    internal static bool GamblerLesson => Current == Course.Listening && Session.Style == ChefStyle.Gambler;
    internal static bool SeparateSeats => Current == Course.Listening &&
        Session.Style is ChefStyle.Scarecrow or ChefStyle.Shepherd or ChefStyle.Hunter or ChefStyle.Gambler;
    internal static bool ShowSkills =>
#if RATLAB_TEST_ROOM
        Current != Course.TestTask &&
#else
        !VariantLesson.Active && !ContentTrial.Active &&
        Current is not (Course.Branch or Course.Tubes or Course.Doors or Course.Remix or Course.Ring or
            Course.DrunkRun or Course.VaultSnack or Course.Toilets) &&
#endif
        !ReorderLab.Requested && Trial == ChefTrial.None && !TrainingRules.KitchenCourse(Current) &&
        !PhoneRelay.Active && !TrickLesson.Experimental &&
        Current is not (Course.Capture or Course.ClosingTime or Course.Sudoku or Course.Computer or
            Course.Annex or Course.Escort or Course.LockTrap);
    internal static bool HasArg(string flag) => Array.IndexOf(Environment.GetCommandLineArgs(), flag) >= 0;

    private void Awake()
    {
        if (!HasArg(LaunchFlag) || !File.Exists(Path.Combine(Paths.GameRootPath, Marker)))
            return;
        Enabled = true;
        _log = Logger;
        _checking = HasArg(CheckFlag);
        Plugin.PuzzleVariants = LegacyChecks;
        Silent = _checking || HasArg("-ratlab-silent");
        if (Silent)
        {
            AudioListener.pause = true;
            AudioListener.volume = 0;
        }
        RoleRuntime.Open(this);
#if RATLAB_TEST_ROOM
        // 测试房展示本版职业默认值，不改写旧副本的设置。
        Config.SaveOnConfigSet = false;
#endif
        BuiltInRoles.Register(this);
#if RATLAB_TEST_ROOM
        foreach (var setting in Config)
            setting.Value.BoxedValue = setting.Value.DefaultValue;
#endif
        new Harmony(Id).PatchAll(typeof(Room).Assembly);
        if (!Isolation.Installed(Id))
        {
            Enabled = false;
            Debug.LogError("Practice isolation unavailable. Check the empty profile and transport patches.");
            Application.Quit(4);
            return;
        }
        Application.runInBackground = true;
#if RATLAB_TRIALS
        if (LidarTrial.Asked)
            gameObject.AddComponent<LidarTrial>();
#endif
        if (_checking && Application.isBatchMode && HasArg("-ratlab-lightweight"))
            Application.targetFrameRate = 60;
        Phase("等待主菜单");
    }

    internal static void Trace(string message)
    {
        // 批处理退出时加载器的日志缓冲可能还没有落盘，直接走本次启动指定的 Unity 日志。
        if (_checking && Application.isBatchMode)
            Debug.Log("[RatLab.Practice] " + message);
        else
            _log.LogInfo(message);
    }
    internal static void Toast(string message)
    {
        NativeHud.Say(message);
        Trace(message);
    }

    private void Phase(string message)
    {
        if (_phase == message)
            return;
        _phase = message;
        Trace("Phase " + message);
    }

    private void Update()
    {
        if (!Enabled)
            return;
        var game = GameManager.instance;
        var canvas = GameCanvas.instance;
        if (PracticeHub.Open && (!game || game.CurrentGameState == null || !canvas || canvas.ShowLoadingScreen || !Round.Active ||
            (TransitionScreen.instance && TransitionScreen.instance.InTransition)))
            PracticeHub.Close();
        if (!game || !canvas || game.CurrentGameState == null || !game.NetworkManagerReal)
            return;
        var net = game.NetworkManagerReal;
        var screen = canvas.CurrentScreen;
        bool busy = !screen || canvas.ShowLoadingScreen || (TransitionScreen.instance && TransitionScreen.instance.InTransition);
        if ((!_ready || _checking) && Time.unscaledTime >= _nextReport)
        {
            _nextReport = Time.unscaledTime + 6f;
            Trace($"Status {SceneManager.GetActiveScene().name} / {game.CurrentGameState.Value} / {screen?.GetType().Name} / busy={busy} / host={net.IsHost} / rats={game.RatControllers.Count} / chefs={game.ChefControllers.Count}");
        }
        if (Time.unscaledTime < _nextStart)
            return;
        if (!net.IsListening)
        {
            if (_hosting || !(screen is StartScreen) || busy)
                return;
            if (Silent)
            {
                AudioListener.pause = true;
                AudioListener.volume = 0;
                GameSettings.Current.MasterVolume = 0;
                if (FMODUnity.RuntimeManager.IsInitialized)
                    FMODUnity.RuntimeManager.GetBus("bus:/").setMute(true);
            }
            _hosting = true;
            Isolation.Report();
            Phase("启动本地练习房");
            net.NetworkConfig.NetworkTransport = net.gameObject.AddComponent<LocalOnly>();
            if (!net.StartHost())
            { Phase("无法启动本地房间"); return; }
            _nextStart = Time.unscaledTime + 1f;
            return;
        }
        if (!net.IsHost || !(net.NetworkConfig.NetworkTransport is LocalOnly) || net.ConnectedClientsIds.Count != 1)
            return;

        if (game.CurrentGameState.Value == GameState.InLobby)
        {
            if (_ready)
            {
                EndMap();
                FieldEffects.Clear();
                ReorderLab.Choice = 0;
                // 从原版暂停页返厅时，旧课已结束。新餐厅打开菜单无需再次换场。
                Current = Course.Sprint;
            }
            _ready = false;
            if (_loading || busy || SceneManager.GetActiveScene().name != game.LobbyScene ||
                !game.GetControlledPlayerController())
                return;
            _loading = true;
            if (Changing)
                ReorderLab.Choice = _pending.Entry.ReorderChoice;
            Phase("载入餐厅 · 1 名厨师与 4 只老鼠");
            game.GameModeVar.Value = GameMode.Versus;
            game.InTestModeVar.Value = true;
            game.ChefClientIdVar.Value = GameManager.CHEF_RANDOM;
            game.CageOpenTimeVar.Value = 4f;
            // 返厅时原版按日期重设主题。仅在明确指定时覆盖，初次加载和换课重载共用此处。
            if (HasArg("-ratlab-regular"))
                game.LevelThemeVar.Value = LevelTheme.Regular;
            else if (HasArg("-ratlab-holidays"))
                game.LevelThemeVar.Value = LevelTheme.Holidays;
            GameSettings.Current.SkipIntro = true;
            game.StartGameServerRpc();
            return;
        }
        if (!Round.Active || busy)
            return;
        if (screen is IntroScreen)
        {
            canvas.SetScreen<GameScreen>();
            return;
        }
        if (_ready && !LegacyChecks)
        {
            PracticeFocus.Tick();
            if (PracticeFocus.Blocked || !Ready)
                return;
        }
        if (ReorderLab.Requested)
        {
            if (screen is not GameScreen)
                return;
#if !RATLAB_TEST_ROOM
            // 旧巡回任务检查不走后面的 Jobs.Tick。
            if (_ready && ReorderLab.CircuitActive)
                ServiceTask.Tick();
#endif
            if (!_ready)
            {
                if (!game.RatCage || game.RatControllers.Count < 4 || game.ChefControllers.Count == 0)
                    return;
                _ready = true;
                _loading = false;
                _pending = default;
                Round.Id++;
                Session.Epoch = (uint)Round.Id;
                ReorderLab.Bind(game);
                bool loaded = RatLab.Rooms.NativeReorder.Active;
#if RATLAB_TEST_ROOM
                loaded |= MapTour.Original;
#else
                if (LegacyChecks)
                {
                    StartCoroutine(ReorderChecks.Run());
                    return;
                }
#endif
                if (!loaded)
                {
                    ReorderLab.Choice = 0;
                    Exercises.Bind(game);
                    ShowMapFailure();
                }
            }
            else if (!LegacyChecks && PracticeFocus.Focused &&
                !(canvas.ModalScreen && canvas.ModalScreen.gameObject.activeInHierarchy))
                ReorderLab.Tick();
            return;
        }
#if !RATLAB_TEST_ROOM
        if (_ready && Current == Course.Toilets && RoomChecks.TestingBonus)
            BonusOvens.Tick();
#endif
        // 练习的两个席位共用一套输入。等原版真正放手后才交给新内鬼。
        if (_ready && MoleLesson && Shepherd.Recruit is RatController recruit && recruit &&
            recruit.IsSpawned && recruit != Exercises.Mole && !recruit.IsHeldByChef && !Exercises.Chef.HeldRat)
        {
            Exercises.EnterMole(recruit);
            Refresh();
        }
        if (_ready && MoleLesson && Exercises.MoleDown && Exercises.Mole.IsControlled)
        {
            Exercises.ControlMole(false);
            Refresh();
        }
        if (_ready && Current == Course.Spirit && !Projection.Active && !Exercises.Mice[0].IsControlled)
            Exercises.FollowControlledRat();
        if (_ready && Current is Course.Tarot or Course.Wildcard)
            Exercises.FollowRevivedRat();
        if (_ready && !TrainingRules.KitchenCourse(Current) && Jobs.Tick())
            Refresh();
#if RATLAB_TEST_ROOM
        if (_ready && ExileDrill.Active)
            ExileDrill.Tick();
#endif
        if (BowlRound.Active)
            BowlRound.Tick();
        if (!(screen is GameScreen))
            return;
        if (!_ready)
        {
            if (!game.RatCage || game.RatControllers.Count < 4 || game.ChefControllers.Count == 0)
                return;
            _ready = true;
            _loading = false;
            Phase("餐厅练习房已就绪");
            Exercises.Bind(game);
            if (Changing)
            {
                var pending = _pending;
                _pending = default;
                var entry = pending.Entry;
#if RATLAB_TEST_ROOM
                if (TestTasks.IsEntry(entry))
                {
                    if (!TestTasks.Start(entry))
                        ShowMapFailure();
                }
                else if (AnnexTour.IsEntry(entry))
                {
                    if (!AnnexTour.Start(entry))
                        ShowMapFailure();
                }
#else
                if (entry == PracticeCatalog.Ring)
                    Select(Course.Ring, kitchenRing: pending.KitchenRing);
                else if (entry == PracticeCatalog.Vault)
                    Select(Course.VaultSnack);
#endif
                else if (!entry.Enter())
                    ShowMapFailure();
            }
#if RATLAB_TEST_ROOM
            else
                OpenTestRoom();
#else
            else if (HasArg("-ratlab-bowls-check") || HasArg("-ratlab-bowl-room"))
                StartHunters(ChefStyle.Gambler);
            else if (Hub)
            {
                PracticeCatalog.At(0, 0).Enter();
                PracticeHub.Show();
            }
            else if (EntryTrial != ChefTrial.None)
                StartTrial(EntryTrial);
            else if (NorthSouth)
                RemixLab.Select(RatLab.Rooms.NativeRemix.NorthSouth, 0);
            else if (EntryDive)
                StartDive();
            else if (EntryPhoneRelay)
                StartPhoneRelay();
            else if (ContentTrial.Entry.HasValue)
                ContentTrial.Start();
            else if (_checking)
                Select(Course.Sprint);
            else if (HasArg("-ratlab-template"))
            {
                var args = Environment.GetCommandLineArgs();
                int index = Array.IndexOf(args, "-ratlab-template") + 1;
                BranchLab.LoadDrawing(index < args.Length ? args[index] : "", fallback: true);
            }
            else if (HasArg("-ratlab-mirror-swap"))
                Select(Course.Sprint, trick: TrickMode.MirrorSwap);
            else if (HasArg("-ratlab-decoy-burst"))
                Select(Course.Sprint, trick: TrickMode.DecoyBurst);
            else if (HasArg("-ratlab-sorting"))
                AnnexLab.Select(2, 0);
            else if (HasArg("-ratlab-storage-turn"))
                AnnexLab.Select(3, 0);
            else if (HasArg("-ratlab-office-turn"))
                AnnexLab.Select(4, 0);
            else if (HasArg("-ratlab-mousepassage"))
                RemixLab.Select(RatLab.Rooms.NativeRemix.MousePassage, 0);
            else if (HasArg("-ratlab-doubleloop"))
                RemixLab.Select(RatLab.Rooms.NativeRemix.DoubleLoop, 0);
            else if (HasArg("-ratlab-shepherd"))
                StartHunters(ChefStyle.Shepherd);
            else if (HasArg("-ratlab-warden"))
                StartHunters(ChefStyle.Scarecrow);
            else if (HasArg("-ratlab-hunter"))
                StartHunters(ChefStyle.Hunter);
            else if (HasArg("-ratlab-gambler"))
                StartHunters(ChefStyle.Gambler);
            else if (HasArg("-ratlab-tarot"))
                Select(Course.Tarot);
            else if (PoisonDrill.Requested)
                Select(Course.Capture);
            else
                Select(HasArg("-ratlab-puppet") ? Course.PuppetAlly :
                    HasArg("-ratlab-spirit") ? Course.Spirit :
                    HasArg("-ratlab-rescue") || LidarTrial.Asked ? Course.Rescue :
                    HasArg("-ratlab-cloak") ? Course.Cloak :
                    HasArg("-ratlab-remix") ? Course.Remix :
                    HasArg("-ratlab-escort") ? Course.Escort :
                    HasArg("-ratlab-annex") ? Course.Annex :
                    HasArg("-ratlab-tubes") ? Course.Tubes :
                    HasArg("-ratlab-branch") ? Course.Branch :
                    HasArg("-ratlab-layout") ? Course.Layout :
                    HasArg("-ratlab-drunk-run") ? Course.DrunkRun :
                    HasArg("-ratlab-vault-snack") ? Course.VaultSnack :
                    HasArg("-ratlab-struggle") ? Course.Struggle :
                    HasArg("-ratlab-traps") ? Course.Traps :
                    HasArg("-ratlab-computer") ? Course.Computer :
                    HasArg("-ratlab-toilets") ? Course.Toilets :
                    HasArg("-ratlab-kitchen") ? Course.TwinOvens : Course.Swap);
            if (_checking && !_checksStarted)
            {
                _checksStarted = true;
                StartCoroutine(RoomChecks.Run());
            }
#endif
            return;
        }
        bool playing = _checking || Application.isFocused;
        if (playing && (!LegacyChecks || BowlRound.Enabled || AfterlifeCheck && Current == Course.Spirit ||
#if RATLAB_TRIALS
            ContentTrial.Active ||
#endif
            TarotCheck && Current == Course.Tarot ||
            EntryTrial != ChefTrial.None && Trial == EntryTrial) &&
            !(canvas.ModalScreen && canvas.ModalScreen.gameObject.activeInHierarchy))
            HandleInput(InputController.instance, net.LocalClientId);
        if (Changing)
            return;

        if (TrickLesson.Experimental)
            TrickLesson.Tick();
        if (playing)
        {
            if (Current == Course.Wisp)
                WispLesson.Tick();
#if !RATLAB_TEST_ROOM
            else if (Current == Course.DrunkRun)
                DrunkRun.Tick();
            else if (ContentTrial.NightShift)
                NightShiftTrial.Tick();
#endif
            switch (Trial)
            {
                case ChefTrial.Exile:
                    ExileLab.Tick();
                    break;
                case ChefTrial.Duel:
#if RATLAB_TEST_ROOM
                    LaserDrill.Tick();
#else
                    DuelLab.Tick();
#endif
                    break;
                case ChefTrial.Orders:
                    OrdersLab.Tick();
                    break;
            }
        }
        Exercises.Observe(playing);
        if (Time.unscaledTime - _lastFrame >= 0.15f)
        {
            _lastFrame = Time.unscaledTime;
            Refresh();
        }
    }

    private static void HandleInput(InputController input, ulong localClientId)
    {
        // 老验证脚本从原版输入注入按键，手动练习的 H / R 由菜单统一判定。
        if (LegacyChecks && input.GetKeyDown(Key.R))
        {
            Retry();
            return;
        }
        if (input.GetKeyDown(Key.G))
            Assist(Key.G);
        else if (input.GetKeyDown(Key.T))
            Assist(Key.T);
        else if (input.GetKeyDown(Key.Y))
            Assist(Key.Y);
        else if (input.GetKeyDown(Key.V))
            Assist(Key.V);
    }

    internal static void Retry()
    {
        if (!Ready)
            return;
        var variant = TaskFeatures.None;
#if RATLAB_TEST_ROOM
        if (TestTasks.Active)
        {
            TestTasks.Retry();
            return;
        }
        if (MapTour.Active)
        {
            MapTour.Retry();
            return;
        }
        if (AnnexTour.Active)
        {
            AnnexTour.Retry();
            return;
        }
#else
        if (ContentTrial.Active)
        {
            ContentTrial.Start();
            return;
        }
        variant = VariantLesson.Current;
        if (Current == Course.Ring)
        {
            ChangeMap(PracticeCatalog.Ring, kitchenRing: RingRun.Site == 7);
            return;
        }
        if (Current == Course.VaultSnack)
        {
            ChangeMap(PracticeCatalog.Vault);
            return;
        }
#endif
        if (ReorderLab.Requested || RandomExile)
            PracticeCatalog.Current?.Enter();
        else if (PhoneRelay.Active)
            StartPhoneRelay();
        else if (Current == Course.Wisp)
            WispLesson.Retry();
        else
            Select(Current, variant: variant, trick: TrickLesson.Mode, trial: Trial, dive: Dive);
    }

    // 菜单与课内按键复用同一个入口，不在游玩时监听数字、地图或标点选课。
    internal static void Assist(Key key)
    {
        if (!Ready || PracticeHub.Open)
            return;
#if RATLAB_TEST_ROOM
        if (SabotageDrill.Active && key == Key.G)
        {
            SabotageDrill.Next();
            return;
        }
        if (TestTasks.Active || ExileDrill.Participant)
            return;
        if (MapTour.Active)
        {
            MapTour.Assist(key);
            return;
        }
        if (Current == Course.Capture)
        {
            RescueDrill.Assist(key);
            return;
        }
#else
        if (ContentTrial.Active)
        {
            ContentTrial.Assist(key);
            return;
        }
        if (LidarTrial.Asked && Current == Course.Rescue)
        {
            if (key == Key.G)
                LidarTrial.SwitchSide();
            return;
        }
        if (VariantLesson.Active || Current is Course.Doors or Course.DrunkRun or Course.VaultSnack)
            return;
#endif
        if (PhoneRelay.Active)
        {
            if (key == Key.G)
                PhoneRelay.ToggleDifficulty();
            return;
        }
        if (key == Key.G && Plugin.FastPoison && Exercises.Chef.HeldObject)
            return;
        if (ReorderLab.Requested)
        {
            if (key == Key.V)
                ReorderLab.SwitchSide();
            return;
        }
#if !RATLAB_TEST_ROOM
        if (Current == Course.Ring)
        {
            if (key == Key.G)
                ChangeMap(PracticeCatalog.Ring, kitchenRing: RingRun.Site == 10);
            return;
        }
        if (Current == Course.Toilets)
        {
            if (key == Key.G)
                Exercises.ToiletG();
            else if (key == Key.T)
                Exercises.ToiletT();
            return;
        }
        if (Current == Course.Remix)
        {
            if (key == Key.G)
                RemixLab.Next();
            else if (key == Key.T)
                RemixLab.Focus();
            else if (key == Key.Y)
                RemixLab.Bell();
            else if (key == Key.V)
                RemixLab.SwitchSide();
            return;
        }
        if (Current == Course.Tubes)
        {
            if (key == Key.G)
                TubeLab.Next();
            else if (key == Key.T)
                TubeLab.Focus();
            return;
        }
        if (Current == Course.Branch)
        {
            if (key == Key.G)
                BranchLab.Next();
            else if (key == Key.T)
                BranchLab.Focus();
            else if (key == Key.V)
                BranchLab.SwitchSide();
            else if (key == Key.Y)
                BranchLab.ShowMap = !BranchLab.ShowMap;
            return;
        }
#endif
        if (Current == Course.Wisp)
        {
            WispLesson.Assist(key);
            return;
        }
        if (Current == Course.Tarot)
        {
            if (key == Key.G)
                Exercises.ToggleTarotPartner();
            else if (key == Key.T)
                PracticeHub.PickTarot();
            else if (key == Key.Y)
                Exercises.ToggleTarotCage();
            return;
        }
        if (Dive)
        {
            if (key == Key.G)
                FlightPitchCourse.Assist();
            else if (key == Key.T)
                FlightPitchCourse.Kitchen();
            return;
        }
        if (Trial != ChefTrial.None)
        {
            if (Trial == ChefTrial.Exile)
                ExileLab.Assist(key);
            else if (Trial == ChefTrial.Orders)
                OrdersLab.Assist(key);
            return;
        }
        if (Current == Course.Sprint && key == Key.G)
        {
#if !RATLAB_TEST_ROOM
            TrickLesson.Next();
#endif
            return;
        }
        if (TrickLesson.Experimental)
            return;
        if (Current == Course.Sprint && key == Key.Y)
        {
            Exercises.TryCoverTrickster();
            return;
        }
        if (Current == Course.Listening && Session.Style == ChefStyle.Scarecrow && key == Key.Y)
        {
            // 扣鼠后只切换现有双方，避免重新布场时把手中的鼠提前放走。
            if (Exercises.Chef.IsControlled && Sentry.Holding)
            {
                if (!Sentry.Held(Exercises.Mice[0]))
                    return;
                Exercises.SwitchSide();
            }
            else
                Exercises.SentryY();
            Refresh();
            return;
        }
        if (Current == Course.Annex)
        {
            if (key == Key.G)
                AnnexLab.Next();
            else if (key == Key.T)
                AnnexLab.Focus();
#if !RATLAB_TEST_ROOM
            else if (key == Key.Y)
                AnnexLab.Bell();
#endif
            else if (key == Key.V)
                AnnexLab.SwitchSide();
            return;
        }
        if (Current is Course.Escort or Course.Struggle && key == Key.V)
        {
            Select(Current == Course.Escort ? Course.Struggle : Course.Escort);
            return;
        }
        if (Current == Course.Escort)
        {
            if (key == Key.G)
                Exercises.EscortPull();
            else if (key == Key.T)
                Exercises.TogglePulls();
            return;
        }
        if (Current == Course.Struggle)
        {
            if (key == Key.G)
                Exercises.StruggleG();
            else if (key == Key.Y)
                Exercises.StruggleY();
            return;
        }
        if (Current == Course.Traps)
        {
            if (key == Key.G)
                Exercises.TrapG();
            else if (key == Key.T)
                Exercises.TrapT();
            return;
        }
        if (Current == Course.LockTrap)
        {
            if (key == Key.T)
                Exercises.LockTrapT();
            return;
        }
        if (Current == Course.Computer)
        {
            if (key == Key.T)
                Exercises.FocusStation(4);
            return;
        }
        if (TrainingRules.PuppetCourse(Current))
        {
            if (key == Key.T && !PropLesson && !Exercises.UsingPuppetItem)
                PuppetPracticeView.Toggle();
            else if (key == Key.Y && PropLesson)
                Exercises.NextProp();
            else if (key == Key.Y)
                Exercises.StunAlly();
            else if (key == Key.G)
                Exercises.Assist(Current);
            return;
        }
        if (Current == Course.Cloak)
        {
            if (key == Key.G)
                TryChefSkill();
            return;
        }
        if (TrainingRules.KitchenCourse(Current))
        {
            if (key == Key.G)
                KitchenG();
            else if (key == Key.T)
                KitchenT();
            return;
        }
        if (Current == Course.Listening && key == Key.V)
        {
            StartHunters(TrainingRules.NextStyle(Session.Style));
            Toast(NativeHud.StyleName(Session.Style));
            return;
        }
#if !RATLAB_TEST_ROOM
        else if (key == Key.V)
        {
            Quick = !Quick;
            Toast(Quick ? Lessons["rescue.enabled"] : Lessons["rescue.disabled"]);
        }
#endif
        if (GamblerLesson)
        {
            if (key == Key.T)
                Exercises.SwitchGambleView();
            else if (key == Key.G)
                Exercises.StageGamble();
            return;
        }
        if (TrainingRules.HunterCourse(Current, Session.Style))
        {
            if (MoleLesson && key == Key.Y)
                HunterY();
            else if (key == Key.G)
                HunterG();
            else if (key == Key.T)
                HunterT();
            return;
        }
        if (Projection.Active && Current is Course.Spirit or Course.Wildcard)
        {
            if (key == Key.Y)
                Exercises.PrepareVessel();
            else if (key == Key.T)
                Exercises.TradeBody();
            else if (key == Key.G && Current == Course.Wildcard && Exercises.Chef.HeldObject)
                Exercises.WildcardAssist();
            else if (key == Key.G)
                Exercises.Assist(Course.Spirit);
            return;
        }
        if (Current == Course.Spirit || Current == Course.Wildcard &&
            Exercises.Mice[0].RatStateVar.Value == RatController.RatState.Dead)
        {
            if (key == Key.G && Exercises.CanPracticeDeath)
                Exercises.Mice[0].KillMeServerRpc();
            else if (key == Key.Y && Exercises.AfterlifeGhost)
                Exercises.PrepareVessel();
            else if (key == Key.T && Exercises.Mice[0].IsControlled && !Exercises.Mice[0].IsStunnedOrDead())
                Exercises.ToCage();
            return;
        }
        if (Current == Course.Wildcard)
        {
            if (key == Key.G)
                Exercises.WildcardAssist();
            if (key == Key.T)
            {
                if (Exercises.CurrentJob == Job.Glider)
                    Exercises.ToWall();
                else
                    Exercises.ToCage();
            }
            return;
        }
        if (Current is Course.Swap or Course.Thunder && key == Key.G)
        {
            if (Current == Course.Swap)
                Exercises.SwapScene = (Exercises.SwapScene + 1) % 3;
            else
                Exercises.HoldCheese = !Exercises.HoldCheese;
            Select(Current);
        }
        else if (Current == Course.RescueRelay && key == Key.G)
        {
            Exercises.OtherApproach = !Exercises.OtherApproach;
            Select(Current);
        }
        else if (Current is not (Course.ClosingTime or Course.RescueRelay))
        {
            if (Current == Course.Flight && key == Key.T)
                Exercises.ToWall();
            else if (Current == Course.Layout && key == Key.T)
                Exercises.NextTable();
            else if (Current == Course.Layout && key == Key.Y)
                Exercises.FocusStation(Restaurant.Station(GameGoal.PushBottle));
            else if (!Projection.Active && key == Key.T)
                Exercises.ToCage();
            if (key == Key.G)
            {
                if (Current == Course.Layout)
                    Select(Current);
                else if (Current == Course.Rescue)
                    Exercises.Wall();
                else
                    Exercises.Assist(Current);
                Refresh();
            }
        }
    }

    internal static void StartHunters(ChefStyle style)
    {
        if (!Round.Active)
            return;
        Session.Style = style;
        Select(Course.Listening);
    }

    internal static void HunterG()
    {
        if (!Round.Active || !TrainingRules.HunterCourse(Current, Session.Style))
            return;
        if (Session.Style == ChefStyle.Hunter)
        {
            Exercises.NextHuntTier();
            return;
        }
#if RATLAB_TEST_ROOM
        if (!ChefDrills.CanSwitchMole)
#else
        if (MoleLesson && Shepherd.Recruit && Exercises.Chef.HeldRat == Shepherd.Recruit)
#endif
            return;
        if (MoleLesson && Exercises.Mole && Exercises.Mole.IsSpawned)
        {
            Exercises.ControlMole(!Exercises.Mole.IsControlled);
            Refresh();
            return;
        }
        Select(Current);
    }

    internal static void HunterT()
    {
        if (Round.Active && TrainingRules.HunterCourse(Current, Session.Style))
            Exercises.PlaceHunterTargets();
    }

    internal static void HunterY()
    {
        if (!Round.Active || !MoleLesson)
            return;
#if RATLAB_TEST_ROOM
        if (!ChefDrills.CanFeedMole)
            return;
#endif
        Exercises.MoleY();
        Refresh();
    }

    internal static void KitchenG()
    {
        if (!Round.Active || !TrainingRules.KitchenCourse(Current))
            return;
        Exercises.AlternateCounter = !Exercises.AlternateCounter;
        Select(Current);
    }

    internal static void KitchenT()
    {
        if (!Round.Active)
            return;
        switch (Current)
        {
            case Course.TwinOvens:
                TwinOvens.FocusNext();
                break;
            case Course.PrepCounter:
                Exercises.Reset(Current, !Exercises.CounterMouse);
                Refresh();
                break;
        }
    }

    internal static bool Afterlife => GameManager.instance &&
        GameManager.instance.GetControlledPlayerController() is GhostController ghost &&
        LocalView.TryGetActorFrame(ghost, out var state) && state.Job is Job.Medium or Job.Tarot && state.BoostUntil == 0;

    internal static bool PressMedium()
    {
        var before = GameManager.instance.GetControlledPlayerController();
        RoleRuntime.Press(RoleRuntime.Of(Job.Medium));
        if (GameManager.instance.GetControlledPlayerController() == before)
            return false;
        Exercises.FollowControlledRat();
        return true;
    }

    internal static bool ReturnSpirit(ulong owner)
    {
        if (GameManager.instance.GetControlledPlayerController() is not GhostController ghost ||
            ghost.OwnerClientId != owner)
            return false;
        Session.Wire.Press(new RolePress(RoleKeys.Of(Job.Medium), ghost.NetworkManager.ServerTime.Time,
            ghost.FirstPersonCameraPosition.position, ghost.FirstPersonCameraPosition.forward, 0));
        if (GameManager.instance.GetControlledPlayerController() == ghost)
            return false;
        Exercises.FollowControlledRat();
        return true;
    }

    // 菜单明确选随机或单练。调绳速、切换记单模式只重建当前挑战，保留原入口。
    internal static void StartTrial(ChefTrial trial, bool? randomExile = null) =>
        Select(Course.Sprint, trial: trial, randomExile: randomExile ?? (RandomExile && Trial == trial));
    internal static void StartDive() => Select(Course.Flight, dive: true);
    internal static void StartPhoneRelay() => Select(Course.Layout, phoneRelay: true);

    internal static void Select(Course course, Func<Job, bool> enabled = null, TaskFeatures variant = TaskFeatures.None,
        TrickMode trick = TrickMode.Original, ChefTrial trial = ChefTrial.None, bool dive = false, bool randomExile = false,
        bool phoneRelay = false, bool kitchenRing = false, bool contentTrial = false)
    {
        if (!Round.Active || ReorderLab.Requested || Changing)
            return;
        if (!LegacyChecks && variant != TaskFeatures.None)
            return;
#if !RATLAB_TEST_ROOM
        if (!LegacyChecks && course == Course.Doors)
            return;
#endif
        if (phoneRelay && (course != Course.Layout || variant != TaskFeatures.None ||
            trial != ChefTrial.None || dive || trick != TrickMode.Original))
            return;
        bool twoDigits = phoneRelay && PhoneRelay.TwoDigits;
        EndMap(keepTarot: course == Course.Tarot);
        if (!LegacyChecks)
        {
            var screen = GameCanvas.instance.GetScreen<GameScreen>();
            if (screen && screen.EmoteMenu && screen.EmoteMenu.IsActive)
                screen.EmoteMenu.IsActive = false;
        }
#if !RATLAB_TEST_ROOM
        if (course != Course.Branch)
            BranchLab.ForgetDrawing();
#endif
        Current = course;
        if (course == Course.Cloak)
            Session.Style = ChefStyle.Cloak;
        Round.Id++;
        _tauntFrame = -1;
        // 每次从快捷方式直达的课次相同。电话练习单独抽种子，避免重开游戏总是同一串号码。
        Session.Epoch = phoneRelay ? (uint)UnityEngine.Random.Range(1, int.MaxValue) : (uint)Round.Id;
        bool special =
#if RATLAB_TEST_ROOM
            course is Course.TestTask or Course.Capture ||
#else
            contentTrial || LidarTrial.Asked || course is Course.Ring or Course.DrunkRun or Course.VaultSnack or Course.Branch or
                Course.Tubes or Course.Remix or Course.Doors ||
#endif
            course is Course.LockTrap or Course.Annex ||
            phoneRelay || trial != ChefTrial.None || variant != TaskFeatures.None || trick != TrickMode.Original;
        var job = special ? Job.None : course switch
        {
            Course.Sprint => Job.Trickster,
            Course.Escape => Job.Fighter,
            Course.Flight => Job.Glider,
            Course.Spirit => Job.Medium,
            Course.Wildcard => Job.Wildcard,
            Course.Tarot => Job.Tarot,
            Course.PuppetAlly or Course.PuppetCorpse or Course.PuppetProp => Job.Puppeteer,
            Course.Thunder => Job.Shaman,
            Course.Struggle => Exercises.StruggleJob,
            Course.Wisp => Job.Wisp,
            Course.Escort or Course.Dodge => Job.None,
#if !RATLAB_TEST_ROOM
            Course.Toilets => Job.None,
#endif
            Course.Traps or Course.Computer => Job.None,
            Course.Swap or Course.RescueRelay => Job.Magician,
            _ when TrainingRules.KitchenCourse(course) => Job.None,
            _ => Job.Scout
        };
        ulong player = GameManager.instance.NetworkManagerReal.LocalClientId;
        Capture.Reset();
        Capture.GuardThisRound();
        Session.ResetReport();
        var roster = new Dictionary<ulong, Job> { [player] = job };
        if (SeparateSeats)
        {
            roster.Clear();
            // 切到侦察员时，守望者仍要用自己的席位推进巡逻和扣留。
            foreach (var rat in Exercises.Mice)
                roster[Plugin.Seat(rat)] = Session.Style == ChefStyle.Scarecrow && rat == Exercises.Mice[0] ? Job.Scout : Job.None;
        }
        // 单机陪练共享房主的网络所有权。抽签只需知道有队友，不另授予它们技能。
        if (course == Course.Wildcard)
            for (int i = 1; i < Exercises.Mice.Length; i++)
                roster[ulong.MaxValue - (ulong)i] = Job.None;
        var style = trial == ChefTrial.Duel ? ChefStyle.Gunslinger :
            special ? ChefStyle.None : course is Course.Listening or Course.Cloak ? Session.Style :
            course is Course.Traps or Course.Struggle or Course.Escort ? ChefStyle.None : ChefStyle.Listen;
        Jobs.Start(roster, new Dictionary<ulong, ChefStyle> { [player] = style },
            course == Course.Layout && !special ? Restaurant.Draw(true, true) : 0, enabled,
            cageHunger: LegacyChecks && AfterlifeCheck && course == Course.Spirit);
        RoleRuntime.Launch();
        NativeHud.Reset();
        if (TrainingRules.KitchenCourse(course))
            PrepCounter.Place(Exercises.AlternateCounter);
        else
            PrepCounter.Clear();
        Exercises.Reset(course, variant: variant, phoneRelay: phoneRelay);
#if RATLAB_TEST_ROOM
        if (ExileDrill.Active)
            ExileDrill.Start();
        if (course == Course.Capture)
            RescueDrill.Start();
#else
        if (Plugin.FastPoison)
            PoisonDrill.Stage();
#endif
        if (course == Course.Wisp)
            WispLesson.Start();
        if (course == Course.Sprint && trick != TrickMode.Original)
            TrickLesson.Begin(trick);
        bool stage = phoneRelay || dive || trial != ChefTrial.None || course == Course.Annex;
#if !RATLAB_TEST_ROOM
        if (course == Course.Doors)
            DoorLesson.Start();
        stage |= contentTrial || course is Course.Branch or Course.Tubes or Course.Remix or Course.Ring or
            Course.DrunkRun or Course.VaultSnack;
#endif
        if (stage)
        {
            try
            {
                Trial = trial;
                RandomExile = randomExile && trial is ChefTrial.Exile or ChefTrial.Orders;
                if (phoneRelay)
                {
                    if (!PhoneRelay.Begin(twoDigits))
                        throw new InvalidOperationException("Phone relay is unavailable in this restaurant.");
                }
                else if (dive)
                    FlightPitchCourse.Enter();
                else if (trial == ChefTrial.Exile)
                    ExileLab.Start();
                else if (trial == ChefTrial.Duel)
#if RATLAB_TEST_ROOM
                    LaserDrill.Start();
#else
                    DuelLab.Start();
#endif
                else if (trial == ChefTrial.Orders)
                    OrdersLab.Start();
                else if (course == Course.Annex)
                    AnnexLab.Start();
#if !RATLAB_TEST_ROOM
                else if (contentTrial)
                    ContentTrial.Begin();
                else if (course == Course.Remix)
                    RemixLab.Start();
                else if (course == Course.Tubes)
                    TubeLab.Start();
                else if (course == Course.Branch)
                    BranchLab.Start();
                else if (course == Course.Ring && !RingRun.Begin(kitchenRing))
                    throw new InvalidOperationException("Ring delivery is unavailable in this restaurant.");
                else if (course == Course.DrunkRun && !DrunkRun.Begin())
                    throw new InvalidOperationException("Beer taps are unavailable in this restaurant.");
                else if (course == Course.VaultSnack && !VaultSnack.Begin())
                    throw new InvalidOperationException("The secret room is unavailable in this restaurant.");
#endif
            }
            catch (Exception error)
            {
                Trace((trial == ChefTrial.None ? course.ToString() : trial.ToString()) + " could not start: " + error);
                Select(Course.Layout);
                Toast(Lessons[phoneRelay ? "relay.unavailable" : "map.failed"]);
                return;
            }
        }
        if (job == Job.Trickster)
            Exercises.PlaceDecoyTrial(Exercises.Mice[0]);
#if RATLAB_TRIALS
        if (LidarTrial.Asked)
            LidarTrial.Stage(course == Course.Rescue);
#endif
        Refresh();
        Trace(
#if RATLAB_TRIALS
            contentTrial ? "Set trial " + ContentTrial.Title :
#endif
            phoneRelay ? "Set course PhoneRelay" : dive ? "Set trial Dive" :
            trial == ChefTrial.None ? "Set course " + course : "Set trial " + trial);
    }

    internal static bool TryChefSkill()
    {
        if (!Round.Active || TrainingRules.KitchenCourse(Current) || GamblerLesson && !Exercises.Chef.IsControlled)
            return false;
        var role = RoleRuntime.Of(ChefSkills.Assigned(Exercises.Chef.OwnerClientId));
        if (role == null || !RoleRuntime.TryPracticeChefPress(Exercises.Chef, role))
            return false;
        Refresh();
        return true;
    }

    internal static void Refresh()
    {
        var player = GameManager.instance.GetControlledPlayerController();
        if (!player || !player.IsSpawned)
            return;
        if (player is GhostController && !Projection.Active && !LocalView.TryGetActorFrame(player, out _))
            Exercises.InheritRatName(player);
        LocalView.Receive(Jobs.State(player));
    }

    [HarmonyPrefix, HarmonyPatch(typeof(RatController), "FixedUpdate")]
    private static void Advance(RatController __instance)
    {
#if !RATLAB_TEST_ROOM
        if (Current == Course.DrunkRun && Ready)
            DrunkRun.BeforeMove(__instance);
#endif
        if (Ready && !ReorderLab.Requested && !Sentry.Held(__instance))
            Exercises.MoveDummy(__instance);
    }

    [HarmonyPrefix, HarmonyPatch(typeof(InputController), nameof(InputController.GetTauntTriggered))]
    private static bool AllowTaunt() => !TrainingRules.KitchenCourse(Current) || !Round.Active;

    [HarmonyPrefix, HarmonyPatch(typeof(RatController), nameof(RatController.TauntClientRpc))]
    private static void Use(RatController __instance)
    {
        if (!Ready || ReorderLab.Requested || TrainingRules.KitchenCourse(Current) || Exercises.Relay?.Finished == true ||
            !__instance.IsControlled || __instance.TimeSinceTaunt != 0 ||
            __instance.IsStunnedOrDead() || _tauntFrame == Time.frameCount)
            return;
        _tauntFrame = Time.frameCount;
        bool special = TrickLesson.Experimental && !__instance.IsHeldByChef;
        if (!(special ? TrickLesson.Use(__instance) : Jobs.Use(__instance)))
            return;
        Refresh();
        Trace($"Skill used in {Current}");
    }

    // 捡过的戒指、吃掉的奶酪和已开启的暗门都随原版餐厅重建。
    internal static bool NeedsReload(PracticeEntry entry) =>
#if RATLAB_TEST_ROOM
        TestTasks.Active || TestTasks.IsEntry(entry) || AnnexTour.Active || AnnexTour.IsEntry(entry) ||
#else
        entry == PracticeCatalog.Ring || entry == PracticeCatalog.Vault || Current is Course.Ring or Course.VaultSnack ||
#endif
        entry.ReorderChoice != 0 || ReorderLab.Requested;

    private static void ShowMapFailure()
    {
        Select(Course.Layout);
        PracticeHub.Show(mapFailed: true);
    }

    internal static bool ChangeMap(PracticeEntry entry, bool kitchenRing = false)
    {
        if (!Ready || LegacyChecks || entry == null || PracticeHub.Open || !NeedsReload(entry))
            return false;
        var game = GameManager.instance;
        PracticeHud.Hide();
        EndMap();
        if (!ReorderLab.Requested)
        {
            Exercises.LeaveRestaurant();
            Jobs.End();
            LocalView.Receive(default);
            PrepCounter.Clear();
#if !RATLAB_TEST_ROOM
            BranchLab.ForgetDrawing();
#endif
            Capture.Reset();
            Current = Course.Sprint;
        }
        Trace($"Changing restaurant to {entry.Id} choice={entry.ReorderChoice}");
        _pending = (entry, kitchenRing);
        _ready = false;
        game.ReturnToLobbyServerRpc();
        return true;
    }

    private static void EndMap(bool keepTarot = false)
    {
#if RATLAB_TEST_ROOM
        ExileDrill.End();
        TestTasks.Reset();
        if (Current == Course.Capture)
            RescueDrill.Reset();
#else
        ContentTrial.End();
        if (Current == Course.Capture)
            PoisonDrill.Clear();
#endif
        if (Current == Course.Tarot)
            Exercises.EndTarot(keepTarot);
        if (BowlRound.Active || Current == Course.Listening)
            BowlRound.Reset();
        BottleCheck.Reset();
        CageCheck.Reset();
        if (ReorderLab.Requested)
        {
            ReorderLab.Reset();
            return;
        }
        if (Current == Course.Wisp)
            WispLesson.End();
        if (Current is Course.Spirit or Course.Wildcard && Ready)
            Exercises.ResetPracticeDeath();
        if (Current == Course.LockTrap)
            Exercises.EndLockTrap();
        if (Current == Course.Traps)
        {
            SelfCare.Reset();
            CaughtTrap.Clear();
        }
        if (Current == Course.Flight)
        {
            if (Dive)
                FlightPitchCourse.Clear();
            else
                Movement.ResetWing();
        }
        switch (Trial)
        {
            case ChefTrial.Exile:
                ExileLab.End();
                break;
            case ChefTrial.Duel:
#if RATLAB_TEST_ROOM
                LaserDrill.End();
#endif
                DuelLab.End();
                break;
            case ChefTrial.Orders:
                OrdersLab.End();
                break;
        }
        Trial = ChefTrial.None;
        RandomExile = false;
        if (PhoneRelay.Active)
            PhoneRelay.End();
#if !RATLAB_TEST_ROOM
        if (Current == Course.Ring)
            Restaurant.Apply(0);
        else if (Current == Course.DrunkRun)
            DrunkRun.End();
        else if (Current == Course.VaultSnack)
            VaultSnack.End();
        else if (Current == Course.Branch)
            BranchLab.End();
        else if (Current == Course.Tubes)
            TubeLab.End();
        else if (Current == Course.Doors)
            DoorLesson.End();
        else if (Current == Course.Remix)
            RemixLab.End();
        if (VariantLesson.Active)
            VariantLesson.End();
#endif
        if (TrickLesson.Experimental)
            TrickLesson.End();
        if (Current == Course.Annex)
            AnnexLab.End();
    }

    private void OnDestroy()
    {
        if (!Enabled)
            return;
        var cleanup = new Cleanup();
        cleanup.Run(PracticeHub.Close);
        cleanup.Run(PracticeHud.Hide);
        cleanup.Run(() => EndMap());
        cleanup.Run(MoleResult.Clear);
        cleanup.Run(HudArt.ClearOutlinedMaterials);
        cleanup.Run(RoleIcons.Clear);
        cleanup.Finish();
    }

    private void LateUpdate()
    {
        if (!Enabled)
            return;
        TimingCheckHud.Tick();
        BottleCheck.Tick();
        CageCheck.Tick();
        var canvas = GameCanvas.instance;
        if (_ready && !LegacyChecks)
        {
            PracticeFocus.LateTick();
            if (PracticeHub.Open)
            {
                RoleRuntime.View.StopAim();
                if (BowlRound.Enabled)
                    BowlHud.Hide();
                if (Current == Course.Traps)
                    SelfCare.Draw(false);
                if (TrickLesson.Experimental)
                    TrickLesson.Cancel();
#if !RATLAB_TEST_ROOM
                BranchMap.Draw(false);
#endif
                PracticeHud.Hide();
                NativeHud.Hide();
#if RATLAB_TEST_ROOM
                SabotageDrill.Draw(false);
                PracticeMenu.DrawTestRoom();
#else
                PracticeMenu.Draw();
#endif
                return;
            }
        }
        bool inGame = _ready && Round.Active && canvas && !canvas.ShowLoadingScreen && canvas.CurrentScreen is GameScreen &&
            !(TransitionScreen.instance && TransitionScreen.instance.InTransition);
        // 暂停或切出窗口时取消瞄准，回来后不能把中途松开的键当作施放。
        bool controls = inGame && !PracticeFocus.Blocked && (_checking || Application.isFocused);
        if (!controls)
            RoleRuntime.View.StopAim();
#if RATLAB_TEST_ROOM
        SabotageDrill.Draw(controls);
#endif
        // 方向键、包扎和治疗判定共用正式入口。练习只补充焦点与菜单状态。
        if (Current == Course.Traps)
            SelfCare.Draw(controls);
        if (!inGame)
        {
            if (BowlRound.Enabled)
                BowlHud.Hide();
            if (TrickLesson.Experimental)
                TrickLesson.Cancel();
#if !RATLAB_TEST_ROOM
            BranchMap.Draw(false);
#endif
            PracticeHud.Hide();
            NativeHud.Hide();
            return;
        }
        if (ReorderLab.Requested)
        {
            if (!LegacyChecks)
                PracticeHud.DrawRestaurant();
            return;
        }
        // 试射室只用左键。测试房在餐厅瞄准时也走枪手的冲刺键。
        if (controls && (Trial != ChefTrial.Duel || DuelLab.CanRecall
#if RATLAB_TEST_ROOM
            || LaserDrill.Aiming
#endif
            ))
        {
#if !RATLAB_TEST_ROOM
            if (ContentTrial.Active)
            {
                if (!canvas.ModalScreen || !canvas.ModalScreen.gameObject.activeInHierarchy)
                    ContentTrial.Press();
            }
            else
#endif
                LocalView.SendAimed();
        }
        if (BowlRound.Enabled)
        {
            PracticeHud.Hide();
            // Hide 也会清掉刚由 GamblerView.OnAim 画在厨师脚下的圈。
            if (!RoleRuntime.View.Aiming)
                NativeHud.Hide();
            BowlHud.Draw();
            return;
        }
        PracticeHud.Draw(Current);
#if !RATLAB_TEST_ROOM
        if (Current == Course.Branch)
            BranchMap.Draw(BranchLab.ShowMap, InputController.instance.GetShowTodo());
#endif
        // 本课保留鼠夹预览和伤势反馈，不显示职业技能栏。
        if (Current == Course.LockTrap && LocalView.TryGetActorFrame(GameManager.instance.GetControlledPlayerController(), out var frame))
            TrapView.Draw(frame);
#if RATLAB_TEST_ROOM
        // Hide 也会摘掉枪口瞄准器。餐厅里保留刚才画出的预览，直到收圈入场。
        if (LaserDrill.Aiming || LaserDrill.Locked)
            return;
#endif
        if (ShowSkills)
            LocalView.Draw();
        else
            NativeHud.Hide();
    }
}
