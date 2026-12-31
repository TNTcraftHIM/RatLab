using System;
using System.Collections.Generic;
using BepInEx;
using HarmonyLib;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RatLab.API;

/// <summary>房主设置面板和本地提示。绘制事件中只在值变化时写配置。</summary>
[BepInPlugin(Id, "Rat Lab Core API", Version)]
public sealed partial class Panel : BaseUnityPlugin
{
    public const string Id = "ratlab.api";
    public const string Version = BuildInfo.Version;

    public static bool ReadOnly { get; private set; }
    public bool Hosting { get; private set; }
    /// <summary>房主在大厅绘制或采集房规时的 NGO 连接数，含房主本人。其他时候为 0。</summary>
    public int ConnectedClientCount { get; private set; }

    /// <summary>房主在大厅、加载和 Round.Started 中核对本机与每条在线连接的模块版本。未上报时返回 false。</summary>
    public static bool AllClientsReportModule(string id, string version) =>
        LobbySync.AllClientsReportModule(id, version);

    /// <summary>开局核对本机和每条连接的核心与指定模块。同版时返回 null，否则给房主首位未通过者及原因。</summary>
    public static string MatchVersionIssue(string id, string version)
    {
        if (LobbySync.ModuleIssue(id, version, Version) is not { } issue)
            return null;
        var player = Round.ControlledPlayer(issue.Client);
        string name = player ? PlayerName(player.UserNameVar.Value.ToString()) : "";
        if (name.Length == 0 || name.IndexOf('<') >= 0 || name.IndexOf('>') >= 0)
        {
            // 与模组状态页一样按连接编号排序，不把网络编号当作玩家序号。
            int seat = 1;
            var game = GameManager.instance;
            if (game && game.IsHost)
                foreach (ulong client in game.NetworkManager.ConnectedClientsIds)
                    if (client < issue.Client)
                        seat++;
            name = Text.Format("lobby.player", seat);
        }
        string why = issue.Module == null ? Text["lobby.missing"] :
            issue.Reported == null ? Text["lobby.disabled"] + " " + ModuleName(issue.Module) :
            Text["lobby.mismatch"] + " " + ModuleName(issue.Module) + " " + issue.Reported;
        return name + " · " + why;
    }

    /// <summary>注册模组的设置入口。用插件 GUID 作为唯一标识，卸载时释放返回的句柄。</summary>
    public static IDisposable RegisterOptions(string id, TextTable words, string title, Action<Panel> draw,
        bool versusOnly = true) => RegisterOptions(id, words, title, draw, Array.Empty<TextTable>(), versusOnly);

    /// <summary>额外词表按资源名登记在本模组内，供客机翻译其他表中的名称。</summary>
    public static IDisposable RegisterOptions(string id, TextTable words, string title, Action<Panel> draw,
        TextTable[] extraTables, bool versusOnly = true)
    {
        if (!ValidKey(id) || string.IsNullOrWhiteSpace(title))
            throw new ArgumentException("Provide a stable module ID and a title.");
        if (draw == null)
            throw new ArgumentNullException(nameof(draw));
        if (extraTables == null || Array.IndexOf(extraTables, null) >= 0)
            throw new ArgumentException("Provide a list of non-null text tables.", nameof(extraTables));
        if (Modules.Exists(other => other.Id == id))
            throw new InvalidOperationException($"Settings already registered by {id}.");
        var module = new Module(id, words, title, draw, versusOnly);
        foreach (var table in extraTables)
            module.Tables.Add(table.Name, table);
        Modules.Add(module);
        _registrations++;
        Modules.Sort((a, b) => a.VersusOnly != b.VersusOnly
            ? a.VersusOnly.CompareTo(b.VersusOnly) : string.CompareOrdinal(a.Id, b.Id));
        return module;
    }

    public static IDisposable RegisterOptions(string id, string title, Action<Panel> draw, bool versusOnly = true) =>
        RegisterOptions(id, null, title, draw, versusOnly);

    private sealed class Module : IDisposable
    {
        public readonly string Id;
        public readonly bool VersusOnly;
        public readonly Section Page;
        public readonly Dictionary<string, TextTable> Tables = new(StringComparer.Ordinal);
        public bool CaptureFailed;
        public Module(string id, TextTable words, string title, Action<Panel> draw, bool versusOnly)
        {
            Id = id;
            if (words != null)
                Tables.Add("", words);
            VersusOnly = versusOnly;
            Page = new Section(this, null, words, title, draw);
        }

        public void Dispose()
        {
            if (!Modules.Remove(this))
                return;
            _registrations++;
            if (_page?.Owner == this)
                _page = null;
        }
    }

    private sealed class Section
    {
        public readonly Module Owner;
        public readonly Section Parent;
        private readonly TextTable _words;
        private readonly string _title;
        public readonly Action<Panel> Draw;
        public string Title => _words == null ? _title : _words[_title];
        public Caption Label => _words == null ? new Caption(_title) : _words.Label(_title);
        public Section(Module owner, Section parent, TextTable words, string title, Action<Panel> draw)
        {
            Owner = owner;
            Parent = parent;
            _words = words;
            _title = title;
            Draw = draw;
        }
    }

    private static int _registrations;
    private static readonly List<Module> Modules = new();
    private static readonly TextTable Text = new(typeof(Panel), "api");
    private static Section _page;
    private static object _screen;
    private int _moduleOffset;
    private bool _leaving;
    private string _choiceLanguage;
    private readonly Dictionary<(TextTable Table, string[] Keys), string[]> _choiceCache = new();

    private static bool ValidKey(string key) => !string.IsNullOrWhiteSpace(key) &&
        key.Length <= 128 && key.IndexOfAny(InvalidKeys) < 0;
    private static readonly char[] InvalidKeys = { '/', '\t', '\r', '\n' };
    private static string Back(string title) => title == null ? Text["page.back"] : Text.Format("page.parent", title);

    /// <summary>标题界面允许预设全部选项。进入合作大厅后只显示通用房规。</summary>
    public bool Versus { get; private set; }
    private static IPanelView _registered, _drawing;
    private static bool _expand;
    private static (GameManager Game, int RoundId, string Text, string Subtitle, float Expires) _notice;

    private void Awake() => PluginPatches.Install(this, Id);

    private void OnDestroy()
    {
        LobbySync.Close();
        ReadOnly = _guest = false;
        Harmony.UnpatchID(Id);
        Modules.Clear();
        _registrations++;
        _page = null;
        _screen = null;
        _notice = default;
        _choiceCache.Clear();
        _choiceLanguage = null;
        try
        {
            UnregisterView(_registered);
        }
        finally
        {
            Round.Shutdown();
        }
    }

    /// <summary>接管房间设置界面，替换时释放旧实例。</summary>
    public static void RegisterView(IPanelView view)
    {
        if (view == null)
            throw new ArgumentNullException(nameof(view));
        if (ReferenceEquals(view, _registered))
            return;
        UnregisterView(_registered);
        _registered = view;
    }

    /// <summary>只注销当前注册的同一实例，旧插件迟到的卸载不影响新界面。</summary>
    public static void UnregisterView(IPanelView view)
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
        if (string.IsNullOrEmpty(message) || !Round.Connected(game) || !Round.InVersus(game))
        {
            _notice = default;
            return;
        }
        // 同局加载时两个模块可能先后报告结果。沿用原生标题和副句，不把两段文字挤在一行。
        bool loading = Round.Active && GameCanvas.instance && GameCanvas.instance.ShowLoadingScreen;
        if (loading && ReferenceEquals(_notice.Game, game) && _notice.RoundId == Round.Id &&
            float.IsPositiveInfinity(_notice.Expires))
        {
            if (message != _notice.Text)
                _notice.Subtitle = message;
            return;
        }
        _notice = (game, Round.Id, message, null, loading ? float.PositiveInfinity : Time.unscaledTime + 4f);
    }

    private static bool HasOptions(bool versus) => Modules.Count > 0 && (versus || !Modules[0].VersusOnly);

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
        LobbySync.Poll(game, _snapshotCurrent);
        ReadOnly = false;
        var canvas = GameCanvas.instance;
        Hosting = false;
        ConnectedClientCount = 0;
        if (_notice.Text != null && (!ReferenceEquals(game, _notice.Game) || Round.Id != _notice.RoundId ||
            !Round.Connected(game) || !Round.InVersus(game) || Time.unscaledTime >= _notice.Expires ||
            (float.IsPositiveInfinity(_notice.Expires) && !Round.Active)))
            _notice = default;

        if (!canvas || !game || canvas.ShowLoadingScreen)
        {
            _page = default;
            _guest = _expand = false;
            _registered?.Begin(false, false, false);
            return;
        }

        if (_notice.Text != null)
        {
            var hud = canvas.GetScreen<GameScreen>();
            void Show(string message)
            {
                var toast = UnityEngine.Object.Instantiate(hud.GameMessageElementPrefab, hud.GameMessageParent, false);
                toast.MessageText.richText = false;
                toast.MessageText.text = message;
                toast.Timer = 6f;
                toast.PlaySoundOnDestroy = false;
            }
            Show(_notice.Text);
            if (_notice.Subtitle != null)
                Show(_notice.Subtitle);
            _notice = default;
        }
        bool lobby = Lobby(game);
        bool versus = Versus = !lobby || game.GameModeVar.Value == GameMode.Versus;
        if (lobby && game.IsHost)
        {
            ConnectedClientCount = game.NetworkManager.ConnectedClientsIds.Count;
            PublishOptions(versus);
        }
        // 采集房规时，模组回调可能已经替换或注销了视图。
        var view = _registered;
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
        if (expand || !visible || !view.Expanded || !ReferenceEquals(_screen, screen) ||
            (!versus && _page?.Owner.VersusOnly == true))
        {
            _page = null;
            _moduleOffset = 0;
            _showMembers = false;
            _guestPath = "";
        }
        _screen = visible ? screen : null;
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
            _leaving = false;
            _drawing.End();
        }
    }

    private void DrawOptions(bool versus)
    {
        if ((Hosting || ReadOnly) && _page == null && DrawLobby())
            return;
        if (_page != null)
        {
            var page = _page;
            _leaving = _drawing.Button(Back(page.Parent?.Title));
            _drawing.Title(page.Title);
            page.Draw(this);
            if (_leaving && _page == page)
                _page = page.Parent;
            return;
        }

        int count = versus ? Modules.Count : Modules.FindIndex(m => m.VersusOnly);
        if (count < 0)
            count = Modules.Count;
        int start = PageStart(_moduleOffset, count);
        for (int i = start; i < count && i < start + EntriesPerPage; i++)
        {
            var module = Modules[i];
            if (_drawing.Button(module.Page.Title))
                _page = module.Page;
        }
        _moduleOffset = DrawPageButtons(start, count);
    }

    private const int EntriesPerPage = 8;
    private static int PageStart(int offset, int count) => offset < count ? offset : 0;

    private static int DrawPageButtons(int start, int count, int step = EntriesPerPage)
    {
        // 两个按钮都按当前页绘制，点击只改变下一帧的起点。
        bool previous = start > 0 && _drawing.Button(Text["lobby.previous"]);
        bool next = start + step < count && _drawing.Button(Text["lobby.next"]);
        return previous ? start - step : next ? start + step : start;
    }

    /// <summary>子页的键在当前父页内唯一，显示名称随本机语言切换。</summary>
    public void Page(TextTable text, string key, Action<Panel> draw) => Child(text, key, draw, null);
    public void Page(string title, Action<Panel> draw) => Page(null, title, draw);

    /// <summary>同一行左侧进入详情，右侧切换开关。读取快照不改变值。</summary>
    public bool Feature(TextTable words, string key, bool value, Action<Panel> detail) =>
        Child(words, key, detail, value);

    public bool Feature(string title, bool value, Action<Panel> detail) => Feature(null, title, value, detail);

    private bool Child(TextTable words, string key, Action<Panel> draw, bool? enabled)
    {
        if (!ValidKey(key))
            throw new ArgumentException("A page key must be one nonempty path segment.", nameof(key));
        if (draw == null)
            throw new ArgumentNullException(nameof(draw));
        if (_recording != null)
        {
            _recording.Visit(this, key, words == null ? new Caption(key) : words.Label(key), enabled, draw);
            return enabled ?? false;
        }
        string title = words == null ? key : words[key];
        bool open, value = false;
        if (enabled.HasValue)
            value = _drawing.Feature(title, enabled.Value, out open);
        else
            open = _drawing.Button(title);
        if (open && !_leaving && _page != null && ReferenceEquals(_drawing, _registered))
            _page = new Section(_page.Owner, _page, words, key, draw);
        return value;
    }

    /// <summary>只在按下按钮的这一帧返回 true。</summary>
    public bool Button(string caption) => _recording == null && _drawing.Button(caption);
    public void Note(string text) => Note(new Caption(text));

    public void Note(Caption text)
    {
        if (_recording == null)
            _drawing.Note(text.Value);
        else
            _recording.Note(text);
    }

    public bool Toggle(string title, bool value) => Toggle(new Caption(title), value);

    public bool Toggle(Caption title, bool value)
    {
        if (_recording == null)
            return _drawing.Toggle(title.Value, value);
        _recording.Add("B", title, value ? 1 : 0);
        return value;
    }

    /// <summary>显示互斥的具名选项。返回有效下标，客机只收到当前名称。</summary>
    public int Choice(string title, int value, IReadOnlyList<string> choices)
    {
        if (choices == null || choices.Count == 0)
            throw new ArgumentException("Provide at least one choice.", nameof(choices));
        if (value < 0 || value >= choices.Count)
            throw new ArgumentOutOfRangeException(nameof(value));
        if (_recording == null)
            return _drawing.Choice(title, value, choices);
        _recording.Choice(new Caption(title), new Caption(choices[value]));
        return value;
    }

    /// <summary>按名称键声明选项。客机只翻译房主当前选中的一项，不使用本机选项下标。</summary>
    public int Choice(TextTable table, string key, int value, string[] keys)
    {
        if (table == null)
            throw new ArgumentNullException(nameof(table));
        if (keys == null || keys.Length == 0)
            throw new ArgumentException("Provide at least one choice.", nameof(keys));
        if (value < 0 || value >= keys.Length)
            throw new ArgumentOutOfRangeException(nameof(value));
        if (_recording == null)
            return _drawing.Choice(table[key], value, ChoiceLabels(table, keys));
        _recording.Choice(table.Label(key), table.Label(keys[value]));
        return value;
    }

    private string[] ChoiceLabels(TextTable table, string[] keys)
    {
        string language = TextTable.Language;
        if (!string.Equals(_choiceLanguage, language, StringComparison.Ordinal))
        {
            _choiceCache.Clear();
            _choiceLanguage = language;
        }
        var entry = (table, keys);
        if (!_choiceCache.TryGetValue(entry, out var labels))
        {
            labels = Array.ConvertAll(keys, name => table[name]);
            if (_choiceCache.Count >= 64)
                _choiceCache.Clear();
            _choiceCache[entry] = labels;
        }
        return labels;
    }

    public int Step(string title, int value, int min, int max, int scale = 1) =>
        Step(new Caption(title), value, min, max, scale);

    public int Step(Caption title, int value, int min, int max, int scale = 1)
    {
        if (_recording == null)
            return _drawing.Step(title.Value, value, min, max, scale);
        _recording.Add("N", title, value, scale);
        return value;
    }
}
