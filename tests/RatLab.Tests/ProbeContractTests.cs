using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using RatLab.Advanced;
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
        var wireTableKeys = Regex.Matches(wirePs1, @"\b([A-Z][A-Za-z]+)\s*=\s*\d+")
            .Select(m => m.Groups[1].Value)
            .ToHashSet(StringComparer.Ordinal);
        var errors = new List<string>();

        foreach (var (file, text) in Files(".cs", ".ps1"))
        {
            foreach (Match m in Regex.Matches(text, @"\$RatLabWire\.([A-Z][A-Za-z]+)"))
            {
                string kind = m.Groups[1].Value;
                if (kind is "Keys" or "Values" or "Count")
                    continue;
                if (!wireTableKeys.Contains(kind) || !liveMessages.Contains(kind))
                    errors.Add($"{file}: $RatLabWire.{kind} does not exist on Message / Wire.ps1");
            }

            foreach (Match m in Regex.Matches(text, @"\$RatLabWire\[['""]([A-Z][A-Za-z]+)['""]\]"))
            {
                string kind = m.Groups[1].Value;
                if (!wireTableKeys.Contains(kind) || !liveMessages.Contains(kind))
                    errors.Add($"{file}: $RatLabWire['{kind}'] does not exist on Message / Wire.ps1");
            }

            if (file.EndsWith(".ps1", StringComparison.OrdinalIgnoreCase))
            {
                foreach (Match m in Regex.Matches(text, @"foreach\s*\(\s*\$kind\s+in\s+([^\)]+)\)"))
                {
                    foreach (Match item in Regex.Matches(m.Groups[1].Value, @"'([A-Z][A-Za-z]+)'"))
                    {
                        string kind = item.Groups[1].Value;
                        if (!wireTableKeys.Contains(kind) || !liveMessages.Contains(kind))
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
        string shortcutRoute = File.ReadAllText(Path.Combine(Root, "extensions/RatLab.Rooms/NativeShortcutRoute.cs"));
        var manualBlock = Regex.Match(shortcutRoute, @"ManualMaps\s*=\s*\{([\s\S]*?)\};");
        Assert.True(manualBlock.Success, "Could not parse ShortcutRoute.ManualMaps");
        var liveManualRooms = Regex.Matches(manualBlock.Groups[1].Value, @"\(\s*(\d+)\s*,\s*(\d+)\s*,")
            .Select(m => int.Parse(m.Groups[1].Value))
            .ToHashSet();
        int expectedCount = liveManualRooms.Count;
        Assert.DoesNotContain(19, liveManualRooms);

        var errors = new List<string>();
        foreach (var (file, text) in Files(".cs", ".ps1"))
        {
            if (!file.StartsWith("tests/RatLab.RoomsPair/", StringComparison.Ordinal))
                continue;
            if (Regex.IsMatch(text, @"\breorder-19\b|\bReorder19\b"))
                errors.Add($"{file}: references removed room 19 (reorder-19)");
            foreach (Match m in Regex.Matches(text, @"only the (\d+) multiplayer layouts are available"))
                if (int.Parse(m.Groups[1].Value) != expectedCount)
                    errors.Add($"{file}: claims {m.Groups[1].Value} multiplayer layouts, ShortcutRoute.ManualMaps has {expectedCount}");
        }

        Assert.True(errors.Count == 0, string.Join(Environment.NewLine, errors));
    }
}
