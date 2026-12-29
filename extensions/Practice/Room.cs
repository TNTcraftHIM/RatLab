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

[BepInPlugin(Id, "Rat Lab · Solo Practice", "0.0.28")]
[HarmonyPatch]
public sealed class Room : BaseUnityPlugin
{
    private const string Id = "ratlab.practice";
    internal static readonly TextTable Lessons = new(typeof(Room), "lessons");
    private static readonly Key[] Keys =
    {
        Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4, Key.Digit5, Key.Digit6, Key.Digit7, Key.Digit8,
        Key.Digit9, Key.Digit0, Key.Minus, Key.Equals, Key.X, Key.J, Key.K, Key.P, Key.B, Key.U, Key.I, Key.N,
        Key.O, Key.M, Key.Comma, Key.Period, Key.Slash, Key.LeftBracket, Key.RightBracket, Key.Semicolon, Key.Quote, Key.Backquote
    };
    private static ManualLogSource _log;
    private string _phase;
    private bool _hosting, _loading, _ready, _showMenu;
    private static bool _checking;
    private float _nextReport, _nextStart;
    private float _lastFrame;
    private static int _tauntFrame;
    internal static bool Quick = true;
    internal static bool Silent { get; private set; }
    internal static bool Enabled { get; private set; }
    internal static Course Current { get; private set; } = Course.Sprint;
    internal static readonly TaskLesson Lesson = TrainingRules.SelectTask(Environment.GetCommandLineArgs());
    internal static bool LocalLesson(TaskLesson lesson) => Lesson == lesson && Round.Active &&
        GameManager.instance.CurrentLevel.Id == LevelId.Restaurant;
    internal static bool MoleLesson => Current == Course.Listening && Session.Style == ChefStyle.Shepherd;
    internal static bool SeparateSeats => Current == Course.Listening && Session.Style is ChefStyle.Shepherd or ChefStyle.Hunter;
    internal static bool ShowSkills => !TrainingRules.KitchenCourse(Current) && !VariantLesson.Active && !TrickLesson.Experimental &&
        Current is not (Course.Capture or Course.ClosingTime or Course.Sudoku or Course.Computer or Course.Toilets or Course.Branch or Course.Annex or Course.Tubes or Course.Doors or Course.Escort or Course.Remix);
    internal static bool HasArg(string flag) => Array.IndexOf(Environment.GetCommandLineArgs(), flag) >= 0;

    private void Awake()
    {
        if (!HasArg("-ratlab-practice") || !File.Exists(Path.Combine(Paths.GameRootPath, ".ratlab-solo")))
            return;
        Enabled = true;
        _log = Logger;
        _checking = HasArg("-ratlab-verify");
        Silent = _checking || HasArg("-ratlab-silent");
        if (Silent)
        {
            AudioListener.pause = true;
            AudioListener.volume = 0;
        }
        new Harmony(Id).PatchAll(typeof(Room).Assembly);
        Application.runInBackground = true;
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
            }
            _ready = false;
            if (_loading || busy || SceneManager.GetActiveScene().name != game.LobbyScene ||
                !game.GetControlledPlayerController())
                return;
            _loading = true;
            Phase("载入餐厅 · 1 名厨师与 4 只老鼠");
            game.GameModeVar.Value = GameMode.Versus;
            game.InTestModeVar.Value = true;
            game.ChefClientIdVar.Value = GameManager.CHEF_RANDOM;
            game.CageOpenTimeVar.Value = 4f;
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
        if (_ready && Current == Course.Toilets && RoomChecks.TestingBonus)
            BonusOvens.Tick();
        if (_ready && MoleLesson && Exercises.MoleDown && Exercises.Mole.IsControlled)
        {
            Exercises.ControlMole(false);
            Refresh();
        }
        if (_ready && !TrainingRules.KitchenCourse(Current) && Jobs.Tick())
            Refresh();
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
            if (!_checking && HasArg("-ratlab-template"))
            {
                var args = Environment.GetCommandLineArgs();
                int index = Array.IndexOf(args, "-ratlab-template") + 1;
                if (index >= args.Length || !BranchLab.LoadDrawing(args[index]))
                    Select(Course.Branch);
            }
            else if (!_checking && Lesson != TaskLesson.None)
            {
                switch (Lesson)
                {
                    case TaskLesson.Candles:
                        Select(Course.Sprint);
                        if (!CandleLesson.Begin(hidden: false))
                            Toast(Lessons["candles.missing"]);
                        break;
                    case TaskLesson.CoffeeReturn:
                        if (!CoffeeReturnLesson.Begin())
                            Toast(Lessons["coffee.unavailable"]);
                        break;
                    case TaskLesson.LastCall:
                        LastCallLesson.Restart();
                        break;
                }
            }
            else if (!_checking && HasArg("-ratlab-mirror-swap"))
                Select(Course.Sprint, trick: TrickMode.MirrorSwap);
            else if (!_checking && HasArg("-ratlab-decoy-burst"))
                Select(Course.Sprint, trick: TrickMode.DecoyBurst);
            else if (!_checking && HasArg("-ratlab-safe-sum"))
                Select(Course.Layout, variant: TaskFeatures.Notes);
            else if (!_checking && HasArg("-ratlab-wire-shuffle"))
                Select(Course.Layout, variant: TaskFeatures.Cables);
            else if (!_checking && HasArg("-ratlab-bottle-weight"))
                Select(Course.Layout, variant: TaskFeatures.Bottle);
            else if (!_checking && HasArg("-ratlab-sorting"))
                AnnexLab.Select(2, 0);
            else if (!_checking && HasArg("-ratlab-storage-turn"))
                AnnexLab.Select(3, 0);
            else if (!_checking && HasArg("-ratlab-office-turn"))
                AnnexLab.Select(4, 0);
            else if (!_checking && HasArg("-ratlab-mousepassage"))
                RemixLab.Select(RatLab.Rooms.NativeRemix.MousePassage, 0);
            else if (!_checking && HasArg("-ratlab-doubleloop"))
                RemixLab.Select(RatLab.Rooms.NativeRemix.DoubleLoop, 0);
            else if (!_checking && HasArg("-ratlab-shepherd"))
                StartHunters(ChefStyle.Shepherd);
            else if (!_checking && HasArg("-ratlab-warden"))
                StartHunters(ChefStyle.Scarecrow);
            else if (!_checking && HasArg("-ratlab-hunter"))
                StartHunters(ChefStyle.Hunter);
            else
                Select(_checking ? Course.Sprint : HasArg("-ratlab-puppet") ? Course.PuppetAlly :
                    HasArg("-ratlab-cloak") ? Course.Cloak :
                    HasArg("-ratlab-remix") ? Course.Remix :
                    HasArg("-ratlab-escort") ? Course.Escort :
                    HasArg("-ratlab-doors") ? Course.Doors :
                    HasArg("-ratlab-annex") ? Course.Annex :
                    HasArg("-ratlab-tubes") ? Course.Tubes :
                    HasArg("-ratlab-branch") ? Course.Branch :
                    HasArg("-ratlab-layout") ? Course.Layout :
                    HasArg("-ratlab-struggle") ? Course.Struggle :
                    HasArg("-ratlab-traps") ? Course.Traps :
                    HasArg("-ratlab-computer") ? Course.Computer :
                    HasArg("-ratlab-toilets") ? Course.Toilets :
                    HasArg("-ratlab-kitchen") ? Course.TwinOvens : Course.Swap);
            if (_checking)
                StartCoroutine(RoomChecks.Run());
            return;
        }
        if (!_checking)
            HandleInput(InputController.instance, net.LocalClientId);

        if (TrickLesson.Experimental)
            TrickLesson.Tick();
        Exercises.Observe(_checking || Application.isFocused);
        if (Time.unscaledTime - _lastFrame >= 0.15f)
        {
            _lastFrame = Time.unscaledTime;
            Refresh();
        }
    }

    private void HandleInput(InputController input, ulong localClientId)
    {
        switch (Lesson)
        {
            case TaskLesson.Candles when CandleLesson.Active != null:
                if (input.GetKeyDown(Key.T))
                    CandleLesson.Active.Next(true);
                else if (input.GetKeyDown(Key.G))
                    CandleLesson.Active.Next(false);
                return;
            case TaskLesson.CoffeeReturn:
                CoffeeReturnLesson.Input(input);
                return;
            case TaskLesson.LastCall:
                LastCallLesson.Input(input);
                return;
        }
        if (input.GetKeyDown(Key.Backslash))
        {
            _showMenu = false;
            BranchLab.LoadDrawing();
            return;
        }
        for (int i = 0; i < Keys.Length; i++)
            if (input.GetKeyDown(Keys[i]))
            {
                _showMenu = false;
                Select((Course)(i + 1));
            }
        if (input.GetKeyDown(Key.R))
            Select(Current, variant: VariantLesson.Current, trick: TrickLesson.Mode);
        if (input.GetKeyDown(Key.H))
            _showMenu = !_showMenu;
        if (Current == Course.Sprint && Lesson == TaskLesson.None && input.GetKeyDown(Key.G))
        {
            _showMenu = false;
            TrickLesson.Next();
            return;
        }
        if (TrickLesson.Experimental)
            return;
        if (Current == Course.Layout && input.GetKeyDown(Key.Y))
        {
            _showMenu = false;
            VariantLesson.Next();
            return;
        }
        if (VariantLesson.Active)
        {
            if (input.GetKeyDown(Key.T))
                VariantLesson.Focus();
            return;
        }
        if (Current == Course.Remix)
        {
            if (input.GetKeyDown(Key.G))
                RemixLab.Next();
            else if (input.GetKeyDown(Key.T))
                RemixLab.Focus();
            else if (input.GetKeyDown(Key.Y))
                RemixLab.Bell();
            else if (input.GetKeyDown(Key.V))
                RemixLab.SwitchSide();
            return;
        }
        if (Current == Course.Doors)
        {
            if (input.GetKeyDown(Key.T))
                DoorLesson.Focus();
            return;
        }
        if (Current == Course.Listening && Session.Style == ChefStyle.Scarecrow && input.GetKeyDown(Key.Y))
        {
            Exercises.SentryY();
            Refresh();
            return;
        }
        if (Current == Course.Annex)
        {
            if (input.GetKeyDown(Key.G))
                AnnexLab.Next();
            else if (input.GetKeyDown(Key.T))
                AnnexLab.Focus();
            else if (input.GetKeyDown(Key.Y))
                AnnexLab.Bell();
            else if (input.GetKeyDown(Key.V))
                AnnexLab.SwitchSide();
            return;
        }
        if (Current == Course.Tubes)
        {
            if (input.GetKeyDown(Key.G))
                TubeLab.Next();
            else if (input.GetKeyDown(Key.T))
                TubeLab.Focus();
            return;
        }
        if (Current == Course.Branch)
        {
            if (input.GetKeyDown(Key.G))
                BranchLab.Next();
            else if (input.GetKeyDown(Key.T))
                BranchLab.Focus();
            else if (input.GetKeyDown(Key.V))
                BranchLab.SwitchSide();
            else if (input.GetKeyDown(Key.Y))
                BranchLab.ShowMap = !BranchLab.ShowMap;
            return;
        }
        if (Current is Course.Escort or Course.Struggle && input.GetKeyDown(Key.V))
        {
            Select(Current == Course.Escort ? Course.Struggle : Course.Escort);
            return;
        }
        if (Current == Course.Escort)
        {
            if (input.GetKeyDown(Key.G))
                Exercises.EscortPull();
            else if (input.GetKeyDown(Key.T))
                Exercises.TogglePulls();
            return;
        }
        if (Current == Course.Struggle)
        {
            if (input.GetKeyDown(Key.G))
                Exercises.StruggleG();
            else if (input.GetKeyDown(Key.Y))
                Exercises.StruggleY();
            return;
        }
        if (Current == Course.Traps)
        {
            if (input.GetKeyDown(Key.G))
                Exercises.TrapG();
            else if (input.GetKeyDown(Key.T))
                Exercises.TrapT();
            return;
        }
        if (Current == Course.Computer)
        {
            if (input.GetKeyDown(Key.T))
                Exercises.FocusStation(4);
            return;
        }
        if (Current == Course.Toilets)
        {
            if (input.GetKeyDown(Key.G))
                Exercises.ToiletG();
            else if (input.GetKeyDown(Key.T))
                Exercises.ToiletT();
            return;
        }
        if (TrainingRules.PuppetCourse(Current))
        {
            if (input.GetKeyDown(Key.T))
                PuppetPracticeView.Toggle();
            if (input.GetKeyDown(Key.G))
                Exercises.Assist(Current);
            return;
        }
        if (Current == Course.Cloak)
        {
            if (input.GetKeyDown(Key.G))
                TryChefSkill();
            return;
        }
        if (TrainingRules.KitchenCourse(Current))
        {
            if (input.GetKeyDown(Key.G))
                KitchenG();
            else if (input.GetKeyDown(Key.T))
                KitchenT();
            return;
        }
        if (LocalView.ActionPressed())
        {
            if (Current == Course.Listening)
                TryChefSkill();
            else if (Projection.Active && ReturnSpirit(localClientId))
                Refresh();
        }
        if (Current == Course.Listening && input.GetKeyDown(Key.V))
        {
            StartHunters(TrainingRules.NextStyle(Session.Style));
            Toast(NativeHud.StyleName(Session.Style));
            return;
        }
        else if (input.GetKeyDown(Key.V))
        {
            Quick = !Quick;
            Toast(Quick ? Lessons["rescue.enabled"] : Lessons["rescue.disabled"]);
        }
        if (TrainingRules.HunterCourse(Current, Session.Style))
        {
            if (MoleLesson && input.GetKeyDown(Key.Y))
                HunterY();
            else if (input.GetKeyDown(Key.G))
                HunterG();
            else if (input.GetKeyDown(Key.T))
                HunterT();
            return;
        }
        if (Projection.Active && Current is Course.Spirit or Course.Wildcard)
        {
            if (input.GetKeyDown(Key.Y))
                Exercises.PrepareVessel();
            else if (input.GetKeyDown(Key.T))
                Exercises.TradeBody();
            else if (input.GetKeyDown(Key.G))
                Exercises.Assist(Course.Spirit);
            return;
        }
        if (Current == Course.Wildcard)
        {
            if (input.GetKeyDown(Key.G))
                Exercises.WildcardAssist();
            if (input.GetKeyDown(Key.T))
            {
                if (Exercises.CurrentJob == Job.Glider)
                    Exercises.ToWall();
                else
                    Exercises.ToCage();
            }
            return;
        }
        if (Current is Course.Swap or Course.Thunder && input.GetKeyDown(Key.G))
        {
            if (Current == Course.Swap)
                Exercises.SwapScene = (Exercises.SwapScene + 1) % 3;
            else
                Exercises.HoldCheese = !Exercises.HoldCheese;
            Select(Current);
        }
        else if (Current == Course.RescueRelay && input.GetKeyDown(Key.G))
        {
            Exercises.OtherApproach = !Exercises.OtherApproach;
            Select(Current);
        }
        else if (Current is not (Course.ClosingTime or Course.RescueRelay))
        {
            if (Current == Course.Flight && input.GetKeyDown(Key.T))
                Exercises.ToWall();
            else if (Current == Course.Layout && input.GetKeyDown(Key.T))
                Exercises.NextTable();
            else if (!Projection.Active && input.GetKeyDown(Key.T))
                Exercises.ToCage();
            if (input.GetKeyDown(Key.G))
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

    internal static bool ReturnSpirit(ulong owner)
    {
        if (!Jobs.Return(owner))
            return false;
        Exercises.FollowControlledRat();
        return true;
    }

    internal static void Select(Course course, Func<Job, bool> enabled = null, TaskFeatures variant = TaskFeatures.None,
        TrickMode trick = TrickMode.Original)
    {
        if (!Round.Active)
            return;
        EndMap();
        if (course != Course.Branch)
            BranchLab.ForgetDrawing();
        Current = course;
        if (course == Course.Cloak)
            Session.Style = ChefStyle.Cloak;
        Round.Id++;
        _tauntFrame = -1;
        Session.Epoch = (uint)Round.Id;
        bool special = Lesson != TaskLesson.None || variant != TaskFeatures.None || trick != TrickMode.Original;
        var job = special ? Job.None : course switch
        {
            Course.Sprint => Job.Trickster,
            Course.Escape => Job.Fighter,
            Course.Flight => Job.Glider,
            Course.Spirit => Job.Medium,
            Course.Wildcard => Job.Wildcard,
            Course.PuppetAlly or Course.PuppetCorpse => Job.Puppeteer,
            Course.Thunder => Job.Shaman,
            Course.Struggle => Exercises.StruggleJob,
            Course.Escort => Job.None,
            Course.Traps or Course.Computer or Course.Toilets or Course.Branch or Course.Tubes or Course.Annex or Course.Doors or Course.Remix => Job.None,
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
            foreach (var rat in Exercises.Mice)
                roster[Plugin.Seat(rat)] = Job.None;
        }
        // 单机陪练共享房主的网络所有权。抽签只需知道有队友，不另授予它们技能。
        if (course == Course.Wildcard)
            for (int i = 1; i < Exercises.Mice.Length; i++)
                roster[ulong.MaxValue - (ulong)i] = Job.None;
        var style = special ? ChefStyle.None : course is Course.Listening or Course.Cloak ? Session.Style :
            course is Course.Traps or Course.Branch or Course.Tubes or Course.Annex or Course.Doors or Course.Struggle or Course.Escort or Course.Remix ? ChefStyle.None : ChefStyle.Listen;
        Jobs.Start(roster, new Dictionary<ulong, ChefStyle> { [player] = style },
            course == Course.Layout && !special ? Restaurant.Draw(true, true) : 0, enabled);
        NativeHud.Reset();
        if (TrainingRules.KitchenCourse(course))
            PrepCounter.Place(Exercises.AlternateCounter);
        else
            PrepCounter.Clear();
        Exercises.Reset(course, variant: variant);
        if (course == Course.Sprint && trick != TrickMode.Original)
            TrickLesson.Begin(trick);
        if (course == Course.Doors)
            DoorLesson.Start();
        if (course is Course.Branch or Course.Annex or Course.Tubes or Course.Remix)
        {
            try
            {
                if (course == Course.Remix)
                    RemixLab.Start();
                else if (course == Course.Annex)
                    AnnexLab.Start();
                else if (course == Course.Tubes)
                    TubeLab.Start();
                else
                    BranchLab.Start();
            }
            catch (Exception error)
            {
                Trace(course + " could not start: " + error);
                Select(Course.Layout);
                Toast(Lessons["map.failed"]);
                return;
            }
        }
        if (course == Course.Rescue && !_checking)
            Exercises.Wall();
        Refresh();
        Trace("Set course " + course);
    }

    internal static bool TryChefSkill()
    {
        if (!Round.Active || TrainingRules.KitchenCourse(Current))
            return false;
        var candidate = Exercises.Chef.HeldRat;
        if (!ChefSkills.Begin(Exercises.Chef))
            return false;
        if (MoleLesson && candidate && Shepherd.Recruited)
            Exercises.EnterMole(candidate);
        Refresh();
        return true;
    }

    private static void Refresh()
    {
        var player = GameManager.instance.GetControlledPlayerController();
        if (player && player.IsSpawned)
            LocalView.Receive(Jobs.State(player));
    }

    [HarmonyPrefix, HarmonyPatch(typeof(RatController), "FixedUpdate")]
    private static void Advance(RatController __instance)
    {
        if (Round.Active)
            Exercises.MoveDummy(__instance);
    }

    [HarmonyPrefix, HarmonyPatch(typeof(InputController), nameof(InputController.GetTauntTriggered))]
    private static bool AllowTaunt() => !TrainingRules.KitchenCourse(Current) || !Round.Active;

    [HarmonyPrefix, HarmonyPatch(typeof(RatController), nameof(RatController.TauntClientRpc))]
    private static void Use(RatController __instance)
    {
        if (!Round.Active || TrainingRules.KitchenCourse(Current) || Exercises.Relay?.Finished == true ||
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

    private static void EndMap()
    {
        if (TrickLesson.Experimental)
            TrickLesson.End();
        if (VariantLesson.Active)
            VariantLesson.End();
        if (Current == Course.Branch)
            BranchLab.End();
        else if (Current == Course.Annex)
            AnnexLab.End();
        else if (Current == Course.Tubes)
            TubeLab.End();
        else if (Current == Course.Doors)
            DoorLesson.End();
        else if (Current == Course.Remix)
            RemixLab.End();
    }

    private void OnDestroy()
    {
        if (Enabled)
            EndMap();
    }

    private void LateUpdate()
    {
        if (!Enabled)
            return;
        var canvas = GameCanvas.instance;
        if (!_ready || !Round.Active || !canvas || canvas.ShowLoadingScreen || canvas.CurrentScreen is not GameScreen ||
            (TransitionScreen.instance && TransitionScreen.instance.InTransition))
        {
            if (TrickLesson.Experimental)
                TrickLesson.Cancel();
            BranchMap.Draw(false);
            PracticeHud.Hide();
            NativeHud.Hide();
            return;
        }
        if (MoleLesson && Exercises.Mole && Exercises.Mole.IsControlled)
            LocalView.SendAimed();
        if (Lesson != TaskLesson.None)
            PracticeHud.Hide();
        else
            PracticeHud.Draw(Current, _showMenu);
        if (Current == Course.Branch)
            BranchMap.Draw(BranchLab.ShowMap && !_showMenu, InputController.instance.GetShowTodo());
        if (ShowSkills && !(Lesson != TaskLesson.None && InputController.instance.GetShowTodo()))
            LocalView.Draw();
        else
            NativeHud.Hide();
    }
}
