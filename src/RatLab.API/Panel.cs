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
    /// <summary>编译依赖标记使用的版本，引用此常量会把值写入调用方程序集。</summary>
    public const string Version = BuildInfo.Version;

    /// <summary>当前加载的核心版本。联机查询使用此属性，不使用编译时的版本常量。</summary>
    public static string RuntimeVersion => Version;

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
            issue.Reported == null ? Text["lobby.missing"] + " " + ModuleName(issue.Module) :
            Text["lobby.mismatch"] + " " + ModuleName(issue.Module) + " " + issue.Reported;
        return name + " · " + why;
    }

    /// <summary>注册模组的设置入口。用插件 GUID 作为唯一标识，卸载时释放返回的句柄。</summary>
    public static IDisposable RegisterOptions(string id, TextTable words, string title, Action<Panel> draw,
        bool versusOnly = true) => RegisterOptions(id, words, title, draw, Array.Empty<TextTable>(), versusOnly);

    /// <summary>额外词表按资源名登记在本模组内，供客机翻译其他表中的名称。</summary>
    public static IDisposable RegisterOptions(string id, TextTable words, string title, Action<Panel> draw,
        TextTable[] extraTables, bool versusOnly = true) => RegisterOptions(id, words, title, draw, extraTables, versusOnly, null);

    /// <summary>挂在另一个模组下面。under 填对方的插件 GUID，对方没装时这一页留在「更多」。只在对抗模式显示。</summary>
    public static IDisposable RegisterOptions(string id, TextTable words, string title, Action<Panel> draw, string under)
    {
        if (under == null)
            throw new ArgumentNullException(nameof(under));
        return RegisterOptions(id, words, title, draw, Array.Empty<TextTable>(), true, under);
    }

    // 公开的重载都转到这里。发布后公开成员不能删，所以全参数的这一个留在内部。
    internal static IDisposable RegisterOptions(string id, TextTable words, string title, Action<Panel> draw,
        TextTable[] extraTables, bool versusOnly, string under)
    {
        if (!ValidKey(id) || string.IsNullOrWhiteSpace(title))
            throw new ArgumentException("Provide a stable module ID and a title.");
        if (draw == null)
            throw new ArgumentNullException(nameof(draw));
        if (extraTables == null || Array.IndexOf(extraTables, null) >= 0)
            throw new ArgumentException("Provide a list of non-null text tables.", nameof(extraTables));
        if (Modules.Exists(other => other.Id == id))
            throw new InvalidOperationException($"Settings already registered by {id}.");
        if (under != null && (!ValidKey(under) || under == id))
            throw new ArgumentException("Provide the GUID of another plugin.", nameof(under));
        var module = new Module(id, words, title, draw, versusOnly, under);
        foreach (var table in extraTables)
            module.Tables.Add(table.Name, table);
        // 页签名和组名来自核心词表，客机也要能按键换成本机语言。
        if (!module.Tables.ContainsKey(Text.Name))
            module.Tables.Add(Text.Name, Text);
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
        public readonly string Id, Under;
        public readonly bool VersusOnly;
        private readonly TextTable _words;
        private readonly string _title;
        public readonly Action<Panel> Draw;
        public readonly Dictionary<string, TextTable> Tables = new(StringComparer.Ordinal);
        public bool CaptureFailed;
        public string Title => _words == null ? _title : _words[_title];
        public Caption Label => _words == null ? new Caption(_title) : _words.Label(_title);

        public Module(string id, TextTable words, string title, Action<Panel> draw, bool versusOnly, string under)
        {
            Id = id;
            Under = under;
            _words = words;
            _title = title;
            Draw = draw;
            if (words != null)
                Tables.Add("", words);
            VersusOnly = versusOnly;
        }

        public void Dispose()
        {
            if (Modules.Remove(this))
                _registrations++;
        }
    }

    private static int _registrations;
    private static readonly List<Module> Modules = new();
    private static readonly TextTable Text = new(typeof(Panel), "api");

    private static bool ValidKey(string key) => LobbyPage.ValidKey(key);

    // 只给这份快照添加别名。外部职业用 GUID 和职业名，同名任务用稳定的任务编号区分。
    private static Dictionary<string, TextTable> TablesOf(Module module, bool ownRolesOnly = false)
    {
        if (module == null)
            return null;
        var tables = new Dictionary<string, TextTable>(module.Tables, StringComparer.Ordinal);
        foreach (var role in Roles.All)
        {
            if (role.Words == null || ownRolesOnly && role.Guid != module.Id)
                continue;
            string alias = role.Guid == module.Id ? role.Words.Name : role.Id;
            tables.TryAdd(alias, role.Words);
        }
        foreach (var task in Tasks.All)
            if (!ownRolesOnly || task.Guid == module.Id)
                tables.TryAdd("task_" + (int)task.Goal, task.Words);
        return tables;
    }

    /// <summary>标题界面允许预设全部选项。进入合作大厅后只显示通用房规。</summary>
    public bool Versus { get; private set; }
    private static IPanelView _registered, _drawing;
    private static bool _expand;
    private static (GameManager Game, int RoundId, string Text, string Subtitle, float Expires) _notice;

    private void Awake()
    {
        PluginPatches.Install(this, Id);
        Roles.Changed += EntriesChanged;
        Tasks.Changed += EntriesChanged;
    }

    private static void EntriesChanged() => _registrations++;

    private void OnDestroy()
    {
        Roles.Changed -= EntriesChanged;
        Tasks.Changed -= EntriesChanged;
        LobbySync.Close();
        ReadOnly = _guest = false;
        Harmony.UnpatchID(Id);
        Modules.Clear();
        _registrations++;
        _notice = default;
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
    internal static void RegisterView(IPanelView view)
    {
        if (view == null)
            throw new ArgumentNullException(nameof(view));
        if (ReferenceEquals(view, _registered))
            return;
        UnregisterView(_registered);
        _registered = view;
    }

    /// <summary>只注销当前注册的同一实例，旧插件迟到的卸载不影响新界面。</summary>
    internal static void UnregisterView(IPanelView view)
    {
        if (view == null || !ReferenceEquals(view, _registered))
            return;
        _registered = null;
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
        bool lobby = Lobby(game);
        if (!lobby || !game.IsHost)
            _snapshotCurrent = null;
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
                DrawBoard(versus);
        }
        finally
        {
            _drawing.End();
        }
    }

    /// <summary>子页的键在当前父页内唯一，显示名称随本机语言切换。</summary>
    public void Page(TextTable text, string key, Action<Panel> draw) => Child(text, key, draw, null);
    public void Page(string title, Action<Panel> draw) => Page(null, title, draw);

    /// <summary>同一行左侧进入详情，右侧切换开关。读取快照不改变值。</summary>
    public bool Feature(TextTable words, string key, bool value, Action<Panel> detail) =>
        Child(words, key, detail, value);

    public bool Feature(string title, bool value, Action<Panel> detail) => Feature(null, title, value, detail);

    /// <summary>带默认值的功能行。</summary>
    public bool Feature(TextTable words, string key, bool value, bool initial, Action<Panel> detail) =>
        Child(words, key, detail, value, initial);
    public bool Feature(string title, bool value, bool initial, Action<Panel> detail) =>
        Child(null, title, detail, value, initial);

    // 内部调用方已有自己的标题词条，但外部职业的页键必须用稳定的 GUID.职业 ID，避免同名碰撞。
    internal bool Feature(string key, Caption title, bool value, bool initial, Action<Panel> detail) =>
        Child(key, title, detail, value, initial);

    private bool Child(TextTable words, string key, Action<Panel> draw, bool? enabled, bool? initial = null)
    {
        if (!ValidKey(key))
            throw new ArgumentException("A page key must be one nonempty path segment.", nameof(key));
        if (draw == null)
            throw new ArgumentNullException(nameof(draw));
        return Child(key, words == null ? new Caption(key) : words.Label(key), draw, enabled, initial);
    }

    /// <summary>只在按下按钮的这一帧返回 true。</summary>
    public bool Button(string caption) => _recording == null && Shown() && _drawing.Button(caption);
    public void Note(string text) => Note(new Caption(text));

    public void Note(Caption text)
    {
        if (_recording != null)
            _recording.Note(text);
        else if (Shown())
            _drawing.Note(text.Value);
    }

    public bool Toggle(string title, bool value) => Toggle(new Caption(title), value);
    public bool Toggle(Caption title, bool value) => Toggle(title, value, null);

    /// <summary>带默认值的开关。改过时板子上有图钉，房主能一键恢复。</summary>
    public bool Toggle(Caption title, bool value, bool initial) => Toggle(title, value, (bool?)initial);
    public bool Toggle(string title, bool value, bool initial) => Toggle(new Caption(title), value, (bool?)initial);

    private bool Toggle(Caption title, bool value, bool? initial)
    {
        int number = value ? 1 : 0;
        int? start = initial.HasValue ? initial.Value ? 1 : 0 : null;
        if (_recording != null)
        {
            _recording.Add("B", title, number, initial: start);
            return value;
        }
        return Quiet(title, ref number, start, 0) ? number == 1 : _drawing.Toggle(title.Value, value, initial);
    }

    /// <summary>显示互斥的具名选项。返回有效下标，客机只收到当前名称。</summary>
    public int Choice(string title, int value, IReadOnlyList<string> choices) => Choice(title, value, choices, null);

    /// <summary>带默认项的选项。</summary>
    public int Choice(string title, int value, IReadOnlyList<string> choices, int initial) =>
        Choice(title, value, choices, (int?)initial);

    private int Choice(string title, int value, IReadOnlyList<string> choices, int? initial)
    {
        if (choices == null || choices.Count == 0)
            throw new ArgumentException("Provide at least one choice.", nameof(choices));
        if (value < 0 || value >= choices.Count)
            throw new ArgumentOutOfRangeException(nameof(value));
        if (initial < 0 || initial >= choices.Count)
            throw new ArgumentOutOfRangeException(nameof(initial));
        if (_recording != null)
        {
            _recording.Choice(new Caption(title), new Caption(choices[value]), initial.HasValue && initial.Value != value);
            return value;
        }
        return Quiet(new Caption(title), ref value, initial, 1, choices[value], initial.HasValue ? choices[initial.Value] : null)
            ? value : _drawing.Choice(title, value, choices, initial);
    }

    /// <summary>按名称键声明选项。客机只翻译房主当前选中的一项，不使用本机选项下标。</summary>
    public int Choice(TextTable table, string key, int value, string[] keys) => Choice(table, key, value, keys, null);

    /// <summary>带默认项的选项。</summary>
    public int Choice(TextTable table, string key, int value, string[] keys, int initial) =>
        Choice(table, key, value, keys, (int?)initial);

    private int Choice(TextTable table, string key, int value, string[] keys, int? initial)
    {
        if (table == null)
            throw new ArgumentNullException(nameof(table));
        if (keys == null || keys.Length == 0)
            throw new ArgumentException("Provide at least one choice.", nameof(keys));
        if (value < 0 || value >= keys.Length)
            throw new ArgumentOutOfRangeException(nameof(value));
        if (initial < 0 || initial >= keys.Length)
            throw new ArgumentOutOfRangeException(nameof(initial));
        if (_recording != null)
        {
            _recording.Choice(table.Label(key), table.Label(keys[value]), initial.HasValue && initial.Value != value);
            return value;
        }
        return Quiet(table.Label(key), ref value, initial, 1, table[keys[value]], initial.HasValue ? table[keys[initial.Value]] : null)
            ? value : _drawing.Choice(table[key], value, table.Choices(keys), initial);
    }

    public int Step(string title, int value, int min, int max, int scale = 1) =>
        Step(new Caption(title), value, min, max, scale);

    public int Step(Caption title, int value, int min, int max, int scale = 1) =>
        Step(title, value, min, max, scale, 1, null);

    /// <summary>带默认值和步长的数值。step 是点一下加减号走多少，存的仍是除以 scale 之前的整数。</summary>
    public int Step(Caption title, int value, int min, int max, int scale, int step, int initial) =>
        Step(title, value, min, max, scale, step, (int?)initial);
    public int Step(string title, int value, int min, int max, int scale, int step, int initial) =>
        Step(new Caption(title), value, min, max, scale, step, (int?)initial);

    private int Step(Caption title, int value, int min, int max, int scale, int step, int? initial)
    {
        // 上下限相等就是只读的一行，塔罗师的最后一张牌这样用。
        if (min > max)
            throw new ArgumentOutOfRangeException(nameof(min), "The minimum is above the maximum.");
        if (scale is < 1 or > 1000)
            throw new ArgumentOutOfRangeException(nameof(scale), "Scale must be between 1 and 1000.");
        if (step < 1)
            throw new ArgumentOutOfRangeException(nameof(step));
        if (_recording != null)
        {
            _recording.Add("N", title, value, scale, initial);
            return value;
        }
        return Quiet(title, ref value, initial, scale) ? value :
            _drawing.Step(title.Value, value, min, max, scale, step, initial);
    }
}
