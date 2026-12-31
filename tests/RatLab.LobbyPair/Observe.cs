using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    private static Type _sync, _panel;
    private static int _writes;
    private static string _baseline;
    private static readonly List<string> Changed = new();
    private static readonly string[] CoreModules = { "advanced", "api", "config", "qol" };
    private static readonly string[] MapModules = { "advanced", "api", "config", "maploader", "qol", "rooms" };
    private static readonly (string Key, string Title)[] RatJobs =
    {
        ("Trickster", "欺诈师"), ("Fighter", "格斗家"), ("Puppeteer", "傀儡师"),
        ("Scout", "侦察员"), ("Glider", "飞鼠"), ("Wildcard", "百变鼠"), ("Wisp", Wisp),
        ("Medium", "通灵师"), ("Shaman", "萨满"), ("Magician", "魔术师"), ("Tarot", Tarot)
    };
    private static readonly (string Key, string Title)[] ChefStyles =
    {
        ("Listen", "循声者"), ("Scarecrow", "守望者"), ("Cloak", "隐行者"), ("Shepherd", "牧羊人"), ("Hunter", "追猎者"),
        ("Gunslinger", "枪手"), ("Exile", "放逐者"), ("Gambler", Gambler)
    };
    private static bool StyleEnabled(string key, bool cloak) => key is not ("Gunslinger" or "Exile") && (key != "Cloak" || cloak);
    private static string LocalModules => string.Join("|", Chainloader.PluginInfos
        .Where(p => p.Key.StartsWith("ratlab.", StringComparison.Ordinal) && p.Value.Instance)
        .OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => p.Key + "=" + p.Value.Metadata.Version));
    private static string Expected(bool host) => string.Join("|",
        (_maps ? MapModules : host || !_missing ? CoreModules : new[] { "api", "config" })
        .Select(name => "ratlab." + name + "=" + ProbeBuild.Version));
    private static void InspectPlugins()
    {
        Require(LocalModules == Expected(Host), "runtime plugins and versions");
        var api = Chainloader.PluginInfos["ratlab.api"].Instance.GetType().Assembly;
        _sync = api.GetType("RatLab.API.LobbySync", true);
        _panel = api.GetType("RatLab.API.Panel", true);
        Require((string)AccessTools.Field(_sync, "Channel").GetRawConstantValue() == "ratlab.lobby.4", "channel ratlab.lobby.4");
        if (Host || !_missing)
            CheckChannel("ratlab.advanced", "RatLab.Advanced.Session", "ratlab.advanced." + ProbeBuild.Version);
        if (_maps)
        {
            CheckChannel("ratlab.rooms", "RatLab.Rooms.RoomSync", "ratlab.rooms.7." + ProbeBuild.Version);
            CheckRoomRoutes();
        }
    }

    private static void CheckRoomRoutes()
    {
        var route = Chainloader.PluginInfos["ratlab.rooms"].Instance.GetType().Assembly.GetType("RatLab.Rooms.ShortcutRoute", true);
        var encode = AccessTools.Method(route, "Encode");
        var decode = AccessTools.Method(route, "Room");
        var layout = AccessTools.Method(route, "ReorderLayout");
        var selected = AccessTools.Method(route, "Selected");
        bool Accepts(int option, int code) => (bool)selected.Invoke(null, new object[] { option, 0, code, 0 });
        var choose = AccessTools.Method(route, "Choose");
        var manualIndex = AccessTools.Method(route, "ManualIndex");
        for (int i = 0; i < ManualRoutes.Length; i++)
        {
            var (room, code, expected, _, _) = ManualRoutes[i];
            Require((int)manualIndex.Invoke(null, new object[] { room }) == i &&
                (byte)encode.Invoke(null, new object[] { room, false }) == code &&
                (int)decode.Invoke(null, new object[] { code }) == room && (int)layout.Invoke(null, new object[] { code }) == expected &&
                Accepts(room + 1, code) && Accepts(12, code) == (room is 16 or 17),
                $"manual room {room} code {code} layout {expected}");
        }
        foreach (int draw in new[] { 0, 1 })
        {
            int calls = 0;
            int Pick(int min, int max)
            {
                calls++;
                return min == 0 && max == 2 ? draw : -1;
            }
            var code = (byte)choose.Invoke(null, new object[] { 11, false, (Func<int, int, int>)Pick });
            Require(calls == 1 && code == 25 + draw, $"random overhaul draw {draw} code {code}");
        }
    }

    private static void CheckChannel(string plugin, string type, string expected)
    {
        var sync = Chainloader.PluginInfos[plugin].Instance.GetType().Assembly.GetType(type, true);
        Require((string)AccessTools.Field(sync, "Channel").GetRawConstantValue() == expected, "channel " + expected);
    }

    private static string Snapshot => (string)AccessTools.Property(_sync, "Snapshot").GetValue(null);
    private static string Local => (string)AccessTools.Property(_sync, "Local").GetValue(null);
    private static bool ReadOnly => (bool)AccessTools.Property(_panel, "ReadOnly").GetValue(null);
    private static IReadOnlyDictionary<ulong, string> Reports =>
        (IReadOnlyDictionary<ulong, string>)AccessTools.Property(_sync, "Reports").GetValue(null);
    private static string Digest(string text)
    {
        using var sha = SHA256.Create();
        return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(text))).Replace("-", "");
    }
    private static string RecordSnapshot(string stage)
    {
        string rules = Snapshot;
        if (Encoding.UTF8.GetByteCount(rules) > 16 * 1024)
            throw new InvalidOperationException("oversize snapshot " + stage);
        string hash = Digest(rules);
        Put("rules-" + stage + ".txt", rules);
        Log($"snapshot={stage} sha256={hash} bytes={Encoding.UTF8.GetByteCount(rules)}");
        return hash;
    }
    private static bool HasRules(bool cloak)
    {
        if (string.IsNullOrEmpty(Snapshot))
            return false;
        // Wait for the capture following both reports. A two-player snapshot may predate negotiation.
        string connected = CompactNotes("ratlab.qol") ? "" : "已连入 2 人";
        if (!Snapshot.Contains($"D\t{connected}\t@room.connected,2\n"))
            return false;
        var lines = SnapshotRows;
        return lines[0] == "P\t\t" && lines.Contains("D\t已连入 2 人") &&
            lines.Contains("P\tratlab.qol\t房间与救援") && lines.Contains("N\t总人数\t12\t1") &&
            lines.Contains("P\tratlab.advanced\t" + RulesTitle) && SplitSnapshot(lines, true, true) &&
            lines.Contains("P\t" + RatsPath + "\t老鼠职业") &&
            lines.Count(s => s.StartsWith("F\t" + RatsPath + "/", StringComparison.Ordinal)) == RatJobs.Length &&
            RatJobs.All(job => lines.Contains($"F\t{RatsPath}/job.{job.Key.ToLowerInvariant()}\t{job.Title}\t" +
                (job.Key is "Magician" or "Wisp" ? "0" : "1"))) &&
            lines.Contains($"B\t{Poison}\t0") && lines.Contains($"B\t{FastPoison}\t0") &&
            lines.Contains($"B\t{Priority}\t0") && lines.Contains($"B\t{Phone}\t1") &&
            lines.Contains($"B\t{CageTiming}\t1") &&
            lines.Contains($"B\t{MoveCage}\t1") && lines.Contains($"B\t{CageHunger}\t1") &&
            lines.Contains($"B\t{Ovens}\t1") && lines.Contains($"B\t{Toilets}\t1") && lines.Contains($"B\t{Heist}\t1") &&
            lines.Contains($"B\t{Relight}\t1") &&
            lines.Contains($"B\t{Traps}\t0") && lines.Contains("P\t" + ChefsPath + "\t厨师流派") &&
            lines.Count(s => s.StartsWith("F\t" + ChefsPath + "/", StringComparison.Ordinal)) == ChefStyles.Length &&
            ChefStyles.All(style => lines.Contains($"F\t{ChefsPath}/style.{style.Key.ToLowerInvariant()}\t{style.Title}\t" +
                (StyleEnabled(style.Key, cloak) ? "1" : "0"))) &&
            lines.Count(s => s.StartsWith("N\t", StringComparison.Ordinal)) == 85 && OddsSnapshot(-1, -1) &&
            lines.Contains($"N\t{EscapeTitle}\t10\t1") &&
            lines.Contains("N\t机器厨师时长（秒）\t13\t1") &&
            lines.Contains("F\t" + TaskPath + "/host.goals\t随机任务点\t1") &&
            lines.Contains("F\t" + TaskPath + "/host.expanded-goals\t扩展任务池\t1") &&
            (!_maps || (lines.Contains("P\tratlab.rooms\t" + MapsTitle) && lines.Contains("C\t地图来源\t原版餐厅") &&
                lines.Contains("C\t餐厅布局\t保持原图")));
    }

    private static T Setting<T>(string plugin, string section, string key)
    {
        if (!Chainloader.PluginInfos["ratlab." + plugin].Instance.Config.TryGetEntry<T>(section, key, out var value))
            throw new InvalidOperationException("setting " + section + "/" + key);
        return value.Value;
    }

    private static string FilesFingerprint()
    {
        var files = Directory.GetFiles(Paths.ConfigPath, "ratlab.*.cfg").OrderBy(path => path, StringComparer.Ordinal);
        return string.Join("|", files.Select(path => Path.GetFileName(path) + ":" +
            File.GetLastWriteTimeUtc(path).Ticks + ":" + Digest(Convert.ToBase64String(File.ReadAllBytes(path)))));
    }
    private static bool ConfigDefaults() => !Host && _missing
        ? !File.Exists(Path.Combine(Paths.ConfigPath, "ratlab.advanced.cfg")) &&
            !File.Exists(Path.Combine(Paths.ConfigPath, "ratlab.qol.cfg"))
        : Setting<bool>("advanced", "Match", "Enabled") == Host &&
            Setting<bool>("advanced", "Match", "Tasks") == Host &&
            Setting<bool>("advanced", "Match", "RandomPhone") == Host &&
            Setting<bool>("advanced", "Match", "CageCheck") == Host &&
            Setting<bool>("advanced", "Match", "GoalPriority") != Host &&
            Setting<bool>("advanced", "Match", "GoalOvens") == Host &&
            Setting<bool>("advanced", "Match", "GoalToilets") == Host &&
            Setting<bool>("advanced", "Match", "GoalHeist") == Host &&
            Setting<bool>("advanced", "Match", "GoalRelight") != Host &&
            Setting<bool>("advanced", "Match", "PoisonAlarm") != Host &&
            Setting<bool>("advanced", "Match", "FastPoison") != Host &&
            Setting<bool>("advanced", "Match", "CageHunger") == Host &&
            Setting<bool>("advanced", "Match", "MoveEmptyCage") == Host &&
            Setting<bool>("advanced", "Rats", "Wisp") != Host &&
            Setting<bool>("advanced", "Rats", "Tarot") == Host &&
            Setting<bool>("advanced", "Chef", "Gambler") == Host &&
            Setting<bool>("advanced", "Match", "Traps") != Host &&
            Setting<bool>("advanced", "Rats", "Magician") != Host &&
            Setting<bool>("advanced", "Chef", "Cloak") != Host &&
            Setting<bool>("advanced", "Chef", "Gunslinger") != Host &&
            Setting<bool>("advanced", "Chef", "Exile") != Host &&
            Setting<int>("advanced", "Skills", "Scarecrow") == (Host ? 13 : 6) &&
            Setting<int>("advanced", "Skills", "FighterTugs") == (Host ? 10 : 6) &&
            Setting<int>("advanced", "Skills", "DuelStunTenths") == (Host ? 30 : 15) &&
            Setting<int>("advanced", "Skills", "GunRecallCd") == (Host ? 90 : 30) &&
            Setting<int>("advanced", "Skills", "ScoutRest") == (Host ? 6 : 12) &&
            Setting<int>("advanced", "Skills", "SpiritRest") == (Host ? 0 : 10) &&
            Setting<int>("advanced", "Skills", "TarotCooldown") == (Host ? 30 : 45) &&
            Setting<int>("advanced", "Skills", "GambleRange") == (Host ? 6 : 9) &&
            Setting<int>("advanced", "Skills", "GambleSeconds") == (Host ? 6 : 7) &&
            Setting<int>("advanced", "Skills", "GambleCooldown") == (Host ? 30 : 75) &&
            TarotConfig(-1, -1) &&
            Setting<int>("qol", "Room", "Players") == (Host ? 12 : 9) &&
            (!_maps || MapConfig(Host ? 0 : 2, Host ? 0 : 2, Host ? 0 : 6, Host ? 0 : 3, Host ? 0 : 3));
    private static void GuardConfig()
    {
        var keys = Chainloader.PluginInfos.Where(p => p.Key.StartsWith("ratlab.", StringComparison.Ordinal))
            .SelectMany(p => p.Value.Instance.Config.Keys.Select(k => (Plugin: p.Key, k.Section, k.Key))).ToArray();
        bool installed = Host || !_missing;
        var advanced = keys.Where(k => k.Plugin == "ratlab.advanced").ToArray();
        var rats = advanced.Where(k => k.Section == "Rats").Select(k => k.Key).ToHashSet(StringComparer.Ordinal);
        var chefs = advanced.Where(k => k.Section == "Chef").Select(k => k.Key).ToHashSet(StringComparer.Ordinal);
        int synced = advanced.Count(k => k.Section == "Skills");
        int hostOnly = advanced.Count(k => k.Section == "Match" && k.Key == "WatchTenths");
        Require(advanced.Length == (installed ? 128 : 0) && keys.Count(k => k.Plugin == "ratlab.qol") == (installed ? 3 : 0) &&
            keys.Count(k => k.Plugin == "ratlab.rooms") == (_maps ? 5 : 0) && keys.Length == (_maps ? 136 : installed ? 131 : 0) &&
            synced == (installed ? 67 : 0) && hostOnly == (installed ? 1 : 0) &&
            (!installed || rats.SetEquals(RatJobs.Select(j => j.Key)) &&
                chefs.SetEquals(ChefStyles.Select(s => s.Key).Concat(new[] { "Breath", "QuickCarry" }))),
            "exact configuration inventory");
        Log($"config keys={keys.Length} advanced={advanced.Length} synced={synced} hostOnly={hostOnly} " +
            $"rats={rats.Count} styles={(installed ? ChefStyles.Length : 0)}");
        if (installed)
        {
            var config = Chainloader.PluginInfos["ratlab.advanced"].Instance.Config;
            Require(advanced.Count(k => k.Section == "Tarot") == 15 && OddsGroups.SelectMany(g => g.Cards).All(card =>
                config.TryGetEntry<int>("Tarot", card, out var value) && (int)value.DefaultValue == -1 &&
                value.Description.AcceptableValues is AcceptableValueRange<int> limit && limit.MinValue == -1 &&
                limit.MaxValue == 100), "fifteen tarot chances default auto and range -1 to 100");
            bool DefaultIs(string section, string key, bool expected) =>
                config.TryGetEntry<bool>(section, key, out var entry) && entry.DefaultValue is bool value && value == expected;
            Require(RatJobs.All(job => DefaultIs("Rats", job.Key, true)) &&
                ChefStyles.All(style => DefaultIs("Chef", style.Key, true)) &&
                DefaultIs("Match", "PoisonAlarm", false) && DefaultIs("Match", "GoalPriority", false),
                "eleven mouse jobs and eight chef styles default on, poison and priority default off");
            Require(DefaultIs("Match", "Enabled", true) && DefaultIs("Match", "Tasks", true), "both root switches default on");
            Require(DefaultIs("Match", "CageCheck", true), "cage timing defaults on");
            Require(!advanced.Any(k => k.Section == "Match" && k.Key == "ScaleRitualUses"), "ritual scaling not bound");
            Require(DefaultIs("Match", "FastPoison", false), "quick poisoning defaults off");
            Require(DefaultIs("Match", "RandomPhone", true), "random phone number defaults on");
            Require(DefaultIs("Match", "CageHunger", true), "cage hunger defaults on");
            Require(DefaultIs("Match", "MoveEmptyCage", true), "move empty cage defaults on");
            Require(DefaultIs("Match", "ExpandedGoals", true) && DefaultIs("Match", "GoalOvens", true) &&
                DefaultIs("Match", "GoalToilets", true) && DefaultIs("Match", "GoalHeist", true) &&
                DefaultIs("Match", "GoalRelight", true) &&
                !advanced.Any(k => k.Key is "GoalDoors" or "GoalCandles" or "GoalPour" or "GoalSinks" or
                    "Puzzles" or "ShuffleCables" or "BottleWeight" or "SafeSum"), "four goals default on and old settings unbound");
            var assembly = Chainloader.PluginInfos["ratlab.advanced"].Instance.GetType().Assembly;
            Type AdvancedType(string name) => assembly.GetType("RatLab.Advanced." + name, true);
            bool Wire(string name, int bytes, string field = null) =>
                (int)AccessTools.Field(AdvancedType("Session"), field ?? name + "Bytes").GetValue(null) == bytes &&
                Marshal.SizeOf(AdvancedType(name)) == bytes - sizeof(uint);
            int Code(string type, string name) => Convert.ToInt32(Enum.Parse(AdvancedType(type), name));
            Require(Code("TaskFeatures", "FastPoison") == 32 && Code("TaskFeatures", "All") == 63,
                "quick poisoning flag 32, all features 63");
            Require(Code("TaskFeatures", "CageCheck") == 16 && Code("TaskFeatures", "Bottle") == 2 &&
                Code("TaskFeatures", "Phone") == 8 &&
                Marshal.OffsetOf(AdvancedType("Frame"), "TrapMeters").ToInt32() == 254 &&
                Marshal.OffsetOf(AdvancedType("Frame"), "Features").ToInt32() == 258 &&
                Marshal.OffsetOf(AdvancedType("TaskFrame"), "Features").ToInt32() == 28 &&
                Wire("CageReport", 21) && Marshal.OffsetOf(AdvancedType("CageReport"), "Door").ToInt32() == 8,
                "cage timing flag 16 and report 21");
            Require(Wire("CareRequest", 30, "CareBytes") && Wire("SnareRequest", 17, "SnareBytes") &&
                Code("EffectKind", "SnarePrompt") == 24 && Code("EffectKind", "WardenEnd") == 25 &&
                Code("EffectKind", "WardenHold") == 26, "care 30, snare 17 and prompt 24, warden ends 25 and holds 26");
            var tuning = AdvancedType("Tuning");
            Require(Wire("Frame", 383) && Wire("TaskFrame", 33) && Marshal.SizeOf(tuning) == 67 &&
                Marshal.OffsetOf(tuning, "TarotCooldown").ToInt32() == 63 &&
                Marshal.OffsetOf(tuning, "GambleRange").ToInt32() == 64 &&
                Marshal.OffsetOf(tuning, "GambleSeconds").ToInt32() == 65 &&
                Marshal.OffsetOf(tuning, "GambleCooldown").ToInt32() == 66,
                "advanced frame 383 including epoch and tuning 67, task frame 33");
            Require(Wire("TarotRequest", 28) && Wire("TarotResult", 39) &&
                Marshal.OffsetOf(AdvancedType("TarotResult"), "Partner").ToInt32() == 26 &&
                Marshal.OffsetOf(AdvancedType("TarotResult"), "ShareDelta").ToInt32() == 34 &&
                Wire("GambleReady", 16, "ReadyBytes") && Wire("GambleNotice", 54) &&
                Marshal.OffsetOf(AdvancedType("GambleReady"), "Actor").ToInt32() == 4 &&
                Marshal.OffsetOf(AdvancedType("GambleNotice"), "Left").ToInt32() == 26 &&
                Marshal.OffsetOf(AdvancedType("GambleNotice"), "Middle").ToInt32() == 34 &&
                Marshal.OffsetOf(AdvancedType("GambleNotice"), "Right").ToInt32() == 42,
                "tarot request 28 result 39, gamble ready 16 notice 54");
            Require((int)AccessTools.Field(AdvancedType("Session"), "ActionBytes").GetRawConstantValue() == 5 &&
                (byte)AccessTools.Field(AdvancedType("Session"), "Afterlife").GetRawConstantValue() == 5,
                "action packet 5 bytes, medium afterlife command 5");
            Require(Wire("PuppetRequest", 52, "PuppetBytes") &&
                Convert.ToInt32(Enum.Parse(AdvancedType("EffectKind"), "Bowl")) == 23,
                "puppet request 52 and bowl effect 23");
            var wisp = Enum.Parse(AdvancedType("Job"), "Wisp");
            var duty = AccessTools.Method(assembly.GetType("RatLab.Advanced.JobDraw", true), "Duty");
            Require(Convert.ToInt32(wisp) == 13 && (string)duty.Invoke(null, new[] { wisp }) == "duty.ranger",
                "wisp is ranger 13");
            var tarot = Enum.Parse(AdvancedType("Job"), "Tarot");
            Require(Convert.ToInt32(tarot) == 14 && (string)duty.Invoke(null, new[] { tarot }) == "duty.support" &&
                Convert.ToInt32(Enum.Parse(AdvancedType("ChefStyle"), "Gambler")) == 8, "tarot is support 14 and gambler is style 8");
            foreach (var (key, initial, min, max) in new[]
            {
                ("TarotCooldown", 30, 10, 120), ("GambleRange", 6, 2, 12), ("GambleSeconds", 6, 2, 10),
                ("GambleCooldown", 30, 15, 120), ("DuelStunTenths", 15, 5, 100)
            })
                Require(config.TryGetEntry<int>("Skills", key, out var value) && (int)value.DefaultValue == initial &&
                    value.Description.AcceptableValues is AcceptableValueRange<int> limit && limit.MinValue == min &&
                    limit.MaxValue == max, $"{key} default {initial} and range {min} to {max}");
            Require(config.TryGetEntry<int>("Skills", "FighterTugs", out var presses) &&
                (int)presses.DefaultValue == 8 && presses.Description.AcceptableValues is AcceptableValueRange<int> range &&
                range.MinValue == 2 && range.MaxValue == 30, "fighter default 8 and range 2 to 30");
            Log($"preset fighter={presses.Value} duelStun={Setting<int>("advanced", "Skills", "DuelStunTenths")}");
            Require(config.TryGetEntry<int>("Skills", "GunRecallCd", out var recall) &&
                (int)recall.DefaultValue == 90 && recall.Description.AcceptableValues is AcceptableValueRange<int> duration &&
                duration.MinValue == 30 && duration.MaxValue == 180, "gun recall default 90 and range 30 to 180");
            Require(config.TryGetEntry<int>("Skills", "MoleSwapTenths", out var window) && (int)window.DefaultValue == 30 &&
                window.Description.AcceptableValues is AcceptableValueRange<int> tenths && tenths.MinValue == 10 &&
                tenths.MaxValue == 100, "MoleSwapTenths default 30 and range 10 to 100");
            foreach (var (key, initial) in new[] { ("ScoutRest", 6), ("SpiritRest", 0) })
                Require(config.TryGetEntry<int>("Skills", key, out var delay) &&
                    (int)delay.DefaultValue == initial && delay.Description.AcceptableValues is AcceptableValueRange<int> seconds &&
                    seconds.MinValue == 0 && seconds.MaxValue == 60, $"{key} default {initial} and range 0 to 60");
        }
        Require(ConfigDefaults(), "deliberately different local settings");
        foreach (var plugin in Chainloader.PluginInfos.Where(p => p.Key.StartsWith("ratlab.", StringComparison.Ordinal)))
            plugin.Value.Instance.Config.SettingChanged += (_, args) =>
            {
                var definition = args.ChangedSetting.Definition;
                Changed.Add($"{plugin.Key}/{definition.Section}/{definition.Key}");
                _writes++;
            };
        if (Host)
            return;
        _baseline = FilesFingerprint();
        Put("config-before.txt", _baseline);
    }
    private static void VerifyConfig()
    {
        if (Host)
        {
            Require(ConfigDefaults() && _writes == RuleWrites + BalanceWrites.Length + OddsWrites.Length +
                (_maps ? MapWrites : 0) && Changed.Count == _writes,
                "only expected settings changed");
            Log("changes=" + string.Join(",", Changed));
            return;
        }
        string after = FilesFingerprint();
        Put("config-after.txt", after);
        Log($"guest writes={_writes} baseline={Digest(_baseline)} final={Digest(after)}");
        Require(ConfigDefaults() && _writes == 0 && _baseline == after, "guest config unchanged writes=0");
    }

    private static bool Wall()
    {
        var nest = Object.FindAnyObjectByType<TestModeEnabler>();
        if (!nest || !nest.TestModePostit)
            return false;
        var note = nest.TestModePostit.transform.parent.Find("RatLab · 模组设置");
        if (!note || !note.gameObject.activeInHierarchy)
            return false;
        var mesh = note.GetComponent<MeshRenderer>();
        return mesh && mesh.enabled && !note.GetComponentInChildren<Collider>(true) && note.GetComponentsInChildren<TextMeshPro>()
            .Any(label => label.isActiveAndEnabled && label.color.a > .01f && label.text == (Host ? "模组设置" : "Mod settings"));
    }
    private static Transform Body => Canvas && Canvas.CurrentScreen ?
        Canvas.CurrentScreen.transform.Find("RatLab/Options") : null;
    private static IEnumerable<Transform> Rows => Body ? Body.Cast<Transform>().Where(t => t.gameObject.activeInHierarchy) :
        Enumerable.Empty<Transform>();
    private static bool Visible(TextMeshProUGUI label) => label && label.isActiveAndEnabled && label.gameObject.activeInHierarchy &&
        label.transform.lossyScale.sqrMagnitude > .0001f && label.color.a > .01f && !string.IsNullOrWhiteSpace(label.text);
    private static string[] Texts(Transform t) => t.GetComponentsInChildren<TextMeshProUGUI>().Where(Visible).Select(l => l.text).ToArray();
    private static Transform FindRow(string type, string caption)
    {
        string expected = Displayed(caption);
        return Rows.FirstOrDefault(r => r.name == type && Texts(r).Contains(expected));
    }
    private static bool ReadableNote(string text)
    {
        var row = FindRow("Note", text);
        return row && row.GetComponentsInChildren<TextMeshProUGUI>().Any(l => l.text == Displayed(text) && Visible(l) && !l.isTextTruncated);
    }
    private static bool Value(string title, string amount, bool numeric = false)
    {
        var row = FindRow(Host ? numeric ? "Step" : "Toggle" : "Value", title);
        if (!row || !Texts(row).Contains(amount))
            return false;
        return row.GetComponentsInChildren<CustomButton>().Length == (Host ? numeric ? 2 : 1 : 0);
    }
    private static bool SkillSteps(params (string Label, int Value, int Scale)[] expected) =>
        Rows.Count(r => r.name == (Host ? "Step" : "Value")) == expected.Length &&
        !Rows.Any(r => r.name is "Toggle" or "Feature" or "FeatureValue") &&
        expected.All(s => Value(Catalog[s.Label].Chinese, s.Scale == 1 ? s.Value.ToString(CultureInfo.InvariantCulture) :
            ((decimal)s.Value / s.Scale).ToString("0.0", CultureInfo.InvariantCulture), true));

    private static string ToggleText(bool on) => ChineseMenu ? on ? "开启" : "关闭" : on ? "On" : "Off";
    private static string FeatureKind => Host ? "Feature" : "FeatureValue";
    private static bool FeatureControls(Transform row)
    {
        var details = row.Find("Details");
        var toggle = row.Find("Switch");
        var buttons = row.GetComponentsInChildren<CustomButton>(true);
        if (!details || !details.gameObject.activeInHierarchy || !details.GetComponent<CustomButton>() ||
            Texts(details).Length != 1 || Texts(row).Length != 2)
            return false;
        if (details is not RectTransform left || row.Find(Host ? "Switch" : "Label") is not RectTransform right ||
            left.rect.width <= 0 || right.rect.width <= 0 ||
            left.anchoredPosition.x + left.rect.xMax >= right.anchoredPosition.x + right.rect.xMin)
            return false;
        if (Host)
            return toggle && toggle.gameObject.activeInHierarchy && toggle.GetComponent<CustomButton>() &&
                Texts(toggle).Length == 1 && buttons.Length == 2;
        var label = row.Find("Label")?.GetComponent<TextMeshProUGUI>();
        return !toggle && buttons.Length == 1 && Visible(label) && !label.raycastTarget;
    }
    private static bool Feature(string title, bool enabled)
    {
        var row = FindRow(FeatureKind, title);
        return row && FeatureControls(row) && Texts(row.Find("Details")).Single() == Displayed(title) &&
            Texts(row.Find(Host ? "Switch" : "Label")).Single() == ToggleText(enabled);
    }
    // NativePanel reuses existing children. Sibling indices do not follow their visible order.
    private static IEnumerable<Transform> VisibleRows => Rows.OrderByDescending(row => ((RectTransform)row).anchoredPosition.y);
    private static void Dump(string stage)
    {
        string text = string.Join(" | ", VisibleRows.Select(r => r.name + "=" + string.Join("/", Texts(r))));
        Log($"view={stage} active=[{text.Replace('\r', ' ').Replace('\n', ' ')}]");
    }
    private static void CheckRolePageBounds()
    {
        UnityEngine.Canvas.ForceUpdateCanvases();
        var body = (RectTransform)Body;
        var screen = (RectTransform)body.parent.parent;
        var corners = new Vector3[4];
        body.GetWorldCorners(corners);
        var area = screen.rect;
        bool Fits(Vector3 world)
        {
            var local = screen.InverseTransformPoint(world);
            return local.x >= area.xMin - .5f && local.x <= area.xMax + .5f &&
                local.y >= area.yMin - .5f && local.y <= area.yMax + .5f;
        }
        // The host has one extra row for Reset this page. Ignore the paper background on both peers.
        int count = Rows.Count(r => r.name != "Edge");
        Require(count == (Host ? 16 : 15) && corners.All(Fits) &&
            body.GetComponentsInChildren<TextMeshProUGUI>().All(label => Visible(label) && !label.isTextTruncated),
            $"role page rows={count} readable and inside screen");
    }

    private static void NavigationOnly(bool values)
    {
        if (Host)
            return;
        if (EnglishRules && Rows.SelectMany(Texts).Any(HasChinese))
            throw new InvalidOperationException("untranslated guest row in " + _stage);
        var buttons = Body.GetComponentsInChildren<CustomButton>();
        bool valid = ReadOnly && !Rows.Any(row => row.name is "Toggle" or "Step" or "Feature" or "Choice") &&
            (!values || Rows.Any(row => row.name is "Value" or "FeatureValue" or "ChoiceValue")) &&
            Rows.Where(row => row.name is "Value" or "ChoiceValue").All(row =>
                Texts(row).Length == 2 && row.GetComponentsInChildren<CustomButton>(true).Length == 0) &&
            Rows.Where(row => row.name == "FeatureValue").All(FeatureControls) &&
            buttons.Length > 0 && buttons.All(b => ((b.name == "Control" && b.transform.parent.name == "Button") ||
                (b.name == "Details" && b.transform.parent.name == "FeatureValue")) &&
                !Texts(b.transform).Any(t => t == "恢复本页默认" || t == "Reset this page" || t == "+" || t == "-"));
        if (!valid)
            throw new InvalidOperationException("guest has editable controls");
    }
    private static void Click(Transform row, bool expectEnabled = true)
    {
        if (!row)
            throw new InvalidOperationException("missing active row");
        var button = row.GetComponentsInChildren<CustomButton>().Single();
        if (button.ButtonEnabled != expectEnabled || !button.isActiveAndEnabled || !button.interactable || Busy)
            throw new InvalidOperationException("unexpected button state " + string.Join("/", Texts(row)));
        var evt = new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left };
        button.OnPointerEnter(evt);
        button.OnPointerDown(evt);
        button.OnPointerUp(evt);
        button.OnPointerExit(evt);
    }
    private static string Status => LobbyText("status");
    private static string BackTitle(string parent) => parent == null
        ? ChineseMenu ? "返回房间规则" : "Back to room rules"
        : ChineseMenu ? "返回" + parent : "Back to " + Displayed(parent);
    private static bool Page(string title, string parent = null) =>
        FindRow("Title", title) && FindRow("Button", BackTitle(parent));
    private static bool Home()
    {
        if (!FindRow("Button", Status) || !FindRow("Button", "房间与救援") || !FindRow("Button", RulesTitle) ||
            (_maps && !FindRow("Button", MapsTitle)))
            return false;
        int buttons = _maps ? 4 : 3;
        var rows = VisibleRows.Where(row => row.name != "Edge").ToArray();
        return rows.Length == buttons + (_missing ? 1 : 0) &&
            Body.GetComponentsInChildren<CustomButton>().Length == buttons &&
            rows[0] == FindRow("Button", Status) &&
            (!_missing || rows[1] == FindRow("Note", LobbyText("missing") + " 1"));
    }
    private static bool Rats() => RatPage(false);
    private static bool RatPage(bool wisp, bool tarot = true) => Page("老鼠职业", RulesTitle) &&
        Rows.Count(r => r.name == FeatureKind) == RatJobs.Length && RatJobs.All(job =>
            Feature(job.Title, job.Key switch { "Wisp" => wisp, "Tarot" => tarot, _ => job.Key != "Magician" }));
    private static bool Chefs(bool cloak, bool gambler = true) => Page("厨师流派", RulesTitle) &&
        Rows.Count(r => r.name == FeatureKind) == ChefStyles.Length &&
        ChefStyles.All(style => Feature(style.Title, style.Key == "Gambler" ? gambler : StyleEnabled(style.Key, cloak)));
    private static Func<bool> Open(string page, Func<bool> visible)
    {
        Click(FindRow("Button", page));
        return Until("navigation " + page, visible);
    }
    private static Func<bool> OpenDetails(string title, string parent, Func<bool> content)
    {
        var row = FindRow(FeatureKind, title);
        if (!row || !FeatureControls(row))
            throw new InvalidOperationException("invalid split controls " + title);
        Click(row.Find("Details"));
        return Until("details " + title, () => Page(title, parent) && content());
    }
    private static Func<bool> Back(string parent = null, Func<bool> arrived = null) =>
        Open(BackTitle(parent), arrived ?? Home);
    // The roster is local API UI. Missing plugins only affect the guest's room-rule translations.
    private static string LobbyText(string key, params object[] values)
    {
        var label = Catalog["api:lobby." + key];
        return string.Format(CultureInfo.InvariantCulture, Host ? label.Chinese : label.English, values);
    }

    private static string ModuleCaption(string id, bool details = false)
    {
        const string prefix = "ratlab.";
        if (!id.StartsWith(prefix, StringComparison.Ordinal))
            return id;
        string key = id.Substring(prefix.Length);
        if (!Catalog.TryGetValue("api:lobby.mod-" + key, out var label))
            return id;
        string name = Host ? label.Chinese : label.English;
        return details ? $"{name} ({key})" : name;
    }

    private static bool HasRoster()
    {
        string self = " · " + LobbyText("you");
        string peer = _missing ? LobbyText("missing") + " " + ModuleCaption("ratlab.advanced") : LobbyText("match");
        var notes = VisibleRows.Where(row => row.name == "Note").SelectMany(Texts).ToArray();
        if (notes.Length != (_missing ? 7 : 6) || (_missing && notes[1] != LobbyText("missing") + " 1 (one)"))
            return false;
        // Returning from module details repaints the body one frame before the back button.
        return FindRow("Button", Host ? "返回房间规则" : "Back to room rules") &&
            FindRow("Button", LobbyText("modules")) && ReadableNote(LobbyText("header", 2, 2)) &&
            ReadableNote(LobbyText("version", ProbeBuild.Version)) && ReadableNote(LobbyText("your-version", ProbeBuild.Version)) &&
            ReadableNote("host · " + LobbyText("host") + (Host ? self : "") + "    " + LobbyText("match")) &&
            ReadableNote("one" + (Host ? "" : self) + "    " + peer);
    }

    // Run the loaded API's classifier against copies of the reports. Never edit the live membership or the wire.
    private static void CheckIssueSummaries()
    {
        var panel = Chainloader.PluginInfos["ratlab.api"].Instance;
        var collect = AccessTools.Method(_panel, "CollectIssues");
        var format = AccessTools.Method(collect.ReturnType, "Format");
        var original = Reports.ToDictionary(item => item.Key, item => item.Value);
        ulong guest = original.Keys.Single(id => id != Unity.Netcode.NetworkManager.ServerClientId);
        string host = original[Unity.Netcode.NetworkManager.ServerClientId];
        string partial = string.Join("|", host.Split('|').Where(item => !item.StartsWith("ratlab.advanced=", StringComparison.Ordinal)));
        string Old(string report) => report.Replace("ratlab.api=" + ProbeBuild.Version, "ratlab.api=0.0.1");
        void Sample(string kind, string peer, params string[] reasons)
        {
            var sample = new Dictionary<ulong, string>(original);
            if (peer == null)
                sample.Remove(guest);
            else
                sample[guest] = peer;
            object result = collect.Invoke(panel, new object[] { host, sample });
            string Render(bool names) => (string)format.Invoke(result, new object[] { names }) ?? "-";
            string ExpectedIssues(bool names) => reasons.Length == 0 ? "-" :
                string.Join(" · ", reasons.Select(key => LobbyText(key) + (names ? " 1 (one)" : " 1")));
            string root = Render(false), roster = Render(true);
            Require(root == ExpectedIssues(false) && roster == ExpectedIssues(true), "classified report " + kind);
            Log($"classification case={kind} root=[{root}] roster=[{roster}]");
        }
        Sample("match", host);
        Sample("absent", null, "unknown");
        Sample("missing", partial, "missing");
        Sample("mismatch", Old(host), "mismatch");
        Sample("both", Old(partial), "missing", "mismatch");
        Require(Reports.Count == original.Count && original.All(item => Reports[item.Key] == item.Value) && HasRoster(),
            "classification kept the live reports and roster");
    }

    private static bool Details(bool host)
    {
        string title = LobbyText("single", host ? 1 : 2, 2, host ? "host" : "one");
        if (!FindRow("Title", title) || !FindRow("Button", LobbyText(host ? "next" : "previous")))
            return false;
        var notes = VisibleRows.Where(r => r.name == "Note").SelectMany(Texts);
        string Line(string module)
        {
            bool absent = _missing && !host && module is "advanced" or "qol";
            string value = absent ? LobbyText("missing") : ProbeBuild.Version;
            return ModuleCaption("ratlab." + module, details: true) + "    " + value;
        }
        var expected = (_maps ? MapModules : CoreModules).Select(Line).ToArray();
        return notes.SequenceEqual(expected) && expected.All(ReadableNote);
    }

    private static IEnumerable<Func<bool>> ExerciseView()
    {
        yield return Until("home data", Home);
        if (!Host)
        {
            Require(GuestMenuIsolated(), "original pause controls hidden");
            string snapshot = Snapshot;
            Click(Body.parent.Find("Control"));
            yield return Until("guest collapses room rules", () => !Busy && Canvas.CurrentScreen is PauseScreen pause &&
                ReadOnly && Body && !Body.gameObject.activeInHierarchy && !Body.parent.Find("Close").gameObject.activeInHierarchy &&
                pause.StartGameButton.gameObject.activeInHierarchy && Body.parent.Find("Control").gameObject.activeInHierarchy);
            Require(_writes == 0 && Snapshot == snapshot, "guest collapse restores original pause controls");
            Click(Body.parent.Find("Control"));
            yield return Until("guest expands room rules", () => GuestMenuIsolated() && Home());
            Require(_writes == 0 && Snapshot == snapshot && ConfigDefaults(), "guest expanded read-only rules unchanged");
        }
        var tab = Body.parent.Find("Control/Label").GetComponent<TextMeshProUGUI>();
        Require(Visible(tab) && (Host || tab.text.Contains("read-only")), "tab identifies access");
        Require(Home(), _maps ? "four top level buttons only" : "three top level buttons only");
        NavigationOnly(false);
        Dump("home");
        Picture("home");
        yield return Open(Status, HasRoster);
        NavigationOnly(false);
        Dump("roster");
        CheckIssueSummaries();
        Log($"roster host=match one={(_missing ? "missing" : "match")} names=host,one version={ProbeBuild.Version}");
        Picture("roster");
        yield return Open(LobbyText("modules"), () => Details(true));
        NavigationOnly(false);
        Dump("modules-host");
        Require(Details(true), "host module details");
        yield return Open(LobbyText("next"), () => Details(false));
        NavigationOnly(false);
        Dump("modules-one");
        Require(Details(false), "guest module details");
        Picture("modules");
        yield return Open(LobbyText("previous"), () => Details(true));
        yield return Open(LobbyText("back"), HasRoster);
        yield return Back();
        yield return Open("房间与救援", () => Page("房间与救援") && Value("总人数", "12", true) && FindRow("Note", "已连入 2 人") &&
            Value("逆风开笼", ToggleText(false)) && Value("数独开笼", ToggleText(false)));
        NavigationOnly(true);
        Require(!FindRow("Button", "老鼠职业"), "room capacity and rescue live in one page");
        Log($"labels language={(EnglishRules ? "en" : "zh")} source={(Host ? "host" : _missing ? "fallback" : "local")} readonly={ReadOnly}");
        Dump("room");
        Picture("room");
        yield return Back();
        yield return Open(RulesTitle, Combined);
        NavigationOnly(true);
        Require(Combined(), "independent role and task controls");
        Require(BalanceView(false), "fourteen balance values before switches on rules");
        Dump("rules");
        Picture("rules");
        yield return OpenDetails(RoleTitle, RulesTitle, RolesEnabled);
        NavigationOnly(true);
        Require(Value("全员职业", ToggleText(false)) && Value("技能鼠上限", "3", true) &&
            !Value("总人数", "12", true), "advanced enable and role settings");
        Require(FindRow("Note", Preview), "one rat role preview on versus");
        Require(!Rows.Any(BalanceRow), "no balance controls on role details");
        CheckRolePageBounds();
        Dump("advanced");
        Picture("advanced");
        Require(Value(Traps, ToggleText(false)), "traps on role page only");
        yield return Back(RulesTitle, Combined);
        yield return Open("老鼠职业", Rats);
        NavigationOnly(true);
        Require(Feature("魔术师", false), "rats magician off");
        Require(FindRow("Note", Preview), "one rat role preview on roles");
        Dump("rats");
        Picture("rats");
        foreach (var (job, key, seconds) in new[] { ("scout", "skill.scan-rest", "6"), ("medium", "skill.spirit-rest", "0") })
        {
            yield return OpenDetails(Catalog["roles:job." + job].Chinese, "老鼠职业", () =>
                Value(Catalog[key].Chinese, seconds, true) && NoteFromCatalog("job." + job));
            NavigationOnly(true);
            Dump(job);
            yield return Back("老鼠职业", Rats);
        }
        yield return OpenDetails("欺诈师", "老鼠职业", () => NoteFromCatalog("job.trickster") &&
            NoteFromCatalog("job.trickster.boost") && SkillSteps(("skill.decoy-cd", 30, 1),
                ("skill.decoy", 30, 10), ("skill.boost", 3, 1), ("skill.acceleration", 35, 1)));
        NavigationOnly(true);
        Dump("trickster");
        Picture("trickster");
        yield return Back("老鼠职业", Rats);
        yield return OpenDetails("傀儡师", "老鼠职业", () => NoteFromCatalog("job.puppeteer") &&
            SkillSteps(("skill.mask-cost", 5, 1), ("skill.mask-drain", 10, 10), ("skill.puppet-cd", 20, 1)));
        NavigationOnly(true);
        Dump("puppeteer");
        Picture("puppeteer");
        yield return Back("老鼠职业", Rats);
        yield return OpenDetails(Tarot, "老鼠职业", TarotPage);
        NavigationOnly(true);
        Require(_writes == 0 && ConfigDefaults(), "tarot details keep the preset");
        Dump("tarot");
        Picture("tarot");
        foreach (var wait in InspectChances())
            yield return wait;
        yield return Back("老鼠职业", Rats);
        yield return OpenDetails("魔术师", "老鼠职业", () => Value("换位冷却（秒）", "20", true) &&
            Value("换位消耗饱食度（%）", "15", true));
        NavigationOnly(true);
        Require(_writes == 0 && ConfigDefaults(), "disabled magician opens without enabling");
        yield return Back("老鼠职业", Rats);
        yield return OpenDetails(Wisp, "老鼠职业", () =>
            SkillSteps(("skill.wisp-opacity", 10, 1), ("skill.wisp-full", 15, 10)) &&
            NoteFromCatalog("job.wisp", 10, 1.5m) && NoteFromCatalog("job.wisp.note"));
        NavigationOnly(true);
        Require(_writes == 0 && ConfigDefaults(), "disabled wisp opens without enabling");
        Dump("wisp");
        Picture("wisp");
        yield return Back("老鼠职业", Rats);
        yield return OpenDetails("格斗家", "老鼠职业", () => FighterPage(10));
        NavigationOnly(true);
        Require(_writes == 0 && ConfigDefaults(), "fighter three settings and ten presses");
        Dump("fighter");
        Picture("fighter");
        yield return Back("老鼠职业", Rats);
        yield return Back(RulesTitle, Combined);
        yield return OpenDetails(TaskTitle, RulesTitle, () => TaskPage());
        foreach (var wait in CheckTaskDetails())
            yield return wait;
        yield return Back(RulesTitle, Combined);
        yield return OpenDetails(RoleTitle, RulesTitle, RolesEnabled);
        yield return Open("厨师通用", () => CommonPage(true));
        NavigationOnly(true);
        Require(!FindRow(FeatureKind, "隐行者"), "chef utilities separate from styles");
        Dump("common");
        bool Cooldowns() => Page("基础冷却", "厨师通用") && NoteFromCatalog("skill.chef-note") &&
            SkillSteps(("skill.chef-cd", 30, 1), ("skill.chef-mid-cd", 26, 1), ("skill.chef-large-cd", 22, 1));
        yield return Open("基础冷却", Cooldowns);
        NavigationOnly(true);
        Dump("cooldowns");
        if (EnglishRules)
            foreach (var wait in CheckLanguageSwitch("cooldowns", Cooldowns))
                yield return wait;
        yield return Back("厨师通用", () => CommonPage(true));
        yield return Back(RoleTitle, RolesEnabled);
        yield return Back(RulesTitle, Combined);
        yield return Open("厨师流派", () => Chefs(false));
        NavigationOnly(true);
        Require(Chefs(false), "eight chef styles and cloak off");
        Dump("chef");
        Picture("chef");
        bool EchoPage() => SkillSteps(("skill.warning", 5, 10), ("skill.listen-scan", 25, 10), ("skill.echo", 15, 10)) &&
            NoteFromCatalog("chef.listen", 2.5m) && FindRow("Button", "再次敲锅");
        yield return OpenDetails("循声者", "厨师流派", EchoPage);
        NavigationOnly(true);
        Dump("echo");
        yield return Open("再次敲锅", () => Page("再次敲锅", "循声者") &&
            SkillSteps(("skill.listen-follow", 6, 1), ("skill.listen-cast", 4, 10),
                ("skill.listen-root", 12, 10), ("skill.listen-extra-cd", 5, 1)) &&
            NoteFromCatalog("chef.listen-follow", 6));
        NavigationOnly(true);
        Dump("second-strike");
        yield return Back("循声者", () => Page("循声者", "厨师流派") && EchoPage());
        yield return Back("厨师流派", () => Chefs(false));
        yield return OpenDetails("牧羊人", "厨师流派", () =>
            SkillSteps(("skill.mole-swap", 30, 10), ("skill.mole-food", 10, 1), ("skill.mole-boost", 25, 1)) &&
            NoteFromCatalog("chef.shepherd", 3) && NoteFromCatalog("chef.mole-food", 10));
        NavigationOnly(true);
        Dump("shepherd");
        yield return Back("厨师流派", () => Chefs(false));
        yield return OpenDetails("枪手", "厨师流派", () => GunslingerPage(30));
        NavigationOnly(true);
        Require(_writes == 0 && ConfigDefaults(), "disabled gunslinger opens without enabling");
        Dump("gunslinger");
        Picture("gunslinger");
        yield return Back("厨师流派", () => Chefs(false));
        yield return OpenDetails("放逐者", "厨师流派", () =>
            SkillSteps(("skill.exile-time", 30, 1), ("skill.exile-cost", 20, 1)) &&
            NoteFromCatalog("chef.exile", 30) && NoteFromCatalog("chef.exile-return", 20));
        NavigationOnly(true);
        Require(_writes == 0 && ConfigDefaults(), "disabled exiler opens without enabling");
        Dump("exile");
        Picture("exile");
        yield return Back("厨师流派", () => Chefs(false));
        bool GamblePage() => GambleDetails(6, 30);
        yield return OpenDetails(Gambler, "厨师流派", GamblePage);
        NavigationOnly(true);
        Require(_writes == 0 && ConfigDefaults(), "gambler details keep the preset");
        Dump("gambler");
        Picture("gambler");
        if (EnglishRules)
            foreach (var wait in CheckLanguageSwitch("gambler", () => Page(Gambler, "厨师流派") && GamblePage()))
                yield return wait;
        yield return Back("厨师流派", () => Chefs(false));
        bool WardenDetails() => WardenPage(13);
        yield return OpenDetails("守望者", "厨师流派", WardenDetails);
        NavigationOnly(true);
        Require(FindRow(Host ? "Step" : "Value", "报警前等待（秒）") &&
            FindRow(Host ? "Step" : "Value", "折返读条（秒）"), "chef skills scarecrow 13");
        Dump("warden");
        Picture("warden");
        if (EnglishRules)
            foreach (var wait in CheckLanguageSwitch("warden", () => Page("守望者", "厨师流派") && WardenDetails()))
                yield return wait;
        yield return Gate("checked-language");
        yield return Back("厨师流派", () => Chefs(false));
        yield return OpenDetails("隐行者", "厨师流派", () =>
            SkillSteps(("skill.cloak-cd", 8, 1), ("skill.cloak-enter", 15, 10), ("skill.cloak-exit", 15, 10),
                ("skill.cloak-slow", 65, 1), ("skill.cloak-speed", 30, 1)) &&
            NoteFromCatalog("chef.cloak", 8, 1.5m, 1.5m) && NoteFromCatalog("chef.cloak-move", 1, 50));
        NavigationOnly(true);
        Require(_writes == 0 && ConfigDefaults() && HasRules(false), "left details never toggle or write");
        Dump("phantom");
        Picture("phantom");
        yield return Back("厨师流派", () => Chefs(false));
        Require(_writes == 0 && ConfigDefaults(), "nested back returns to each parent");
        if (!Host)
            Require(Feature("隐行者", false) && !FindRow(FeatureKind, "隐行者").Find("Switch"),
                "guest has details button and noninteractive value");
        foreach (bool on in new[] { true, false })
        {
            string edge = on ? "on" : "restored";
            yield return Delay(.75f);
            yield return Gate("arm-" + edge);
            if (Host)
            {
                var button = FindRow("Feature", "隐行者").Find("Switch");
                long tick = Stopwatch.GetTimestamp();
                Click(button);
                Put("tick-" + edge, tick.ToString(CultureInfo.InvariantCulture));
            }
            yield return Until("refresh " + edge, () => Chefs(on) && HasRules(on), 5);
            if (!Host)
            {
                long received = Stopwatch.GetTimestamp();
                yield return Until("timestamp " + edge, () => Has("host-tick-" + edge));
                long changed = long.Parse(PeerData("tick-" + edge), CultureInfo.InvariantCulture);
                double ms = (received - changed) * 1000d / Stopwatch.Frequency;
                Log($"sync={edge} elapsedMs={(long)Math.Ceiling(ms)}");
                Require(ms >= 0 && ms <= 500, "live refresh within 500ms " + edge);
                NavigationOnly(true);
            }
            else
                Require(Setting<bool>("advanced", "Chef", "Cloak") == on && _writes == (on ? 1 : 2),
                    "right switch changes only cloak " + edge);
            Require(Chefs(on), "chef cloak " + edge);
            yield return Gate("sync-" + edge, RecordSnapshot(edge));
            Require(PeerData("sync-" + edge) == Digest(Snapshot), "snapshot agreed " + edge);
        }
        if (!Host)
            Require(ReadOnly && _writes == 0 && ConfigDefaults(), "guest controls navigation only");
        else
            Require(_writes == 2 && Changed.All(key => key == "ratlab.advanced/Chef/Cloak"), "only cloak changed twice");
        yield return Back(RulesTitle, Combined);
        foreach (var wait in ExerciseFighter())
            yield return wait;
        foreach (var wait in ExerciseSwitches())
            yield return wait;
        foreach (var wait in ExerciseModes())
            yield return wait;
        foreach (var wait in ExerciseBalance())
            yield return wait;
        foreach (var wait in ExerciseChances())
            yield return wait;
        yield return Back();
    }

    private static void Picture(string stage)
    {
        if (!_pictures)
            return;
        // Off-screen HDRP request, like the practice-room probe. Restore camera and canvas in the same frame.
        var cam = GameCamera.instance.Cam;
        var ui = Canvas.MyCanvas;
        var mode = ui.renderMode;
        var previous = ui.worldCamera;
        float distance = ui.planeDistance;
        int layers = cam.cullingMask;
        var active = RenderTexture.active;
        var target = RenderTexture.GetTemporary(1024, 576, 24);
        var texture = new Texture2D(1024, 576, TextureFormat.RGBA32, false);
        try
        {
            ui.renderMode = RenderMode.ScreenSpaceCamera;
            ui.worldCamera = cam;
            ui.planeDistance = Mathf.Max(cam.fieldOfView < 65f ? .34f : .06f, cam.nearClipPlane + .04f);
            cam.cullingMask |= 1 << 5;
            UnityEngine.Canvas.ForceUpdateCanvases();
            RenderPipeline.SubmitRenderRequest(cam, new RenderPipeline.StandardRequest { destination = target });
            RenderTexture.active = target;
            texture.ReadPixels(new Rect(0, 0, texture.width, texture.height), 0, 0);
            byte[] jpeg = texture.EncodeToJPG(86);
            File.WriteAllBytes(Marker(Role + "-" + stage + ".jpg"), jpeg);
            Log($"preview={stage} bytes={jpeg.Length}");
        }
        finally
        {
            cam.cullingMask = layers;
            ui.renderMode = mode;
            ui.worldCamera = previous;
            ui.planeDistance = distance;
            RenderTexture.active = active;
            RenderTexture.ReleaseTemporary(target);
            Object.Destroy(texture);
            UnityEngine.Canvas.ForceUpdateCanvases();
        }
    }
}
