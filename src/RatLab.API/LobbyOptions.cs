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
    private bool _showMembers;
    private int _memberOffset;
    private float _nextCapture;
    private Func<bool> _snapshotCurrent;
    private int _detail = -1;
    private (string Host, string Peer, string Language) _detailSource;
    private readonly List<string> _detailLines = new();
    private float _nextNames;
    private readonly SortedDictionary<ulong, string> _players = new();
    private Listing _recording;
    private string _last, _guestPath = "";
    private (string Language, int Registrations, string Host, string Guest) _locale;
    private readonly Dictionary<string, PageData> _published = new(StringComparer.Ordinal);
    private const int MaxDepth = 8;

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

        public void Visit(Panel panel, string key, Caption title, bool? enabled, Action<Panel> draw)
        {
            if (_depth >= MaxDepth)
                throw new InvalidOperationException("Settings pages contain a cycle or are nested too deeply.");
            var parent = _path;
            string child = parent.Length == 0 ? key : parent + "/" + key;
            if (!_paths.Add(child))
                throw new InvalidOperationException($"Duplicate settings page: {child}");
            _path = child;
            _rows.Append(enabled.HasValue ? "F\t" : "P\t").Append(_path).Append('\t').Append(SingleLine(title.Value));
            if (enabled.HasValue)
                _rows.Append(enabled.Value ? "\t1" : "\t0");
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

        public void Choice(Caption label, Caption selected)
        {
            _rows.Append("C\t").Append(SingleLine(label.Value)).Append('\t').Append(SingleLine(selected.Value));
            string left = label.Tag(_primary, false), right = selected.Tag(_primary, false);
            EndRow(left != null && right != null ? left + "|" + right : null);
        }

        public void Add(string kind, Caption label, int value, int scale = 0)
        {
            if (kind == "N" && scale is < 1 or > 1000)
                throw new ArgumentOutOfRangeException(nameof(scale));
            _rows.Append(kind).Append('\t').Append(SingleLine(label.Value)).Append('\t').Append(value);
            if (scale > 0)
                _rows.Append('\t').Append(scale);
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
                    Visit(panel, module.Id, module.Page.Label, null, module.Page.Draw);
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

    private sealed class PageData
    {
        public string Path, Title;
        public PageData Parent;
        public readonly List<(string Label, int Value, int Scale, PageData Child, string[] Choice)> Rows = new();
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

    // 换语言、模块登记或快照变化时才重新取词。客机只读数据，不执行设置回调。
    private bool ReadListing()
    {
        string data = LobbySync.Snapshot;
        LobbySync.Reports.TryGetValue(NetworkManager.ServerClientId, out string host);
        var locale = (TextTable.Language, _registrations, host, LobbySync.Local);
        if (_last == data && _locale == locale)
            return _published.Count > 0;
        _last = data;
        _locale = locale;
        _published.Clear();
        if (string.IsNullOrEmpty(data))
            return false;
        if (!ParseListing(data))
        {
            _published.Clear();
            _guestPath = "";
            return false;
        }
        if (!_published.ContainsKey(_guestPath))
            _guestPath = "";
        return true;
    }

    private Module LocalModule(string id)
    {
        string version = LobbySync.VersionOf(_locale.Guest, id);
        if (version == null || version != LobbySync.VersionOf(_locale.Host, id))
            return null;
        return Modules.Find(module => module.Id == id);
    }

    private static void Translate(ref string[] fields, Module module)
    {
        int count = fields[0] switch { "D" => 2, "P" or "B" or "C" => 3, "N" or "F" => 4, _ => 0 };
        if (count == 0 || fields.Length != count + 1 || !fields[count].StartsWith("@", StringComparison.Ordinal))
            return;
        string info = fields[count].Substring(1);
        Array.Resize(ref fields, count);
        if (module == null || info.Length > 2 * Caption.MaxTagLength + 1)
            return;
        string[] labels = info.Split('|');
        if (labels.Length != (fields[0] == "C" ? 2 : 1))
            return;
        int slot = fields[0] is "P" or "F" ? 2 : 1;
        for (int i = 0; i < labels.Length; i++)
        {
            labels[i] = Caption.Localize(module.Tables, labels[i], fields[slot + i], fields[0] == "D");
            if (labels[i] == null)
                return;
        }
        Array.Copy(labels, 0, fields, slot, labels.Length);
    }

    private bool ParseListing(string data)
    {
        string[] lines = data.Split('\n');
        if (lines[0] != "P\t\t")
            return false;
        var page = new PageData { Path = "", Title = "" };
        _published.Add("", page);
        int depth = 0;
        bool sameApi = LobbySync.VersionOf(_locale.Host, Id) == Version && LobbySync.VersionOf(_locale.Guest, Id) == Version;
        Module module = null;
        for (int i = 1; i < lines.Length; i++)
        {
            if (lines[i].Length == 0)
                continue;
            if (lines[i] == "E")
            {
                if (page.Parent == null)
                    return false;
                page = page.Parent;
                depth--;
                continue;
            }
            var fields = lines[i].Split('\t');
            if (depth == 0)
                module = fields.Length > 1 && fields[0] == "P" ? LocalModule(fields[1]) : null;
            if (fields[0] == "D" && fields.Length == 3 && fields[1].Length == 0)
            {
                if (!sameApi || module == null || !fields[2].StartsWith("@", StringComparison.Ordinal))
                    return false;
                var note = Caption.ExpandNote(module.Tables, fields[2].Substring(1));
                if (string.IsNullOrWhiteSpace(note))
                    return false;
                page.Rows.Add((note, 0, -1, null, null));
                continue;
            }
            Translate(ref fields, module);
            switch (fields[0])
            {
                case "P" when fields.Length == 3:
                case "F" when fields.Length == 4 && fields[3] is "0" or "1" && depth > 0:
                    string path = fields[1];
                    string prefix = page.Path == "" ? "" : page.Path + "/";
                    if (++depth > MaxDepth || !path.StartsWith(prefix, StringComparison.Ordinal) ||
                        !ValidKey(path.Substring(prefix.Length)) || _published.ContainsKey(path))
                        return false;
                    var child = new PageData { Path = path, Title = fields[2], Parent = page };
                    _published.Add(path, child);
                    page.Rows.Add((child.Title, fields.Length == 3 ? -1 : fields[3] == "1" ? 1 : 0, 0, child, null));
                    page = child;
                    break;
                case "D" when fields.Length == 2:
                    page.Rows.Add((fields[1], 0, -1, null, null));
                    break;
                case "B" when fields.Length == 3 && fields[2] is "0" or "1" && depth > 0:
                    page.Rows.Add((fields[1], fields[2] == "1" ? 1 : 0, 0, null, null));
                    break;
                case "C" when fields.Length == 3 && depth > 0:
                    page.Rows.Add((fields[1], 0, 0, null, new[] { fields[2] }));
                    break;
                case "N" when fields.Length == 4 && depth > 0 && int.TryParse(fields[2], out int value) &&
                    int.TryParse(fields[3], out int scale) && scale is > 0 and <= 1000:
                    page.Rows.Add((fields[1], value, scale, null, null));
                    break;
                default:
                    return false;
            }
        }
        return depth == 0;
    }

    private bool DrawLobby()
    {
        if (_showMembers)
        {
            if (_drawing.Button(Text[_detail >= 0 ? "lobby.back" : "page.back"]))
            {
                if (_detail >= 0)
                    _detail = -1;
                else
                    _showMembers = false;
            }
            _drawing.Title(Text["lobby.status"]);
            Members();
            return true;
        }
        bool listed = !ReadOnly || ReadListing();
        if (_guestPath == "")
        {
            if (_drawing.Button(Text["lobby.status"]))
            {
                _showMembers = true;
                _memberOffset = 0;
                _detail = -1;
                _nextNames = 0;
                return true;
            }
            if (RefreshPlayers(out _, out _) && _rootIssueNote != null)
                _drawing.Note(_rootIssueNote);
        }
        if (!ReadOnly)
            return false;
        if (!listed)
        {
            _drawing.Note(Text[string.IsNullOrEmpty(_last) ? "lobby.wait" : "lobby.invalid"]);
            return true;
        }
        var current = _published[_guestPath];
        bool root = current.Parent == null;
        if (!root)
        {
            if (_drawing.Button(Back(current.Parent.Parent == null ? null : current.Parent.Title)))
                _guestPath = current.Parent.Path;
            _drawing.Title(current.Title);
        }
        else if (current.Rows.Count == 0)
            _drawing.Note(Text["lobby.none"]);

        int first = root ? PageStart(_moduleOffset, current.Rows.Count) : 0;
        int end = root ? Math.Min(current.Rows.Count, first + EntriesPerPage) : current.Rows.Count;
        for (int i = first; i < end; i++)
        {
            var (label, value, scale, child, choice) = current.Rows[i];
            if (child != null)
            {
                bool open;
                if (value < 0)
                    open = _drawing.Button(label);
                else
                    _drawing.Feature(label, value == 1, out open);
                if (open)
                    _guestPath = child.Path;
            }
            else if (choice != null)
                _drawing.Choice(label, 0, choice);
            else if (scale < 0)
                _drawing.Note(label);
            else if (scale == 0)
                _drawing.Toggle(label, value == 1);
            else
                _drawing.Step(label, value, value, value, scale);
        }
        if (root)
            _moduleOffset = DrawPageButtons(first, current.Rows.Count);
        return true;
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

    private void MemberModules(string name, string host, string peer)
    {
        _drawing.Title(Text.Format("lobby.single", _detail + 1, _players.Count, name));
        if (peer == null)
            _drawing.Note(Text["lobby.unknown"]);
        else
        {
            ReadModuleDetails(host, peer);
            foreach (string line in _detailLines)
                _drawing.Note(line);
        }
        _detail = DrawPageButtons(_detail, _players.Count, step: 1);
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

    private void Members()
    {
        if (!RefreshPlayers(out var net, out var host))
            return;
        var reports = LobbySync.Reports;
        var players = _players;
        if (_detail >= players.Count)
            _detail = -1;
        if (_detail >= 0)
        {
            var member = players.ElementAt(_detail);
            reports.TryGetValue(member.Key, out var manifest);
            MemberModules(member.Value.Length == 0 ? Text.Format("lobby.player", _detail + 1) : member.Value, host, manifest);
            return;
        }
        _drawing.Note(Text.Format("lobby.header", players.Count, reports.Count));
        if (_rosterIssueNote != null)
            _drawing.Note(_rosterIssueNote);
        _drawing.Note(host != null ? Text.Format("lobby.version", LobbySync.VersionOf(host, Id)) : Text["lobby.host-unknown"]);
        _drawing.Note(Text.Format("lobby.your-version", LobbySync.VersionOf(LobbySync.Local, Id) ?? Version));
        if (LobbySync.Omitted > 0)
            _drawing.Note(Text.Format("lobby.omitted", LobbySync.Omitted));
        int first = PageStart(_memberOffset, players.Count);
        int index = 0;
        foreach (var entry in players)
        {
            index++;
            if (index <= first || index > first + EntriesPerPage)
                continue;
            reports.TryGetValue(entry.Key, out var peer);
            var name = entry.Value.Length > 0 ? entry.Value : Text.Format("lobby.player", index);
            if (entry.Key == NetworkManager.ServerClientId)
                name += " · " + Text["lobby.host"];
            if (entry.Key == net.LocalClientId)
                name += " · " + Text["lobby.you"];
            _drawing.Note(name + "    " + Summary(host, peer));
        }
        _memberOffset = DrawPageButtons(first, players.Count);
        if (players.Count > 0 && _drawing.Button(Text["lobby.modules"]))
            _detail = first;
        _drawing.Note(Text["lobby.details"]);
    }
}
