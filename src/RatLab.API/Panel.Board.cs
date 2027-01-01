using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.ExceptionServices;
using System.Text;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.API;

// 房规板怎么走一遍各模块的设置。房主直接跑模块的回调，客机把房主发来的数据按同样的调用重放，
// 两边之后是同一套画法。
public sealed partial class Panel
{
    internal const string TabMatch = "match", TabRats = "rats", TabChef = "chef", TabTasks = "tasks", TabMaps = "maps";
    private const string TabPlayers = "players", TabMore = "more";
    private static readonly string[] BuiltInTabs = { TabMatch, TabRats, TabChef, TabTasks, TabMaps };
    // 「改动」便签最多列这么多行，再多只写还有几项。一行常要折成两行，12 行时恢复键会压到底边的状态字。
    private const int MaxChangeLines = 7;
    // 改过什么每隔这么久重数一遍。行上的图钉由画法当帧自己判断，这里只管页签、名单和页脚上的。
    private const float AuditInterval = 0.25f;
    // 会一次抹掉很多改动的键要在这么多秒内再按一次。
    private const float ConfirmSeconds = 3f;
    // 清扫每遍只恢复范围内最后一行，防止异常回调不接返回值时死循环。
    private const int MaxSweepSteps = 512;

    /// <summary>按名单项的键找小图。随包的职业模块登记自己的图集，没有图的返回 null。</summary>
    internal static Func<string, Icon?> Icons;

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
        Pane,
        /// <summary>不画，把所有页签走一遍，数出哪些行不是默认值。</summary>
        Audit,
        /// <summary>不画，把所有页签走一遍，把范围内的行改回默认，或者把名单上的开关全开全关。</summary>
        Sweep
    }

    private Where _where;
    private int _level;
    private string _path = "";
    // 记住选中的页签和每个页签里选中的那一项，再按 F8 回到原处。
    private string _tab = TabMatch;
    private readonly Dictionary<string, string> _picked = new(StringComparer.Ordinal);
    private bool _pickedSeen, _scanLoose, _boardReadOnly;
    private int _items;
    private readonly HashSet<string> _seenTabs = new(StringComparer.Ordinal);
    private readonly List<Module> _shown = new(), _loose = new();
    private readonly Dictionary<Module, Exception> _boardErrors = new();
    private readonly List<string> _tabIds = new(), _tabTitles = new();
    private readonly List<bool> _tabChanged = new();

    // 不画的两遍里，当前这些行算在哪个页签，一路进了哪些页。
    private string _zone;
    private readonly List<string> _trail = new();
    private readonly List<(string Tab, string Path)> _moduleChanges = new();
    private readonly HashSet<string> _changedTabs = new(StringComparer.Ordinal), _changedPaths = new(StringComparer.Ordinal);
    private readonly List<string> _changeLines = new();
    private int _changes;
    private float _nextAudit;
    // 等下一帧执行的清扫。Tab 和 Under 为 null 表示不限；All 有值时不恢复默认，只把名单上的开关拨到这个值。
    private (bool Pending, string Tab, string Under, bool? All) _sweep;
    private int _sweepSeen, _sweepTarget;
    private (string Path, string Title, int Value) _sweepLast;
    private readonly HashSet<(string Path, string Title, int Value)> _sweepSkip = new();
    private (string Id, float Until) _armed;

    private bool Run(Module module, Where where)
    {
        if (_boardErrors.ContainsKey(module))
            return false;
        _where = where;
        _level = 0;
        _path = module.Id;
        _trail.Clear();
        if (where is Where.Audit or Where.Sweep)
        {
            _zone = TabOf(module);
            // 没放进固定页签的行，在便签里带上模组的名字。
            _trail.Add(module.Title);
        }
        try
        {
            module.Draw(this);
            return true;
        }
        catch (Exception error) when (error is not OutOfMemoryException && !ReadOnly && !LobbySync.IsBundled(module.Id))
        {
            // 同一帧还会数改动、恢复默认或画详情。跳过这个扩展，画完其余模块后再抛出原异常。
            _boardErrors.Add(module, error);
            if (where == Where.Scan && _changedPaths.Contains(module.Id))
                _nextAudit = 0;
            return false;
        }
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

    private static string Amount(int value, int scale) => scale == 0 ? Text[value == 1 ? "value.on" : "value.off"] :
        scale == 1 ? value.ToString(CultureInfo.InvariantCulture) :
        ((float)value / scale).ToString("0.0", CultureInfo.InvariantCulture);

    private string TabTitle(string tab) => Array.IndexOf(BuiltInTabs, tab) >= 0 || tab == TabMore
        ? Text["tab." + tab] : _shown.Find(module => module.Id == tab)?.Title ?? tab;

    // 整个模块走完才给页签和沿途各页加图钉。子页抛错时，前面几行也不进改动便签。
    private void Audit(Module module)
    {
        int start = _changeLines.Count;
        _moduleChanges.Clear();
        if (!Run(module, Where.Audit))
        {
            _changeLines.RemoveRange(start, _changeLines.Count - start);
            return;
        }
        _changes += _moduleChanges.Count;
        foreach (var (tab, path) in _moduleChanges)
        {
            _changedTabs.Add(tab);
            for (string scope = path; ;)
            {
                // 固定页签上的改动不属于同一模块在「更多」里的设置。
                if (scope == module.Id && Array.IndexOf(BuiltInTabs, tab) >= 0)
                    break;
                _changedPaths.Add(scope);
                int cut = scope.LastIndexOf('/');
                if (cut < 0)
                    break;
                scope = scope.Substring(0, cut);
            }
        }
    }

    // was 为 null 是客机不知道默认是哪一项。
    private void Changed(string path, string title, string now, string was)
    {
        _moduleChanges.Add((_zone, path));
        if (_changeLines.Count >= MaxChangeLines)
            return;
        var head = new StringBuilder(TabTitle(_zone));
        // 固定页签里的行不带模组名，第一段是模组名时跳过。
        for (int i = Array.IndexOf(BuiltInTabs, _zone) >= 0 ? 1 : 0; i < _trail.Count; i++)
            head.Append(" · ").Append(_trail[i]);
        head.Append(" · ").Append(title);
        _changeLines.Add(was == null ? Text.Format("board.now", head, now) : Text.Format("board.was", head, now, was));
    }

    private bool InSweep(string path) => (_sweep.Tab == null || _sweep.Tab == _zone) && (_sweep.Under == null ||
        path == _sweep.Under || path.StartsWith(_sweep.Under + "/", StringComparison.Ordinal));

    private bool SweepHit(string path, string title, int value)
    {
        var key = (path, title, value);
        if (_sweepSkip.Contains(key))
            return false;
        _sweepSeen++;
        if (_sweepTarget == 0)
        {
            _sweepLast = key;
            return false;
        }
        return _sweepSeen == _sweepTarget;
    }

    private void SweepModules()
    {
        foreach (var module in _shown)
        {
            // 计数时只走了半个模块，下一遍不再走它，恢复目标的行号要与下一遍一致。
            var before = (_sweepSeen, _sweepLast);
            if (!Run(module, Where.Sweep))
                (_sweepSeen, _sweepLast) = before;
        }
    }

    private void RunSweep()
    {
        if (_sweep.All.HasValue)
        {
            SweepModules();
            return;
        }
        // 从后往前每次只恢复范围内最后一行：开关拨回默认可能藏起后面的行，要先恢复它后面的项。
        _sweepSkip.Clear();
        (string Path, string Title, int Value) tried = default;
        int triedAt = 0;
        try
        {
            for (int step = 0; step < MaxSweepSteps; step++)
            {
                _sweepTarget = 0;
                _sweepSeen = 0;
                SweepModules();
                if (_sweepSeen == 0)
                    break;
                // 回调没接返回值时，末尾还是同一行和同一值，跳过它继续恢复前面的项，也不致死循环。
                if (triedAt == _sweepSeen && _sweepLast == tried)
                {
                    _sweepSkip.Add(tried);
                    triedAt = 0;
                    continue;
                }
                _sweepTarget = _sweepSeen;
                _sweepSeen = 0;
                tried = _sweepLast;
                triedAt = _sweepTarget;
                SweepModules();
            }
        }
        finally
        {
            _sweepSkip.Clear();
            _sweepTarget = 0;
        }
    }

    // 不画的几遍在这里处理叶子行。返回 false 时这一行照常画。scale 为 0 表示开关。
    private bool Quiet(Caption title, ref int value, int? initial, int scale, string now = null, string was = null)
    {
        switch (_where)
        {
            case Where.Paper:
            case Where.Pane:
                return false;
            case Where.Scan:
                if (_level == 0)
                    _scanLoose = true;
                return true;
            case Where.Audit:
                if (initial.HasValue && initial.Value != value)
                    Changed(_path, title.Value, now ?? Amount(value, scale), was ?? Amount(initial.Value, scale));
                return true;
            case Where.Sweep:
                if (!_sweep.All.HasValue && initial.HasValue && initial.Value != value && InSweep(_path) &&
                    SweepHit(_path, title.Value, value))
                    value = initial.Value;
                return true;
            default:
                return true;
        }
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

    // 点了名单上的另一项。它这一帧已经画过了，记成「见到了」，帧末才不会被当成消失的项清掉。
    private void Pick(string path)
    {
        _picked[_tab] = path;
        _pickedSeen = true;
    }

    private bool Armed(string id) => _armed.Id == id && Time.unscaledTime < _armed.Until;

    // 第一次按只是上膛，键上的字换成「再点一次确认」。
    private bool Confirm(string id)
    {
        if (Armed(id))
        {
            _armed = default;
            return true;
        }
        _armed = (id, Time.unscaledTime + ConfirmSeconds);
        return false;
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
        if (_where is Where.Audit or Where.Sweep)
        {
            string zone = _zone;
            _zone = tab;
            try
            {
                Enter(tab, draw);
            }
            finally
            {
                _zone = zone;
            }
            return;
        }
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

    /// <summary>之后的行要靠另一个已经关掉的开关才起作用，画淡。只影响房主看到的画面。</summary>
    internal void Mute(bool off)
    {
        if (_recording == null && _where is Where.Paper or Where.List or Where.Pane)
            _drawing.Muted = off;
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
        string path = _path + "/" + key;
        switch (_where)
        {
            case Where.Scan:
                if (_level == 0)
                    _scanLoose = true;
                return value;
            case Where.Skip:
                return value;
            case Where.Audit:
            case Where.Sweep:
                if (_where == Where.Audit)
                {
                    if (enabled.HasValue && initial.HasValue && initial.Value != value)
                        Changed(path, title.Value, Amount(value ? 1 : 0, 0), Amount(initial.Value ? 1 : 0, 0));
                }
                else if (enabled.HasValue)
                {
                    // 全开全关只拨页签名单上的那一层。
                    bool? target = _sweep.All.HasValue ? _level == 1 && _zone == _sweep.Tab ? _sweep.All : null :
                        InSweep(path) ? initial : null;
                    if (target.HasValue && target.Value != value &&
                        (_sweep.All.HasValue || SweepHit(path, title.Value, value ? 1 : 0)))
                        value = target.Value;
                }
                bool named = title.Value.Length > 0;
                if (named)
                    _trail.Add(title.Value);
                try
                {
                    Enter(key, draw);
                }
                finally
                {
                    if (named)
                        _trail.RemoveAt(_trail.Count - 1);
                }
                return value;
            case Where.List:
                bool selected = Picked(path);
                var icon = Icons?.Invoke(key);
                bool changed = _changedPaths.Contains(path);
                if (_drawing.Item(key, title.Value, icon, enabled, initial, changed ? Mark.Changed : Mark.None, selected, out bool next))
                    Pick(path);
                if (selected)
                {
                    _where = Where.Pane;
                    try
                    {
                        if (_drawing.Pane(key, title.Value, icon, changed && !ReadOnly ? Text["board.reset"] : null))
                            _sweep = (true, null, path, null);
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
        // 房主和客机切角色时清掉上次选中的页签和项，不把客机看过的页带进自己的房间。
        if (_boardReadOnly != ReadOnly)
        {
            _boardReadOnly = ReadOnly;
            _tab = TabMatch;
            _picked.Clear();
            _armed = default;
            _sweep = default;
        }
        _boardErrors.Clear();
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
            // 扩展报错仍保留登记的名字和页签归属。换掉位置会把已按下的恢复键交给另一个模块。
            if (!Run(module, Where.Scan) || _scanLoose)
                _loose.Add(module);
        }

        if (_sweep.Pending)
        {
            try
            {
                if (!ReadOnly)
                    RunSweep();
            }
            finally
            {
                _sweep = default;
                _nextAudit = 0;
            }
        }
        if (Time.unscaledTime >= _nextAudit)
        {
            _nextAudit = Time.unscaledTime + AuditInterval;
            _changes = 0;
            _changedTabs.Clear();
            _changedPaths.Clear();
            _changeLines.Clear();
            foreach (var module in _shown)
                Audit(module);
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
            _tabChanged.Add(_changedTabs.Contains(id));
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
        bool? all = _drawing.Layout(_tab, !Paper(_tab));
        if (all.HasValue && !ReadOnly)
            _sweep = (true, _tab, null, all);
        _items = 0;
        _pickedSeen = false;
        if (_tab == TabPlayers)
            DrawPlayers();
        else if (Array.IndexOf(BuiltInTabs, _tab) >= 0)
        {
            foreach (var module in _shown)
                Run(module, Where.Skip);
            if (_tab == TabMatch)
                DrawChanges();
        }
        else
        {
            if (_picked.TryGetValue(_tab, out string picked) && !_loose.Exists(m => m.Id == picked && TabOf(m) == _tab))
                _picked.Remove(_tab);
            // 别的模组自己开的页签里，页签的主人排第一个，挂在它下面的照原来的顺序跟在后面。
            foreach (var module in _loose)
                if (module.Id == _tab)
                    DrawLoose(module);
            foreach (var module in _loose)
                if (module.Id != _tab && TabOf(module) == _tab)
                    DrawLoose(module);
        }
        // 记住的那一项这一帧没出现（模组卸了，或房主换了设置），下一帧改选第一项。
        if (_items > 0 && !_pickedSeen)
            _picked.Remove(_tab);
        DrawFooter();
        if (_boardErrors.Count > 1)
            throw new AggregateException(_boardErrors.Values);
        foreach (var error in _boardErrors.Values)
            ExceptionDispatchInfo.Capture(error).Throw();
    }

    // 「更多」和模组自己的页签里，一个模组是名单上的一项，点它在右边看它的设置。
    private void DrawLoose(Module module)
    {
        bool selected = Picked(module.Id);
        bool changed = _changedPaths.Contains(module.Id);
        if (_drawing.Item(module.Id, module.Title, null, null, null, changed ? Mark.Changed : Mark.None, selected, out _))
            Pick(module.Id);
        if (!selected)
            return;
        if (_drawing.Pane(module.Id, module.Title, null, changed && !ReadOnly ? Text["board.reset"] : null))
            _sweep = (true, _tab, module.Id, null);
        Run(module, Where.Pane);
    }

    // 「本局」页右边的便签：哪些地方不是默认值。客机也看得到，只是没有恢复键。
    private void DrawChanges()
    {
        _drawing.Group("changes", Text["group.changes"], null, null);
        try
        {
            if (_changes == 0)
                _drawing.Note(Text["board.no-changes"]);
            foreach (string line in _changeLines)
                _drawing.Note(line);
            if (_changes > _changeLines.Count)
                _drawing.Note(Text.Format("board.more-changes", _changes - _changeLines.Count));
            if (_changes > 0 && !ReadOnly && _drawing.Button(Text[Armed("all") ? "board.confirm" : "board.reset-all"]) &&
                Confirm("all"))
                _sweep = (true, null, null, null);
        }
        finally
        {
            _drawing.EndGroup();
        }
    }

    private void DrawFooter()
    {
        string note = _changes == 0 ? null : Text.Format(ReadOnly ? "board.host-changed" : "board.changed", _changes);
        // 客机这一页只能看。房规还没到或者读不出来时只有「玩家」一个页签，这句话写在哪一页都看得到的底边。
        if (ReadOnly)
        {
            if (!_validListing)
                note = Text[string.IsNullOrEmpty(_last) ? "lobby.wait" : "lobby.invalid"];
            else if (_shown.Count == 0 && _rootNotes.Count == 0)
                note = Text["lobby.none"];
            else
            {
                note = note == null ? Text["board.guest-note"] : Text["board.guest-note"] + " · " + note;
                foreach (string line in _rootNotes)
                    note += " · " + line;
            }
        }
        string arm = "tab:" + _tab;
        string reset = ReadOnly || !_changedTabs.Contains(_tab) ? null : Text[Armed(arm) ? "board.confirm" : "board.reset-tab"];
        string status = null;
        bool alert = false;
        if (RefreshPlayers(out _, out _))
        {
            alert = _rootIssueNote != null;
            status = Text.Format("lobby.header", _players.Count, LobbySync.Reports.Count) + " · " +
                (_rootIssueNote ?? Text["lobby.match"]);
        }
        if (_drawing.Footer(note, _changes > 0, reset, status, alert) && Confirm(arm))
            _sweep = (true, _tab, null, null);
    }

    private void DrawPlayers()
    {
        if (!RefreshPlayers(out var net, out var host))
            return;
        if (_picked.TryGetValue(TabPlayers, out string picked) &&
            (!ulong.TryParse(picked, NumberStyles.None, CultureInfo.InvariantCulture, out ulong pickedId) ||
            !_players.ContainsKey(pickedId)))
            _picked.Remove(TabPlayers);
        var reports = LobbySync.Reports;
        string[] expected = null;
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
            bool matches = peer != null && host != null;
            if (matches && peer != host)
            {
                ClassifyPeer(expected ??= host.Split('|'), peer, out bool missing, out bool mismatch, out bool tasks);
                matches = !missing && !mismatch && !tasks;
            }
            if (_drawing.Item(key, name, null, null, null, matches ? Mark.Ok : Mark.Alert, selected, out _))
                Pick(key);
            if (!selected)
                continue;
            _drawing.Pane(key, name, null, null);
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
                    // 客机只收到当前选中的名称和「不是默认」这一个记号。
                    if (_where == Where.Audit)
                    {
                        if (row.Changed)
                            Changed(_path, row.Label, row.Selected[0], null);
                    }
                    else if (Shown())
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
