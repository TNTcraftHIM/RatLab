using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using TMPro;
using UnityEngine;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    private const string MapsTitle = "地图与房间", Source = "地图来源", Variant = "餐厅布局", Divider = "桌间隔断";
    private const string Manual = "地图", Extra = "扩建房间", Remix = "房间布局", Drawing = "拼房地图";
    private const string ChallengeHint = "短局固定两项任务，不分职业。切回餐厅后沿用原设置。";
    private static readonly string[] Sources = { "原版餐厅", "自制地图" };
    private static readonly string[] Variants = { "保持原图", "随机大改", "手选地图", "单间扩建", "原房重组挑战" };
    // Expected UI order, independent of the plugin's table. Room 11 is the separate two-map draw.
    private static readonly (int Room, int Code, int Layout, string Key, string Title)[] ManualRoutes =
    {
        (16, 25, 13, "rooms.open-kitchen-layout", "开放厨房"),
        (17, 26, 15, "rooms.gravity-layout", "失重厅"),
        (14, 23, 11, "rooms.dispatch-layout", "三门配货间"),
        (15, 24, 12, "rooms.east-layout", "环廊餐厅"),
        (7, 17, 1, "rooms.swap", "办公室与储藏室对调"),
        (8, 18, 2, "rooms.dining", "前厅长桌横摆"),
        (9, 19, 3, "rooms.swap-dining", "长桌横摆与后场对调"),
        (10, 20, 4, "rooms.central", "长桌居中"),
        (12, 21, 8, "rooms.tables", "四桌换位"),
        (13, 22, 9, "rooms.cross", "两间房，四张桌"),
        (18, 27, 17, "rooms.storm-layout", "血月烛海"),
        (20, 29, 22, "rooms.mirror-layout", "盗梦镜厅"),
        (21, 30, 23, "rooms.flooded-layout", "洪灾跳板厅"),
        (22, 31, 16, "rooms.closing-layout", "打烊搬家"),
        (23, 32, 24, "rooms.unfinished-layout", "没画完的餐厅")
    };
    private static readonly string[] Maps = ManualRoutes.Select(m => m.Title).ToArray();
    private static int ManualIndex(int room) => Array.FindIndex(ManualRoutes, m => m.Room == room);
    private static string ReorderKey(int room) => room == 11 ? "rooms.random-reorder" : ManualRoutes[ManualIndex(room)].Key;
    private static readonly string[] Annexes = { "随机", "备货间", "值班室", "分拣间", "转向备货间", "转向值班室", "传菜间" };
    private static readonly string[] Dividers = { "不加隔断", "随机", "靠厨房开洞", "靠窗开洞" };
    private static readonly string[] Layouts = { "随机", "交错厨房", "并排厨房", "双厨换向", "交错库房", "双环厨房", "鼠道厨房" };
    private static readonly string[] Drawings = { "随机生成", "码头", "双闸回廊", "折返廊", "房主自带图" };

    // Expected saved values after each click: Mode, decimal Room, Layout, Drawing and Screen.
    private static readonly string[] ChallengeChecks = { "111000", "116000", "10000", "30000", "20000", "00000" };
    private static readonly string[] MapSteps =
    {
        "111000", "116000", "10000", "11000", "12000", "13000", "14000", "15000", "16000",
        "15000", "14000", "13000", "12000", "11000", "10000",
        "30000", "30100", "30200", "30300", "30400", "30500", "30600", "30500", "30400", "30300", "30200", "30100", "30000",
        "20000", "20010", "20020", "20030", "20040", "20030", "20020", "20010", "20000", "00000"
    };
    private static readonly string[] DividerSteps =
    {
        "00001", "00002", "00003", "00002", "111002", "116002", "117002", "114002", "115002", "17002",
        "18002", "19002", "110002", "112002", "113002", "118002", "119002", "120002", "121002", "122002",
        "121002", "120002", "119002", "118002", "113002", "112002", "110002", "19002", "18002", "17002",
        "115002", "114002", "117002", "116002", "111002", "011002", "211002", "011002", "111002", "116002",
        "10002", "10001", "10000", "10001", "10002", "11002", "12002", "13002", "14002", "15002", "16002",
        "36002", "10002", "30002", "20002", "00002", "00001", "00000"
    };
    // After the ordinary walk, exercise both directions across each boundary.
    // Page 0 is collapsed. Button-only actions must leave the wire and both configurations unchanged.
    private static readonly (string State, string Row, string Input, int Page)[] BrowserSteps =
    {
        ("00003", Divider, "<", 0), ("00000", Divider, ">", 0), ("30000", Variant, "<", 0),
        ("30600", Remix, "<", 0), ("30000", Remix, ">", 0), ("00000", Variant, ">", 0),
        ("20000", Source, "<", 0), ("20040", Drawing, "<", 0), ("20000", Drawing, ">", 0),
        ("00000", Source, ">", 0), ("111000", Variant, ">", 0), ("116000", Variant, ">", 0),
        ("116000", null, "open", 1), ("122000", Manual, "<", 3), ("116000", Manual, ">", 1),
        ("116000", null, "next", 2), ("116000", null, "next", 3), ("116000", null, "next", 1),
        ("116000", null, "close", 0), ("116000", null, "open", 1), ("17000", null, "pick5", 0),
        ("17000", null, "open", 1), ("18000", Manual, ">", 2), ("18000", null, "pick6", 0),
        ("18000", null, "open", 2), ("112000", null, "pick9", 0), ("112000", null, "open", 2),
        ("112000", null, "next", 3), ("121000", null, "pick14", 0), ("121000", null, "open", 3),
        ("111000", Variant, "<", 0), ("121000", Variant, ">", 0), ("10000", Variant, ">", 0),
        ("16000", Extra, "<", 0), ("10000", Extra, ">", 0), ("30000", Variant, ">", 0),
        ("00000", Variant, ">", 0), ("111000", Variant, ">", 0), ("121000", Variant, ">", 0),
        ("121000", null, "open", 3), ("221000", Source, ">", 0), ("021000", Source, "<", 0),
        ("111000", Variant, ">", 0), ("121000", Variant, ">", 0), ("121000", null, "open", 3),
        ("121000", null, "next", 1), ("116000", null, "pick1", 0), ("10000", Variant, ">", 0),
        ("30000", Variant, ">", 0), ("00000", Variant, ">", 0)
    };

    private static int[] MapValues(string code) => new[] { code[0] - '0', Convert.ToInt32(code.Substring(1, code.Length - 4), 10),
        code[code.Length - 3] - '0', code[code.Length - 2] - '0', code[code.Length - 1] - '0' };
    private static int MapVariant(int mode, int room) =>
        mode == 3 ? 4 : mode != 1 ? 0 : room == 11 ? 1 : room >= 7 ? 2 : 3;

    // Some layout changes write Room first and then Mode. Other settings must stay unchanged.
    private static string[] MapChanges(int[] from, int[] to) => new[] { 1, 0, 2, 3, 4 }
        .Where(i => from[i] != to[i]).Select(i => "ratlab.rooms/Match/" +
            new[] { "Mode", "Room", "Layout", "Drawing", "Screen" }[i]).ToArray();

    private static (string Title, bool Increase) NextArrow(int[] previous, int[] next)
    {
        if ((previous[0] == 2) != (next[0] == 2))
            return (Source, next[0] == 2);
        int from = MapVariant(previous[0], previous[1]), to = MapVariant(next[0], next[1]);
        if (from != to)
            return (Variant, to > from);
        if (previous[4] != next[4])
            return (Divider, next[4] > previous[4]);
        if (next[0] == 2)
            return (Drawing, next[3] > previous[3]);
        if (to == 4)
            return (Remix, next[2] > previous[2]);
        if (to == 3)
            return (Extra, next[1] > previous[1]);
        return (Manual, ManualIndex(next[1]) > ManualIndex(previous[1]));
    }

    private static IEnumerable<string> StepsForRules(bool roles, bool tasks) =>
        roles && tasks ? ChallengeChecks.Concat(DividerSteps).Concat(BrowserSteps.Select(step => step.State)) :
            roles || tasks ? ChallengeChecks : MapSteps;

    private static int MapWrites
    {
        get
        {
            int total = 0;
            var previous = MapValues("00000");
            foreach (string code in RuleModes.SelectMany(mode => StepsForRules(mode.Roles, mode.Tasks)))
            {
                var next = MapValues(code);
                total += MapChanges(previous, next).Length;
                previous = next;
            }
            return total;
        }
    }

    private static bool MapConfig(int mode, int room, int layout, int drawing, int screen = 0) =>
        Setting<int>("rooms", "Match", "Mode") == mode && Setting<int>("rooms", "Match", "Room") == room &&
        Setting<int>("rooms", "Match", "Layout") == layout && Setting<int>("rooms", "Match", "Drawing") == drawing &&
        Setting<int>("rooms", "Match", "Screen") == screen;

    private static CustomButton Arrow(Transform row, string caption) =>
        row.GetComponentsInChildren<CustomButton>().Single(b => Texts(b.transform).Single() == caption);

    private static bool Choice(string title, string selected, int index, int last)
    {
        var row = FindRow(Host ? "Choice" : "ChoiceValue", title);
        if (!row)
            return false;
        var labels = row.Cast<Transform>().Where(t => t.name == "Label")
            .Select(t => t.GetComponent<TextMeshProUGUI>()).ToArray();
        string caption = Displayed(selected);
        if (Host && last > 0)
            caption += $" ({index + 1}/{last + 1})";
        if (labels.Length != 2 || labels.Any(l => !Visible(l) || l.raycastTarget || l.fontSizeMin < 17) ||
            labels[0].text != Displayed(title) || labels[1].text != caption ||
            row.GetComponentsInChildren<CustomButton>(true).Length != (Host ? 2 : 0))
            return false;
        if (!Host)
            return Texts(row).Length == 2;
        var left = Arrow(row, "<");
        var right = Arrow(row, ">");
        return left.transform.localPosition.x < right.transform.localPosition.x &&
            left.ButtonEnabled == (last > 0) && right.ButtonEnabled == (last > 0);
    }

    private static bool MapHints(int mode, int room, int layout, int drawing, int screen, string[] records)
    {
        // Reused UI rows keep their original sibling indices. Compare top-to-bottom as displayed.
        var visible = Rows.Where(r => r.name == "Note").OrderByDescending(r => ((RectTransform)r).anchoredPosition.y)
            .SelectMany(Texts).ToArray();
        var notes = records.Where(s => s.StartsWith("D\t", StringComparison.Ordinal)).Select(s => s.Substring(2)).ToArray();
        if (!visible.SequenceEqual(notes.Select(Displayed)))
            return false;
        string text = string.Join(" ", notes);
        if (mode <= 1)
        {
            if (mode == 1 && room >= 7)
                return notes.SequenceEqual(new[] { Catalog[ReorderKey(room) + "-note"].Chinese,
                    Catalog["rooms.reorder-rules"].Chinese, Catalog["rooms.reorder-settings"].Chinese });
            var expected = new List<string>();
            if (mode == 1)
            {
                string key = room switch { 0 => "rooms.passage-random", 6 => "rooms.pantry-note", _ => "rooms.passage" };
                expected.Add(Catalog[key].Chinese);
            }
            if (screen != 0)
            {
                expected.Add("餐厅桌间加一道隔断，老鼠钻洞，厨师从两侧绕行。");
                expected.Add("2～16 人，真人单厨。原有任务和服务铃不变。");
            }
            else
                expected.Add(mode == 1 ? "2～16 人，真人单厨。扩建不改变任务和服务铃。" : "保留原版房间。职业和任务可独立设置。");
            return notes.SequenceEqual(expected);
        }
        string objectives = mode == 2 ? "2～4 人，真人单厨。敲响服务铃，让水槽溢水。" : "2～4 人，真人单厨。敲响服务铃，触发警报器。";
        if (text.Contains("职业对抗") || text.Contains("任务异化") || text.Contains("隔断") || text.Contains("2～16") ||
            notes.Count(n => n == ChallengeHint) != 1 || notes.First() != ChallengeHint || notes.Last() != objectives)
            return false;
        if (mode != 2 || drawing != 4)
        {
            string hint = mode == 2 ? "rooms.drawing-" + drawing : layout == 0 ? "rooms.random-note" : "rooms.route-" + layout;
            return notes.SequenceEqual(new[] { ChallengeHint, Catalog[hint].Chinese, objectives }) &&
                !text.Contains("Practice.room") && !text.Contains("BepInEx/config/");
        }
        return text.Contains("BepInEx/config/RatLab/Layouts/") && text.Contains("Practice.room") &&
            text.Contains("房主") && text.Contains("开局") && text.Contains("共享") && text.Contains("客机") &&
            (text.Contains("不用复制") || text.Contains("无需复制"));
    }

    private const int PerPage = 5;
    private static string BrowseTitle(string key, params object[] values) =>
        string.Format(CultureInfo.InvariantCulture, Catalog["rooms.browse-" + key].Chinese, values);

    private static string MapButton(int index, int room) =>
        (ManualRoutes[index].Room == room ? "• " : "") + $"{index + 1}. {Maps[index]}";

    private static string NextPage(int page)
    {
        int first = page % (Maps.Length / PerPage) * PerPage;
        return BrowseTitle("next", first + 1, first + PerPage);
    }

    private static bool BrowserVisible(bool manual, int room, int page)
    {
        var captions = new List<string> { BackTitle(null) };
        if (manual && Host)
        {
            if (page == 0)
                captions.Add(BrowseTitle("open"));
            else
            {
                captions.Add(BrowseTitle("close", page, Maps.Length / PerPage));
                for (int i = (page - 1) * PerPage; i < page * PerPage; i++)
                    captions.Add(MapButton(i, room));
                captions.Add(NextPage(page));
            }
        }
        return VisibleRows.Where(row => row.name == "Button").SelectMany(Texts).SequenceEqual(captions);
    }

    private static void BrowserClick(string title, string input, int room, int page)
    {
        if (title != null)
        {
            Click(Arrow(FindRow("Choice", title), input).transform);
            return;
        }
        string button = input switch
        {
            "open" => BrowseTitle("open"),
            "close" => BrowseTitle("close", page, Maps.Length / PerPage),
            "next" => NextPage(page),
            _ => MapButton(int.Parse(input.Substring(4), CultureInfo.InvariantCulture) - 1, room)
        };
        Click(FindRow("Button", button));
    }

    private static bool Selected(int mode, int room, int layout, int drawing, int screen = 0, int page = 0)
    {
        if (!Page(MapsTitle))
            return false;
        var expected = new List<string>();
        bool Row(string title, string[] choices, int index)
        {
            if (index < 0 || !Choice(title, choices[index], index, choices.Length - 1))
                return false;
            expected.Add($"C\t{title}\t{choices[index]}");
            return true;
        }
        int variant = MapVariant(mode, room);
        if (!Row(Source, Sources, mode == 2 ? 1 : 0))
            return false;
        if (mode == 2)
        {
            if (!Row(Drawing, Drawings, drawing))
                return false;
        }
        else
        {
            if (!Row(Variant, Variants, variant))
                return false;
            if (variant == 4 && !Row(Remix, Layouts, layout) ||
                variant == 3 && !Row(Extra, Annexes, room) ||
                variant == 2 && !Row(Manual, Maps, ManualIndex(room)) ||
                variant is 0 or 3 && !Row(Divider, Dividers, screen))
                return false;
            if (variant is 1 or 2)
            {
                var key = ReorderKey(room);
                var title = variant == 2 ? "rooms.map" : "rooms.choose";
                if (!Snapshot.Replace("\r", "").Split('\n').Any(s => s.EndsWith($"\t@{title}|{key}", StringComparison.Ordinal)))
                    return false;
            }
        }
        var records = SnapshotRows.SkipWhile(s => s != "P\tratlab.rooms\t" + MapsTitle)
            .Skip(1).TakeWhile(s => s != "E").ToArray();
        var visible = VisibleRows.Where(r => r.name is "Choice" or "ChoiceValue")
            .Select(r => Texts(r).First()).ToArray();
        return BrowserVisible(variant == 2, room, page) &&
            records.Where(s => s.StartsWith("C\t", StringComparison.Ordinal)).SequenceEqual(expected) &&
            visible.SequenceEqual(expected.Select(row => Displayed(row.Split('\t')[1]))) &&
            MapHints(mode, room, layout, drawing, screen, records);
    }

    // Inspect both challenges from the same saved on/on preset, then the restored restaurant.
    private static IEnumerable<Func<bool>> InspectMapRules(string stage, int mode)
    {
        string snapshot = Snapshot;
        int writes = _writes;
        bool challenge = mode >= 2;
        yield return Back();
        yield return Open(RulesTitle, () => RulePage(true, true, challenge));
        NavigationOnly(true);
        Dump("rules-" + stage);
        Picture("rules-" + stage);
        foreach (var wait in InspectRuleDetails(true, true, challenge))
            yield return wait;
        yield return Back();
        yield return Open(MapsTitle, () => Selected(mode, 0, 0, 0));
        NavigationOnly(true);
        Require(snapshot == Snapshot && _writes == writes && ReadOnly != Host, "both presets visible without edits " + stage);
    }

    private static IEnumerable<Func<bool>> ExerciseMaps(string rules, bool roles, bool tasks)
    {
        bool active = roles || tasks;
        int before = _writes;
        yield return Open(MapsTitle, () => Selected(0, 0, 0, 0));
        NavigationOnly(true);
        Require(_writes == before && (Host || _writes == 0), "initial named map selection " + rules);
        var previous = MapValues("00000");
        int next = 0, page = 0;
        foreach (string code in StepsForRules(roles, tasks))
        {
            string stage = $"choice-{rules}-{++next}";
            var values = MapValues(code);
            int mode = values[0], room = values[1], layout = values[2], drawing = values[3], screen = values[4];
            var changes = MapChanges(previous, values);
            int writesBeforeClick = _writes;
            string prior = Snapshot;
            yield return Gate("ready-" + stage);
            int check = next - ChallengeChecks.Length - DividerSteps.Length - 1;
            if (roles && tasks && check >= 0)
            {
                var step = BrowserSteps[check];
                if (Host)
                    BrowserClick(step.Row, step.Input, previous[1], page);
                page = step.Page;
            }
            else if (Host)
            {
                var (title, increase) = NextArrow(previous, values);
                Click(Arrow(FindRow("Choice", title), increase ? ">" : "<").transform);
            }
            previous = values;
            yield return Until(stage, () => Selected(mode, room, layout, drawing, screen, page), 5);
            NavigationOnly(true);
            if (changes.Length == 0)
                Require(prior == Snapshot && _writes == writesBeforeClick, "browser navigation without edits " + stage);
            if (roles && tasks && next is 4 or 5 or 6)
                foreach (var wait in InspectMapRules(stage, mode))
                    yield return wait;
            Require(SplitSnapshot(SnapshotRows, roles, tasks, mode >= 2) &&
                Setting<bool>("advanced", "Match", "Enabled") == (Host && roles) &&
                Setting<bool>("advanced", "Match", "Tasks") == (Host && tasks), "restaurant presets preserved " + stage);
            if (!active && drawing == 4)
            {
                int writes = _writes;
                string snapshot = Snapshot;
                yield return Back();
                yield return Open(MapsTitle, () => Selected(mode, room, layout, drawing));
                NavigationOnly(true);
                Require(_writes == writes && snapshot == Snapshot, "host drawing navigation preserves selections");
            }
            UnityEngine.Canvas.ForceUpdateCanvases();
            Require(Rows.Where(r => r.name is "Note" or "Choice" or "ChoiceValue" or "Button")
                .SelectMany(r => r.GetComponentsInChildren<TextMeshProUGUI>())
                .All(label => Visible(label) && !label.isTextTruncated), "readable map hints " + stage);
            Require(Host ? _writes == writesBeforeClick + changes.Length &&
                Changed.Skip(writesBeforeClick).SequenceEqual(changes) &&
                MapConfig(mode, room, layout, drawing, screen) : _writes == 0 && MapConfig(2, 2, 6, 3, 3), "named selection " + stage);
            if (roles && tasks && check >= 0)
            {
                var step = BrowserSteps[check];
                string action = step.Row == null ? step.Input : step.Row + step.Input;
                Log($"browser stage={stage} action={(Host ? action : "observe")} page={(Host ? page : 0)} writes={_writes - writesBeforeClick}");
            }
            Log($"map stage={stage} mode={mode} room={room} layout={layout} drawing={drawing} screen={screen} readonly={ReadOnly}");
            Dump(stage);
            if ((!active && next is 3 or 4 or 5 or 6 or 7 or 8 or 9 or 22 or 29 or 30 or 31 or 32 or 33) ||
                (active && next == 4) || (roles && tasks && next is 1 or 2 or >= 5 and <= 41 or 43 or 47 or 57 or 59 or 62 or 77 or 78 or 87))
                Picture(stage);
            yield return Gate(stage, RecordSnapshot(stage));
            Require(PeerData(stage) == Digest(Snapshot), "matching selection " + stage);
        }
        Require(Selected(0, 0, 0, 0) && SplitSnapshot(SnapshotRows, roles, tasks),
            "original map restored " + rules);
        yield return Back();
    }
}
