using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Bootstrap;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    private const string Preview = "按当前人数，抽到职业 1 只，普通鼠 0 只。";
    private const string MapParent = "地图与任务";
    private const string Sites = "随机任务点", Pool = "扩展任务池";
    private static readonly string[] Modes = { "原餐厅", "餐厅捷径", "拼房挑战", "原房重组" };
    private static readonly string[] Layouts = { "随机", "交错厨房", "并排厨房" };
    private static readonly string[] Drawings = { "随机生成", "码头", "双闸回廊", "折返廊", "房主自带图" };
    private static readonly (string Key, int Mode, int Room, int Layout, int Drawing)[] MapSteps =
    {
        ("Mode", 1, 0, 0, 0), ("Room", 1, 1, 0, 0), ("Room", 1, 0, 0, 0),
        ("Mode", 2, 0, 0, 0), ("Drawing", 2, 0, 0, 1), ("Drawing", 2, 0, 0, 2),
        ("Drawing", 2, 0, 0, 3), ("Drawing", 2, 0, 0, 4), ("Drawing", 2, 0, 0, 3),
        ("Drawing", 2, 0, 0, 2), ("Drawing", 2, 0, 0, 1),
        ("Drawing", 2, 0, 0, 0), ("Mode", 3, 0, 0, 0), ("Layout", 3, 0, 1, 0),
        ("Layout", 3, 0, 2, 0), ("Layout", 3, 0, 1, 0), ("Layout", 3, 0, 0, 0),
        ("Mode", 2, 0, 0, 0), ("Mode", 1, 0, 0, 0), ("Mode", 0, 0, 0, 0)
    };

    private static bool MapConfig(int mode, int room, int layout, int drawing) =>
        Setting<int>("rooms", "Match", "Mode") == mode && Setting<int>("rooms", "Match", "Room") == room &&
        Setting<int>("rooms", "Match", "Layout") == layout && Setting<int>("rooms", "Match", "Drawing") == drawing;

    private static int ShuffledPlans()
    {
        // The host enabled every group. Compare the visible count to this build's complete table.
        // The missing-plugin guest can only inspect the received note.
        var text = Rows.Where(r => r.name == "Note").SelectMany(Texts)
            .Single(s => s.EndsWith(" 套摆位。", StringComparison.Ordinal));
        var fields = text.Split(' ');
        if (fields.Length < 2 || !int.TryParse(fields[fields.Length - 2], out int count) || count <= 0 ||
            !Snapshot.Split('\n').Contains("D\t" + text))
            return 0;
        if (Host)
        {
            var advanced = Chainloader.PluginInfos["ratlab.advanced"].Instance.GetType().Assembly;
            var seating = advanced.GetType("RatLab.Advanced.Seating", true);
            if ((int)AccessTools.Field(seating, "Plans").GetValue(null) != count)
                return 0;
        }
        return count;
    }

    private static bool MapPage(bool sites = true, bool pool = true) =>
        Page(MapParent, "进阶对抗") && Feature(Sites, sites) && Feature(Pool, pool) &&
        Value("强化鼠夹", ToggleText(false)) && Rows.Count(r => r.name == FeatureKind) == 2;

    private static bool Group(params string[] names) => Rows.Count(r => r.name == (Host ? "Toggle" : "Value")) == 3 &&
        names.All(name => Value(name, ToggleText(true)));

    private static IEnumerable<Func<bool>> CheckMapDetails()
    {
        Require(MapPage(), "two independent task feature rows");
        Dump("tasks");
        Picture("tasks");
        yield return OpenDetails(Sites, MapParent, () => Group("警报器和接线盒", "咖啡机、电视和酒瓶", "保险箱和密码纸"));
        NavigationOnly(true);
        int plans = ShuffledPlans();
        Require(_writes == 0 && plans > 0, "three shuffle choices and complete table");
        Log($"shuffle plans={plans}");
        Dump("sites");
        Picture("sites");
        yield return Back(MapParent, () => MapPage());
        yield return OpenDetails(Pool, MapParent, () => Group("两台微波炉同时运转", "堵住男女厕马桶", "厨房门留缝"));
        NavigationOnly(true);
        Require(_writes == 0 && Rows.Any(r => r.name == "Note" && Texts(r).Any(s => s.Contains("3/3"))),
            "three selected tasks and full pool");
        Dump("pool");
        Picture("pool");
        yield return Back(MapParent, () => MapPage());
    }

    private static IEnumerable<Func<bool>> ExerciseSwitches()
    {
        yield return Open(MapParent, () => MapPage());
        int expected = 2;
        foreach (string key in new[] { "ShuffleGoals", "ExpandedGoals" })
        {
            bool shuffle = key == "ShuffleGoals";
            string title = shuffle ? Sites : Pool;
            string path = shuffle ? "host.goals" : "host.expanded-goals";
            foreach (bool on in new[] { false, true })
            {
                string stage = key + (on ? "-restored" : "-off");
                expected++;
                yield return Gate("ready-" + stage);
                if (Host)
                    Click(FindRow("Feature", title).Find("Switch"));
                string record = "F\tratlab.advanced/page.map/" + path + "\t" + title + (on ? "\t1" : "\t0");
                yield return Until(stage, () => MapPage(!shuffle || on, shuffle || on) &&
                    Snapshot.Split('\n').Contains(record), 5);
                NavigationOnly(true);
                Require(Host ? _writes == expected && Changed.Last() == "ratlab.advanced/Match/" + key &&
                    Setting<bool>("advanced", "Match", key) == on : _writes == 0, "isolated switch " + stage);
                yield return Gate(stage, RecordSnapshot(stage));
                Require(PeerData(stage) == Digest(Snapshot), "matching switch " + stage);
            }
        }
        yield return Back("进阶对抗", AdvancedPage);
    }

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
            labels[0].text != title || labels[1].text != selected ||
            row.GetComponentsInChildren<CustomButton>(true).Length != (Host ? 2 : 0))
            return false;
        if (!Host)
            return Texts(row).Length == 2;
        var left = Arrow(row, "<");
        var right = Arrow(row, ">");
        return left.transform.localPosition.x < right.transform.localPosition.x &&
            left.ButtonEnabled == (index != 0) && right.ButtonEnabled == (index != last);
    }

    private static bool MapHints(int mode, int drawing, string[] records)
    {
        // Reused UI rows keep their original sibling indices. Compare top-to-bottom as displayed.
        var notes = Rows.Where(r => r.name == "Note").OrderByDescending(r => ((RectTransform)r).anchoredPosition.y)
            .SelectMany(Texts).ToArray();
        if (!notes.SequenceEqual(records.Where(s => s.StartsWith("D\t", StringComparison.Ordinal)).Select(s => s.Substring(2))))
            return false;
        string text = string.Join(" ", notes);
        bool blocked = text.Contains("原餐厅") && text.Contains("进阶") && text.Contains("捷径");
        bool passage = text.Contains("近路") && text.Contains("服务铃") && text.Contains("进阶") &&
            text.Contains("全员") && text.Contains("同版") && text.Contains("地图扩展");
        if (blocked != (mode is 2 or 3) || passage != (mode == 1))
            return false;
        if (mode != 2 || drawing != 4)
            return !text.Contains("Practice.room") && !text.Contains("BepInEx/config/");
        return text.Contains("BepInEx/config/RatLab/Layouts/") && text.Contains("Practice.room") &&
            text.Contains("房主") && text.Contains("开局") && text.Contains("共享") && text.Contains("客机") &&
            (text.Contains("不用复制") || text.Contains("无需复制"));
    }

    private static bool Selected(int mode, int room, int layout, int drawing)
    {
        if (!Page("地图玩法") || !Choice("地图模式", Modes[mode], mode, Modes.Length - 1))
            return false;
        var records = Snapshot.Split('\n').SkipWhile(s => s != "P\tratlab.rooms\t地图玩法")
            .Skip(1).TakeWhile(s => s != "E").ToArray();
        var expected = new List<string> { "C\t地图模式\t" + Modes[mode] };
        if (mode == 1)
        {
            string shortcut = room == 0 ? "随机" : "备货间";
            if (!Choice("捷径房间", shortcut, room, 2))
                return false;
            expected.Add("C\t捷径房间\t" + shortcut);
        }
        if (mode == 2)
        {
            if (!Choice("拼房地图", Drawings[drawing], drawing, Drawings.Length - 1))
                return false;
            expected.Add("C\t拼房地图\t" + Drawings[drawing]);
        }
        if (mode == 3)
        {
            if (!Choice("房间布局", Layouts[layout], layout, 6))
                return false;
            expected.Add("C\t房间布局\t" + Layouts[layout]);
        }
        return records.Where(s => s.StartsWith("C\t", StringComparison.Ordinal)).SequenceEqual(expected) &&
            Rows.Count(r => r.name is "Choice" or "ChoiceValue") == expected.Count && MapHints(mode, drawing, records);
    }

    private static IEnumerable<Func<bool>> ExerciseMaps()
    {
        yield return Open("地图玩法", () => Selected(0, 0, 0, 0));
        NavigationOnly(true);
        Require(Host ? _writes == 6 : _writes == 0, "initial named map selection");
        // Exercise both arrows, including a change between two non-random layouts on the same row.
        int next = 0;
        foreach (var (key, mode, room, layout, drawing) in MapSteps)
        {
            string stage = "choice-" + ++next;
            yield return Gate("ready-" + stage);
            if (Host)
            {
                var (title, desired) = key switch
                {
                    "Mode" => ("地图模式", mode),
                    "Room" => ("捷径房间", room),
                    "Drawing" => ("拼房地图", drawing),
                    _ => ("房间布局", layout)
                };
                string arrow = desired > Setting<int>("rooms", "Match", key) ? ">" : "<";
                Click(Arrow(FindRow("Choice", title), arrow).transform);
            }
            yield return Until(stage, () => Selected(mode, room, layout, drawing), 5);
            NavigationOnly(true);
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
                yield return Open("地图玩法", () => Selected(mode, room, layout, drawing));
                NavigationOnly(true);
                Require(_writes == writes && snapshot == Snapshot, "host drawing navigation preserves selections");
            }
            // Use the live TMP layout on both ends. The full source string can survive even when a line is clipped.
            UnityEngine.Canvas.ForceUpdateCanvases();
            Require(Rows.Where(r => r.name is "Note" or "Choice" or "ChoiceValue")
                .SelectMany(r => r.GetComponentsInChildren<TextMeshProUGUI>())
                .All(label => Visible(label) && !label.isTextTruncated), "readable map hints " + stage);
            Require(Host ? _writes == next + 6 && Changed.Last() == "ratlab.rooms/Match/" + key &&
                MapConfig(mode, room, layout, drawing) : _writes == 0 && MapConfig(2, 2, 6, 3), "named selection " + stage);
            Log($"map stage={stage} mode={mode} room={room} layout={layout} drawing={drawing} readonly={ReadOnly}");
            Dump(stage);
            if (next is 2 or 5 or 6 or 7 or 8 or 9 or 15)
                Picture(stage);
            yield return Gate(stage, RecordSnapshot(stage));
            Require(PeerData(stage) == Digest(Snapshot), "matching selection " + stage);
        }
        Require(ConfigDefaults() && Selected(0, 0, 0, 0), "original map restored");
        yield return Back();
    }
}
