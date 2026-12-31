using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.API;

public sealed partial class Panel
{
    private static bool _guest;
    private float _nextCapture;
    private Func<bool> _snapshotCurrent;
    private (string Host, string Peer, string Language) _detailSource;
    private readonly List<string> _detailLines = new();
    private float _nextNames;
    private readonly SortedDictionary<ulong, string> _players = new();
    private Listing _recording;
    private string _last;
    private (string Language, int Registrations, int RolesCount, string Host, string Guest) _locale;
    private readonly List<Module> _replayed = new();
    private readonly List<string> _rootNotes = new();
    private bool _validListing;

    // 房主和客机共用一份声明。表头进入子页，E 回到上一级，按钮动作不会进入快照。
    private sealed class Listing
    {
        private readonly StringBuilder _rows = new();
        private readonly List<(int Position, string Suffix)> _labels = new();
        private readonly HashSet<string> _paths = new(StringComparer.Ordinal);
        private TextTable _primary;
        private Dictionary<string, TextTable> _noteTables;
        private bool _shortened;
        private string _path = "";
        private int _depth;

        private void EndRow(string tag)
        {
            if (tag != null)
                _labels.Add((_rows.Length, "\t@" + tag));
            _rows.Append('\n');
        }

        public void Visit(Panel panel, string key, Caption title, bool? enabled, Action<Panel> draw,
            string tab = null, bool? initial = null)
        {
            if (_depth >= LobbyPage.MaxDepth)
                throw new InvalidOperationException("Settings pages contain a cycle or are nested too deeply.");
            var parent = _path;
            string child = parent.Length == 0 ? key : parent + "/" + key;
            if (!_paths.Add(child))
                throw new InvalidOperationException($"Duplicate settings page: {child}");
            _path = child;
            _rows.Append(enabled.HasValue ? "F\t" : "P\t").Append(_path).Append('\t').Append(SingleLine(title.Value));
            if (enabled.HasValue)
                _rows.Append(enabled.Value ? "\t1" : "\t0");
            if (tab != null)
                _rows.Append("\tt=").Append(tab);
            if (initial.HasValue)
                _rows.Append(initial.Value ? "\td=1" : "\td=0");
            EndRow(title.Tag(_primary, false));
            _depth++;
            try
            {
                draw(panel);
            }
            finally
            {
                _depth--;
                _rows.Append("E\n");
                _path = parent;
            }
        }

        public void Note(Caption text)
        {
            string value = SingleLine(text.Value);
            string tag = text.Tag(_primary);
            if (_noteTables != null && tag != null && value.Length > 0 && Caption.ExpandNote(_noteTables, tag) == value)
            {
                // 缺正文时键和参数是必需字段，随模块一起计入 UTF-8 预算。
                _rows.Append("D\t\t@").Append(tag).Append('\n');
                _shortened = true;
                return;
            }
            _rows.Append("D\t").Append(value);
            EndRow(tag);
        }

        public void Choice(Caption label, Caption selected, bool changed)
        {
            _rows.Append("C\t").Append(SingleLine(label.Value)).Append('\t').Append(SingleLine(selected.Value));
            if (changed)
                _rows.Append("\tm=1");
            string left = label.Tag(_primary, false), right = selected.Tag(_primary, false);
            EndRow(left != null && right != null ? left + "|" + right : null);
        }

        public void Add(string kind, Caption label, int value, int scale = 0, int? initial = null)
        {
            if (kind == "N" && scale is < 1 or > 1000)
                throw new ArgumentOutOfRangeException(nameof(scale));
            _rows.Append(kind).Append('\t').Append(SingleLine(label.Value)).Append('\t').Append(value);
            if (scale > 0)
                _rows.Append('\t').Append(scale);
            if (initial.HasValue)
                _rows.Append("\td=").Append(initial.Value);
            EndRow(label.Tag(_primary, false));
        }

        public string Capture(Panel panel, bool versus)
        {
            const string root = "P\t\t\n";
            var sections = new List<(string Id, string Text, int Bytes, (int Position, string Suffix)[] Labels)>();
            var required = new List<(string Id, string Version)>();
            bool compact = LobbySync.Reports.Count > 1 && AllClientsReportModule(Id, Version);
            int left = LobbySync.SendSnapshot - root.Length, used = 0;
            bool skipped = false;
            foreach (var module in Modules.ToArray())
            {
                if (!versus && module.VersusOnly)
                    continue;
                // 每个模组只采一次。只隔离后台采集，界面上的回调仍由 DrawVisible 处理。
                _rows.Clear();
                _labels.Clear();
                module.Tables.TryGetValue("", out _primary);
                // 扩展上报了同一版本，也可能只在房主端注册词表。保留原文，仍按余量附带翻译标签。
                string version = compact && LobbySync.IsBundled(module.Id)
                    ? LobbySync.VersionOf(LobbySync.Local, module.Id) : null;
                _noteTables = version != null && AllClientsReportModule(module.Id, version) ? module.Tables : null;
                _shortened = false;
                try
                {
                    Visit(panel, module.Id, module.Label, null, module.Draw, module.Under);
                    string text = _rows.ToString();
                    int bytes = Encoding.UTF8.GetByteCount(text);
                    if (bytes > left)
                        skipped = true;
                    else
                    {
                        if (!LobbySync.ValidSnapshot(text))
                            throw new InvalidOperationException("Invalid settings data.");
                        sections.Add((module.Id, text, bytes, _labels.ToArray()));
                        if (_shortened)
                            required.Add((module.Id, version));
                        used += bytes;
                    }
                    module.CaptureFailed = false;
                }
                catch (Exception error) when (error is not OutOfMemoryException)
                {
                    skipped = true;
                    if (!module.CaptureFailed)
                        Debug.LogWarning($"[RatLab] Settings capture failed for {module.Id}: {error}");
                    module.CaptureFailed = true;
                }
            }
            // 完整快照正好放得下时，无须为缺项说明预留空间。
            _rows.Clear().Append(root);
            if (skipped || used > left)
            {
                string notice = "D\t" + Text["lobby.limit"] + "\n";
                _rows.Append(notice);
                left -= Encoding.UTF8.GetByteCount(notice);
            }
            int spare = used <= left ? left - used : LobbySync.FitModules(sections, left, section => (section.Id, section.Bytes));
            foreach (var section in sections)
            {
                int from = 0;
                foreach (var label in section.Labels)
                {
                    // 标签只含 ASCII 键与十进制数。
                    if (label.Suffix.Length > spare)
                        continue;
                    _rows.Append(section.Text, from, label.Position - from).Append(label.Suffix);
                    from = label.Position;
                    spare -= label.Suffix.Length;
                }
                _rows.Append(section.Text, from, section.Text.Length - from);
            }
            // 只在待发送时复核本次用到的词表。失配时在本帧采集完整说明。
            panel._snapshotCurrent = required.Count == 0 ? null : () =>
            {
                if (AllClientsReportModule(Id, Version) &&
                    required.All(pair => AllClientsReportModule(pair.Id, pair.Version)))
                    return true;
                panel._nextCapture = 0;
                return false;
            };
            return _rows.ToString();
        }
    }

    private static string SingleLine(string text) => (text ?? "").Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');

    private void PublishOptions(bool versus)
    {
        if (LobbySync.Snapshot.Length > 0 && Time.unscaledTime < _nextCapture)
            return;
        _nextCapture = Time.unscaledTime + .25f;
        Hosting = true;
        _recording = new Listing();
        try
        {
            LobbySync.Publish(_recording.Capture(this, versus));
        }
        finally
        {
            _recording = null;
            Hosting = false;
        }
    }

    // 换语言、模块登记或快照变化时才重新读。客机只读数据，不执行设置回调。
    private bool ReadListing()
    {
        string data = LobbySync.Snapshot;
        LobbySync.Reports.TryGetValue(NetworkManager.ServerClientId, out string host);
        var locale = (TextTable.Language, _registrations, Roles.All.Count, host, LobbySync.Local);
        if (_last == data && _locale == locale)
            return _replayed.Count > 0;
        _last = data;
        _locale = locale;
        _replayed.Clear();
        _rootNotes.Clear();
        _validListing = false;
        _nextAudit = 0;
        if (string.IsNullOrEmpty(data))
            return false;
        bool sameApi = LobbySync.VersionOf(host, Id) == Version && LobbySync.VersionOf(LobbySync.Local, Id) == Version;
        var root = LobbyPage.Read(data, LocalTables, sameApi);
        if (root == null)
            return false;
        _validListing = true;
        Prepare(root);
        foreach (var row in root.Rows)
            if (row.Child != null)
                _replayed.Add(new Module(row.Child.Path, null, row.Child.Title, row.Child.Draw, false, row.Child.Tab));
            else if (row.Kind == 'D' && !string.IsNullOrWhiteSpace(row.Label))
                _rootNotes.Add(Text.HasTranslation("lobby.limit", row.Label) ? Text["lobby.limit"] : row.Label);
        return _replayed.Count > 0;
    }

    private void Prepare(LobbyPage page)
    {
        page.Draw = _ => Replay(page);
        foreach (var row in page.Rows)
            if (row.Child != null)
                Prepare(row.Child);
    }

    private Module LocalModule(string id)
    {
        string version = LobbySync.VersionOf(_locale.Guest, id);
        if (version == null || version != LobbySync.VersionOf(_locale.Host, id))
            return null;
        return Modules.Find(module => module.Id == id);
    }

    // 登记职业的词表跟在职业页后面，客机同版时一并拿来换成本机语言。
    private Dictionary<string, TextTable> LocalTables(string id)
    {
        var module = LocalModule(id);
        if (module == null)
            return null;
        if (id != "ratlab.advanced" || Roles.All.Count == 0)
            return module.Tables;
        var tables = new Dictionary<string, TextTable>(module.Tables, StringComparer.Ordinal);
        foreach (var role in Roles.All)
        {
            if (role.Words == null || tables.ContainsKey(role.Words.Name))
                continue;
            string version = LobbySync.VersionOf(_locale.Guest, role.Guid);
            if (version != null && version == LobbySync.VersionOf(_locale.Host, role.Guid))
                tables.Add(role.Words.Name, role.Words);
        }
        return tables;
    }

    // 上报和比对只用 GUID。内置模块在详情里附短号，第三方保留完整标识。
    private static string ModuleName(string id, bool details = false)
    {
        string name = id switch
        {
            Id => Text["lobby.mod-api"],
            "ratlab.config" => Text["lobby.mod-config"],
            "ratlab.qol" => Text["lobby.mod-qol"],
            "ratlab.advanced" => Text["lobby.mod-advanced"],
            "ratlab.maploader" => Text["lobby.mod-maploader"],
            "ratlab.rooms" => Text["lobby.mod-rooms"],
            _ => null
        };
        if (name == null)
            return id;
        return details ? name + " (" + id.Substring("ratlab.".Length) + ")" : name;
    }

    private static string Summary(string host, string peer)
    {
        if (peer == null || host == null)
            return Text["lobby.unknown"];
        if (peer == host)
            return Text["lobby.match"];
        foreach (string part in host.Split('|'))
        {
            int stop = part.IndexOf('=');
            if (stop < 0)
                continue;
            string module = part.Substring(0, stop);
            string version = LobbySync.VersionOf(peer, module);
            if (version == null)
                return Text["lobby.missing"] + " " + ModuleName(module);
            if (version != part.Substring(stop + 1))
                return Text["lobby.mismatch"] + " " + ModuleName(module) + " " + version;
        }
        return Text["lobby.extra"];
    }

    private static string PlayerName(string name)
    {
        var text = new StringBuilder();
        foreach (char c in name)
        {
            if (char.IsControl(c) || c is '\u2028' or '\u2029' or (>= '\u202A' and <= '\u202E') or (>= '\u2066' and <= '\u2069'))
                continue;
            if (text.Length >= 21 && !char.IsLowSurrogate(c))
                return text.Append('…').ToString();
            text.Append(c);
        }
        return text.ToString().Trim();
    }

    private void ReadModuleDetails(string host, string peer)
    {
        // 报告已按模块 ID 排序并校验。只保留当前详情的文字，姓名和页码另取。
        var source = (host, peer, TextTable.Language);
        if (_detailSource == source)
            return;
        var modules = new SortedDictionary<string, (string Expected, string Own)>(StringComparer.Ordinal);
        void Read(string manifest, bool fromHost)
        {
            foreach (string item in manifest.Split('|'))
            {
                int split = item.IndexOf('=');
                string id = item.Substring(0, split);
                string version = item.Substring(split + 1);
                modules.TryGetValue(id, out var row);
                modules[id] = fromHost ? (version, null) : (row.Expected, version);
            }
        }
        bool compare = host != null && host != peer;
        if (compare)
            Read(host, true);
        Read(peer, false);
        _detailLines.Clear();
        foreach (var module in modules)
        {
            var (expected, own) = module.Value;
            string status = own == null ? Text["lobby.missing"] : !compare || expected == own ? own :
                expected == null ? $"{own} · {Text["lobby.extra"]}" : $"{own} · {Text["lobby.mismatch"]} ({expected})";
            _detailLines.Add(ModuleName(module.Key, details: true) + "    " + status);
        }
        _detailSource = source;
    }

    private string _summaryHost, _summaryLanguage, _rootIssueNote, _rosterIssueNote;
    private int _summaryReports = -1, _summaryConnected = -1;

    private struct IssueBucket
    {
        public int Count;
        private string _first, _second, _third;

        public void Add(string name)
        {
            Count++;
            if (_first == null)
                _first = ShortName(name);
            else if (_second == null)
                _second = ShortName(name);
            else if (_third == null)
                _third = ShortName(name);
        }

        public readonly void Append(StringBuilder text, string label, bool includeNames)
        {
            if (Count == 0)
                return;
            if (text.Length > 0)
                text.Append(" · ");
            text.Append(label).Append(' ').Append(Count.ToString(System.Globalization.CultureInfo.InvariantCulture));
            if (!includeNames || _first == null)
                return;
            text.Append(" (").Append(_first);
            if (_second != null)
                text.Append(", ").Append(_second);
            if (_third != null)
                text.Append(", ").Append(_third);
            if (Count > 3)
                text.Append(", …");
            text.Append(')');
        }
    }

    private struct LobbyIssueSummary
    {
        public IssueBucket Unreported, MissingModule, VersionMismatch;
        public readonly bool HasIssues => Unreported.Count > 0 || MissingModule.Count > 0 || VersionMismatch.Count > 0;

        public readonly string Format(bool includeNames)
        {
            if (!HasIssues)
                return null;
            var text = new StringBuilder();
            Unreported.Append(text, Text["lobby.unknown"], includeNames);
            MissingModule.Append(text, Text["lobby.missing"], includeNames);
            VersionMismatch.Append(text, Text["lobby.mismatch"], includeNames);
            return text.ToString();
        }
    }

    private static string ShortName(string name)
    {
        if (name.Length <= 12)
            return name;
        int end = char.IsHighSurrogate(name[11]) ? 11 : 12;
        return name.Substring(0, end).TrimEnd() + "…";
    }

    private static void ClassifyPeer(string[] hostModules, string peer, out bool missing, out bool mismatch)
    {
        missing = false;
        mismatch = false;
        foreach (string part in hostModules)
        {
            int stop = part.IndexOf('=');
            if (stop < 0)
                continue;
            string version = LobbySync.VersionOf(peer, part.Substring(0, stop));
            if (version == null)
                missing = true;
            else if (version != part.Substring(stop + 1))
                mismatch = true;
            if (missing && mismatch)
                return;
        }
    }

    private LobbyIssueSummary CollectIssues(string host, IReadOnlyDictionary<ulong, string> reports)
    {
        var summary = new LobbyIssueSummary();
        if (host == null)
            return summary;
        string[] expected = null;
        int index = 0;
        foreach (var entry in _players)
        {
            index++;
            if (!reports.TryGetValue(entry.Key, out var peer) || peer == null)
            {
                summary.Unreported.Add(entry.Value.Length > 0 ? entry.Value : Text.Format("lobby.player", index));
                continue;
            }
            if (peer == host)
                continue;
            expected ??= host.Split('|');
            ClassifyPeer(expected, peer, out bool missing, out bool mismatch);
            if (!missing && !mismatch)
                continue;
            string name = entry.Value.Length > 0 ? entry.Value : Text.Format("lobby.player", index);
            if (missing)
                summary.MissingModule.Add(name);
            if (mismatch)
                summary.VersionMismatch.Add(name);
        }
        return summary;
    }

    private bool RefreshPlayers(out NetworkManager net, out string host)
    {
        var game = GameManager.instance;
        if (!Round.Connected(game))
        {
            net = null;
            host = null;
            _players.Clear();
            _nextNames = 0;
            _summaryHost = _summaryLanguage = _rootIssueNote = _rosterIssueNote = null;
            _summaryReports = _summaryConnected = -1;
            return false;
        }
        net = game.NetworkManager;
        var reports = LobbySync.Reports;
        reports.TryGetValue(NetworkManager.ServerClientId, out host);
        int connected = net.IsHost && net.ConnectedClientsIds != null ? net.ConnectedClientsIds.Count : 0;
        bool rosterChanged = reports.Count != _summaryReports || connected != _summaryConnected || host != _summaryHost;
        bool refreshed = rosterChanged || Time.unscaledTime >= _nextNames;
        if (refreshed)
        {
            _nextNames = Time.unscaledTime + .25f;
            _players.Clear();
            if (game.AllPlayerControllers != null)
                foreach (var actor in game.AllPlayerControllers)
                    if (actor && actor.IsSpawned)
                        _players[actor.OwnerClientId] = PlayerName(actor.UserNameVar.Value.ToString());
            foreach (var id in reports.Keys)
                if (!_players.ContainsKey(id))
                    _players.Add(id, "");
            if (net.IsHost && net.ConnectedClientsIds != null)
                foreach (var id in net.ConnectedClientsIds)
                    if (!_players.ContainsKey(id))
                        _players.Add(id, "");
        }
        string language = TextTable.Language;
        if (refreshed || language != _summaryLanguage)
        {
            var issues = CollectIssues(host, reports);
            _rootIssueNote = issues.Format(includeNames: false);
            _rosterIssueNote = issues.Format(includeNames: true);
            _summaryHost = host;
            _summaryLanguage = language;
            _summaryReports = reports.Count;
            _summaryConnected = connected;
        }
        return true;
    }
}
