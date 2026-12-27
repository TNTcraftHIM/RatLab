using System;
using BepInEx;
using HarmonyLib;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RatLab.API;

/// <summary>房主设置面板和本地提示。绘制事件中只在值变化时写配置。</summary>
[BepInPlugin(Id, "Rat Lab Base API", Version)]
public sealed class Panel : BaseUnityPlugin
{
    public const string Id = "ratlab.api";
    public const string Version = "0.0.11.1";
    public static event Action<Panel> RoomOptions;
    public static event Action<Panel> GameOptions;
    public bool Hosting { get; private set; }
    public int Present { get; private set; }

    private static IPanelView _view;
    private (object Screen, string Title, Action<Panel> Draw) _page;
    private object _homeScreen;
    private static bool _expand;
    private static string _notice;
    private static float _expires;

    private void Awake() => new Harmony(Id).PatchAll(typeof(Panel).Assembly);

    /// <summary>注册房间设置界面。未安装界面时只提供事件和本地提示。</summary>
    public static void Register(IPanelView view)
    {
        _view?.Begin(false, false, false);
        _view = view;
        _expand = false;
    }

    public static void Notify(string message)
    {
        _notice = message;
        _expires = Time.unscaledTime + 4f;
    }

    private static bool HasOptions(bool versus) => RoomOptions != null || (versus && GameOptions != null);

    /// <summary>从房主的大厅等待画面进入原版设置页，展开房间规则。</summary>
    public static bool OpenSettings()
    {
        var canvas = GameCanvas.instance;
        var game = GameManager.instance;
        if (_view == null || !canvas || !game || canvas.ShowLoadingScreen || canvas.CurrentScreen is not GameScreen ||
            game.CurrentGameState.Value != GameState.InLobby || !game.IsHost ||
            canvas.TransitionScreen.InTransition || !HasOptions(game.GameModeVar.Value == GameMode.Versus))
            return false;

        canvas.SetScreen<LobbySettingsScreen>();
        _expand = true;
        return true;
    }

    private void LateUpdate()
    {
        var canvas = GameCanvas.instance;
        var game = GameManager.instance;
        if (!canvas || !game || canvas.ShowLoadingScreen)
        {
            _page = default;
            Hosting = _expand = false;
            Present = 0;
            _view?.Begin(false, false, false);
            return;
        }

        if (!string.IsNullOrEmpty(_notice) && game.CurrentGameState.Value == GameState.InGame &&
            game.GameModeVar.Value == GameMode.Versus && Time.unscaledTime < _expires)
        {
            var hud = canvas.GetScreen<GameScreen>();
            var toast = UnityEngine.Object.Instantiate(hud.GameMessageElementPrefab, hud.GameMessageParent, false);
            toast.MessageText.richText = false;
            toast.MessageText.text = _notice;
            toast.Timer = 6f;
            toast.PlaySoundOnDestroy = false;
            _notice = null;
        }
        if (_view == null)
            return;

        bool lobby = game.CurrentGameState.Value == GameState.InLobby && game.IsHost;
        bool versus = !lobby || game.GameModeVar.Value == GameMode.Versus;
        bool options = HasOptions(versus);
        bool ready = lobby && options && !canvas.TransitionScreen.InTransition;
        if (!_expand && ready && InputController.instance && InputController.instance.GetKeyDown(Key.F8))
        {
            if (canvas.CurrentScreen is GameScreen)
                OpenSettings();
            else if (canvas.CurrentScreen is LobbySettingsScreen)
                canvas.SetScreen<GameScreen>();
        }

        var screen = canvas.CurrentScreen;
        Hosting = lobby && screen is LobbySettingsScreen;
        bool visible = options && (Hosting || screen is StartScreen);
        // 墙贴可在 Begin 里请求打开，不能清掉本帧刚产生的请求。
        bool expand = _expand && Hosting;
        _expand = false;
        _view.Begin(visible, expand, ready && screen is GameScreen);
        if (expand || !visible || !_view.Expanded || !versus || !ReferenceEquals(_page.Screen, screen))
            _page = default;
        Present = visible && Hosting ? game.NetworkManager.ConnectedClientsIds.Count : 0;
        if (!visible)
            return;

        if (_view.Expanded)
            DrawOptions(versus);
        _view.End();
    }

    private void DrawOptions(bool versus)
    {
        if (_page.Draw != null)
        {
            bool back = Button("返回房间规则");
            _view.Title(_page.Title);
            _page.Draw(this);
            if (back)
                _page = default;
            return;
        }

        // 本帧画完所有首页入口，下帧再切页，避免后续按钮瞬间移位。
        _homeScreen = versus ? GameCanvas.instance.CurrentScreen : null;
        RoomOptions?.Invoke(this);
        if (versus)
            GameOptions?.Invoke(this);
        _homeScreen = null;
    }

    /// <summary>在首页放置入口。子页打开时只调用该页的绘制函数。</summary>
    public void Page(string title, Action<Panel> draw)
    {
        if (_homeScreen != null && Button(title))
            _page = (_homeScreen, title, draw);
    }

    /// <summary>只在按下按钮的这一帧返回 true。</summary>
    public bool Button(string caption) => _view.Button(caption);
    public void Note(string text) => _view.Note(text);
    public bool Toggle(string title, bool value) => _view.Toggle(title, value);
    public int Step(string title, int value, int min, int max, int scale = 1) => _view.Step(title, value, min, max, scale);
}
