using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Text;
using BepInEx.Bootstrap;
using HarmonyLib;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.API;

/// <summary>大厅内自报已启用的 Rat Lab 模块与主动参与的插件。房主汇总并附上只读房规。</summary>
[HarmonyPatch]
internal static class LobbySync
{
    internal const string Channel = "ratlab.lobby.4";
    private const string Prefix = "ratlab.";
    private const byte Report = 1, State = 2;
    private const int Header = sizeof(byte) + sizeof(uint);
    // 收的上限发布后不再改，旧版会一直按它拒收。房规发多少以后可以调，不超过收的上限就行。
    private const int MaxMembers = 32, MaxManifest = 2 * 1024;
    internal const int MaxSnapshot = 64 * 1024, SendSnapshot = 32 * 1024;
    private const int MaxRoster = MaxMembers * (20 + 1 + MaxManifest + 1);
    private static readonly UTF8Encoding Utf8 = new(false, true);
    private static readonly SortedDictionary<ulong, string> Members = new();
    private static readonly Dictionary<ulong, (uint Token, object Client, string Manifest)> Recipients = new();
    private static readonly HashSet<ulong> PendingReplies = new();
    private static string _sentSnapshot;
    private static GameManager _game;
    private static NetworkManager _network;
    private static CustomMessagingManager _messages;
    private static ulong _localId;
    private static Registration _registration;
    private static bool _host, _dirty, _loading;
    private static object _hostClient;
    private static float _nextSend, _retry;

    public static IReadOnlyDictionary<ulong, string> Reports { get; } = new ReadOnlyDictionary<ulong, string>(Members);
    public static string Local { get; private set; } = "";
    internal static int Omitted { get; private set; }
    public static string Snapshot { get; private set; } = "";

    private static bool Attached => _messages != null && ReferenceEquals(_game, GameManager.instance) && Round.Connected(_game) &&
        ReferenceEquals(_network, _game.NetworkManager) && ReferenceEquals(_messages, _network.CustomMessagingManager) &&
        _host == _network.IsHost && _localId == _network.LocalClientId;

    private static bool Current => !_loading && Attached && _game.CurrentGameState.Value == GameState.InLobby;
    private static bool Starting => _loading && Attached && (_game.CurrentGameState.Value == GameState.InitializingGame ||
        (_host && _game.CurrentGameState.Value == GameState.InGame));

    internal static bool AllClientsReportModule(string id, string version) => ModuleIssue(id, version) == null;

    // 任务还要核对本机当前、进厅时和每个客机实际登记的集合。同插件的职业只要求同版。
    internal static bool TaskSetMatches(string id, string version) => TaskSuffix(id) is string suffix &&
        ModuleIssue(id, version, Panel.Version, suffix) == null;

    // 开局同时核对核心与玩法。房规翻译等单模块查询仍然只比较指定模块。
    internal static (ulong Client, string Module, string Reported)? ModuleIssue(string id, string version,
        string apiVersion = null, string taskSuffix = null)
    {
        if (!_host || (!Current && !Starting) || !RoleCheck.ValidGuid(id) || string.IsNullOrEmpty(version))
            return (_localId, null, null);

        // 房主没有上报包。客机必须仍是上报时那条 NGO 连接，重连后复用编号也不能沿用旧报告。
        var clients = _network.ConnectedClients;
        if (!SameConnection(_localId, _hostClient))
            return (_localId, null, null);
        if (Check(_localId, Local) is { } local)
            return local;
        foreach (var pair in clients)
        {
            if (pair.Key == _localId)
                continue;
            if (!Recipients.TryGetValue(pair.Key, out var report) || !ReferenceEquals(report.Client, pair.Value))
                return (pair.Key, null, null);
            if (Check(pair.Key, report.Manifest) is { } issue)
                return issue;
        }
        return null;

        (ulong, string, string)? Check(ulong client, string manifest)
        {
            if (apiVersion != null)
            {
                string api = Loaded(client, manifest, Panel.Id, apiVersion);
                if (api != apiVersion)
                    return (client, Panel.Id, api);
            }
            string actual = Loaded(client, manifest, id, version, taskSuffix);
            return actual == version ? null : (client, id, actual);
        }

        // 房主在进厅后仍可能停用模块。清单一致时再核对当前实例。
        static string Loaded(ulong client, string manifest, string module, string expected, string suffix = null)
        {
            string entry = EntryOf(manifest, module);
            if (suffix != null && entry != expected + suffix)
                return null;
            string reported = VersionPart(entry);
            if (client != _localId || reported != expected)
                return reported;
            return Chainloader.PluginInfos.TryGetValue(module, out var plugin) ? ReportedVersion(module, plugin) : null;
        }
    }

    private static bool SameConnection(ulong id, object original) => original != null &&
        _network.ConnectedClients.TryGetValue(id, out var current) && ReferenceEquals(original, current);

    // 房主先改状态，再通知所有人过场。客机的状态同步也可能晚于这次 RPC。
    // 只补错过大厅首帧的登记，房主本机嵌套执行 RPC 时直接沿用同一份。
    [HarmonyPrefix, HarmonyPatch(typeof(GameManager), "StartLoadLevelClientRpc")]
    private static void Loading(GameManager __instance)
    {
        if (!ReferenceEquals(__instance, GameManager.instance) || Attached)
            return;
        Poll(__instance);
        // 客机尚显示大厅，但首包已随过场发出。状态同步到达时无需再补同一包。
        if (!_host && Current)
            _nextSend = float.PositiveInfinity;
    }

    public static void Poll(GameManager game, Func<bool> snapshotCurrent = null)
    {
        if (ReferenceEquals(game, _game) && Starting)
            return;
        bool initializing = false;
        if (!ReferenceEquals(game, _game) || !Current)
        {
            Close();
            if (!ReferenceEquals(game, GameManager.instance) || !Round.Connected(game) ||
                game.NetworkManager.CustomMessagingManager == null)
                return;
            initializing = game.CurrentGameState.Value == GameState.InitializingGame;
            if (!initializing && game.CurrentGameState.Value != GameState.InLobby)
                return;
            _game = game;
            _network = game.NetworkManager;
            _messages = _network.CustomMessagingManager;
            _host = _network.IsHost;
            _localId = _network.LocalClientId;
            _registration = new Registration();
            if (_host)
            {
                _network.ConnectedClients.TryGetValue(_localId, out var host);
                _hostClient = host;
                _network.OnServerStopped += _registration.Stopped;
            }
            Local = Manifest();
            if (Local.Length != 0)
                Members.Add(_localId, Local);
            _game.CurrentGameState.OnValueChanged += _registration.StateChanged;
            _network.OnClientDisconnectCallback += _registration.Disconnected;
            _messages.RegisterNamedMessageHandler(Channel, _registration.Message);
            _nextSend = 0;
            _retry = 2;
            if (initializing && (_host || Local.Length == 0))
            {
                Close(true);
                return;
            }
        }

        float now = Time.unscaledTime;
        if (now < _nextSend || Local.Length == 0)
            return;
        if (_host)
        {
            // 新连接可能在上次采集和这次下发之间加入。等房规恢复必要原文后再回复。
            if (!_dirty || Recipients.Count == 0 || (snapshotCurrent != null && !snapshotCurrent()))
                return;
            _dirty = false;
            // 限频期间可能改回原值。名单变化时已将上次下发的快照置空。
            bool all = _sentSnapshot != Snapshot;
            if (!all && PendingReplies.Count == 0)
                return;
            _nextSend = now + 0.5f;
            Broadcast(all);
            _sentSnapshot = Snapshot;
            PendingReplies.Clear();
        }
        else
        {
            // 首包可能早于房主注册。收到本次大厅的快照后即停止重发。
            _nextSend = now + _retry;
            _retry = Math.Min(_retry * 2, 30f);
            try
            {
                SendReport();
            }
            finally
            {
                if (initializing)
                    Close(true);
            }
        }
    }

    private static void SendReport()
    {
        byte[] data = Utf8.GetBytes(Local);
        using var packet = new FastBufferWriter(Header + data.Length, Allocator.Temp);
        packet.WriteByteSafe(Report);
        packet.WriteValueSafe(_registration.Token);
        packet.WriteBytesSafe(data, data.Length);
        // NGO 的非分片消息连头最多 1,296 字节，装不下满额清单。
        _messages.SendNamedMessage(Channel, NetworkManager.ServerClientId, packet, NetworkDelivery.ReliableFragmentedSequenced);
    }

    // 退订不影响正在分发的事件。即使复用同一条连接，旧回调也不能清理后一次登记。
    private sealed class Registration
    {
        public readonly uint Token = unchecked((uint)Guid.NewGuid().GetHashCode()) | 1u;
        public Dictionary<ulong, object> Missing;

        public void Message(ulong sender, FastBufferReader reader)
        {
            if (this == _registration)
                Receive(sender, reader);
        }

        public void StateChanged(GameState previous, GameState current)
        {
            if (this != _registration || (_loading && previous == GameState.InitializingGame && current == GameState.InGame))
                return;
            bool starting = previous == GameState.InLobby && current is GameState.InitializingGame or GameState.InGame &&
                Attached && _game.CurrentGameState.Value == current;
            // 客机还没收到本厅回执，离厅时按原标识和原清单补发一次，不等待回复。
            try
            {
                if (starting && !_host && Local.Length != 0 && !float.IsPositiveInfinity(_nextSend))
                    SendReport();
            }
            finally
            {
                if (this == _registration)
                    Close(starting && (_host || current == GameState.InitializingGame));
            }
        }

        public void Stopped(bool _)
        {
            if (this == _registration)
                Close();
        }

        public void Disconnected(ulong id)
        {
            if (this != _registration || _loading)
                return;
            if (id == _localId || id == NetworkManager.ServerClientId)
                Close();
            else if (RemoveReport(id))
                _dirty = _host;
        }
    }

    private static bool RemoveReport(ulong id)
    {
        if (!Members.Remove(id))
            return false;
        Recipients.Remove(id);
        PendingReplies.Remove(id);
        _sentSnapshot = null;
        return true;
    }

    internal static void FinishLoading()
    {
        if (_loading)
            Close();
    }

    public static void Close(bool starting = false)
    {
        if (_messages == null || (_loading && starting))
            return;
        bool listening = !_loading || _registration.Missing != null;
        if (!_loading)
        {
            _network.OnClientDisconnectCallback -= _registration.Disconnected;
            if (!_host)
                _game.CurrentGameState.OnValueChanged -= _registration.StateChanged;
            _dirty = false;
            PendingReplies.Clear();
            _sentSnapshot = null;
            Members.Clear();
            Snapshot = "";
            Omitted = 0;
        }
        // 离厅清空界面，只为还没有清单的原连接保留接收。已报过的版本和缺项都冻结。
        if (starting && _host && Local.Length != 0 && _network.ConnectedClients.Count <= MaxMembers)
            foreach (var pair in _network.ConnectedClients)
                if (pair.Key != _localId && pair.Value != null && (!Recipients.TryGetValue(pair.Key, out var report) ||
                    !ReferenceEquals(report.Client, pair.Value)))
                {
                    Recipients.Remove(pair.Key);
                    (_registration.Missing ??= new()).Add(pair.Key, pair.Value);
                }
        if (listening && (!starting || _registration.Missing == null))
            _messages.UnregisterNamedMessageHandler(Channel);
        _loading = starting;
        // 客机离厅立即撤销订阅和清单，只在本次过场保留连接身份，防止下一帧重复补报。
        if (!_host || !starting)
            Local = "";
        if (starting)
            return;
        if (_host)
        {
            _game.CurrentGameState.OnValueChanged -= _registration.StateChanged;
            _network.OnServerStopped -= _registration.Stopped;
        }
        _registration = null;
        _messages = null;
        _network = null;
        _game = null;
        _localId = 0;
        _hostClient = null;
        _host = false;
        Recipients.Clear();
    }

    public static void Publish(string value)
    {
        if (!_host || !Current || value == Snapshot || !ValidSnapshot(value))
            return;
        Snapshot = value;
        _dirty = true;
    }

    private static void Broadcast(bool all)
    {
        // 成员按网络编号排序。空行之后是原样保留换行和制表符的房主参数。
        var text = new StringBuilder();
        List<ulong> stale = null;
        foreach (var pair in Members)
        {
            // 离线回调可能晚于同号新连接。只在组包时清退旧报告，不把旧清单发给其他成员。
            if (pair.Key != _localId && (!Recipients.TryGetValue(pair.Key, out var report) ||
                !SameConnection(pair.Key, report.Client)))
            {
                (stale ??= new List<ulong>()).Add(pair.Key);
                continue;
            }
            text.Append(pair.Key.ToString(CultureInfo.InvariantCulture)).Append('\t').Append(pair.Value).Append('\n');
        }
        if (stale != null)
        {
            foreach (ulong id in stale)
                RemoveReport(id);
            all = true;
        }
        byte[] data = Utf8.GetBytes(text.Append('\n').Append(Snapshot).ToString());
        foreach (var pair in Recipients)
        {
            if (!all && !PendingReplies.Contains(pair.Key))
                continue;
            if (!SameConnection(pair.Key, pair.Value.Client))
                continue;
            using var packet = new FastBufferWriter(Header + data.Length, Allocator.Temp);
            packet.WriteByteSafe(State);
            packet.WriteValueSafe(pair.Value.Token);
            packet.WriteBytesSafe(data, data.Length);
            _messages.SendNamedMessage(Channel, pair.Key, packet, NetworkDelivery.ReliableFragmentedSequenced);
        }
    }

    private static void Receive(ulong sender, FastBufferReader reader)
    {
        int size = reader.Length - reader.Position - Header;
        if (size <= 0 || (_loading ? !_host || !Starting || Round.Active : !Current))
            return;
        object client = null;
        if (_host)
        {
            if (sender == _localId || !_network.ConnectedClients.TryGetValue(sender, out var connection) || connection == null || size > MaxManifest ||
                (Members.Count >= MaxMembers && !Members.ContainsKey(sender)))
                return;
            if (_loading && (_registration.Missing == null || !_registration.Missing.TryGetValue(sender, out var original) ||
                !ReferenceEquals(original, connection)))
                return;
            client = connection;
        }
        else if (sender != NetworkManager.ServerClientId || size > MaxRoster + 1 + MaxSnapshot)
            return;

        reader.ReadByteSafe(out byte kind);
        reader.ReadValueSafe(out uint token);
        if (token == 0 || (_host ? kind != Report : kind != State || token != _registration.Token))
            return;
        var data = new byte[size];
        reader.ReadBytesSafe(ref data, size);
        string text;
        try
        {
            text = Utf8.GetString(data);
        }
        catch (DecoderFallbackException)
        {
            return;
        }
        if (!_host)
        {
            AcceptState(text);
            return;
        }
        // 上报包没有可指定的玩家编号，房主只根据 NGO 的实际发送者记账。
        if ((Recipients.TryGetValue(sender, out var previous) && token == previous.Token &&
            ReferenceEquals(client, previous.Client) && previous.Manifest == text) ||
            !ValidManifest(text))
            return;
        Recipients[sender] = (token, client, text);
        if (_loading)
        {
            // 首份合法报告仅供开局核对，不再广播成员或房规。
            _registration.Missing.Remove(sender);
            return;
        }
        // 只有令牌或连接换了，其他成员看到的名单不变。
        if (previous.Manifest == text)
            PendingReplies.Add(sender);
        else
        {
            Members[sender] = text;
            _sentSnapshot = null;
        }
        _dirty = true;
    }

    private static void AcceptState(string text)
    {
        int end = text.IndexOf("\n\n", StringComparison.Ordinal);
        if (end <= 0 || end >= MaxRoster)
            return;
        string snapshot = text.Substring(end + 2);
        if (!ValidSnapshot(snapshot))
            return;
        string[] rows = text.Substring(0, end).Split('\n');
        if (rows.Length is < 2 or > MaxMembers)
            return;
        var reports = new Dictionary<ulong, string>(rows.Length);
        ulong last = 0;
        foreach (string row in rows)
        {
            int tab = row.IndexOf('\t');
            if (tab is <= 0 or > 20)
                return;
            string number = row.Substring(0, tab);
            // TryParse 即使设为 NumberStyles.None 也容许尾随空字符。
            if (!ulong.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out ulong id) ||
                id.ToString(CultureInfo.InvariantCulture) != number ||
                (reports.Count == 0 ? id != NetworkManager.ServerClientId : id <= last))
                return;
            string manifest = row.Substring(tab + 1);
            if (!ValidManifest(manifest))
                return;
            reports.Add(id, manifest);
            last = id;
        }
        // 任何一行无效都保留上一份完整快照。本机清单也不能由远端改写。
        if (!reports.TryGetValue(_localId, out string own) || own != Local)
            return;
        Members.Clear();
        foreach (var pair in reports)
            Members.Add(pair.Key, pair.Value);
        Snapshot = snapshot;
        _nextSend = float.PositiveInfinity;
    }

    internal static bool IsBundled(string id) => id is Panel.Id or "ratlab.config" or "ratlab.qol" or
        "ratlab.advanced" or "ratlab.rooms";

    // 仅在超限时分两遍预留完整条目。两遍均保持原顺序，剩余字节可继续放较小的扩展或翻译标签。
    internal static int FitModules<T>(List<T> entries, int remaining, Func<T, (string Id, int Bytes)> describe)
    {
        bool Skip(T entry, bool firstPass)
        {
            var (id, bytes) = describe(entry);
            if (IsBundled(id) != firstPass)
                return false;
            if (bytes > remaining)
                return true;
            remaining -= bytes;
            return false;
        }
        entries.RemoveAll(entry => Skip(entry, true));
        entries.RemoveAll(entry => Skip(entry, false));
        return remaining;
    }

    // 只有本机能检查插件类是否主动参与。远端清单只验证格式，不能据此推断本机的安装情况。
    private static string ReportedVersion(string id, BepInEx.PluginInfo plugin)
    {
        // 单人插件没有启动标记时会直接退出 Awake，加载器仍可能把它列为已启用。
        if (!RoleCheck.ValidGuid(id) || PluginPatches.RetiredFile(id) != null || id is "ratlab.practice" or "ratlab.testroom")
            return null;
        var instance = plugin?.Instance;
        if (!instance || !instance.isActiveAndEnabled)
            return null;
        var metadata = plugin.Metadata;
        if (metadata?.GUID != id || (!id.StartsWith(Prefix, StringComparison.Ordinal) &&
            !Roles.Owns(id) && !Tasks.Owns(id) && !instance.GetType().IsDefined(typeof(LobbyModuleAttribute), inherit: false)))
            return null;
        return metadata.Version?.ToString();
    }

    // 同号冲突已从 Tasks.All 排除。按原名排序，避免登记顺序或截短的 GameGoal 影响比对。
    private static string TaskSuffix(string id)
    {
        if (!Tasks.Owns(id))
            return null;
        var names = Tasks.All.Where(task => task.Guid == id).Select(task => task.Name).OrderBy(name => name, StringComparer.Ordinal);
        return "+t" + Role.Hash(string.Join("|", names)).ToString("x16", CultureInfo.InvariantCulture);
    }

    private static string Manifest()
    {
        var modules = new List<(string Id, string Text)>();
        int bytes = 0;
        foreach (var pair in Chainloader.PluginInfos)
        {
            string version = ReportedVersion(pair.Key, pair.Value);
            if (version == null)
                continue;
            string row = pair.Key + "=" + version + TaskSuffix(pair.Key);
            modules.Add((pair.Key, row));
            bytes += row.Length + 1;
        }
        modules.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
        // ID 和版本只含 ASCII。每项多算一个分隔符，最后一项省下的一个字节留给清单。
        int count = modules.Count;
        if (bytes > MaxManifest + 1)
            FitModules(modules, MaxManifest + 1, item => (item.Id, item.Text.Length + 1));
        Omitted = count - modules.Count;
        // 本机条目来自已核对的 BepInEx 元数据。远端输入才需要按报文重新解析。
        return modules.Exists(item => item.Id == Panel.Id) ? string.Join("|", modules.ConvertAll(item => item.Text)) : "";
    }

    internal static string VersionOf(string manifest, string id) => VersionPart(EntryOf(manifest, id));

    internal static string VersionPart(string entry)
    {
        int plus = entry?.IndexOf('+') ?? -1;
        return plus < 0 ? entry : entry.Substring(0, plus);
    }

    internal static string EntryOf(string manifest, string id)
    {
        if (manifest == null)
            return null;
        foreach (string pair in manifest.Split('|'))
            if (pair.StartsWith(id + "=", StringComparison.Ordinal))
                return pair.Substring(id.Length + 1);
        return null;
    }

    private static bool ValidManifest(string text)
    {
        if (text.Length is 0 or > MaxManifest)
            return false;
        string previous = null;
        bool api = false;
        foreach (string item in text.Split('|'))
        {
            int split = item.IndexOf('=');
            if (split <= 0)
                return false;
            string id = item.Substring(0, split);
            string entry = item.Substring(split + 1);
            string version = VersionPart(entry);
            if (!RoleCheck.ValidGuid(id) || string.CompareOrdinal(previous, id) >= 0 ||
                !Version.TryParse(version, out var number) || number.ToString() != version)
                return false;
            if (entry != version)
            {
                if (entry.Length != version.Length + 18 || entry[version.Length + 1] != 't')
                    return false;
                for (int i = version.Length + 2; i < entry.Length; i++)
                    if (entry[i] is not (>= '0' and <= '9' or >= 'a' and <= 'f'))
                        return false;
            }
            api |= id == Panel.Id;
            previous = id;
        }
        return api;
    }

    internal static bool ValidSnapshot(string value)
    {
        if (value == null || value.Length > MaxSnapshot)
            return false;
        foreach (char c in value)
            if (char.IsControl(c) && c is not ('\n' or '\t' or '\r'))
                return false;
        try
        {
            return Utf8.GetByteCount(value) <= MaxSnapshot;
        }
        catch (EncoderFallbackException)
        {
            return false;
        }
    }
}
