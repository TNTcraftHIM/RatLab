using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    private const string MapsTitle = "地图与房间", MatchType = "对局类型", Expansion = "原版地图增强", Divider = "桌间隔断";
    private const string ChallengeHint = "短局固定两项任务，不分职业。切回餐厅后沿用原设置。";
    private static readonly string[] Modes = { "原版餐厅", "原房重组挑战", "自定义地图挑战" };
    private static readonly string[] Rooms = { "关闭", "随机", "备货间", "值班室", "分拣间", "转向备货间", "转向值班室",
        "传菜间", "办公室与仓库对调", "前厅长桌横摆", "长桌横摆与后场对调", "长桌居中", "随机整厅重排", "四桌换位", "两间房，四张桌",
        "三门配货间", "洗杯后廊", "开放厨房", "失重厅" };
    private static readonly string[] ReorderHints = { "rooms.swap-note", "rooms.dining-note", "rooms.swap-dining-note",
        "rooms.central-note", "rooms.random-reorder-note", "rooms.tables-note", "rooms.cross-note", "rooms.dispatch-layout-note",
        "rooms.east-layout-note", "rooms.open-kitchen-layout-note", "rooms.gravity-layout-note" };
    private static readonly string[] Dividers = { "保留原布局", "随机", "靠厨房开洞", "靠窗开洞" };
    private static readonly string[] Layouts = { "随机", "交错厨房", "并排厨房", "双厨换向", "交错库房", "双环厨房", "鼠道厨房" };
    private static readonly string[] Drawings = { "随机生成", "码头", "双闸回廊", "折返廊", "房主自带图" };
    // UI order differs from the stable on-disk Mode numbers. Each step is one native arrow click.
    private static readonly string[] ChallengeChecks = { "1000", "3000", "2000", "3000", "0000" };
    private static readonly string[] MapSteps =
    {
        "1000", "1100", "1200", "1300", "1400", "1500", "1600", "1500", "1400", "1300", "1200", "1100", "1000", "0000",
        "3000", "3010", "3020", "3030", "3040", "3050", "3060", "3050", "3040", "3030", "3020", "3010", "3000",
        "2000", "2001", "2002", "2003", "2004", "2003", "2002", "2001", "2000", "3000", "0000"
    };
    // Keep the kitchen opening saved through fixed and random layouts, then both challenges.
    // Mode is the first digit. Room uses as many decimal digits as needed before layout, drawing and screen.
    private static readonly string[] DividerSteps =
    {
        "00001", "00002", "00003", "10003", "10002", "10001", "10000", "10001", "10002",
        "11002", "12002", "13002", "14002", "15002", "16002", "17002", "18002", "19002",
        "110002", "111002", "112002", "113002", "114002", "115002", "116002", "117002",
        "116002", "115002", "114002", "113002", "112002", "111002", "110002",
        "19002", "18002", "17002", "16002", "15002", "14002", "13002", "12002", "11002", "10002",
        "30002", "20002", "30002", "00002", "00001", "00000"
    };
    private static int[] MapValues(string code) => new[] { code[0] - '0', Convert.ToInt32(code.Substring(1, code.Length - 4), 10),
        code[code.Length - 3] - '0', code[code.Length - 2] - '0', code[code.Length - 1] - '0' };
    private static int MapWrites => MapSteps.Length + (RuleModes.Length - 1) * ChallengeChecks.Length + DividerSteps.Length;
    private static int TypeIndex(int mode) => mode is 0 or 1 ? 0 : mode == 3 ? 1 : 2;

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
        if (labels.Length != 2 || labels.Any(l => !Visible(l) || l.raycastTarget) ||
            labels[0].text != Displayed(title) || labels[1].text != Displayed(selected) ||
            row.GetComponentsInChildren<CustomButton>(true).Length != (Host ? 2 : 0))
            return false;
        if (!Host)
            return Texts(row).Length == 2;
        var left = Arrow(row, "<");
        var right = Arrow(row, ">");
        return left.transform.localPosition.x < right.transform.localPosition.x &&
            left.ButtonEnabled == (index != 0) && right.ButtonEnabled == (index != last);
    }

    private static bool MapHints(int mode, int room, int drawing, int screen, string[] records)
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
                return notes.SequenceEqual(new[] { Catalog[ReorderHints[room - 7]].Chinese,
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
                expected.Add("2–16 人，真人单厨。原有任务和服务铃不变。");
            }
            else
                expected.Add(mode == 1 ? "2–16 人，真人单厨。扩建不改变任务和服务铃。" : "保留原版房间。职业和任务可独立设置。");
            return notes.SequenceEqual(expected);
        }
        string objectives = mode == 2 ? "2–4 人，真人单厨。敲响服务铃，让水槽溢水。" : "2–4 人，真人单厨。敲响服务铃，触发警报器。";
        if (text.Contains("职业对抗") || text.Contains("原版任务增强") || text.Contains("隔断") || text.Contains("2–16") ||
            notes.Count(n => n == ChallengeHint) != 1 || notes.First() != ChallengeHint || notes.Last() != objectives)
            return false;
        if (mode != 2 || drawing != 4)
            return !text.Contains("Practice.room") && !text.Contains("BepInEx/config/");
        return text.Contains("BepInEx/config/RatLab/Layouts/") && text.Contains("Practice.room") &&
            text.Contains("房主") && text.Contains("开局") && text.Contains("共享") && text.Contains("客机") &&
            (text.Contains("不用复制") || text.Contains("无需复制"));
    }

    private static bool Selected(int mode, int room, int layout, int drawing, int screen = 0)
    {
        int type = TypeIndex(mode);
        string title = mode switch { 2 => "拼房地图", 3 => "房间布局", _ => Expansion };
        var list = mode switch { 2 => Drawings, 3 => Layouts, _ => Rooms };
        int index = mode switch { 0 => 0, 1 => room + 1, 2 => drawing, _ => layout };
        if (!Page(MapsTitle) || !Choice(MatchType, Modes[type], type, Modes.Length - 1) ||
            !Choice(title, list[index], index, list.Length - 1))
            return false;
        // A room sign and an option can have the same caption but different localization keys.
        if (mode == 1 && room >= 7)
        {
            string key = ReorderHints[room - 7].Replace("-note", "");
            if (!Snapshot.Replace("\r", "").Split('\n').Contains($"C\t{Expansion}\t{list[index]}\t@rooms.choose|{key}"))
                return false;
        }
        var records = SnapshotRows.SkipWhile(s => s != "P\tratlab.rooms\t" + MapsTitle)
            .Skip(1).TakeWhile(s => s != "E").ToArray();
        var expected = new List<string> { $"C\t{MatchType}\t{Modes[type]}", $"C\t{title}\t{list[index]}" };
        if (mode == 0 || mode == 1 && room <= 6)
        {
            if (!Choice(Divider, Dividers[screen], screen, Dividers.Length - 1))
                return false;
            expected.Add($"C\t{Divider}\t{Dividers[screen]}");
        }
        return records.Where(s => s.StartsWith("C\t", StringComparison.Ordinal)).SequenceEqual(expected) &&
            Rows.Count(r => r.name is "Choice" or "ChoiceValue") == expected.Count && MapHints(mode, room, drawing, screen, records);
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
        int next = 0;
        var steps = (active ? ChallengeChecks : MapSteps).Select(code => code + "0");
        if (roles && tasks)
            steps = steps.Concat(DividerSteps);
        foreach (string code in steps)
        {
            string stage = $"choice-{rules}-{++next}";
            var values = MapValues(code);
            int mode = values[0], room = values[1], layout = values[2], drawing = values[3], screen = values[4];
            int index = Enumerable.Range(0, values.Length).Single(i => values[i] != previous[i]);
            string key = new[] { "Mode", "Room", "Layout", "Drawing", "Screen" }[index];
            yield return Gate("ready-" + stage);
            if (Host)
            {
                int fromType = TypeIndex(previous[0]), toType = TypeIndex(mode);
                string title = index == 4 ? Divider : fromType != toType ? MatchType :
                    mode switch { 2 => "拼房地图", 3 => "房间布局", _ => Expansion };
                bool increase = fromType == toType ? values[index] > previous[index] : toType > fromType;
                Click(Arrow(FindRow("Choice", title), increase ? ">" : "<").transform);
            }
            previous = values;
            yield return Until(stage, () => Selected(mode, room, layout, drawing, screen), 5);
            NavigationOnly(true);
            if (Host && mode == 1 && room + 1 == Rooms.Length - 1)
            {
                int writes = _writes;
                string snapshot = Snapshot;
                Click(Arrow(FindRow("Choice", Expansion), ">").transform, expectEnabled: false);
                yield return Delay(.35f);
                Require(writes == _writes && snapshot == Snapshot && Selected(mode, room, layout, drawing, screen),
                    "layout stops at upper bound " + stage);
            }
            if (Host && roles && tasks && (next == 8 || next == ChallengeChecks.Length + DividerSteps.Length))
            {
                int writes = _writes;
                string snapshot = Snapshot;
                Click(Arrow(FindRow("Choice", Divider), screen == 0 ? "<" : ">").transform, expectEnabled: false);
                yield return Delay(.35f);
                Require(writes == _writes && snapshot == Snapshot && Selected(mode, room, layout, drawing, screen),
                    "divider stops at boundary " + stage);
            }
            if (roles && tasks && next is 2 or 3 or 5)
                foreach (var wait in InspectMapRules(stage, mode))
                    yield return wait;
            Require(SplitSnapshot(SnapshotRows, roles, tasks, mode >= 2) &&
                Setting<bool>("advanced", "Match", "Enabled") == (Host && roles) &&
                Setting<bool>("advanced", "Match", "Tasks") == (Host && tasks), "restaurant presets preserved " + stage);
            if (drawing == 4)
            {
                int writes = _writes;
                string snapshot = Snapshot;
                if (Host)
                {
                    Click(Arrow(FindRow("Choice", "拼房地图"), ">").transform, expectEnabled: false);
                    yield return Delay(.35f);
                    Require(_writes == writes && Selected(mode, room, layout, drawing) &&
                        MapConfig(mode, room, layout, drawing), "host drawing stops at upper bound");
                }
                yield return Back();
                yield return Open(MapsTitle, () => Selected(mode, room, layout, drawing));
                NavigationOnly(true);
                Require(_writes == writes && snapshot == Snapshot, "host drawing navigation preserves selections");
            }
            UnityEngine.Canvas.ForceUpdateCanvases();
            Require(Rows.Where(r => r.name is "Note" or "Choice" or "ChoiceValue")
                .SelectMany(r => r.GetComponentsInChildren<TextMeshProUGUI>())
                .All(label => Visible(label) && !label.isTextTruncated), "readable map hints " + stage);
            Require(Host ? _writes == before + next && Changed.Last() == "ratlab.rooms/Match/" + key &&
                MapConfig(mode, room, layout, drawing, screen) : _writes == 0 && MapConfig(2, 2, 6, 3, 3), "named selection " + stage);
            Log($"map stage={stage} mode={mode} room={room} layout={layout} drawing={drawing} screen={screen} readonly={ReadOnly}");
            Dump(stage);
            if ((!active && next is 1 or 2 or 4 or 5 or 6 or 7 or 21 or 29 or 30 or 31 or 32 or 33) ||
                (active && next == 2) || (roles && tasks && next is 3 or 5 or 6 or 7 or 8 or 9 or 12 or >= 21 and <= 37 or 42 or 49 or 50 or 52))
                Picture(stage);
            yield return Gate(stage, RecordSnapshot(stage));
            Require(PeerData(stage) == Digest(Snapshot), "matching selection " + stage);
        }
        Require(Selected(0, 0, 0, 0) && SplitSnapshot(SnapshotRows, roles, tasks),
            "original map restored " + rules);
        yield return Back();
    }
}
