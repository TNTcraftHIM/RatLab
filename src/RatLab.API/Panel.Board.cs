using System;
using System.Collections.Generic;
using System.Globalization;
using Unity.Netcode;

namespace RatLab.API;

// 房规板怎么走一遍各模块的设置。房主直接跑模块的回调，客机把房主发来的数据按同样的调用重放，
// 两边之后是同一套画法。
public sealed partial class Panel
{
    internal const string TabMatch = "match", TabRats = "rats", TabChef = "chef", TabTasks = "tasks", TabMaps = "maps";
    private const string TabPlayers = "players", TabMore = "more";
    private static readonly string[] BuiltInTabs = { TabMatch, TabRats, TabChef, TabTasks, TabMaps };

    // 纸面页签把各组平铺在一张纸上。其余页签左边是名单，右边是选中那一项的详情。
    private static bool Paper(string tab) => tab is TabMatch or TabTasks or TabMaps;

    private enum Where
    {
        /// <summary>只看模块页第一层写了哪些页签、有没有页签之外的内容。</summary>
        Scan,
        /// <summary>在模块页第一层，等着遇到选中的页签。</summary>
        Skip,
        Paper,
        List,
        Pane
    }

    private Where _where;
    private int _level;
    private string _path = "";
    // 记住选中的页签和每个页签里选中的那一项，再按 F8 回到原处。
    private string _tab = TabMatch;
    private readonly Dictionary<string, string> _picked = new(StringComparer.Ordinal);
    private bool _pickedSeen, _scanLoose;
    private int _items;
    private readonly HashSet<string> _seenTabs = new(StringComparer.Ordinal);
    private readonly List<Module> _shown = new(), _loose = new();
    private readonly List<string> _tabIds = new(), _tabTitles = new();
    private readonly List<bool> _tabChanged = new();

    private void Run(Module module, Where where)
    {
        _where = where;
        _level = 0;
        _path = module.Id;
        module.Draw(this);
    }

    private void Enter(string key, Action<Panel> draw)
    {
        string parent = _path;
        _path = parent + "/" + key;
        _level++;
        try
        {
            draw(this);
        }
        finally
        {
            _level--;
            _path = parent;
        }
    }

    // 叶子行只画在纸面和详情里。扫描时记下模块页第一层有没有页签之外的内容。
    private bool Shown()
    {
        if (_where == Where.Scan && _level == 0)
            _scanLoose = true;
        return _where is Where.Paper or Where.Pane;
    }

    private bool Picked(string path)
    {
        _items++;
        if (!_picked.TryGetValue(_tab, out string picked))
            _picked[_tab] = picked = path;
        if (picked != path)
            return false;
        _pickedSeen = true;
        return true;
    }

    /// <summary>随包模块把内容放进固定页签。写在模块页的第一层，同一个页签可以由几个模块各写一段。</summary>
    internal void Tab(string tab, Action<Panel> draw)
    {
        if (Array.IndexOf(BuiltInTabs, tab) < 0)
            throw new ArgumentException("Unknown tab.", nameof(tab));
        if (_recording != null)
        {
            _recording.Visit(this, tab, Text.Label("tab." + tab), null, draw, tab);
            return;
        }
        if (_level != 0)
            throw new InvalidOperationException("A tab belongs on the first level of a module page.");
        if (_where == Where.Scan)
            _seenTabs.Add(tab);
        if (_where != Where.Skip || tab != _tab)
            return;
        _where = Paper(tab) ? Where.Paper : Where.List;
        try
        {
            Enter(tab, draw);
        }
        finally
        {
            _where = Where.Skip;
        }
    }

    /// <summary>纸面页签里的一组，组名在核心词表里。几个模块用同一个键，就画进同一格。</summary>
    internal void Group(string key, Action<Panel> draw) => Child(key, Text.Label("group." + key), draw, null, null);

    /// <summary>纸面页签里没有名字的一格。</summary>
    internal void Card(string key, Action<Panel> draw) => Child(key, new Caption(""), draw, null, null);

    private bool Child(string key, Caption title, Action<Panel> draw, bool? enabled, bool? initial)
    {
        bool value = enabled ?? false;
        if (_recording != null)
        {
            _recording.Visit(this, key, title, enabled, draw, null, initial);
            return value;
        }
        switch (_where)
        {
            case Where.Scan:
                if (_level == 0)
                    _scanLoose = true;
                return value;
            case Where.Skip:
                return value;
            case Where.List:
                string path = _path + "/" + key;
                bool selected = Picked(path);
                if (_drawing.Item(key, title.Value, enabled, initial, Mark.None, selected, out bool next))
                    _picked[_tab] = path;
                if (selected)
                {
                    _where = Where.Pane;
                    try
                    {
                        _drawing.Pane(key, title.Value);
                        Enter(key, draw);
                    }
                    finally
                    {
                        _where = Where.List;
                    }
                }
                return enabled.HasValue && next;
            default:
                bool on = _drawing.Group(key, title.Value, enabled, initial);
                try
                {
                    Enter(key, draw);
                }
                finally
                {
                    _drawing.EndGroup();
                }
                return enabled.HasValue && on;
        }
    }

    // 模组挂在谁下面，谁就是它所在的页签。对方没装，或者没人挂着也不挂别人，就在「更多」。
    private string TabOf(Module module)
    {
        if (module.Under != null && _shown.Exists(other => other.Id == module.Under))
            return module.Under;
        return _loose.Exists(other => other.Under == module.Id) ? module.Id : TabMore;
    }

    private void DrawBoard(bool versus)
    {
        _shown.Clear();
        if (ReadOnly)
        {
            if (ReadListing())
                _shown.AddRange(_replayed);
        }
        else
            foreach (var module in Modules)
                if (versus || !module.VersusOnly)
                    _shown.Add(module);

        _seenTabs.Clear();
        _loose.Clear();
        foreach (var module in _shown)
        {
            _scanLoose = false;
            Run(module, Where.Scan);
            if (_scanLoose)
                _loose.Add(module);
        }

        _tabIds.Clear();
        _tabTitles.Clear();
        _tabChanged.Clear();
        void Add(string id, string title)
        {
            if (_tabIds.Contains(id))
                return;
            _tabIds.Add(id);
            _tabTitles.Add(title);
            _tabChanged.Add(false);
        }
        foreach (string tab in BuiltInTabs)
            if (_seenTabs.Contains(tab))
                Add(tab, Text["tab." + tab]);
        if (Hosting || ReadOnly)
            Add(TabPlayers, Text["tab.players"]);
        bool more = false;
        foreach (var module in _loose)
        {
            string tab = TabOf(module);
            if (tab == TabMore)
                more = true;
            else
                Add(tab, _shown.Find(other => other.Id == tab).Title);
        }
        if (more || _tabIds.Count == 0)
            Add(TabMore, Text["tab.more"]);

        int index = Math.Max(0, _tabIds.IndexOf(_tab));
        index = _drawing.Tabs(_tabTitles, _tabChanged, index);
        _tab = _tabIds[index];
        _drawing.Layout(_tab, !Paper(_tab));
        _items = 0;
        _pickedSeen = false;
        if (_tab == TabPlayers)
            DrawPlayers();
        else if (Array.IndexOf(BuiltInTabs, _tab) >= 0)
            foreach (var module in _shown)
                Run(module, Where.Skip);
        else
            foreach (var module in _loose)
            {
                if (TabOf(module) != _tab)
                    continue;
                bool selected = Picked(module.Id);
                if (_drawing.Item(module.Id, module.Title, null, null, Mark.None, selected, out _))
                    _picked[_tab] = module.Id;
                if (!selected)
                    continue;
                _drawing.Pane(module.Id, module.Title);
                Run(module, Where.Pane);
            }
        // 记住的那一项这一帧没出现（模组卸了，或房主换了设置），下一帧改选第一项。
        if (_items > 0 && !_pickedSeen)
            _picked.Remove(_tab);
        if (ReadOnly && _shown.Count == 0 && _tab != TabPlayers)
            _drawing.Note(Text[string.IsNullOrEmpty(_last) ? "lobby.wait" : "lobby.invalid"]);
        DrawFooter();
    }

    private void DrawFooter()
    {
        if (!RefreshPlayers(out _, out _))
        {
            _drawing.Footer(null, null, false);
            return;
        }
        string status = Text.Format("lobby.header", _players.Count, LobbySync.Reports.Count);
        _drawing.Footer(null, status + " · " + (_rootIssueNote ?? Text["lobby.match"]), _rootIssueNote != null);
    }

    private void DrawPlayers()
    {
        if (!RefreshPlayers(out var net, out var host))
            return;
        var reports = LobbySync.Reports;
        int index = 0;
        foreach (var entry in _players)
        {
            index++;
            reports.TryGetValue(entry.Key, out var peer);
            string name = entry.Value.Length > 0 ? entry.Value : Text.Format("lobby.player", index);
            if (entry.Key == NetworkManager.ServerClientId)
                name += " · " + Text["lobby.host"];
            if (entry.Key == net.LocalClientId)
                name += " · " + Text["lobby.you"];
            string key = entry.Key.ToString(CultureInfo.InvariantCulture);
            bool selected = Picked(key);
            bool same = peer != null && host != null && peer == host;
            if (_drawing.Item(key, name, null, null, same ? Mark.Ok : Mark.Alert, selected, out _))
                _picked[_tab] = key;
            if (!selected)
                continue;
            _drawing.Pane(key, name);
            _drawing.Note(Summary(host, peer));
            if (peer != null)
            {
                ReadModuleDetails(host, peer);
                foreach (string line in _detailLines)
                    _drawing.Note(line);
            }
            if (entry.Key == net.LocalClientId && LobbySync.Omitted > 0)
                _drawing.Note(Text.Format("lobby.omitted", LobbySync.Omitted));
        }
    }

    // 把房主发来的一页按原来的调用顺序重放。标题已经换成本机语言，键取路径的最后一段。
    private void Replay(LobbyPage page)
    {
        foreach (var row in page.Rows)
            switch (row.Kind)
            {
                case 'P' or 'F':
                    var child = row.Child;
                    if (_level == 0 && _recording == null && child.Tab != null && Array.IndexOf(BuiltInTabs, child.Tab) >= 0)
                    {
                        Tab(child.Tab, child.Draw);
                        break;
                    }
                    Child(child.Path.Substring(child.Path.LastIndexOf('/') + 1), new Caption(child.Title), child.Draw,
                        row.Kind == 'F' ? row.Value == 1 : null, row.Initial.HasValue ? row.Initial.Value == 1 : null);
                    break;
                case 'D':
                    Note(new Caption(row.Label));
                    break;
                case 'B':
                    Toggle(new Caption(row.Label), row.Value == 1, row.Initial.HasValue ? row.Initial.Value == 1 : null);
                    break;
                case 'C':
                    if (Shown())
                        _drawing.Choice(row.Label, 0, row.Selected, row.Changed ? -1 : null);
                    break;
                case 'N':
                    Step(new Caption(row.Label), row.Value, row.Value, row.Value, row.Scale, 1, row.Initial);
                    break;
            }
        if (page.Unread > 0)
            Note(new Caption(Text.Format("lobby.unread", page.Unread)));
    }
}
