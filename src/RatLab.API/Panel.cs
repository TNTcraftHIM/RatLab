using System;
using BepInEx;
using HarmonyLib;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RatLab.API;

/// <summary>房主设置面板和本地提示。绘制事件中只在值变化时写配置。</summary>
[BepInPlugin(Id, "Rat Lab Base API", Version)]
public sealed partial class Panel : BaseUnityPlugin
{
    public const string Id = "ratlab.api";
    public const string Version = "0.0.21";

    public static event Action<Panel> RoomOptions
    {
        add => SetOptions(_roomOptions + value, _gameOptions);
        remove => SetOptions(_roomOptions - value, _gameOptions);
    }

    public static event Action<Panel> GameOptions
    {
        add => SetOptions(_roomOptions, _gameOptions + value);
        remove => SetOptions(_roomOptions, _gameOptions - value);
    }

    public static bool ReadOnly { get; private set; }
    public bool Hosting { get; private set; }
    public int Present { get; private set; }

    /// <summary>房主在大厅、加载和 Round.Started 中核对本机与每条在线连接的模块版本。未上报时返回 false。</summary>
    public static bool AllHave(string id, string version) => LobbySync.AllHave(id, version);

    private static Action<Panel> _roomOptions, _gameOptions;
    private static Delegate[] _common = Array.Empty<Delegate>();
    private static Delegate[] _home = Array.Empty<Delegate>();
    private static readonly TextTable Text = new(typeof(Panel), "api");
    private static (object Screen, Action<Panel> Owner, string Title, TextTable Words, Action<Panel> Draw) _page;
    private static IPanelView _registered, _drawing;
    private static bool _expand;
    private static (GameManager Game, int RoundId, string Text, float Expires) _notice;
    private Action<Panel> _owner;

    private void Awake() => new Harmony(Id).PatchAll(typeof(Panel).Assembly);

    private void OnDestroy()
    {
        LobbySync.Close();
        ReadOnly = _guest = false;
        Harmony.UnpatchID(Id);
        SetOptions(null, null);
        _notice = default;
        try
        {
            Unregister(_registered);
        }
        finally
        {
            Round.Shutdown();
        }
    }

    private static void SetOptions(Action<Panel> room, Action<Panel> game)
    {
        _roomOptions = room;
        _gameOptions = game;
        // 只在订阅变化时拆分首页。子页回调可能来自另一对象，归属按放置入口的订阅判断。
        _common = room?.GetInvocationList() ?? Array.Empty<Delegate>();
        _home = game == null ? _common : (room + game).GetInvocationList();
        if (_page.Owner != null && Array.IndexOf(_home, _page.Owner) < 0)
            _page = default;
    }

    /// <summary>接管房间设置界面，替换时释放旧实例。</summary>
    public static void Register(IPanelView view)
    {
        if (view == null)
            throw new ArgumentNullException(nameof(view));
        if (ReferenceEquals(view, _registered))
            return;
        Unregister(_registered);
        _registered = view;
    }

    /// <summary>只注销当前注册的同一实例，旧插件迟到的卸载不影响新界面。</summary>
    public static void Unregister(IPanelView view)
    {
        if (view == null || !ReferenceEquals(view, _registered))
            return;
        _registered = null;
        _page = default;
        _expand = false;
        // 扩展可能在绘制回调中换界面。等本帧的 End 完成再释放它。
        if (!ReferenceEquals(view, _drawing))
            view.Dispose();
    }

    public static void Notify(string message)
    {
        var game = GameManager.instance;
        _notice = !string.IsNullOrEmpty(message) && Round.Connected(game) && Round.InVersus(game)
            ? (game, Round.Id, message, Time.unscaledTime + 4f)
            : default;
    }

    private static bool HasOptions(bool versus) => _roomOptions != null || (versus && _gameOptions != null);

    private static bool Lobby(GameManager game) => Round.Connected(game) &&
        game.CurrentGameState.Value == GameState.InLobby;

    /// <summary>房主进入原版设置页。客机在本机暂停页看房主已发布的值，不能打开房主控件。</summary>
    public static bool OpenSettings()
    {
        var canvas = GameCanvas.instance;
        var game = GameManager.instance;
        if (_registered == null || !canvas || canvas.ShowLoadingScreen || canvas.CurrentScreen is not GameScreen ||
            !Lobby(game) || canvas.TransitionScreen.InTransition)
            return false;

        _guest = !game.IsHost;
        if (_guest)
            canvas.SetScreen<PauseScreen>();
        else
            canvas.SetScreen<LobbySettingsScreen>();
        _expand = true;
        return true;
    }

    private void LateUpdate()
    {
        var game = GameManager.instance;
        Round.Poll(game);
        LobbySync.Poll(game);
        ReadOnly = false;
        var canvas = GameCanvas.instance;
        var view = _registered;
        Hosting = false;
        Present = 0;
        if (_notice.Text != null && (!ReferenceEquals(game, _notice.Game) || Round.Id != _notice.RoundId ||
            !Round.Connected(game) || !Round.InVersus(game) || Time.unscaledTime >= _notice.Expires))
            _notice = default;

        if (!canvas || !game || canvas.ShowLoadingScreen)
        {
            _page = default;
            _guest = _expand = false;
            view?.Begin(false, false, false);
            return;
        }

        if (_notice.Text != null)
        {
            var hud = canvas.GetScreen<GameScreen>();
            var toast = UnityEngine.Object.Instantiate(hud.GameMessageElementPrefab, hud.GameMessageParent, false);
            toast.MessageText.richText = false;
            toast.MessageText.text = _notice.Text;
            toast.Timer = 6f;
            toast.PlaySoundOnDestroy = false;
            _notice = default;
        }
        bool lobby = Lobby(game);
        bool versus = !lobby || game.GameModeVar.Value == GameMode.Versus;
        if (lobby && game.IsHost)
        {
            Present = game.NetworkManager.ConnectedClientsIds.Count;
            PublishOptions(versus);
        }
        if (view == null)
            return;

        bool ready = lobby && !canvas.TransitionScreen.InTransition;
        if (!_expand && ready && InputController.instance && InputController.instance.GetKeyDown(Key.F8))
        {
            if (canvas.CurrentScreen is GameScreen)
                OpenSettings();
            else if ((game.IsHost && canvas.CurrentScreen is LobbySettingsScreen) || (_guest && canvas.CurrentScreen is PauseScreen))
                canvas.SetScreen<GameScreen>();
        }

        var screen = canvas.CurrentScreen;
        Hosting = lobby && game.IsHost && screen is LobbySettingsScreen;
        ReadOnly = _guest = _guest && lobby && !game.IsHost && screen is PauseScreen;
        bool visible = Hosting || ReadOnly || (HasOptions(versus) && screen is StartScreen);
        // 墙贴可在 Begin 里请求打开，不能清掉本帧刚产生的请求。
        bool expand = _expand && (Hosting || ReadOnly);
        _expand = false;
        if (expand || !visible || !ReferenceEquals(_page.Screen, screen) ||
            (!versus && _page.Owner != null && Array.IndexOf(_common, _page.Owner) < 0))
            _page = default;

        if (expand || !visible || !view.Expanded)
            _lobbyPage = 0;

        _drawing = view;
        try
        {
            view.Begin(visible, expand, ready && screen is GameScreen);
            if (visible)
                DrawVisible(versus);
        }
        finally
        {
            _drawing = null;
            if (!ReferenceEquals(view, _registered))
                view.Dispose();
        }
    }

    private void DrawVisible(bool versus)
    {
        try
        {
            if (_drawing.Expanded)
                DrawOptions(versus);
            else
                _page = default;
        }
        finally
        {
            _owner = null;
            _drawing.End();
        }
    }

    private void DrawOptions(bool versus)
    {
        if ((Hosting || ReadOnly) && _page.Draw == null && DrawLobby())
            return;
        if (_page.Draw != null)
        {
            var page = _page;
            if (Button(Text["page.back"]))
                _page = default;
            _drawing.Title(page.Words == null ? page.Title : page.Words[page.Title]);
            page.Draw(this);
            return;
        }

        // 本帧画完所有首页入口，下帧再切页，避免后续按钮瞬间移位。
        foreach (Action<Panel> draw in versus ? _home : _common)
        {
            _owner = draw;
            draw(this);
        }
    }

    /// <summary>在首页放置入口。子页打开时只调用该页的绘制函数。</summary>
    public void Page(string title, Action<Panel> draw) => Page(null, title, draw);

    /// <summary>本机切换语言后，已打开的子页标题也按同一个键刷新。</summary>
    public void Page(TextTable text, string key, Action<Panel> draw)
    {
        if (_recording != null)
        {
            _recording.Pages.Add((text == null ? key : text[key], draw));
            return;
        }
        if (_owner != null && Button(text == null ? key : text[key]) &&
            ReferenceEquals(_drawing, _registered) && Array.IndexOf(_home, _owner) >= 0)
            _page = (GameCanvas.instance.CurrentScreen, _owner, key, text, draw);
    }

    /// <summary>只在按下按钮的这一帧返回 true。</summary>
    public bool Button(string caption) => _recording == null && _drawing.Button(caption);
    public void Note(string text)
    {
        if (_recording == null)
            _drawing.Note(text);
    }

    public bool Toggle(string title, bool value)
    {
        if (_recording == null)
            return _drawing.Toggle(title, value);
        _recording.Add("B", title, value ? 1 : 0);
        return value;
    }

    public int Step(string title, int value, int min, int max, int scale = 1)
    {
        if (_recording == null)
            return _drawing.Step(title, value, min, max, scale);
        _recording.Add("N", title, value, scale);
        return value;
    }
}
