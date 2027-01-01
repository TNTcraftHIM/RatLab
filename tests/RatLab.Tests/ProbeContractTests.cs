using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using RatLab.Advanced;
using RatLab.Rooms;
using Xunit;

namespace RatLab.Tests;

// Guards the legacy offline probe suites (GoalsPair, RushTrio, RoomsPair) against drifting behind
// RatLab.Advanced (Tuning, Session, Message, Role API config keys) and RatLab.Rooms (ManualMaps).
public sealed class ProbeContractTests
{
    private static readonly string Root = FindRepoRoot();
    private static readonly string[] ProbeSuites =
    {
        "tests/RatLab.GoalsPair",
        "tests/RatLab.RushTrio",
        "tests/RatLab.RoomsPair"
    };

    private static string FindRepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "RatLab.slnx")))
                return dir.FullName;
        throw new InvalidOperationException("Could not locate repository root from " + AppContext.BaseDirectory);
    }

    private static IEnumerable<(string Relative, string Text)> Files(params string[] extensions)
    {
        foreach (string suite in ProbeSuites)
        {
            string full = Path.Combine(Root, suite);
            foreach (string path in Directory.EnumerateFiles(full))
            {
                string name = Path.GetFileName(path);
                if (!extensions.Any(ext => name.EndsWith(ext, StringComparison.OrdinalIgnoreCase)))
                    continue;
                yield return (Path.GetRelativePath(Root, path).Replace('\\', '/'), File.ReadAllText(path));
            }
        }
    }

    private static Dictionary<string, HashSet<string>> LiveAdvancedConfigKeys(
        out Dictionary<string, HashSet<string>> roleSheetKeys)
    {
        var keys = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        roleSheetKeys = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        void Add(string section, string key)
        {
            if (!keys.TryGetValue(section, out var set))
                keys[section] = set = new HashSet<string>(StringComparer.Ordinal);
            set.Add(key);
        }

        string hostOptions = File.ReadAllText(Path.Combine(Root, "src/RatLab.Advanced/Settings/HostOptions.cs"));
        foreach (Match m in Regex.Matches(hostOptions, @"(?:new\s+Option\(\s*config\s*,|config\.Bind\()\s*""([^""]+)""\s*,\s*""([^""]+)"""))
            Add(m.Groups[1].Value, m.Groups[2].Value);

        Add("Match", "PoisonSeconds");
        foreach (var field in typeof(Tuning).GetFields(BindingFlags.Public | BindingFlags.Instance))
            Add("Skills", field.Name);
        foreach (string card in Enum.GetNames(typeof(TarotCard)))
            if (card != "None")
                Add("Tarot", card);

        foreach (string folder in new[] { "src/RatLab.Advanced/Rats", "src/RatLab.Advanced/Chefs" })
        {
            foreach (string path in Directory.EnumerateFiles(Path.Combine(Root, folder), "*.cs"))
            {
                string text = File.ReadAllText(path);
                var roleMatch = Regex.Match(text, @"\[BuiltInRole\][\s\S]*?RoleInfo\s+Info\s*=>\s*new\(\s*""([^""]+)""");
                if (!roleMatch.Success)
                    continue;
                string role = roleMatch.Groups[1].Value;
                bool recruited = Regex.IsMatch(text, @"\bRecruited\s*=\s*true\b");
                bool chef = Regex.IsMatch(text, @"\bSide\s*=\s*RoleSide\.Chef\b");
                bool passive = Regex.IsMatch(text, @"\bPassive\s*=\s*true\b");
                bool hasCooldown = Regex.IsMatch(text, @"\bCooldown\s*=");
                bool hasReserve = Regex.IsMatch(text, @"\bReserve\s*=");
                if (!recruited)
                    Add(role, "Enabled");
                var sheet = new HashSet<string>(StringComparer.Ordinal);
                foreach (Match num in Regex.Matches(text, @"new\s*(?:RoleNumber)?\s*\(\s*""([^""]+)""\s*,\s*initial:"))
                {
                    Add(role, num.Groups[1].Value);
                    sheet.Add(num.Groups[1].Value);
                }
                if ((chef || recruited) && !hasCooldown && !passive && !hasReserve)
                    sheet.Add("{cooldown}");
                roleSheetKeys[role] = sheet;
            }
        }
        return keys;
    }

    private static HashSet<string> RoomsConfigKeys() =>
        new(new[] { "Mode", "Room", "Layout", "Drawing", "Screen" }, StringComparer.Ordinal);

    [Fact]
    public void EveryReflectedTuningFieldInLegacyProbesExistsOnTuning()
    {
        var liveFields = typeof(Tuning)
            .GetFields(BindingFlags.Public | BindingFlags.Instance)
            .Select(f => f.Name)
            .ToHashSet(StringComparer.Ordinal);
        var errors = new List<string>();

        foreach (var (file, text) in Files(".cs"))
        {
            foreach (Match m in Regex.Matches(text, @"\bRead\(\s*tuning\s*,\s*""([^""]+)""\s*\)"))
                if (!liveFields.Contains(m.Groups[1].Value))
                    errors.Add($"{file}: Tuning field '{m.Groups[1].Value}' does not exist on Tuning");

            foreach (Match m in Regex.Matches(text, @"\bTuned\(\s*""([^""]+)""\s*\)"))
                if (!liveFields.Contains(m.Groups[1].Value))
                    errors.Add($"{file}: Tuned(\"{m.Groups[1].Value}\") references retired Tuning field");

            if (Regex.IsMatch(text, @"\bReadSettings\("))
                errors.Add($"{file}: legacy ReadSettings(...) silently skips retired Tuning fields; use ReadRoleSettings(...)");
        }

        Assert.True(errors.Count == 0, string.Join(Environment.NewLine, errors));
    }

    [Fact]
    public void EveryReflectedSessionMemberInLegacyProbesExistsOnSession()
    {
        const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
        var members = typeof(Session).GetFields(flags).Select(f => f.Name)
            .Concat(typeof(Session).GetProperties(flags).Select(p => p.Name))
            .ToHashSet(StringComparer.Ordinal);
        var errors = new List<string>();

        foreach (var (file, text) in Files(".cs"))
        {
            foreach (Match m in Regex.Matches(text, @"\b(?:Read\(\s*_session|Advanced\(\s*""Session"")\s*,\s*""([^""]+)""\s*\)"))
                if (!members.Contains(m.Groups[1].Value))
                    errors.Add($"{file}: Session.{m.Groups[1].Value} does not exist on Session");
        }

        Assert.True(errors.Count == 0, string.Join(Environment.NewLine, errors));
    }

    [Fact]
    public void EveryAdvancedConfigKeyInLegacyProbesAndPresetsIsLive()
    {
        var liveKeys = LiveAdvancedConfigKeys(out var roleSheetKeys);
        var roomsKeys = RoomsConfigKeys();
        var errors = new List<string>();

        foreach (var (file, text) in Files(".cs"))
        {
            foreach (Match m in Regex.Matches(text, @"(!)?\s*(?:config|settings|cfg)\.TryGetEntry(?:<[^>]+>)?\(\s*""([^""]+)""\s*,\s*""([^""]+)"""))
            {
                if (m.Groups[1].Success)
                    continue;
                string section = m.Groups[2].Value;
                string key = m.Groups[3].Value;
                if (section == "Match" && roomsKeys.Contains(key))
                    continue;
                if (!liveKeys.TryGetValue(section, out var allowed) || !allowed.Contains(key))
                    errors.Add($"{file}: TryGetEntry(\"{section}\", \"{key}\") is not a live RatLab.Advanced config entry");
            }

            foreach (Match m in Regex.Matches(text, @"\bHostValue\(\s*""([^""]+)"""))
                if (!liveKeys["Skills"].Contains(m.Groups[1].Value))
                    errors.Add($"{file}: HostValue(\"{m.Groups[1].Value}\") checks retired [Skills] key");

            foreach (Match m in Regex.Matches(text, @"\b(?:RoleNumber|RoleBook\.Number|RoleDefault|PresetNumber|LiveNumber)\(\s*""([^""]+)""\s*,\s*""([^""]+)"""))
            {
                string role = m.Groups[1].Value;
                string key = m.Groups[2].Value;
                if (!roleSheetKeys.TryGetValue(role, out var allowed) || !allowed.Contains(key))
                    errors.Add($"{file}: role number ({role}, {key}) is not registered on BuiltInRoles");
            }

            foreach (Match m in Regex.Matches(text, @"\(\s*""([A-Za-z]+)""\s*,\s*""([^""]+)""\s*,\s*(?:null|""[^""]*"")\s*,"))
            {
                string role = m.Groups[1].Value;
                string key = m.Groups[2].Value;
                if (!roleSheetKeys.TryGetValue(role, out var allowed) || !allowed.Contains(key))
                    errors.Add($"{file}: ReadRoleSettings entry ({role}, {key}) is not registered on BuiltInRoles");
            }

            if (Regex.IsMatch(text, @"key\.Section\s+is\s+""Rats""\s+or\s+""Chef"""))
                errors.Add($"{file}: legacy [Rats]/[Chef] role-toggle loop does not control migrated [role] Enabled switches");
        }

        foreach (var (file, text) in Files(".ini.example"))
        {
            string section = "";
            int lineNumber = 0;
            foreach (string raw in text.Split('\n'))
            {
                lineNumber++;
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal))
                    continue;
                if (line.StartsWith("[", StringComparison.Ordinal) && line.EndsWith("]", StringComparison.Ordinal))
                {
                    section = line.Substring(1, line.Length - 2).Trim();
                    continue;
                }
                int eq = line.IndexOf('=');
                if (eq <= 0)
                    continue;
                string key = line.Substring(0, eq).Trim();
                if (!liveKeys.TryGetValue(section, out var allowed) || !allowed.Contains(key))
                    errors.Add($"{file}:{lineNumber}: [{section}] {key} is not a live RatLab.Advanced config entry");
            }
        }

        Assert.True(errors.Count == 0, string.Join(Environment.NewLine, errors));
    }

    [Fact]
    public void EveryWireMessageKindInLegacyProbesExistsOnMessageEnumAndWireTable()
    {
        var liveMessages = Enum.GetNames(typeof(Message)).ToHashSet(StringComparer.Ordinal);
        string wirePs1 = File.ReadAllText(Path.Combine(Root, "tests/RatLab.LocalPair/Wire.ps1"));
        var wireSizes = Regex.Matches(wirePs1, @"\b([A-Z][A-Za-z]+)\s*=\s*(\d+)")
            .ToDictionary(m => m.Groups[1].Value, m => int.Parse(m.Groups[2].Value), StringComparer.Ordinal);
        const int head = sizeof(uint) + sizeof(byte);
        Assert.Equal(head + Marshal.SizeOf<StateMessage>(), wireSizes[nameof(Message.State)]);
        Assert.Equal(head + Marshal.SizeOf<TaskFrame>(), wireSizes[nameof(Message.Tasks)]);

        // PaperEffect 只在长度表中区分方向。两端都用 20 号，房主通知只有消息头。
        Assert.Equal(20, (byte)Message.Paper);
        Assert.DoesNotContain("PaperEffect", liveMessages);
        Assert.Equal(head + Marshal.SizeOf<PaperRequest>(), wireSizes[nameof(Message.Paper)]);
        Assert.Equal(head, wireSizes["PaperEffect"]);
        Assert.Equal(26, (byte)Message.Slip);
        Assert.Equal(head + sizeof(ulong) + sizeof(byte), wireSizes[nameof(Message.Slip)]);
        bool KnownSize(string key) => wireSizes.ContainsKey(key) &&
            liveMessages.Contains(key == "PaperEffect" ? nameof(Message.Paper) : key);
        var errors = new List<string>();

        foreach (var (file, text) in Files(".cs", ".ps1"))
        {
            foreach (Match m in Regex.Matches(text, @"\$RatLabWire\.([A-Z][A-Za-z]+)"))
            {
                string kind = m.Groups[1].Value;
                if (kind is "Keys" or "Values" or "Count")
                    continue;
                if (!KnownSize(kind))
                    errors.Add($"{file}: $RatLabWire.{kind} does not exist on Message / Wire.ps1");
            }

            foreach (Match m in Regex.Matches(text, @"\$RatLabWire\[['""]([A-Z][A-Za-z]+)['""]\]"))
            {
                string kind = m.Groups[1].Value;
                if (!KnownSize(kind))
                    errors.Add($"{file}: $RatLabWire['{kind}'] does not exist on Message / Wire.ps1");
            }

            if (file.EndsWith(".ps1", StringComparison.OrdinalIgnoreCase))
            {
                foreach (Match m in Regex.Matches(text, @"foreach\s*\(\s*\$kind\s+in\s+([^\)]+)\)"))
                {
                    foreach (Match item in Regex.Matches(m.Groups[1].Value, @"'([A-Z][A-Za-z]+)'"))
                    {
                        string kind = item.Groups[1].Value;
                        if (!KnownSize(kind))
                            errors.Add($"{file}: wire message kind '{kind}' does not exist on Message / Wire.ps1");
                    }
                }
            }

            foreach (Match m in Regex.Matches(text, @"\bmessage=([A-Z][A-Za-z]+)\b"))
            {
                string kind = m.Groups[1].Value;
                if (!liveMessages.Contains(kind))
                    errors.Add($"{file}: message={kind} does not exist on Message enum");
            }

            if (file.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) &&
                Regex.IsMatch(text, @"switch\s*\(\s*packet\?\.Kind\s*\)"))
            {
                foreach (Match m in Regex.Matches(text, @"\bcase\s+""([A-Z][A-Za-z]+)""\s*:"))
                {
                    string kind = m.Groups[1].Value;
                    if (!liveMessages.Contains(kind))
                        errors.Add($"{file}: switch(packet?.Kind) handles retired Message.{kind}");
                }
            }
        }

        Assert.True(errors.Count == 0, string.Join(Environment.NewLine, errors));
    }

    [Fact]
    public void RoomsPairManualMapsMatchShortcutRoute()
    {
        string probe = File.ReadAllText(Path.Combine(Root, "tests/RatLab.RoomsPair/Reorder.cs"));
        int[] ProbeOrder(string field)
        {
            var values = Regex.Match(probe, $@"\b{field}\s*=\s*\{{([\d,\s]+)\}}").Groups[1].Value;
            return values.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(int.Parse).ToArray();
        }

        int[] rooms = { 17, 7, 18, 20, 21, 23 };
        Assert.Equal(rooms, ProbeOrder("ManualRoomOrder"));
        Assert.Equal(rooms, ShortcutRoute.ManualMaps.Select(map => map.Room));
        Assert.Equal(Enumerable.Range(0, rooms.Length), rooms.Select(ShortcutRoute.ManualIndex));
        Assert.Equal((7, (byte)17, 1, "rooms.furniture-layout"), ShortcutRoute.ManualMaps[1]);

        // RoomsPair supplies a draw index for each physical layout behind room 7.
        int[] furniture = { 17, 18, 19, 20, 21, 22, 23, 24, 25, 31 };
        Assert.Equal(furniture, ProbeOrder("FurnitureCodes"));
        Assert.Equal(furniture, Enumerable.Range(0, 256).Where(ShortcutRoute.IsFurniture));
        for (int i = 0; i < furniture.Length; i++)
            Assert.Equal(furniture[i], (int)ShortcutRoute.Choose(7, false, (_, _) => i));
        foreach (var (room, code, layout) in new[] { (16, 25, 13), (22, 31, 16) })
        {
            Assert.Equal(room, ShortcutRoute.Room(code));
            Assert.Equal(layout, ShortcutRoute.ReorderLayout(code));
            Assert.Equal(1, ShortcutRoute.ManualIndex(ShortcutRoute.NormalizeRoom(room)));
        }

        int expectedCount = Enumerable.Range(0, 256).Select(ShortcutRoute.ReorderLayout)
            .Where(layout => layout != 0).Distinct().Count();
        Assert.Equal(15, expectedCount);

        var errors = new List<string>();
        foreach (var (file, text) in Files(".cs", ".ps1"))
        {
            if (!file.StartsWith("tests/RatLab.RoomsPair/", StringComparison.Ordinal))
                continue;
            if (Regex.IsMatch(text, @"\breorder-19\b|\bReorder19\b"))
                errors.Add($"{file}: references removed room 19 (reorder-19)");
            foreach (Match m in Regex.Matches(text, @"only the (\d+) multiplayer layouts are available"))
                if (int.Parse(m.Groups[1].Value) != expectedCount)
                    errors.Add($"{file}: claims {m.Groups[1].Value} multiplayer layouts, ShortcutRoute exposes {expectedCount}");
        }

        Assert.True(errors.Count == 0, string.Join(Environment.NewLine, errors));
    }

    [Fact]
    public void GravityParkourEvidenceFollowsTheNativeDeckOrder()
    {
        static string[] Stages(string file, string pattern)
        {
            string text = File.ReadAllText(Path.Combine(Root, "tests/RatLab.RoomsPair", file));
            return Regex.Matches(text, pattern).Select(m => m.Groups[1].Value).ToArray();
        }

        string layout = File.ReadAllText(Path.Combine(Root, "extensions/RatLab.Rooms/NativeGravityAnomaly.cs"));
        var skyDecks = Regex.Matches(layout, @"""Sky deck (\d+)""");
        Assert.NotEmpty(skyDecks);
        string[] jumps = new[] { "float1", "float2" }.Concat(skyDecks.Select(m => "sky" + m.Groups[1].Value)).ToArray();
        string[] route = jumps.Prepend("ramp").Append("floor").ToArray();

        const string landing = @"\(\s*['""](ramp|float\d+|sky\d+|floor)['""]\s*,";
        const string sample = "Test-GravityAnomalyEvidence.ps1";
        Assert.Equal(route, Stages("GravityAnomaly.cs", landing));
        Assert.Equal(route, Stages("GravityAnomalyEvidence.ps1", landing));
        Assert.Equal(jumps, Stages(sample, @"\bGRAVITY_AIR\s+stage=(\w+)\s+owner="));
        Assert.Equal(route, Stages(sample, @"\bGRAVITY_PARKOUR\s+stage=(\w+)\s+owner="));
    }

    [Fact]
    public void RoomsPairTabFloorPlansMatchNativeDrawContract()
    {
        var words = new Dictionary<string, (string Zh, string En)>(StringComparer.Ordinal);
        foreach (string raw in File.ReadAllLines(Path.Combine(Root, "extensions/RatLab.Rooms/Text/rooms.tsv")))
        {
            string[] cols = raw.Split('\t');
            if (cols.Length >= 3)
                words[cols[0]] = (cols[1], cols[2]);
        }

        string[] removedTitleKeys =
        {
            "rooms.open-kitchen-layout",
            "rooms.gravity-layout",
            "rooms.storm-layout",
            "rooms.mirror-layout",
            "rooms.flooded-layout",
            "rooms.closing-layout",
            "rooms.unfinished-layout"
        };
        foreach (string key in removedTitleKeys.Concat(new[] { "rooms.south-alley" }))
            Assert.True(words.ContainsKey(key), $"Missing key {key} in rooms.tsv");

        var southAlley = words["rooms.south-alley"];
        string[] nativeFiles =
        {
            "extensions/RatLab.Rooms/NativeOpenKitchen.cs",
            "extensions/RatLab.Rooms/NativeGravityAnomaly.cs",
            "extensions/RatLab.Rooms/NativeStormCycle.cs",
            "extensions/RatLab.Rooms/NativeMirrorHall.cs",
            "extensions/RatLab.Rooms/NativeFloodedBistro.cs",
            "extensions/RatLab.Rooms/NativeClosingTime.cs",
            "extensions/RatLab.Rooms/NativeUnfinishedDiner.cs"
        };
        foreach (string rel in nativeFiles)
        {
            string text = File.ReadAllText(Path.Combine(Root, rel));
            foreach (string key in removedTitleKeys)
                Assert.DoesNotContain($"\"{key}\"", text, StringComparison.Ordinal);
        }
        Assert.Contains("rooms.south-alley",
            File.ReadAllText(Path.Combine(Root, "extensions/RatLab.Rooms/NativeOpenKitchen.cs")),
            StringComparison.Ordinal);
        string reorderDraw = File.ReadAllText(Path.Combine(Root, "extensions/RatLab.Rooms/NativeReorder.cs"));
        Assert.Contains("WithGravityTables", reorderDraw, StringComparison.Ordinal);
        Assert.Contains("table_high (1)", reorderDraw, StringComparison.Ordinal);

        string ReadRel(string rel) => File.ReadAllText(Path.Combine(Root, rel));
        var errors = new List<string>();

        // 1. OpenKitchen probe, checker and synthetic test.
        string okCs = ReadRel("tests/RatLab.RoomsPair/OpenKitchen.cs");
        string okPs1 = ReadRel("tests/RatLab.RoomsPair/OpenKitchenEvidence.ps1");
        string okTest = ReadRel("tests/RatLab.RoomsPair/Test-OpenKitchenEvidence.ps1");
        var okTitle = words["rooms.open-kitchen-layout"];

        if (Regex.IsMatch(okCs, @"labels\.Any\s*\([^)]*archLabel") ||
            okCs.Contains("archLabel + \"/\" + alleyLabel", StringComparison.Ordinal))
            errors.Add("OpenKitchen.cs still requires removed Open Kitchen map title on Tab floor plan.");
        if (!okCs.Contains("omits the map title", StringComparison.Ordinal) ||
            !okCs.Contains("OpenKitchenNorthArch", StringComparison.Ordinal) ||
            !okCs.Contains("OpenKitchenEastArch", StringComparison.Ordinal) ||
            !okCs.Contains("OpenKitchenNorthPier", StringComparison.Ordinal) ||
            !okCs.Contains("PassageClear", StringComparison.Ordinal) ||
            !okCs.Contains("MatchesQuadShape", StringComparison.Ordinal) ||
            !okCs.Contains("alleyLabel", StringComparison.Ordinal) ||
            !okCs.Contains("tabTitles=", StringComparison.Ordinal) ||
            !okCs.Contains("roomLabel=", StringComparison.Ordinal) ||
            okCs.Contains("new Vector2(2f, -15f)", StringComparison.Ordinal) ||
            okCs.Contains("new Vector2(6f, -16.5f)", StringComparison.Ordinal) ||
            !okCs.Contains("new Vector2(6f, -18.675f)", StringComparison.Ordinal))
            errors.Add("OpenKitchen.cs must verify no map title, plan-style South Alley walls (SE cap without double-stroked stock sides), passages, and South Alley room clue.");

        if (okPs1.Contains($"{okTitle.Zh}/{southAlley.Zh}", StringComparison.Ordinal) ||
            okPs1.Contains($"{okTitle.En}/{southAlley.En}", StringComparison.Ordinal))
            errors.Add("OpenKitchenEvidence.ps1 still accepts removed Open Kitchen map title in labels.");
        if (okPs1.Contains("64 * [int]$active", StringComparison.Ordinal))
            errors.Add("OpenKitchenEvidence.ps1 pins brittle exact Tab vertex total 64 instead of style-resilient > 0 + peer match.");
        if (!okPs1.Contains("tabTitles", StringComparison.Ordinal) ||
            !okPs1.Contains("tabOpenings", StringComparison.Ordinal) ||
            !okPs1.Contains("roomLabel", StringComparison.Ordinal) ||
            !okPs1.Contains($"'{southAlley.Zh}','{southAlley.En}'", StringComparison.Ordinal))
            errors.Add("OpenKitchenEvidence.ps1 must enforce tabTitles=0, tabOpenings=4, and South Alley roomLabel.");

        if (okTest.Contains($"$labels = if ($active) {{ '{okTitle.Zh}/{southAlley.Zh}' }}", StringComparison.Ordinal))
            errors.Add("Test-OpenKitchenEvidence.ps1 still emits removed Open Kitchen map title as valid evidence.");
        if (!okTest.Contains($"roomLabel={okTitle.Zh}", StringComparison.Ordinal) ||
            !okTest.Contains($"roomLabel={okTitle.En}", StringComparison.Ordinal) ||
            !okTest.Contains("tabTitles=1", StringComparison.Ordinal) ||
            !okTest.Contains("tabOpenings=2", StringComparison.Ordinal))
            errors.Add("Test-OpenKitchenEvidence.ps1 must negatively mutate leaked map titles (Zh/En) and missing Tab openings.");

        // 2. GravityAnomaly probe, checker and synthetic test.
        string gaCs = ReadRel("tests/RatLab.RoomsPair/GravityAnomaly.cs");
        string gaPs1 = ReadRel("tests/RatLab.RoomsPair/GravityAnomalyEvidence.ps1");
        string gaTest = ReadRel("tests/RatLab.RoomsPair/Test-GravityAnomalyEvidence.ps1");
        var gaTitle = words["rooms.gravity-layout"];

        if (Regex.IsMatch(gaCs, @"labels\.Any\s*\([^)]*\btext\s*==\s*label\b") ||
            gaCs.Contains("carries the localized room label", StringComparison.Ordinal))
            errors.Add("GravityAnomaly.cs still requires removed Gravity Hall map title on Tab floor plan.");
        if (!gaCs.Contains("omits the map title", StringComparison.Ordinal) ||
            !gaCs.Contains("tabLabels=", StringComparison.Ordinal) ||
            !gaCs.Contains("tabTitles=", StringComparison.Ordinal) ||
            !gaCs.Contains("MatchesQuadShape", StringComparison.Ordinal) ||
            !gaCs.Contains("MatchesCircleShape", StringComparison.Ordinal) ||
            !gaCs.Contains("MatchesOrientedQuadShape", StringComparison.Ordinal) ||
            !gaCs.Contains("HasRelocatedGravityTablesTabInk", StringComparison.Ordinal))
            errors.Add("GravityAnomaly.cs must assert zero Tab titles/labels while verifying style-resilient shapes for covers, ramp, floats, and 5 relocated tables.");
        if (gaCs.Contains("TopBounds(tableHigh1)", StringComparison.Ordinal) ||
            !gaCs.Contains("ProjectedTableCorners(tableHigh1)", StringComparison.Ordinal))
            errors.Add("GravityAnomaly.cs must project angled table_high (1) via mesh 4-corner projection, not world-axis TopBounds.");

        if (gaPs1.Contains($"'{gaTitle.Zh}','{gaTitle.En}'", StringComparison.Ordinal))
            errors.Add("GravityAnomalyEvidence.ps1 still accepts removed Gravity Hall map title.");
        if (Regex.IsMatch(gaPs1, @"\b(?:180|452)\s*\*\s*\[int\]\$active"))
            errors.Add("GravityAnomalyEvidence.ps1 pins a brittle exact Tab vertex total instead of style-resilient > 0 + peer match.");
        if (!gaPs1.Contains("tabLabels", StringComparison.Ordinal) ||
            !gaPs1.Contains("tabTitles", StringComparison.Ordinal))
            errors.Add("GravityAnomalyEvidence.ps1 must enforce tabLabels=0 and tabTitles=0.");

        if (gaTest.Contains($"$label = if ($active) {{ '{gaTitle.Zh}' }}", StringComparison.Ordinal))
            errors.Add("Test-GravityAnomalyEvidence.ps1 still emits removed Gravity Hall map title as valid evidence.");
        if (!gaTest.Contains($"label={gaTitle.Zh}", StringComparison.Ordinal) ||
            !gaTest.Contains($"label={gaTitle.En}", StringComparison.Ordinal) ||
            !gaTest.Contains("tabTitles=1", StringComparison.Ordinal) ||
            !gaTest.Contains("tabLabels=1", StringComparison.Ordinal))
            errors.Add("Test-GravityAnomalyEvidence.ps1 must negatively mutate leaked Gravity Hall titles and stray Tab labels.");

        // 3. ManualMaps probe (Rooms 18, 20, 21, 22), ReorderEvidence checker and Test-ReorderEvidence synthetic test.
        string mmCs = ReadRel("tests/RatLab.RoomsPair/ManualMaps.cs");
        string rePs1 = ReadRel("tests/RatLab.RoomsPair/ReorderEvidence.ps1");
        string reTest = ReadRel("tests/RatLab.RoomsPair/Test-ReorderEvidence.ps1");

        if (mmCs.Contains("t.text == map.Label", StringComparison.Ordinal) ||
            mmCs.Contains("manual index and labelled Tab overlay", StringComparison.Ordinal))
            errors.Add("ManualMaps.cs still looks up removed map titles on Tab floor plan.");
        if (!mmCs.Contains("omits the map title", StringComparison.Ordinal) ||
            !mmCs.Contains("titles=", StringComparison.Ordinal) ||
            !mmCs.Contains("room=", StringComparison.Ordinal) ||
            !mmCs.Contains("TabGeometry", StringComparison.Ordinal) ||
            !mmCs.Contains("CheckManualTab", StringComparison.Ordinal) ||
            !mmCs.Contains("HasRelocatedGravityTablesTabInk", StringComparison.Ordinal) ||
            !mmCs.Contains("NativeClosingTime", StringComparison.Ordinal))
            errors.Add("ManualMaps.cs must verify no map title and style-resilient per-map Tab geometry/clues (including 5 relocated tables & South Alley on Closing Time).");
        if (mmCs.Contains("TopBounds(tableHigh1)", StringComparison.Ordinal) ||
            !mmCs.Contains("ProjectedTableCorners(tableHigh1)", StringComparison.Ordinal))
            errors.Add("ManualMaps.cs must project angled table_high (1) via mesh 4-corner projection on Closing Time, not world-axis TopBounds.");
        if (mmCs.Contains("Stepping stones", StringComparison.Ordinal) ||
            !mmCs.Contains(words["rooms.flooded-layout"].Zh, StringComparison.Ordinal) ||
            !mmCs.Contains(words["rooms.flooded-layout"].En, StringComparison.Ordinal) ||
            !mmCs.Contains("layers.Length == 0 && tab == 0", StringComparison.Ordinal) ||
            !mmCs.Contains("GetTriangles(s)", StringComparison.Ordinal) ||
            !mmCs.Contains("GetPropertyBlock(block, s)", StringComparison.Ordinal))
            errors.Add("ManualMaps.cs must inspect multi-submesh Tab ink, check Sinking Bistro shorelines (no retired stepping stones), and require zero Tab layers on Blood Moon.");

        if (rePs1.Contains("manual index and labelled Tab overlay", StringComparison.Ordinal) ||
            rePs1.Contains($"'{words["rooms.storm-layout"].Zh}','{words["rooms.mirror-layout"].Zh}'", StringComparison.Ordinal))
            errors.Add("ReorderEvidence.ps1 still requires removed map titles on ManualMaps.");
        if (rePs1.Contains("$expectedTabs", StringComparison.Ordinal))
            errors.Add("ReorderEvidence.ps1 pins brittle exact Tab vertex totals instead of style-resilient > 0 / == 0 + peer match.");
        if (!rePs1.Contains("manual Tab floor plan omits the map title", StringComparison.Ordinal) ||
            !rePs1.Contains("$tab -eq 0", StringComparison.Ordinal) ||
            !rePs1.Contains($"'{southAlley.Zh}','{southAlley.En.Replace(' ', '_')}'", StringComparison.Ordinal))
            errors.Add("ReorderEvidence.ps1 must verify zero titles, stock Blood Moon Tab (tab=0), non-zero Tab on Rooms 20/21/22, and South Alley clue only on Room 22.");

        if (reTest.Contains("OK manual index and labelled Tab overlay", StringComparison.Ordinal) ||
            reTest.Contains($"18 {{ '{words["rooms.storm-layout"].Zh}'", StringComparison.Ordinal))
            errors.Add("Test-ReorderEvidence.ps1 still emits removed manual map titles as valid evidence.");
        foreach (string key in new[] { "rooms.storm-layout", "rooms.mirror-layout", "rooms.flooded-layout", "rooms.closing-layout" })
        {
            var title = words[key];
            if (!reTest.Contains($"room={title.Zh}", StringComparison.Ordinal) ||
                !reTest.Contains($"room={title.En.Replace(' ', '_')}", StringComparison.Ordinal))
                errors.Add($"Test-ReorderEvidence.ps1 must negatively mutate leaked {key} title ({title.Zh} / {title.En}).");
        }
        if (!reTest.Contains("titles=1", StringComparison.Ordinal) ||
            !reTest.Contains("South_Alley", StringComparison.Ordinal) ||
            !reTest.Contains("pieces=62 tab=0", StringComparison.Ordinal) ||
            !reTest.Contains("pieces=62 tab=12", StringComparison.Ordinal))
            errors.Add("Test-ReorderEvidence.ps1 must test titles=1 rejection, Blood Moon tab=0 enforcement (rejecting tab=12), and English South_Alley acceptance on Room 22.");

        Assert.True(errors.Count == 0, string.Join(Environment.NewLine, errors));
    }
}
