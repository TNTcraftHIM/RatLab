using System;
using System.Collections.Generic;
using System.Globalization;

namespace RatLab.API;

/// <summary>房规里的一行。Kind 是行首的字母。</summary>
internal readonly struct LobbyRow
{
    public readonly char Kind;
    public readonly string Label;
    /// <summary>选项行只带当前选中的名称，放在只有一项的数组里。</summary>
    public readonly string[] Selected;
    public readonly int Value, Scale;
    /// <summary>d= 列带来的默认值。没带就是 null。</summary>
    public readonly int? Initial;
    /// <summary>m=1 列：选项不是默认的那一项。</summary>
    public readonly bool Changed;
    public readonly LobbyPage Child;

    public LobbyRow(char kind, string label, int value = 0, int scale = 0, int? initial = null,
        string[] selected = null, bool changed = false, LobbyPage child = null)
    {
        Kind = kind;
        Label = label;
        Value = value;
        Scale = scale;
        Initial = initial;
        Selected = selected;
        Changed = changed;
        Child = child;
    }
}

/// <summary>客机收到的一页房规。只读数据，不执行模块回调。</summary>
internal sealed class LobbyPage
{
    internal const int MaxDepth = 8;
    private static readonly char[] InvalidKeys = { '/', '\t', '\r', '\n' };

    public string Path = "", Title = "";
    /// <summary>t= 列。模块页上是它挂在哪个插件下面，第一层的页上是它放在哪个页签。</summary>
    public string Tab;
    public LobbyPage Parent;
    /// <summary>这一页里读不懂、已经跳过的行数。</summary>
    public int Unread;
    public readonly List<LobbyRow> Rows = new();
    /// <summary>重放这一页的回调，由面板在读完后填上。</summary>
    public Action<Panel> Draw;

    internal static bool ValidKey(string key) => !string.IsNullOrWhiteSpace(key) &&
        key.Length <= 128 && key.IndexOfAny(InvalidKeys) < 0;

    private static int Fixed(string kind) => kind switch { "D" => 2, "P" or "B" or "C" => 3, "N" or "F" => 4, _ => 0 };

    /// <summary>读一份房规。层级坏了返回 null，读不懂的叶子行只记数。</summary>
    /// <param name="tablesOf">按模块 GUID 取本机同版的词表，取不到返回 null，那一页就保留房主原文。</param>
    /// <param name="sameApi">两边的核心接口同版时，才认只有词条键、没有正文的说明行。</param>
    internal static LobbyPage Read(string data, Func<string, Dictionary<string, TextTable>> tablesOf, bool sameApi)
    {
        string[] lines = data.Split('\n');
        string[] head = lines[0].Split('\t');
        if (head.Length < 3 || head[0] != "P" || head[1].Length != 0 || head[2].Length != 0)
            return null;
        var root = new LobbyPage();
        var page = root;
        var paths = new HashSet<string>(StringComparer.Ordinal) { "" };
        Dictionary<string, TextTable> tables = null;
        int depth = 0;
        for (int i = 1; i < lines.Length; i++)
        {
            if (lines[i].Length == 0)
                continue;
            string[] fields = lines[i].Split('\t');
            string kind = fields[0];
            if (kind == "E")
            {
                if (page.Parent == null)
                    return null;
                page = page.Parent;
                depth--;
                continue;
            }
            if (depth == 0)
                tables = kind == "P" && fields.Length > 1 ? tablesOf(fields[1]) : null;
            int count = Fixed(kind);
            if (count == 0 || fields.Length < count)
            {
                // 管层级的行只有 P、F 和 E。别的行读不懂就跳过，层级不会乱。
                if (kind is "P" or "F")
                    return null;
                page.Unread++;
                continue;
            }

            // 固定列后面多出来的列按开头认，顺序不限。不认识的开头留给以后的版本。
            string tag = null, tab = null;
            int? initial = null;
            bool changed = false;
            for (int extra = count; extra < fields.Length; extra++)
            {
                string column = fields[extra];
                if (column.StartsWith("@", StringComparison.Ordinal))
                    tag ??= column.Substring(1);
                else if (column.StartsWith("t=", StringComparison.Ordinal))
                    tab = column.Substring(2);
                else if (column.StartsWith("d=", StringComparison.Ordinal))
                {
                    if (int.TryParse(column.Substring(2), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int number))
                        initial = number;
                }
                else if (column == "m=1")
                    changed = true;
            }

            if (kind == "D" && fields[1].Length == 0 && tag != null)
            {
                // 只传了词条键的说明。本机还原不出来就当作读不懂的一行。
                string note = sameApi && tables != null ? Caption.ExpandNote(tables, tag) : null;
                if (string.IsNullOrWhiteSpace(note))
                    page.Unread++;
                else
                    page.Rows.Add(new LobbyRow('D', note));
                continue;
            }
            if (tag != null && tables != null)
                Translate(fields, kind, tag, tables);

            switch (kind)
            {
                case "P":
                case "F":
                    string path = fields[1];
                    string prefix = page.Path.Length == 0 ? "" : page.Path + "/";
                    bool feature = kind == "F";
                    if ((feature && (depth == 0 || fields[3] is not ("0" or "1"))) || ++depth > MaxDepth ||
                        !path.StartsWith(prefix, StringComparison.Ordinal) ||
                        !ValidKey(path.Substring(prefix.Length)) || !paths.Add(path))
                        return null;
                    var child = new LobbyPage { Path = path, Title = fields[2], Parent = page, Tab = tab };
                    page.Rows.Add(feature
                        ? new LobbyRow('F', child.Title, fields[3] == "1" ? 1 : 0, initial: initial, child: child)
                        : new LobbyRow('P', child.Title, child: child));
                    page = child;
                    break;
                case "D":
                    page.Rows.Add(new LobbyRow('D', fields[1]));
                    break;
                case "B" when depth > 0 && fields[2] is "0" or "1":
                    page.Rows.Add(new LobbyRow('B', fields[1], fields[2] == "1" ? 1 : 0, initial: initial));
                    break;
                case "C" when depth > 0:
                    page.Rows.Add(new LobbyRow('C', fields[1], selected: new[] { fields[2] }, changed: changed));
                    break;
                case "N" when depth > 0 && int.TryParse(fields[2], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int value) &&
                    int.TryParse(fields[3], NumberStyles.None, CultureInfo.InvariantCulture, out int scale) && scale is > 0 and <= 1000:
                    page.Rows.Add(new LobbyRow('N', fields[1], value, scale, initial));
                    break;
                default:
                    page.Unread++;
                    break;
            }
        }
        return depth == 0 ? root : null;
    }

    // 标签对得上本机词表里的某种语言，才换成本机语言。对不上就保留房主原文。
    private static void Translate(string[] fields, string kind, string tag, Dictionary<string, TextTable> tables)
    {
        if (tag.Length > 2 * Caption.MaxTagLength + 1)
            return;
        string[] labels = tag.Split('|');
        if (labels.Length != (kind == "C" ? 2 : 1))
            return;
        int slot = kind is "P" or "F" ? 2 : 1;
        for (int i = 0; i < labels.Length; i++)
        {
            labels[i] = Caption.Localize(tables, labels[i], fields[slot + i], kind == "D");
            if (labels[i] == null)
                return;
        }
        Array.Copy(labels, 0, fields, slot, labels.Length);
    }
}
