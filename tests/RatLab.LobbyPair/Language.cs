using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    // The guest renders its own text. Files and hashes always refer to the untouched host snapshot.
    private static bool _checkingChinese;
    private static bool ChineseMenu => Host || _checkingChinese;
    private static bool EnglishRules => !ChineseMenu && !_missing;
    private static string _lastListing;
    private static string[] _plainRows;
    private static readonly Dictionary<string, string> EnglishLabels = new(StringComparer.Ordinal);
    private static readonly Dictionary<string, (string Chinese, string English)> Catalog = new(StringComparer.Ordinal);

    private static void ReadCatalog(string table, string prefix)
    {
        using var reader = new StreamReader(typeof(TrioProbe).Assembly.GetManifestResourceStream("LobbyPair." + table + ".tsv"));
        reader.ReadLine();
        while (reader.ReadLine() is string line)
        {
            if (line.Length == 0)
                continue;
            var fields = line.Split('\t');
            Catalog.Add(prefix + fields[0], (fields[1], fields[2]));
        }
    }

    private static void CheckLabel(string original, string token)
    {
        var parts = token.Split(',');
        if (parts[0].StartsWith("api:", StringComparison.Ordinal) || !Catalog.TryGetValue(parts[0], out var pair))
            throw new InvalidDataException("unknown label " + token);
        object[] args = parts.Skip(1).Select(n => (object)decimal.Parse(n, CultureInfo.InvariantCulture)).ToArray();
        string source = string.Format(CultureInfo.InvariantCulture, pair.Chinese, args);
        string target = string.Format(CultureInfo.InvariantCulture, pair.English, args);
        if (original != source || string.IsNullOrWhiteSpace(target) || HasChinese(target))
            throw new InvalidDataException("label mismatch " + token + " " + original);
        // 魔术师 is both a job (Magician) and a card (The Magician). Cards are looked up by tag.
        if (!parts[0].StartsWith("tarot:", StringComparison.Ordinal))
            EnglishLabels[original] = target;
    }

    private static string[] ParseListing(string snapshot)
    {
        if (Catalog.Count == 0)
        {
            ReadCatalog("api", "api:");
            ReadCatalog("settings", "");
            ReadCatalog("roles", "roles:");
            ReadCatalog("tarot", "tarot:");
            ReadCatalog("qol", "");
            ReadCatalog("rooms", "");
        }
        EnglishLabels.Clear();
        var lines = snapshot.Replace("\r", "").Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            string row = lines[i];
            if (row is "P\t\t" or "E" or "")
                continue;
            var fields = row.Split('\t');
            int width = fields[0] switch { "D" => 2, "F" or "N" => 4, "P" or "B" or "C" => 3, _ => -1 };
            // This three-module fixture fits the 16 KiB limit, so no label needs to be dropped.
            if (fields.Length != width + 1 || !fields[width].StartsWith("@", StringComparison.Ordinal))
                throw new InvalidDataException("missing lobby.3 label " + row);
            var tags = fields[width].Substring(1).Split('|');
            if (tags.Length != (fields[0] == "C" ? 2 : 1))
                throw new InvalidDataException("wrong label count " + row);
            CheckLabel(fields[fields[0] is "P" or "F" ? 2 : 1], tags[0]);
            if (fields[0] == "C")
                CheckLabel(fields[2], tags[1]);
            lines[i] = row.Substring(0, row.LastIndexOf('\t'));
        }
        return lines;
    }

    private static string[] SnapshotRows
    {
        get
        {
            string snapshot = Snapshot;
            if (snapshot != _lastListing)
            {
                _plainRows = ParseListing(snapshot);
                _lastListing = snapshot;
            }
            return _plainRows;
        }
    }

    private static bool HasChinese(string text) => text.Any(c => c is >= '\u3400' and <= '\u9fff');

    private static string Displayed(string original)
    {
        if (!EnglishRules || !HasChinese(original))
            return original;
        _ = SnapshotRows;
        return EnglishLabels.TryGetValue(original, out var english) ? english : original;
    }

    private static bool NoteFromCatalog(string key, params object[] values)
    {
        _ = SnapshotRows;
        return ReadableNote(string.Format(CultureInfo.InvariantCulture, Catalog[key].Chinese, values));
    }

    private static IEnumerable<Func<bool>> CheckLanguageSwitch(string page, Func<bool> visible)
    {
        string snapshot = Snapshot;
        string savedLanguage = GameSettings.Current.LanguageName;
        _checkingChinese = true;
        SokLoc.instance.SetLanguage("Chinese (Simplified)");
        yield return Until(page + " in Chinese", visible);
        NavigationOnly(true);
        Dump(page + "-zh");
        _checkingChinese = false;
        SokLoc.instance.SetLanguage("English");
        yield return Until(page + " in English", visible);
        NavigationOnly(true);
        Dump(page + "-en");
        Require(snapshot == Snapshot && GameSettings.Current.LanguageName == savedLanguage && _writes == 0 && ConfigDefaults(),
            "guest language switched without editing host or guest values " + page);
    }
}
