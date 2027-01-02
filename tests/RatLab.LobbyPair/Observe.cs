using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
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
using UnityEngine.UI;
using Object = UnityEngine.Object;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    // Board.Rows.cs uses Unicode minus U+2212 on Step buttons.
    private const string MinusCaption = "\u2212";

    private static Type _sync, _panel;
    private static int _writes;
    private static string _baseline;
    private static readonly List<string> Changed = new();
    private static readonly string[] CoreModules = { "advanced", "api", "config", "qol" };
    private static readonly string[] MapModules = { "advanced", "api", "config", "qol", "rooms" };
    private static readonly (string Key, string Name, string Title)[] RatJobs =
    {
        ("Trickster", "trickster", "欺诈师"),
        ("Fighter", "fighter", "格斗家"),
        ("Puppeteer", "puppeteer", "傀儡师"),
        ("Scout", "scout", "侦察员"),
        ("Glider", "glider", "飞鼠"),
        ("Wildcard", "wildcard", "百变鼠"),
        ("Wisp", "wisp", Wisp),
        ("Medium", "medium", "通灵师"),
        ("Shaman", "shaman", "萨满"),
        ("Magician", "magician", "魔术师"),
        ("Tarot", "tarot", Tarot)
    };
    private static readonly (string Key, string Name, string Title)[] ChefStyles =
    {
        ("Listen", "listen", "循声者"),
        ("Scarecrow", "scarecrow", "守望者"),
        ("Cloak", "cloak", "隐行者"),
        ("Shepherd", "shepherd", "牧羊人"),
        ("Hunter", "hunter", "追猎者"),
        ("Gunslinger", "gunslinger", "枪手"),
        ("Exile", "exile", "放逐者"),
        ("Gambler", "gambler", Gambler)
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
        var normalize = AccessTools.Method(route, "NormalizeRoom");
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
                Accepts(room + 1, code) && Accepts(12, code) && Accepts(8, code) == (room == 7),
                $"manual room {room} code {code} layout {expected}");
        }
        bool Draws(int room, int expected, params (int Count, int Draw)[] picks)
        {
            int calls = 0;
            bool validRange = true;
            int Pick(int min, int max)
            {
                if (calls >= picks.Length)
                {
                    validRange = false;
                    return min;
                }
                var (count, draw) = picks[calls++];
                validRange &= min == 0 && max == count;
                return draw;
            }
            var code = (byte)choose.Invoke(null, new object[] { room, false, (Func<int, int, int>)Pick, (byte)0 });
            return validRange && calls == picks.Length && code == expected;
        }
        // Drawing manual index 1 (room 7) needs a second draw. The other five stop at the first.
        foreach (var (draw, code) in new[] { (0, 26), (2, 27), (3, 29), (4, 30), (5, 32) })
            Require(Draws(11, code, (6, draw)), $"random overhaul draw {draw} code {code}");

        // Both entry points keep the original room, wire code and scene layout for every variant.
        var furniture = new[]
        {
            (7, 17, 1), (8, 18, 2), (9, 19, 3), (10, 20, 4), (12, 21, 8), (13, 22, 9),
            (14, 23, 11), (15, 24, 12), (16, 25, 13), (22, 31, 16)
        };
        for (int draw = 0; draw < furniture.Length; draw++)
        {
            var (room, code, expected) = furniture[draw];
            Require(Draws(7, code, (furniture.Length, draw)) &&
                Draws(11, code, (6, 1), (furniture.Length, draw)) &&
                (byte)encode.Invoke(null, new object[] { room, false }) == code &&
                (int)decode.Invoke(null, new object[] { code }) == room &&
                (int)normalize.Invoke(null, new object[] { room }) == 7 &&
                (int)layout.Invoke(null, new object[] { code }) == expected && Accepts(8, code) && Accepts(12, code),
                $"shuffled furniture draw {draw} code {code} layout {expected}");
        }
    }

    private static void CheckChannel(string plugin, string type, string expected)
    {
        var sync = Chainloader.PluginInfos[plugin].Instance.GetType().Assembly.GetType(type, true);
        Require((string)AccessTools.Field(sync, "Channel").GetRawConstantValue() == expected, "channel " + expected);
    }

    // Dynamic role-API helpers: handle both ported roles (17/20 today) and remaining unported roles
    // (Puppeteer, Medium, Gunslinger) seamlessly as those three migrate onto RatLab.API.Roles.
    private static IEnumerable<object> RegisteredRoles()
    {
        if (_panel == null)
            return Enumerable.Empty<object>();
        var roles = _panel.Assembly.GetType("RatLab.API.Roles", true);
        var list = (System.Collections.IEnumerable)AccessTools.Property(roles, "All").GetValue(null);
        return list.Cast<object>();
    }

    private static object RoleInfoRef(string name) => RegisteredRoles().FirstOrDefault(role =>
        (string)AccessTools.Field(role.GetType(), "Guid").GetValue(role) == "ratlab.advanced" &&
        (string)AccessTools.Field(role.GetType(), "Name").GetValue(role) == name);

    // On the missing-plugin guest, ratlab.advanced is absent so Roles.All is empty; infer from the host snapshot.
    private static bool IsRolePorted(string name) => (Host || !_missing)
        ? RoleInfoRef(name) != null
        : !string.IsNullOrEmpty(Snapshot) &&
          (Snapshot.Contains($"F\t{RatsPath}/{name}\t", StringComparison.Ordinal) ||
           Snapshot.Contains($"F\t{ChefsPath}/{name}\t", StringComparison.Ordinal));

    private static string RolePath(string name, bool rat) =>
        (rat ? RatsPath : ChefsPath) + "/" + (IsRolePorted(name) ? name : (rat ? "job." : "style.") + name);

    private static string RoleTitle(string name, bool rat)
    {
        EnsureCatalog();
        string key = IsRolePorted(name) && Catalog.ContainsKey($"{name}:{name}")
            ? $"{name}:{name}"
            : $"roles:{(rat ? "job." : "style.")}{name}";
        return Catalog[key].Chinese;
    }

    private static string RoleStepLabel(string roleName, string portedKey, string legacyKey)
    {
        EnsureCatalog();
        if (IsRolePorted(roleName) && Catalog.TryGetValue($"{roleName}:{roleName}.{portedKey}", out var ported))
            return ported.Chinese;
        string full = legacyKey.Contains('.') ? legacyKey : "skill." + legacyKey;
        return Catalog[full].Chinese;
    }

    private static T RoleSetting<T>(string roleName, string portedKey, string legacySection, string legacyKey) =>
        IsRolePorted(roleName)
            ? Setting<T>("advanced", roleName, portedKey)
            : Setting<T>("advanced", legacySection, legacyKey);

    private static bool RoleSwitch(string roleName, bool rat)
    {
        string legacyKey = rat
            ? RatJobs.Single(j => j.Name == roleName).Key
            : ChefStyles.Single(s => s.Name == roleName).Key;
        return RoleSetting<bool>(roleName, "Enabled", rat ? "Rats" : "Chef", legacyKey);
    }

    private static string RoleConfigWriteKey(string roleName, string portedKey, string legacySection, string legacyKey) =>
        "ratlab.advanced/" + (IsRolePorted(roleName) ? $"{roleName}/{portedKey}" : $"{legacySection}/{legacyKey}");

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
        if (Encoding.UTF8.GetByteCount(rules) > 32 * 1024)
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
        // Wait for the capture following both reports. rats.draw,1,0 appears only with 2 connected clients
        // and uses compact encoding only after both peers report ratlab.api and ratlab.advanced.
        string preview = CompactNotes("ratlab.advanced") ? "" : Preview;
        if (!Snapshot.Contains($"D\t{preview}\t@rats.draw,1,0\n", StringComparison.Ordinal))
            return false;
        var lines = SnapshotRows;
        return lines[0] == "P\t\t" &&
            lines.Contains("P\tratlab.qol\t房间与救援") &&
            lines.Contains("P\tratlab.qol/match\t本局\tt=match") &&
            lines.Contains("N\t总人数\t12\t1\td=16") &&
            lines.Contains("P\tratlab.advanced\t" + RulesTitle) &&
            SplitSnapshot(lines, true, true) &&
            lines.Count(s => s.StartsWith("F\t" + RatsPath + "/", StringComparison.Ordinal)) == RatJobs.Length &&
            RatJobs.All(job => lines.Contains($"F\t{RolePath(job.Name, true)}\t{job.Title}\t" +
                (job.Key is "Magician" or "Wisp" ? "0" : "1") + "\td=1")) &&
            lines.Contains($"B\t{Traps}\t0\td=1") &&
            lines.Contains($"B\t{PoisonTrapsTitle}\t1\td=1") &&
            lines.Contains($"N\t{PoisonSecondsTitle}\t45\t1\td=45") &&
            lines.Contains($"B\t{Poison}\t0\td=1") &&
            lines.Contains($"B\t{FastPoison}\t0\td=1") &&
            lines.Contains($"B\t{CageTiming}\t1\td=1") &&
            lines.Contains($"B\t{CageHunger}\t1\td=1") &&
            lines.Contains($"B\t{MoveCage}\t1\td=1") &&
            lines.Contains($"B\t{TaskKickTitle}\t1\td=1") &&
            lines.Contains("B\t全员职业\t1\td=1") &&
            lines.Contains($"B\t{Phone}\t1\td=1") &&
            lines.Contains($"B\t{Ovens}\t1\td=1") &&
            lines.Contains($"B\t{Toilets}\t1\td=1") &&
            lines.Contains($"B\t{Heist}\t1\td=1") &&
            lines.Contains($"B\t{Paper}\t1\td=1") &&
            lines.Contains($"B\t{Relight}\t1\td=1") &&
            lines.Contains($"B\t{Flour}\t1\td=1") && lines.Contains($"B\t{Napkins}\t1\td=1") &&
            lines.Count(s => s.StartsWith("F\t" + ChefsPath + "/", StringComparison.Ordinal)) == ChefStyles.Length &&
            ChefStyles.All(style => lines.Contains($"F\t{RolePath(style.Name, false)}\t{style.Title}\t" +
                (StyleEnabled(style.Key, cloak) ? "1" : "0") + "\td=1")) &&
            lines.Count(s => s.StartsWith("N\t", StringComparison.Ordinal)) == 83 && OddsSnapshot(-1, -1) &&
            lines.Contains($"N\t{EscapeTitle}\t10\t1\td=8") &&
            lines.Contains("N\t机器厨师时长（秒）\t13\t1\td=15") &&
            lines.Contains("F\t" + TasksTabPath + "/host.goals\t随机任务点\t1\td=1") &&
            lines.Contains("F\t" + TasksTabPath + "/host.expanded-goals\t扩展任务池\t1\td=1") &&
            (!_maps || (lines.Contains("P\tratlab.rooms\t" + MapsTitle) &&
                lines.Contains("P\tratlab.rooms/maps\t地图\tt=maps") &&
                lines.Contains("C\t餐厅布局\t保持原图") &&
                lines.Contains("C\t桌间隔断\t不加隔断")));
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
            Setting<bool>("advanced", "Match", "FillRoles") == Host &&
            Setting<bool>("advanced", "Match", "GoalOvens") == Host &&
            Setting<bool>("advanced", "Match", "GoalToilets") == Host &&
            Setting<bool>("advanced", "Match", "GoalHeist") == Host &&
            Setting<bool>("advanced", "Match", "GoalPaper") == Host &&
            Setting<bool>("advanced", "Match", "GoalRelight") == Host &&
            Setting<bool>("advanced", "Match", "GoalFlour") == Host &&
            Setting<bool>("advanced", "Match", "GoalNapkins") == Host &&
            Setting<bool>("advanced", "Match", "Traps") != Host &&
            Setting<bool>("advanced", "Match", "PoisonTraps") == Host &&
            Setting<int>("advanced", "Match", "PoisonSeconds") == (Host ? 45 : 30) &&
            Setting<bool>("advanced", "Match", "PoisonAlarm") != Host &&
            Setting<bool>("advanced", "Match", "FastPoison") != Host &&
            Setting<bool>("advanced", "Match", "CageHunger") == Host &&
            Setting<bool>("advanced", "Match", "MoveEmptyCage") == Host &&
            Setting<bool>("advanced", "Chef", "TaskKick") == Host &&
            RoleSwitch("wisp", true) != Host &&
            RoleSwitch("tarot", true) == Host &&
            RoleSwitch("magician", true) != Host &&
            RoleSwitch("gambler", false) == Host &&
            RoleSwitch("cloak", false) != Host &&
            RoleSwitch("gunslinger", false) != Host &&
            RoleSwitch("exile", false) != Host &&
            RoleSetting<int>("scarecrow", "duration", "Skills", "Scarecrow") == (Host ? 13 : 6) &&
            Setting<int>("advanced", "shepherd", "report-cd") == (Host ? 45 : 23) &&
            RoleSetting<int>("fighter", "escape", "Skills", "FighterTugs") == (Host ? 10 : 6) &&
            RoleSetting<int>("gunslinger", "stun", "Skills", "DuelStunTenths") == (Host ? 30 : 15) &&
            RoleSetting<int>("gunslinger", "recall-cooldown", "Skills", "GunRecallCd") == (Host ? 90 : 30) &&
            RoleSetting<int>("scout", "rest", "Skills", "ScoutRest") == (Host ? 6 : 12) &&
            RoleSetting<int>("medium", "rest", "Skills", "SpiritRest") == (Host ? 0 : 10) &&
            RoleSetting<int>("tarot", "cooldown", "Skills", "TarotCooldown") == (Host ? 30 : 45) &&
            RoleSetting<int>("gambler", "range", "Skills", "GambleRange") == (Host ? 6 : 9) &&
            RoleSetting<int>("gambler", "time", "Skills", "GambleSeconds") == (Host ? 6 : 7) &&
            RoleSetting<int>("gambler", "cooldown", "Skills", "GambleCooldown") == (Host ? 30 : 75) &&
            TarotConfig(-1, -1) &&
            Setting<int>("qol", "Room", "Players") == (Host ? 12 : 9) &&
            (!_maps || MapConfig(Host ? 0 : 1, Host ? 0 : 2, Host ? 0 : 3));

    private static void GuardConfig()
    {
        var keys = Chainloader.PluginInfos.Where(p => p.Key.StartsWith("ratlab.", StringComparison.Ordinal))
            .SelectMany(p => p.Value.Instance.Config.Keys.Select(k => (Plugin: p.Key, k.Section, k.Key))).ToArray();
        bool installed = Host || !_missing;
        var advanced = keys.Where(k => k.Plugin == "ratlab.advanced").ToArray();
        int skills = advanced.Count(k => k.Section == "Skills");
        int roleNumbers = 0, ratCount = 0, styleCount = 0;
        if (installed)
        {
            var registered = RegisteredRoles().Where(r => !(bool)AccessTools.Field(r.GetType(), "Recruited").GetValue(r)).ToArray();
            foreach (var role in registered)
            {
                var side = AccessTools.Field(role.GetType(), "Side").GetValue(role).ToString();
                if (side == "Rats")
                    ratCount++;
                else
                    styleCount++;
                var numbers = (System.Collections.ICollection)AccessTools.Field(role.GetType(), "Numbers").GetValue(role);
                roleNumbers += numbers.Count;
            }
            ratCount += advanced.Count(k => k.Section == "Rats");
            styleCount += advanced.Count(k => k.Section == "Chef" && k.Key is not ("QuickCarry" or "TaskKick"));
        }
        int numericTotal = skills + roleNumbers;
        int hostOnly = advanced.Count(k => k.Section == "Match" && k.Key == "PoisonSeconds");
        Require(advanced.Length == (installed ? 128 : 0) && keys.Count(k => k.Plugin == "ratlab.qol") == (installed ? 3 : 0) &&
            keys.Count(k => k.Plugin == "ratlab.rooms") == (_maps ? 3 : 0) && keys.Length == (_maps ? 134 : installed ? 131 : 0) &&
            numericTotal == (installed ? 66 : 0) && hostOnly == (installed ? 1 : 0) &&
            (!installed || (ratCount == RatJobs.Length && styleCount == ChefStyles.Length)),
            "exact configuration inventory");
        if (_maps)
            Require(!keys.Any(k => k.Plugin == "ratlab.rooms" && k.Key is "Layout" or "Drawing"),
                "retired map keys unbound");
        Log($"config keys={keys.Length} advanced={advanced.Length} numeric={numericTotal} hostOnly={hostOnly} " +
            $"rats={ratCount} styles={styleCount}");
        if (installed)
        {
            var config = Chainloader.PluginInfos["ratlab.advanced"].Instance.Config;
            Require(advanced.Count(k => k.Section == "Tarot") == 15 && OddsGroups.SelectMany(g => g.Cards).All(card =>
                config.TryGetEntry<int>("Tarot", card, out var value) && (int)value.DefaultValue == -1 &&
                value.Description.AcceptableValues is AcceptableValueRange<int> limit && limit.MinValue == -1 &&
                limit.MaxValue == 100), "fifteen tarot chances default auto and range -1 to 100");
            bool DefaultIs(string section, string key, bool expected) =>
                config.TryGetEntry<bool>(section, key, out var entry) && entry.DefaultValue is bool value && value == expected;
            bool RoleDefaultIs(string roleName, bool rat, string legacyKey, bool expected) =>
                IsRolePorted(roleName) ? DefaultIs(roleName, "Enabled", expected) : DefaultIs(rat ? "Rats" : "Chef", legacyKey, expected);
            void CheckIntRange(string section, string key, int initial, int min, int max, string label) =>
                Require(config.TryGetEntry<int>(section, key, out var value) && (int)value.DefaultValue == initial &&
                    value.Description.AcceptableValues is AcceptableValueRange<int> limit && limit.MinValue == min &&
                    limit.MaxValue == max, $"{label} default {initial} and range {min} to {max}");
            void CheckRoleRange(string roleName, string portedKey, string legacyKey, int initial, int min, int max, string label)
            {
                if (IsRolePorted(roleName))
                    CheckIntRange(roleName, portedKey, initial, min, max, label);
                else
                    CheckIntRange("Skills", legacyKey, initial, min, max, label);
            }

            Require(RatJobs.All(job => RoleDefaultIs(job.Name, true, job.Key, true)) &&
                ChefStyles.All(style => RoleDefaultIs(style.Name, false, style.Key, true)) &&
                DefaultIs("Match", "PoisonAlarm", true) && DefaultIs("Match", "FillRoles", true),
                "eleven mouse jobs, eight chef styles, poison alarm and FillRoles default on");
            Require(DefaultIs("Match", "Enabled", true) && DefaultIs("Match", "Tasks", true), "both root switches default on");
            Require(DefaultIs("Match", "CageCheck", true), "cage timing defaults on");
            Require(!advanced.Any(k => k.Section == "Match" && k.Key == "ScaleRitualUses"), "ritual scaling not bound");
            Require(DefaultIs("Match", "Traps", true) && DefaultIs("Match", "PoisonTraps", true), "traps and poison traps default on");
            CheckIntRange("Match", "PoisonSeconds", 45, 20, 90, "PoisonSeconds");
            Require(DefaultIs("Match", "FastPoison", true), "quick poisoning defaults on");
            Require(DefaultIs("Match", "RandomPhone", true), "random phone number defaults on");
            Require(DefaultIs("Match", "CageHunger", true), "cage hunger defaults on");
            Require(DefaultIs("Match", "MoveEmptyCage", true), "move empty cage defaults on");
            Require(DefaultIs("Chef", "TaskKick", true), "chef task kick defaults on");
            Require(DefaultIs("Match", "ExpandedGoals", true) && DefaultIs("Match", "GoalOvens", true) &&
                DefaultIs("Match", "GoalFlour", true) && DefaultIs("Match", "GoalNapkins", true) &&
                DefaultIs("Match", "GoalToilets", true) && DefaultIs("Match", "GoalHeist", true) && DefaultIs("Match", "GoalPaper", true) &&
                DefaultIs("Match", "GoalRelight", true) && DefaultIs("Match", "GoalLock", true) &&
                !advanced.Any(k => k.Key is "GoalPriority" or "GoalDoors" or "GoalCandles" or "GoalPour" or "GoalSinks" or
                    "Puzzles" or "ShuffleCables" or "BottleWeight" or "SafeSum" or
                    "GoalLockSeconds" or "SkillSlots" or "ChefMidCd" or "ChefLargeCd" or
                    "Breath" or "BreathSeconds" or "BreathCd"), "seven goals and task lock default on and old settings unbound");

            var assembly = Chainloader.PluginInfos["ratlab.advanced"].Instance.GetType().Assembly;
            Type AdvancedType(string name) => assembly.GetType("RatLab.Advanced." + name, true);
            int Code(string type, string name) => Convert.ToInt32(Enum.Parse(AdvancedType(type), name));
            Log(Packet.Layout());
            Require(Code("TaskFeatures", "FastPoison") == 32 && Code("TaskFeatures", "PoisonTraps") == 64 &&
                Code("TaskFeatures", "TaskKick") == 128 && Code("TaskFeatures", "Paper") == 256 &&
                Code("TaskFeatures", "All") == 511,
                "quick poisoning flag 32, poison traps 64, task kick 128, paper 256, all features 511");
            Require(Code("TaskFeatures", "CageCheck") == 16 && Code("TaskFeatures", "Bottle") == 2 &&
                Code("TaskFeatures", "Phone") == 8, "cage timing flag 16");
            Require(Code("EffectKind", "SnarePrompt") == 24 && Code("EffectKind", "WardenEnd") == 25 &&
                Code("EffectKind", "WardenHold") == 26, "snare prompt 24, warden ends 25 and holds 26");
            var mediumRole = RoleInfoRef("medium");
            string mediumAllow = mediumRole != null
                ? AccessTools.Field(mediumRole.GetType(), "AllowWhile")?.GetValue(mediumRole)?.ToString() ?? ""
                : "";
            Require(AccessTools.Field(AdvancedType("Session"), "Afterlife") == null &&
                !Enum.IsDefined(AdvancedType("Message"), "Action") && Enum.IsDefined(AdvancedType("Message"), "Choice") &&
                mediumAllow.Contains("Ghost"), "medium uses role ghost press and choice retired action");
            Require(Code("EffectKind", "Bowl") == 23, "bowl effect 23");
            var wisp = Enum.Parse(AdvancedType("Job"), "Wisp");
            var duty = AccessTools.Method(assembly.GetType("RatLab.Advanced.JobDraw", true), "Duty");
            Require(Convert.ToInt32(wisp) == 13 && (string)duty.Invoke(null, new[] { wisp }) == "duty.ranger",
                "wisp is ranger 13");
            var tarot = Enum.Parse(AdvancedType("Job"), "Tarot");
            Require(Convert.ToInt32(tarot) == 14 && (string)duty.Invoke(null, new[] { tarot }) == "duty.support" &&
                Convert.ToInt32(Enum.Parse(AdvancedType("ChefStyle"), "Gambler")) == 8, "tarot is support 14 and gambler is style 8");

            CheckRoleRange("tarot", "cooldown", "TarotCooldown", 30, 10, 120, "TarotCooldown");
            CheckRoleRange("gambler", "range", "GambleRange", 6, 2, 12, "GambleRange");
            CheckRoleRange("gambler", "time", "GambleSeconds", 6, 2, 10, "GambleSeconds");
            CheckRoleRange("gambler", "cooldown", "GambleCooldown", 30, 15, 120, "GambleCooldown");
            CheckRoleRange("gunslinger", "stun", "DuelStunTenths", 15, 5, 100, "DuelStunTenths");
            CheckRoleRange("fighter", "escape", "FighterTugs", 8, 2, 30, "fighter");
            CheckRoleRange("scarecrow", "duration", "Scarecrow", 15, 1, 20, "Scarecrow");
            Log($"preset fighter={RoleSetting<int>("fighter", "escape", "Skills", "FighterTugs")} " +
                $"duelStun={RoleSetting<int>("gunslinger", "stun", "Skills", "DuelStunTenths")}");
            CheckRoleRange("gunslinger", "recall-cooldown", "GunRecallCd", 90, 30, 180, "gun recall");
            CheckRoleRange("shepherd", "swap", "MoleSwapTenths", 30, 10, 100, "MoleSwapTenths");
            CheckIntRange("shepherd", "report-cd", 45, 5, 120, "shepherd report-cd");
            CheckRoleRange("scout", "rest", "ScoutRest", 6, 0, 60, "ScoutRest");
            CheckRoleRange("medium", "rest", "SpiritRest", 0, 0, 60, "SpiritRest");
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
            int expected = RuleWrites + ExpectedBalanceWrites().Length + OddsWrites.Length + (_maps ? MapWrites : 0);
            Require(ConfigDefaults() && _writes == expected && Changed.Count == _writes,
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

    // ---- 6-tab board UI hierarchy (src/RatLab.Config/Board*.cs) ----
    private static Transform Sticker => Canvas && Canvas.CurrentScreen ? Canvas.CurrentScreen.transform.Find("RatLab") : null;
    private static Transform BoardScreen => Canvas && Canvas.CurrentScreen ? Canvas.CurrentScreen.transform.Find("RatLabBoard") : null;
    private static Transform Frame => BoardScreen && BoardScreen.gameObject.activeInHierarchy ? BoardScreen.Find("Frame") : null;
    private static Transform Sheet => Frame ? Frame.Find("Sheet") : null;
    private static Transform Body => Sheet ? Sheet.Find("Body") : null;
    private static Transform CloseButton => Sheet ? Sheet.Find("Close") : null;
    private static TextMeshProUGUI BrandLabel => Frame ? Frame.Find("Brand/Label")?.GetComponent<TextMeshProUGUI>() : null;
    private static Transform ListArea => Body ? Body.Find("List") : null;
    private static Transform PaneArea => Body ? Body.Find("Pane") : null;
    private static Transform PaperArea => Body ? Body.Find("Paper") : null;
    private static Transform PaneReset => PaneArea ? PaneArea.Find("Control") : null;
    private static TextMeshProUGUI PaneTitle => PaneArea ? PaneArea.Find("Label")?.GetComponent<TextMeshProUGUI>() : null;
    private static TextMeshProUGUI ListCountLabel => ListArea ? ListArea.Find("Label")?.GetComponent<TextMeshProUGUI>() : null;
    private static Transform Foot => Sheet ? Sheet.Find("Foot") : null;
    private static Transform FootReset => Foot ? Foot.Find("Control") : null;

    private static TextMeshProUGUI FootLabel(TextAlignmentOptions align) => Foot
        ? Foot.Cast<Transform>().Where(t => t.name == "Label" && t.gameObject.activeInHierarchy)
            .Select(t => t.GetComponent<TextMeshProUGUI>()).FirstOrDefault(l => l && l.alignment == align)
        : null;
    private static string FootLeftText => FootLabel(TextAlignmentOptions.Left)?.text ?? "";
    private static string FootRightText => FootLabel(TextAlignmentOptions.Right)?.text ?? "";

    private static Transform[] TabButtons => Frame
        ? Frame.Cast<Transform>().Where(t => t.name == "Control" && t.gameObject.activeInHierarchy)
            .OrderBy(t => ((RectTransform)t).anchoredPosition.x).ToArray()
        : Array.Empty<Transform>();

    // Selected tab in Board.Tabs has height TabHeight + TabLift + 14 = 90f; unselected has 74f.
    private static Transform ActiveTabButton => TabButtons.FirstOrDefault(t => ((RectTransform)t).sizeDelta.y > 80f);
    private static string ActiveTabTitle => ActiveTabButton ? Texts(ActiveTabButton).FirstOrDefault() ?? "" : "";
    private static string TabTitleText(string tabId) => LocalText("api:tab." + tabId);
    private static bool OnTab(string tabId) => Body && ActiveTabTitle == TabTitleText(tabId);

    private static Func<bool> OpenTab(string tabId, Func<bool> ready)
    {
        string caption = TabTitleText(tabId);
        var tab = TabButtons.SingleOrDefault(t => Texts(t).Contains(caption));
        if (!tab)
            throw new InvalidOperationException("missing tab " + caption);
        if (ActiveTabButton != tab)
            Click(tab);
        return Until("tab " + tabId, () => OnTab(tabId) && ready());
    }

    private static Transform[] ListItems => ListArea && ListArea.gameObject.activeInHierarchy &&
        ListArea.Find("Items/Rows") is { } rows
        ? rows.Cast<Transform>().Where(t => t.name == "Item" && t.gameObject.activeInHierarchy)
            .OrderByDescending(t => ((RectTransform)t).anchoredPosition.y).ToArray()
        : Array.Empty<Transform>();

    private static Transform ItemNameButton(Transform item) =>
        item.Cast<Transform>().FirstOrDefault(t => t.name == "Control" && !t.Find("Knob") && t.gameObject.activeInHierarchy);
    private static Transform ItemSwitch(Transform item) =>
        item.Cast<Transform>().FirstOrDefault(t => t.name == "Control" && t.Find("Knob") && t.gameObject.activeInHierarchy);
    private static string ItemTitle(Transform item) =>
        ItemNameButton(item) is { } name ? Texts(name).FirstOrDefault() ?? "" : "";
    private static string ItemAmount(Transform item) =>
        item.Cast<Transform>().Where(t => t.name == "Label" && t.gameObject.activeInHierarchy)
            .Select(t => t.GetComponent<TextMeshProUGUI>()).FirstOrDefault(Visible)?.text ?? "";

    private static Transform FindListItem(string title, bool raw = false)
    {
        string expected = raw ? title : Displayed(title);
        return ListItems.FirstOrDefault(item => ItemTitle(item) == expected);
    }

    private static bool OnListPane(string tabId, string title, bool raw = false) =>
        OnTab(tabId) && ListArea && ListArea.gameObject.activeInHierarchy &&
        PaneArea && PaneArea.gameObject.activeInHierarchy &&
        PaneTitle && Visible(PaneTitle) && PaneTitle.text == (raw ? title : Displayed(title));

    private static Func<bool> PickItem(string title, Func<bool> ready, bool raw = false)
    {
        var item = FindListItem(title, raw);
        if (!item)
            throw new InvalidOperationException("missing list item " + (raw ? title : Displayed(title)));
        if (PaneTitle?.text != (raw ? title : Displayed(title)))
            Click(ItemNameButton(item));
        return Until("pick " + title, ready);
    }

    private static Transform[] CardRows(string cardKey)
    {
        if (!PaperArea || !PaperArea.gameObject.activeInHierarchy)
            return Array.Empty<Transform>();
        var card = PaperArea.Find(cardKey);
        if (!card || !card.gameObject.activeInHierarchy || card.Find("Rows") is not { } rows)
            return Array.Empty<Transform>();
        return rows.Cast<Transform>().Where(t => t.gameObject.activeInHierarchy)
            .OrderByDescending(t => ((RectTransform)t).anchoredPosition.y).ToArray();
    }

    private static IEnumerable<Transform> VisibleRows
    {
        get
        {
            if (ListArea && ListArea.gameObject.activeInHierarchy && PaneArea && PaneArea.Find("Rows/Rows") is { } paneRows)
                return paneRows.Cast<Transform>().Where(t => t.gameObject.activeInHierarchy)
                    .OrderByDescending(t => ((RectTransform)t).anchoredPosition.y);
            if (PaperArea && PaperArea.gameObject.activeInHierarchy)
                return PaperArea.Cast<Transform>()
                    .Where(card => card.gameObject.activeInHierarchy && card.name != "changes")
                    .OrderBy(card => ((RectTransform)card).anchoredPosition.x)
                    .ThenByDescending(card => ((RectTransform)card).anchoredPosition.y)
                    .SelectMany(card => CardRows(card.name));
            return Enumerable.Empty<Transform>();
        }
    }

    private static bool Visible(TextMeshProUGUI label) => label && label.isActiveAndEnabled && label.gameObject.activeInHierarchy &&
        label.transform.lossyScale.sqrMagnitude > .0001f && label.color.a > .01f && !string.IsNullOrWhiteSpace(label.text);
    private static string[] Texts(Transform t) => t.GetComponentsInChildren<TextMeshProUGUI>().Where(Visible).Select(l => l.text).ToArray();

    private static TextMeshProUGUI[] DirectLabels(Transform row) =>
        row.Cast<Transform>().Where(t => t.name == "Label").Select(t => t.GetComponent<TextMeshProUGUI>()).ToArray();

    private static string RowTitle(Transform row)
    {
        if (row.name == "Button")
            return Texts(row).FirstOrDefault() ?? "";
        var labels = DirectLabels(row);
        int slot = row.name is "Note" or "Toggle" ? 0 : 1;
        return slot < labels.Length && labels[slot] ? labels[slot].text : "";
    }

    private static Transform RowSwitch(Transform row) =>
        row.Cast<Transform>().FirstOrDefault(t => t.name == "Control" && t.Find("Knob") && t.gameObject.activeInHierarchy);

    private static Transform RowReset(Transform row) =>
        row.Cast<Transform>().FirstOrDefault(t => t.name == "Control" && !t.Find("Knob") && t.gameObject.activeInHierarchy &&
            Texts(t).Any(caption => caption != "+" && caption != MinusCaption && caption != "<" && caption != ">"));

    private static TextMeshProUGUI RowWas(Transform row)
    {
        var labels = DirectLabels(row);
        return labels.Length >= 3 && labels[2] && Visible(labels[2]) ? labels[2] : null;
    }

    private static string RowAmount(Transform row)
    {
        if (row.name == "Toggle")
            return RowSwitch(row) is { } sw ? Texts(sw).FirstOrDefault() ?? "" : "";
        if (row.name == "Head")
            return Host
                ? (RowSwitch(row) is { } sw ? Texts(sw).FirstOrDefault() ?? "" : "")
                : (DirectLabels(row).FirstOrDefault() is { } lbl && Visible(lbl) ? lbl.text : "");
        var labels = DirectLabels(row);
        return labels.Length > 0 && labels[0] ? labels[0].text : "";
    }

    private static bool HasPaneReset(bool expectedChanged) => Host
        ? (PaneReset && PaneReset.gameObject.activeInHierarchy && Texts(PaneReset).Contains(LocalText("api:board.reset"))) == expectedChanged
        : !PaneReset || !PaneReset.gameObject.activeInHierarchy;

    private static bool RowPinState(string titleChinese, bool expectedChanged, string defaultDisplay)
    {
        var row = FindRow(Host ? "Step" : "Value", titleChinese);
        if (!row)
            return false;
        var tack = row.Find("Tack");
        if (!tack || tack.gameObject.activeSelf != expectedChanged)
            return false;
        string expectedCaption = LocalText("config:board.default", defaultDisplay);
        if (Host)
        {
            var reset = RowReset(row);
            return expectedChanged ? reset && Texts(reset).Contains(expectedCaption) : !reset;
        }
        if (RowReset(row))
            return false;
        var was = RowWas(row);
        return expectedChanged ? was && was.text == expectedCaption : !was;
    }

    private static Transform FindRow(string type, string caption)
    {
        string expected = Displayed(caption);
        return VisibleRows.FirstOrDefault(r => r.name == type && RowTitle(r) == expected);
    }

    private static bool ReadableNote(string text)
    {
        var row = VisibleRows.FirstOrDefault(r => r.name == "Note" && RowTitle(r) == text);
        return row && row.GetComponentsInChildren<TextMeshProUGUI>().Any(l => l.text == text && Visible(l) && !l.isTextTruncated);
    }

    private static bool HeadSwitch(string title, bool enabled)
    {
        var row = FindRow("Head", title);
        if (!row || RowAmount(row) != ToggleText(enabled))
            return false;
        return Host ? (bool)RowSwitch(row) : !RowSwitch(row);
    }

    private static bool Value(string title, string amount, bool numeric = false)
    {
        var row = FindRow(Host ? numeric ? "Step" : "Toggle" : "Value", title);
        if (!row || RowAmount(row) != amount)
            return false;
        if (!Host)
            return row.GetComponentsInChildren<CustomButton>().Length == 0;
        if (numeric)
            return Arrow(row, MinusCaption) && Arrow(row, "+");
        return (bool)RowSwitch(row);
    }

    private static bool RoleSkillSteps(string roleName, bool rat, params (string PortedKey, string LegacyKey, int Value, int Scale)[] expected)
    {
        string kind = Host ? "Step" : "Value";
        var rows = VisibleRows.Where(r => r.name == kind).ToArray();
        if (rows.Length != expected.Length || VisibleRows.Any(r => r.name is "Toggle" or "Choice"))
            return false;
        for (int i = 0; i < expected.Length; i++)
        {
            var (portedKey, legacyKey, val, scale) = expected[i];
            string label = RoleStepLabel(roleName, portedKey, legacyKey);
            string formatted = scale == 1 ? val.ToString(CultureInfo.InvariantCulture) :
                ((decimal)val / scale).ToString("0.0", CultureInfo.InvariantCulture);
            if (RowTitle(rows[i]) != Displayed(label) || RowAmount(rows[i]) != formatted)
                return false;
        }
        return true;
    }

    private static string ToggleText(bool on) => LocalText(on ? "config:toggle.on" : "config:toggle.off");

    private static string FormatRow(Transform row)
    {
        string title = RowTitle(row);
        return row.name switch
        {
            "Note" => "Note=" + title,
            "Button" => "Button=" + title,
            "Toggle" => $"Toggle={title}/{RowAmount(row)}",
            "Value" => $"Value={title}/{RowAmount(row)}",
            "Step" => $"Step={title}/-/{RowAmount(row)}/+",
            "Choice" => Host ? $"Choice={title}/{RowAmount(row)}/</>" : $"ChoiceValue={title}/{RowAmount(row)}",
            "Head" => string.IsNullOrEmpty(RowAmount(row)) ? $"Head={title}" : $"{(Host ? "Head" : "HeadValue")}={title}/{RowAmount(row)}",
            _ => row.name + "=" + string.Join("/", Texts(row))
        };
    }

    private static void Dump(string stage)
    {
        var parts = new List<string> { "Tab=" + ActiveTabTitle };
        if (ListArea && ListArea.gameObject.activeInHierarchy)
        {
            if (ListCountLabel && Visible(ListCountLabel))
                parts.Add("Count=" + ListCountLabel.text);
            foreach (var item in ListItems)
            {
                string name = ItemTitle(item);
                var sw = ItemSwitch(item);
                string amount = sw ? Texts(sw).FirstOrDefault() ?? "" : ItemAmount(item);
                string kind = sw ? "Item" : (amount is "On" or "Off" or "开启" or "关闭" ? "ItemValue" : "Item");
                parts.Add(string.IsNullOrEmpty(amount) ? $"{kind}={name}" : $"{kind}={name}/{amount}");
            }
            if (PaneTitle && Visible(PaneTitle))
                parts.Add("Pane=" + PaneTitle.text);
            if (PaneReset && PaneReset.gameObject.activeInHierarchy)
                parts.Add("PaneReset=" + string.Join("/", Texts(PaneReset)));
            parts.AddRange(VisibleRows.Select(FormatRow));
        }
        else
        {
            parts.AddRange(VisibleRows.Select(FormatRow));
            var changes = CardRows("changes");
            if (changes.Length > 0)
                parts.Add("Changes=" + string.Join(";", changes.Select(FormatRow)));
        }
        if (!string.IsNullOrEmpty(FootLeftText))
            parts.Add("Foot=" + FootLeftText);
        if (!string.IsNullOrEmpty(FootRightText))
            parts.Add("Status=" + FootRightText);
        string text = string.Join(" | ", parts);
        Log($"view={stage} active=[{text.Replace('\r', ' ').Replace('\n', ' ')}]");
    }

    private static void CheckBoardBounds()
    {
        UnityEngine.Canvas.ForceUpdateCanvases();
        var frame = (RectTransform)Frame;
        var screen = (RectTransform)BoardScreen;
        var corners = new Vector3[4];
        frame.GetWorldCorners(corners);
        var area = screen.rect;
        bool Fits(Vector3 world)
        {
            var local = screen.InverseTransformPoint(world);
            return local.x >= area.xMin - 1f && local.x <= area.xMax + 1f &&
                local.y >= area.yMin - 1f && local.y <= area.yMax + 1f;
        }
        Require(corners.All(Fits) &&
            VisibleRows.SelectMany(r => r.GetComponentsInChildren<TextMeshProUGUI>())
                .Where(Visible).All(label => !label.isTextTruncated),
            "board fits inside screen without truncated rows");
    }

    private static void NavigationOnly(bool values)
    {
        if (Host)
            return;
        if (EnglishRules && BoardScreen.GetComponentsInChildren<TextMeshProUGUI>().Where(Visible).Any(l => HasChinese(l.text)))
            throw new InvalidOperationException("untranslated guest row in " + _stage);
        var buttons = BoardScreen.GetComponentsInChildren<CustomButton>().Where(b => b.gameObject.activeInHierarchy).ToArray();
        var sliders = BoardScreen.GetComponentsInChildren<Slider>().Where(s => s.gameObject.activeInHierarchy).ToArray();
        bool AllowedGuestButton(CustomButton b)
        {
            var t = b.transform;
            return t == CloseButton ||
                (t.parent == Frame && t.name == "Control") ||
                (t.parent && t.parent.name == "Item" && t.name == "Control" && !t.Find("Knob"));
        }
        bool valid = ReadOnly && sliders.Length == 0 &&
            (!FootReset || !FootReset.gameObject.activeInHierarchy) &&
            (!PaneReset || !PaneReset.gameObject.activeInHierarchy) &&
            !CardRows("changes").Any(r => r.name == "Button") &&
            (!ListArea || !ListArea.Cast<Transform>().Any(t => t.name == "Control" && t.gameObject.activeInHierarchy)) &&
            !VisibleRows.Any(row => row.name is "Toggle" or "Step" or "Button") &&
            (!values || VisibleRows.Any(row => row.name is "Value" or "Choice" or "Head")) &&
            VisibleRows.Where(row => row.name is "Value" or "Choice" or "Head")
                .All(row => row.GetComponentsInChildren<CustomButton>().All(b => !b.gameObject.activeInHierarchy)) &&
            buttons.Length > 0 && buttons.All(AllowedGuestButton);
        if (!valid)
            throw new InvalidOperationException("guest has editable controls");
    }

    private static void Click(Transform target, bool expectEnabled = true)
    {
        if (!target)
            throw new InvalidOperationException("missing active row");
        var button = target.GetComponent<CustomButton>() ?? target.GetComponentsInChildren<CustomButton>().Single();
        if (button.ButtonEnabled != expectEnabled || !button.isActiveAndEnabled || !button.interactable || Busy)
            throw new InvalidOperationException("unexpected button state " + string.Join("/", Texts(target)));
        var evt = new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left };
        button.OnPointerEnter(evt);
        button.OnPointerDown(evt);
        button.OnPointerUp(evt);
        button.OnPointerExit(evt);
    }

    private static bool HasTabs()
    {
        var expected = _maps
            ? new[] { "match", "rats", "chef", "tasks", "maps", "players" }
            : new[] { "match", "rats", "chef", "tasks", "players" };
        return TabButtons.Select(t => Texts(t).SingleOrDefault() ?? "")
            .SequenceEqual(expected.Select(TabTitleText));
    }

    private static bool ListItemState(string chineseTitle, bool enabled)
    {
        var item = FindListItem(chineseTitle);
        if (!item)
            return false;
        if (Host)
        {
            var sw = ItemSwitch(item);
            return sw && Texts(sw).SingleOrDefault() == ToggleText(enabled);
        }
        return !ItemSwitch(item) && ItemAmount(item) == ToggleText(enabled);
    }

    private static bool Rats() => RatPage(false);
    private static bool RatPage(bool wisp, bool tarot = true)
    {
        if (!OnTab("rats") || ListItems.Length != RatJobs.Length)
            return false;
        int on = 9 + (wisp ? 1 : 0) - (tarot ? 0 : 1);
        string expectedCount = LocalText("config:board.in-play", on, RatJobs.Length);
        bool bulkOk = ListArea.Cast<Transform>().Count(t => t.name == "Control" && t.gameObject.activeInHierarchy) == (Host ? 2 : 0);
        return ListCountLabel && ListCountLabel.text == expectedCount && bulkOk &&
            RatJobs.All(job => ListItemState(job.Title, job.Key switch { "Wisp" => wisp, "Tarot" => tarot, _ => job.Key != "Magician" }));
    }

    private static bool Chefs(bool cloak, bool gambler = true)
    {
        if (!OnTab("chef") || ListItems.Length != ChefStyles.Length + 1)
            return false;
        int on = 5 + (cloak ? 1 : 0) - (gambler ? 0 : 1);
        string expectedCount = LocalText("config:board.in-play", on, ChefStyles.Length);
        bool bulkOk = ListArea.Cast<Transform>().Count(t => t.name == "Control" && t.gameObject.activeInHierarchy) == (Host ? 2 : 0);
        var common = FindListItem("厨师通用");
        return common && !ItemSwitch(common) && string.IsNullOrEmpty(ItemAmount(common)) &&
            ListCountLabel && ListCountLabel.text == expectedCount && bulkOk &&
            ChefStyles.All(style => ListItemState(style.Title, style.Key == "Gambler" ? gambler : StyleEnabled(style.Key, cloak)));
    }

    private static string LobbyText(string key, params object[] values) => LocalText("api:lobby." + key, values);

    private static string ModuleCaption(string id, bool details = false)
    {
        const string prefix = "ratlab.";
        if (!id.StartsWith(prefix, StringComparison.Ordinal))
            return id;
        string key = id.Substring(prefix.Length);
        EnsureCatalog();
        if (!Catalog.TryGetValue("api:lobby.mod-" + key, out var label))
            return id;
        string name = ChineseMenu ? label.Chinese : label.English;
        return details ? $"{name} ({key})" : name;
    }

    private static string PlayerItemTitle(bool hostRow)
    {
        string self = " · " + LobbyText("you");
        return hostRow
            ? "host · " + LobbyText("host") + (Host ? self : "")
            : "one" + (Host ? "" : self);
    }

    private static string ExpectedFooterStatus() =>
        LobbyText("header", 2, 2) + " · " + (_missing ? LobbyText("missing") + " 1" : LobbyText("match"));

    private static bool PlayerDetails(bool hostRow)
    {
        string title = PlayerItemTitle(hostRow);
        if (!OnListPane("players", title, raw: true) || ListItems.Length != 2)
            return false;
        if (ItemTitle(ListItems[0]) != PlayerItemTitle(true) || ItemAmount(ListItems[0]) != "✓")
            return false;
        if (ItemTitle(ListItems[1]) != PlayerItemTitle(false) || ItemAmount(ListItems[1]) != (_missing ? "!" : "✓"))
            return false;
        string summary = !hostRow && _missing
            ? LobbyText("missing") + " " + ModuleCaption("ratlab.advanced")
            : LobbyText("match");
        string Line(string module)
        {
            bool absent = _missing && !hostRow && module is "advanced" or "qol";
            string value = absent ? LobbyText("missing") : ProbeBuild.Version;
            return ModuleCaption("ratlab." + module, details: true) + "    " + value;
        }
        var expected = new[] { summary }.Concat((_maps ? MapModules : CoreModules).Select(Line)).ToArray();
        var notes = VisibleRows.Where(r => r.name == "Note").Select(RowTitle).ToArray();
        return notes.SequenceEqual(expected) && expected.All(ReadableNote);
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
        Require(Reports.Count == original.Count && original.All(item => Reports[item.Key] == item.Value) && PlayerDetails(true),
            "classification kept the live reports and roster");
    }

    private static IEnumerable<Func<bool>> ExerciseView()
    {
        yield return Until("match tab ready", () => HasTabs() && MatchView(true, true));
        if (!Host)
        {
            Require(GuestMenuIsolated(), "original pause controls hidden");
            string snapshot = Snapshot;
            Click(CloseButton);
            yield return Until("guest collapses room rules", () => !Busy && Canvas.CurrentScreen is PauseScreen pause &&
                ReadOnly && !Body && Sticker && Sticker.gameObject.activeInHierarchy &&
                pause.StartGameButton.gameObject.activeInHierarchy &&
                Texts(Sticker).Contains(LocalText("config:guest.show")));
            Require(_writes == 0 && Snapshot == snapshot, "guest collapse restores original pause controls");
            Click(Sticker.Find("Control"));
            yield return Until("guest expands room rules", () => GuestMenuIsolated() && HasTabs() && MatchView(true, true));
            Require(_writes == 0 && Snapshot == snapshot && ConfigDefaults(), "guest expanded read-only rules unchanged");
        }
        Require(BrandLabel && Visible(BrandLabel) &&
            BrandLabel.text == LocalText(Host ? "config:board.title" : "config:board.guest"), "brand identifies access");
        Require(HasTabs(), _maps ? "six board tabs" : "five board tabs");
        Require(FootRightText == ExpectedFooterStatus(), "footer status matches reports");
        Require(Host ? FootLeftText == LocalText("api:board.changed", 12)
            : FootLeftText == LocalText("api:board.guest-note") + " · " + LocalText("api:board.host-changed", 12),
            "footer reports twelve preset overrides");
        CheckBoardBounds();
        NavigationOnly(true);
        Log($"labels language={(EnglishRules ? "en" : "zh")} source={(Host ? "host" : _missing ? "fallback" : "local")} readonly={ReadOnly}");
        Dump("match");
        Picture("match");

        // Players tab (replaces legacy Mod status -> Module details)
        yield return OpenTab("players", () => PlayerDetails(true));
        NavigationOnly(false);
        Dump("players-host");
        CheckIssueSummaries();
        Log($"roster host=match one={(_missing ? "missing" : "match")} names=host,one version={ProbeBuild.Version}");
        Require(PlayerDetails(true), "host module details");
        Picture("players-host");
        yield return PickItem(PlayerItemTitle(false), () => PlayerDetails(false), raw: true);
        NavigationOnly(false);
        Dump("players-one");
        Require(PlayerDetails(false), "guest module details");
        Picture("players-one");

        // Rats tab
        yield return OpenTab("rats", () => Rats());
        NavigationOnly(true);
        Require(ListItemState("魔术师", false), "rats magician off");
        Dump("rats");
        Picture("rats");

        yield return PickItem("欺诈师", () => OnListPane("rats", "欺诈师") &&
            RoleSkillSteps("trickster", true,
                ("cooldown", "decoy-cd", 30, 1), ("boost", "boost", 3, 1),
                ("decoy", "decoy", 30, 10), ("acceleration", "acceleration", 35, 1)));
        NavigationOnly(true);
        Dump("trickster");
        Picture("trickster");

        yield return PickItem("格斗家", () => FighterPage(10));
        NavigationOnly(true);
        Require(_writes == 0 && ConfigDefaults(), "fighter four settings and ten presses");
        Dump("fighter");
        Picture("fighter");

        yield return PickItem("傀儡师", () => OnListPane("rats", "傀儡师") &&
            NoteFromCatalog("puppeteer:puppeteer.note") &&
            RoleSkillSteps("puppeteer", true,
                ("cooldown", "puppet-cd", 20, 1), ("cost", "mask-cost", 5, 1), ("drain", "mask-drain", 10, 10)));
        NavigationOnly(true);
        Dump("puppeteer");
        Picture("puppeteer");

        yield return PickItem("侦察员", () => OnListPane("rats", "侦察员") &&
            NoteFromCatalog("scout:scout.note") &&
            RoleSkillSteps("scout", true, ("reserve", "scan", 4, 1), ("rest", "scan-rest", 6, 1), ("refill", "scan-refill", 6, 1)));
        NavigationOnly(true);
        Dump("scout");

        yield return PickItem(Wisp, () => OnListPane("rats", Wisp) &&
            NoteFromCatalog("wisp:wisp.note") && RoleSkillSteps("wisp", true, ("opacity", "wisp-opacity", 10, 1)));
        NavigationOnly(true);
        Require(_writes == 0 && ConfigDefaults(), "disabled wisp opens without enabling");
        Dump("wisp");
        Picture("wisp");

        yield return PickItem("通灵师", () => OnListPane("rats", "通灵师") &&
            NoteFromCatalog("medium:medium.note") &&
            RoleSkillSteps("medium", true,
                ("reserve", "spirit", 16, 1), ("rest", "spirit-rest", 0, 1), ("refill", "spirit-refill", 3, 1)));
        NavigationOnly(true);
        Dump("medium");

        yield return PickItem("魔术师", () => OnListPane("rats", "魔术师") &&
            RoleSkillSteps("magician", true, ("cooldown", "swap-cd", 20, 1), ("cost", "swap-cost", 15, 1)));
        NavigationOnly(true);
        Require(_writes == 0 && ConfigDefaults(), "disabled magician opens without enabling");
        Dump("magician");

        yield return PickItem(Tarot, () => TarotPane());
        NavigationOnly(true);
        Require(_writes == 0 && ConfigDefaults(), "tarot details keep the preset");
        Dump("tarot");
        Picture("tarot");
        foreach (var wait in InspectChances())
            yield return wait;

        // Tasks tab
        yield return OpenTab("tasks", () => TasksView());
        NavigationOnly(true);
        Require(TasksView(), "tasks sheet layout and order");
        Dump("tasks");
        Picture("tasks");
        if (EnglishRules)
            foreach (var wait in CheckLanguageSwitch("tasks", () => TasksView()))
                yield return wait;

        // Chef tab
        yield return OpenTab("chef", () => Chefs(false) && CommonView(true));
        NavigationOnly(true);
        Require(Chefs(false), "eight chef styles and cloak off");
        Dump("chef");
        Picture("chef");
        Dump("common");
        if (EnglishRules)
            foreach (var wait in CheckLanguageSwitch("common", () => CommonView(true)))
                yield return wait;

        yield return PickItem("循声者", () => OnListPane("chef", "循声者") &&
            NoteFromCatalog("listen:listen.note") &&
            RoleSkillSteps("listen", false,
                ("warning", "warning", 5, 10), ("scan", "listen-scan", 25, 10), ("marker", "echo", 15, 10),
                ("follow-window", "listen-follow", 6, 1), ("cast", "listen-cast", 4, 10),
                ("root", "listen-root", 12, 10), ("extra-cd", "listen-extra-cd", 5, 1)));
        NavigationOnly(true);
        Dump("echo");

        yield return PickItem("守望者", () => WardenPage(13));
        NavigationOnly(true);
        Require(WardenPage(13), "chef skills scarecrow 13");
        Dump("warden");
        Picture("warden");
        if (EnglishRules)
            foreach (var wait in CheckLanguageSwitch("warden", () => WardenPage(13)))
                yield return wait;

        yield return PickItem("牧羊人", () => OnListPane("chef", "牧羊人") &&
            NoteFromCatalog("shepherd:shepherd.note") &&
            RoleSkillSteps("shepherd", false,
                ("swap", "mole-swap", 30, 10), ("boost", "mole-boost", 25, 1),
                ("report-cd", "shepherd:shepherd.report-cd", 45, 1)));
        NavigationOnly(true);
        Dump("shepherd");

        yield return PickItem("追猎者", () => OnListPane("chef", "追猎者") &&
            NoteFromCatalog("hunter:hunter.note") &&
            RoleSkillSteps("hunter", false,
                ("time", "hunt-time", 20, 1), ("speed", "hunt-speed", 25, 1), ("pressure", "hunt-pressure", 15, 1),
                ("interval", "hunt-interval", 30, 10), ("marker", "hunt-marker", 15, 10)));
        NavigationOnly(true);
        Dump("hunter");

        yield return PickItem("枪手", () => GunslingerPage(30));
        NavigationOnly(true);
        Require(_writes == 0 && ConfigDefaults(), "disabled gunslinger opens without enabling");
        Dump("gunslinger");
        Picture("gunslinger");

        yield return PickItem("放逐者", () => OnListPane("chef", "放逐者") &&
            NoteFromCatalog("exile:exile.note") &&
            RoleSkillSteps("exile", false,
                ("time", "exile-time", 30, 1), ("cost", "exile-cost", 20, 1),
                ("ring", "exile-ring", 20, 10), ("stay", "exile-stay", 5, 10)));
        NavigationOnly(true);
        Require(_writes == 0 && ConfigDefaults(), "disabled exiler opens without enabling");
        Dump("exile");

        yield return PickItem(Gambler, () => GambleDetails(6, 30));
        NavigationOnly(true);
        Require(_writes == 0 && ConfigDefaults(), "gambler details keep the preset");
        Dump("gambler");
        Picture("gambler");
        if (EnglishRules)
            foreach (var wait in CheckLanguageSwitch("gambler", () => GambleDetails(6, 30)))
                yield return wait;
        yield return Gate("checked-language");

        yield return PickItem("隐行者", () => OnListPane("chef", "隐行者") &&
            NoteFromCatalog("cloak:cloak.note") &&
            RoleSkillSteps("cloak", false,
                ("cooldown", "cloak-cd", 8, 1), ("enter", "cloak-enter", 15, 10), ("exit", "cloak-exit", 15, 10),
                ("slow", "cloak-slow", 65, 1), ("speed", "cloak-speed", 30, 1)));
        NavigationOnly(true);
        Require(_writes == 0 && ConfigDefaults() && HasRules(false), "left details never toggle or write");
        Dump("phantom");
        Picture("phantom");

        if (!Host)
            Require(ListItemState("隐行者", false) && !ItemSwitch(FindListItem("隐行者")),
                "guest has details button and noninteractive value");

        string cloakWrite = RoleConfigWriteKey("cloak", "Enabled", "Chef", "Cloak");
        foreach (bool on in new[] { true, false })
        {
            string edge = on ? "on" : "restored";
            yield return Delay(.75f);
            yield return Gate("arm-" + edge);
            if (Host)
            {
                var button = ItemSwitch(FindListItem("隐行者"));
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
                Require(RoleSwitch("cloak", false) == on && _writes == (on ? 1 : 2),
                    "right switch changes only cloak " + edge);
            Require(Chefs(on), "chef cloak " + edge);
            yield return Gate("sync-" + edge, RecordSnapshot(edge));
            Require(PeerData("sync-" + edge) == Digest(Snapshot), "snapshot agreed " + edge);
        }
        if (!Host)
            Require(ReadOnly && _writes == 0 && ConfigDefaults(), "guest controls navigation only");
        else
            Require(_writes == 2 && Changed.All(key => key == cloakWrite), "only cloak changed twice");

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
        yield return OpenTab("match", () => MatchView(true, true));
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
