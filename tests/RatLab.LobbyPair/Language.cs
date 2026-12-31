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
    private static readonly Dictionary<string, (string Chinese, string English, string Module)> Catalog = new(StringComparer.Ordinal);

    private static void EnsureCatalog()
    {
        if (Catalog.Count > 0)
            return;
        var assembly = typeof(TrioProbe).Assembly;
        const string head = "LobbyPair.", tail = ".tsv";
        foreach (string resource in assembly.GetManifestResourceNames().OrderBy(name => name, StringComparer.Ordinal))
        {
            if (!resource.StartsWith(head, StringComparison.Ordinal) || !resource.EndsWith(tail, StringComparison.Ordinal))
                continue;
            string table = resource.Substring(head.Length, resource.Length - head.Length - tail.Length);
            string prefix = table is "settings" or "qol" or "rooms" ? "" : table + ":";
            string module = table switch
            {
                "api" => "ratlab.api",
                "config" => "ratlab.config",
                "qol" => "ratlab.qol",
                "rooms" => "ratlab.rooms",
                _ => "ratlab.advanced"
            };
            using var reader = new StreamReader(assembly.GetManifestResourceStream(resource));
            reader.ReadLine();
            while (reader.ReadLine() is string line)
            {
                if (line.Length == 0)
                    continue;
                var fields = line.Split('\t');
                Catalog.Add(prefix + fields[0], (fields[1], fields[2], module));
            }
        }
    }

    private static string ChineseText(string key, params object[] values)
    {
        EnsureCatalog();
        string text = Catalog[key].Chinese;
        return values.Length == 0 ? text : string.Format(CultureInfo.InvariantCulture, text, values);
    }

    // Local API and Config UI always follow the viewer's language, even on a missing-plugin guest.
    private static string LocalText(string key, params object[] values)
    {
        EnsureCatalog();
        var pair = Catalog[key];
        string text = ChineseMenu ? pair.Chinese : pair.English;
        return values.Length == 0 ? text : string.Format(CultureInfo.InvariantCulture, text, values);
    }

    // Synced module rules follow the guest's language when the same module version is installed,
    // and fall back to the host's Chinese text on a missing-plugin guest.
    private static string RuleText(string key, params object[] values)
    {
        EnsureCatalog();
        var pair = Catalog[key];
        string text = EnglishRules ? pair.English : pair.Chinese;
        return values.Length == 0 ? text : string.Format(CultureInfo.InvariantCulture, text, values);
    }

    // Fixture manifests are checked independently against the two live reports.
    private static bool CompactNotes(string module)
    {
        var guest = Expected(false).Split('|');
        return guest.Contains("ratlab.api=" + ProbeBuild.Version) && guest.Contains(module + "=" + ProbeBuild.Version);
    }

    private static string CheckLabel(string original, string token, string module, bool compact = false, bool allowApiPage = false)
    {
        var parts = token.Split(',');
        if (token.Length > 192 || parts.Length > 4 || !Catalog.TryGetValue(parts[0], out var pair))
            throw new InvalidDataException("unknown label " + token);
        bool apiPage = allowApiPage && pair.Module == "ratlab.api" &&
            (parts[0].StartsWith("api:tab.", StringComparison.Ordinal) || parts[0].StartsWith("api:group.", StringComparison.Ordinal));
        if (!apiPage && (pair.Module != module || module == "ratlab.api"))
            throw new InvalidDataException("wrong label owner " + token + " for " + module);
        var zh = new object[parts.Length - 1];
        var en = new object[zh.Length];
        for (int i = 0; i < zh.Length; i++)
        {
            string item = parts[i + 1];
            if (!pair.Chinese.Contains("{" + i) || !pair.English.Contains("{" + i))
                throw new InvalidDataException("unused argument " + token);
            if (item.StartsWith("$", StringComparison.Ordinal))
            {
                if (!Catalog.TryGetValue(item.Substring(1), out var child) || child.Module != module ||
                    child.Chinese.Contains("{") || child.English.Contains("{") ||
                    string.IsNullOrEmpty(child.Chinese) || string.IsNullOrEmpty(child.English))
                    throw new InvalidDataException("invalid reference " + token);
                zh[i] = child.Chinese;
                en[i] = child.English;
            }
            else
            {
                if (item.Length > 16 || !decimal.TryParse(item, NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign,
                    CultureInfo.InvariantCulture, out decimal number) || number.ToString(CultureInfo.InvariantCulture) != item)
                    throw new InvalidDataException("invalid number " + token);
                zh[i] = en[i] = number;
            }
        }
        string source = string.Format(CultureInfo.InvariantCulture, pair.Chinese, zh);
        string target = string.Format(CultureInfo.InvariantCulture, pair.English, en);
        if (original != (compact ? "" : source) || string.IsNullOrWhiteSpace(source) ||
            string.IsNullOrWhiteSpace(target) || HasChinese(target))
            throw new InvalidDataException("label mismatch " + token + " " + original);
        // 魔术师 is both a job (Magician) and a card (The Magician). Card names are looked up by tag.
        if (!(parts[0].StartsWith("tarot:", StringComparison.Ordinal) && parts[0].EndsWith(".name", StringComparison.Ordinal)))
            EnglishLabels[source] = target;
        return source;
    }

    private static string[] ParseListing(string snapshot)
    {
        EnsureCatalog();
        EnglishLabels.Clear();
        string module = "";
        bool compact = false;
        var lines = snapshot.Replace("\r", "").Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            string row = lines[i];
            if (row is "P\t\t" or "E" or "")
                continue;
            var fields = row.Split('\t');
            string kind = fields[0];
            int width = kind switch { "D" => 2, "F" or "N" => 4, "P" or "B" or "C" => 3, _ => -1 };
            if (width < 0 || fields.Length < width)
                throw new InvalidDataException("malformed lobby.4 row " + row);
            if (kind == "P" && !fields[1].Contains("/"))
            {
                module = fields[1];
                compact = CompactNotes(module);
            }
            // Untitled Card rows (e.g. room, extras, rooms) carry no title and no localization tag.
            if (kind == "P" && fields[2].Length == 0)
            {
                if (fields.Length != width)
                    throw new InvalidDataException("unexpected extra columns on untitled card " + row);
                continue;
            }
            string tag = null;
            var extras = new List<string>();
            for (int c = width; c < fields.Length; c++)
            {
                string col = fields[c];
                if (col.StartsWith("@", StringComparison.Ordinal))
                {
                    if (tag != null || c != fields.Length - 1)
                        throw new InvalidDataException("misplaced lobby.4 tag " + row);
                    tag = col.Substring(1);
                }
                else if (col.StartsWith("t=", StringComparison.Ordinal) && kind is "P" or "F")
                    extras.Add(col);
                else if (col.StartsWith("d=", StringComparison.Ordinal) && kind is "F" or "B" or "N" &&
                    int.TryParse(col.Substring(2), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out _))
                    extras.Add(col);
                else if (col == "m=1" && kind == "C")
                    extras.Add(col);
                else
                    throw new InvalidDataException("unknown lobby.4 column " + row);
            }
            // This three-module fixture fits the 32 KiB sending limit, so no label needs to be dropped.
            if (tag == null)
                throw new InvalidDataException("missing lobby.4 label " + row);
            var tags = tag.Split('|');
            if (tags.Length != (kind == "C" ? 2 : 1))
                throw new InvalidDataException("wrong label count " + row);
            bool note = kind == "D";
            string source = CheckLabel(fields[kind is "P" or "F" ? 2 : 1], tags[0], module, note && compact, allowApiPage: kind == "P");
            if (kind == "C")
                CheckLabel(fields[2], tags[1], module);
            if (note)
                lines[i] = "D\t" + source;
            else
                lines[i] = string.Join("\t", fields.Take(width).Concat(extras));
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
        return ReadableNote(RuleText(key, values));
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
