using System;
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

[BepInPlugin(Id, "Rat Lab · Solo Practice", "0.0.0")]
[HarmonyPatch]
public sealed class Room : BaseUnityPlugin
{
    private const string Id = "ratlab.practice";
    private static readonly Key[] Keys = { Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4, Key.Digit5, Key.Digit6, Key.Digit7 };
    private static ManualLogSource _log;
    private string _phase;
    private bool _hosting, _loading, _ready, _hide, _checking;
    private float _nextReport, _nextStart;
    private float _lastFrame;
    private static int _tauntFrame;
    private static float _until;
    private static string _message;
    internal static bool Quick = true;
    internal static bool Enabled { get; private set; }
    internal static Course Current { get; private set; } = Course.Sprint;
    internal static bool Blackout { get; private set; } = true;
    internal static bool HasArg(string flag) => Array.IndexOf(Environment.GetCommandLineArgs(), flag) >= 0;

    private void Awake()
    {
        if (!HasArg("-ratlab-practice") || !File.Exists(Path.Combine(Paths.GameRootPath, ".ratlab-solo")))
            return;
        Enabled = true;
        _log = Logger;
        _checking = HasArg("-ratlab-verify");
        new Harmony(Id).PatchAll(typeof(Room).Assembly);
        Application.runInBackground = true;
        Phase("等待主菜单");
    }

    internal static void Trace(string message) => _log.LogInfo(message);
    internal static void Toast(string message)
    {
        _message = message;
        _until = Time.unscaledTime + 3.8f;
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
            Select(Course.Sprint);
            if (_checking)
                StartCoroutine(RoomChecks.Run());
            return;
        }
        if (!_checking)
        {
            var input = InputController.instance;
            for (int i = 0; i < Keys.Length; i++)
                if (input.GetKeyDown(Keys[i]))
                    Select((Course)(i + 1));
            if (input.GetKeyDown(Key.R))
                Select(Current);
            if (input.GetKeyDown(Key.H))
                _hide = !_hide;
            if (input.GetKeyDown(Key.B))
            {
                Blackout = !Blackout;
                Toast(Blackout ? "越狱熄灯 · 开启" : "越狱熄灯 · 关闭");
            }
            if (input.GetKeyDown(Key.V))
            {
                Quick = !Quick;
                Toast(Quick ? "逆风开笼 · 开启" : "逆风开笼 · 关闭");
            }
            if (Current != Course.ClosingTime)
            {
                if (input.GetKeyDown(Key.T))
                    Exercises.ToCage();
                if (input.GetKeyDown(Key.G))
                    Exercises.Assist(Current);
            }
        }

        Exercises.Observe();
        if (Time.unscaledTime - _lastFrame >= 0.15f)
        {
            _lastFrame = Time.unscaledTime;
            Refresh();
        }
    }

    internal static void Select(Course course)
    {
        if (!Round.Active)
            return;
        Current = course;
        Round.Id++;
        _tauntFrame = -1;
        _until = 0;
        Session.Members.Reset((uint)Round.Id);
        var job = course == Course.Sprint ? Job.Trickster : course == Course.Escape ? Job.Fighter : Job.Scout;
        Session.Preference = job;
        Session.Members.Confirm((uint)Round.Id, GameManager.instance.NetworkManagerReal.LocalClientId, job);
        Capture.Reset();
        Capture.GuardThisRound();
        Jobs.Start(1);
        ComputerCounter.Reset();
        Exercises.Reset(course);
        Refresh();
        Trace("Set course " + course);
    }

    private static void Refresh()
    {
        var player = GameManager.instance.GetControlledPlayerController();
        if (player && player.IsSpawned)
            LocalView.Receive(Jobs.State(player));
    }

    [HarmonyPostfix, HarmonyPatch(typeof(RatController), nameof(RatController.TauntServerRpc))]
    private static void Use(RatController __instance)
    {
        if (!Round.Active || !__instance.IsControlled || __instance.TimeSinceTaunt != 0 ||
            __instance.IsStunnedOrDead() || _tauntFrame == Time.frameCount)
            return;
        _tauntFrame = Time.frameCount;
        if (!Jobs.Use(__instance))
            return;
        Refresh();
        Toast(Current == Course.Sprint ? "短冲已触发 · 加速度 +35%" :
              Current == Course.Escape ? "挣脱成功 · 厨师禁抓 1.25 秒" : "侦察成功 · 守卫人数见右上角");
    }

    private void OnGUI()
    {
        if (!Enabled)
            return;
        if (!_ready)
        {
            PracticeHud.Load(_phase);
            return;
        }
        if (!Round.Active || !(GameCanvas.instance.CurrentScreen is GameScreen))
            return;
        if (!_hide)
        {
            PracticeHud.Draw(Current, _checking);
            LocalView.Draw();
        }
        if (Time.unscaledTime < _until)
            PracticeHud.Notice(_message);
    }
}
