using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.API;

public sealed partial class Panel
{
    private const int MembersPerPage = 8;
    private static bool _guest;
    private int _lobbyPage, _memberOffset;
    private float _nextCapture;
    private int _detail = -1;
    private float _nextNames;
    private readonly SortedDictionary<ulong, string> _players = new();
    private Listing _recording;
    private string _last;
    private readonly List<PageData> _published = new();

    // 与主页面使用同一套订阅。只取显示的数值，按钮不触发，不读任何插件的私有配置。
    private sealed class Listing
    {
        public readonly List<(string Title, Action<Panel> Draw)> Pages = new();
        public readonly StringBuilder Rows = new("P\t\n");
        public void Add(string kind, string label, int value, int scale = 0)
        {
            Rows.Append(kind).Append('\t').Append(SingleLine(label)).Append('\t').Append(value);
            if (scale > 0)
                Rows.Append('\t').Append(scale);
            Rows.Append('\n');
        }
    }

    private sealed class PageData
    {
        public string Title;
        public readonly List<(string Label, int Value, int Scale)> Rows = new();
    }

    private static string SingleLine(string value) => (value ?? "").Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');

    private void PublishOptions(bool versus)
    {
        if (LobbySync.Snapshot.Length > 0 && Time.unscaledTime < _nextCapture)
            return;
        _nextCapture = Time.unscaledTime + .25f;
        Hosting = true;
        _recording = new Listing();
        try
        {
            foreach (Action<Panel> draw in versus ? _home : _common)
                draw(this);
            foreach (var page in _recording.Pages.ToArray())
            {
                _recording.Rows.Append("P\t").Append(SingleLine(page.Title)).Append('\n');
                page.Draw(this);
            }
            LobbySync.Publish(_recording.Rows.ToString());
        }
        finally
        {
            _recording = null;
            Hosting = false;
        }
    }

    // 客机只解释房主传来的菜单数据。这里不调用设置订阅或保存回调。
    private void ReadListing()
    {
        string data = LobbySync.Snapshot;
        if (_last == data)
            return;
        _last = data;
        _published.Clear();
        PageData page = null;
        foreach (string line in data.Split('\n'))
        {
            if (line.Length == 0)
                continue;
            var fields = line.Split('\t');
            if (fields.Length < 2 || fields[1].Length > 160)
                break;
            if (fields[0] == "P" && fields.Length == 2 && _published.Count < 20)
            {
                page = new PageData { Title = fields[1] };
                _published.Add(page);
            }
            else if (page != null && page.Rows.Count < 24 && fields.Length >= 3 && int.TryParse(fields[2], out int n))
            {
                if (fields[0] == "B" && fields.Length == 3 && n is 0 or 1)
                    page.Rows.Add((fields[1], n, 0));
                if (fields[0] == "N" && fields.Length == 4 && int.TryParse(fields[3], out int scale) && scale is > 0 and <= 1000)
                    page.Rows.Add((fields[1], n, scale));
            }
        }
        if (_lobbyPage > 0 && _lobbyPage >= _published.Count)
            _lobbyPage = 0;
    }

    private bool DrawLobby()
    {
        if (_lobbyPage == -1)
        {
            if (_drawing.Button(Text[_detail >= 0 ? "lobby.back" : "page.back"]))
            {
                if (_detail >= 0)
                    _detail = -1;
                else
                    _lobbyPage = 0;
            }
            _drawing.Title(Text["lobby.status"]);
            Members();
            return true;
        }
        if (_lobbyPage == 0 && _drawing.Button(Text["lobby.status"]))
        {
            _lobbyPage = -1;
            _memberOffset = 0;
            _detail = -1;
            _nextNames = 0;
            return true;
        }
        if (!ReadOnly)
            return false;
        ReadListing();
        if (_published.Count == 0)
        {
            _drawing.Note(Text["lobby.wait"]);
            return true;
        }

        var current = _published[_lobbyPage];
        if (_lobbyPage > 0)
        {
            if (_drawing.Button(Text["page.back"]))
                _lobbyPage = 0;
            _drawing.Title(current.Title);
        }
        else
        {
            if (current.Rows.Count == 0 && _published.Count == 1)
                _drawing.Note(Text["lobby.none"]);
            for (int i = 1; i < _published.Count; i++)
                if (_drawing.Button(_published[i].Title))
                    _lobbyPage = i;
        }
        foreach (var (label, value, scale) in current.Rows)
            if (scale == 0)
                _drawing.Toggle(label, value == 1);
            else
                _drawing.Step(label, value, value, value, scale);
        return true;
    }

    private static string VersionOf(string manifest, string id)
    {
        if (manifest == null)
            return null;
        foreach (string pair in manifest.Split('|'))
            if (pair.StartsWith(id + "=", StringComparison.Ordinal))
                return pair.Substring(id.Length + 1);
        return null;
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
            string version = VersionOf(peer, module);
            string name = module.Substring("ratlab.".Length);
            if (version == null)
                return Text["lobby.missing"] + " " + name;
            if (version != part.Substring(stop + 1))
                return Text["lobby.mismatch"] + " " + name + " " + version;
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

    private void Modules(string name, string host, string peer)
    {
        _drawing.Title(Text.Format("lobby.single", _detail + 1, _players.Count, name));
        var names = new SortedSet<string>(StringComparer.Ordinal);
        foreach (string manifest in new[] { host, peer })
            if (manifest != null)
                foreach (var pair in manifest.Split('|'))
                    names.Add(pair.Split('=')[0]);
        if (peer == null)
            _drawing.Note(Text["lobby.unknown"]);
        else
            foreach (var module in names)
            {
                var own = VersionOf(peer, module);
                var expected = VersionOf(host, module);
                string status = own == null ? Text["lobby.missing"] : expected == null
                    ? (host == null ? own : $"{own} · {Text["lobby.extra"]}") :
                    expected == own ? own : $"{own} · {Text["lobby.mismatch"]} ({expected})";
                _drawing.Note(module.Substring("ratlab.".Length) + "    " + status);
            }
        if (_detail > 0 && _drawing.Button(Text["lobby.previous"]))
            _detail--;
        if (_detail + 1 < _players.Count && _drawing.Button(Text["lobby.next"]))
            _detail++;
    }

    private void Members()
    {
        var game = GameManager.instance;
        var net = game.NetworkManager;
        var reports = LobbySync.Reports;
        reports.TryGetValue(NetworkManager.ServerClientId, out var host);
        var players = _players;
        if (Time.unscaledTime >= _nextNames)
        {
            _nextNames = Time.unscaledTime + .25f;
            players.Clear();
            foreach (var actor in game.AllPlayerControllers)
                if (actor && actor.IsSpawned)
                    players[actor.OwnerClientId] = PlayerName(actor.UserNameVar.Value.ToString());
            foreach (var id in reports.Keys)
                if (!players.ContainsKey(id))
                    players.Add(id, "");
            if (net.IsHost)
                foreach (var id in net.ConnectedClientsIds)
                    if (!players.ContainsKey(id))
                        players.Add(id, "");
        }
        if (_detail >= players.Count)
            _detail = -1;
        if (_detail >= 0)
        {
            var member = players.ElementAt(_detail);
            reports.TryGetValue(member.Key, out var manifest);
            Modules(member.Value.Length == 0 ? Text.Format("lobby.player", _detail + 1) : member.Value, host, manifest);
            return;
        }
        _drawing.Note(Text.Format("lobby.header", players.Count, reports.Count));
        _drawing.Note(host != null ? Text.Format("lobby.version", VersionOf(host, Id)) : Text["lobby.host-unknown"]);
        _drawing.Note(Text.Format("lobby.your-version", VersionOf(LobbySync.Local, Id) ?? Version));
        if (_memberOffset >= players.Count)
            _memberOffset = 0;
        int index = 0;
        foreach (var entry in players)
        {
            index++;
            if (index <= _memberOffset || index > _memberOffset + MembersPerPage)
                continue;
            reports.TryGetValue(entry.Key, out var peer);
            var name = entry.Value.Length > 0 ? entry.Value : Text.Format("lobby.player", index);
            if (entry.Key == NetworkManager.ServerClientId)
                name += " · " + Text["lobby.host"];
            if (entry.Key == net.LocalClientId)
                name += " · " + Text["lobby.you"];
            _drawing.Note(name + "    " + Summary(host, peer));
        }
        if (_memberOffset > 0 && _drawing.Button(Text["lobby.previous"]))
            _memberOffset -= MembersPerPage;
        if (_memberOffset + MembersPerPage < players.Count && _drawing.Button(Text["lobby.next"]))
            _memberOffset += MembersPerPage;
        if (players.Count > 0 && _drawing.Button(Text["lobby.modules"]))
            _detail = _memberOffset;
        _drawing.Note(Text["lobby.details"]);
    }
}
