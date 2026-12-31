using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;

namespace RatLab.API;

// 单机练习直接引用 TextTable.cs，房规接口只随联机 API 编译。
public sealed partial class TextTable
{
    /// <summary>保留房规的词条键。说明可带数字和无参数的词条，其他内容保留原文。</summary>
    public Caption Label(string key, params object[] arguments) => new(this, key, arguments);

    // 视图只取当前选中项。保留键数组的只读视图，换语言或更改候选键后按需取词。
    private readonly ConditionalWeakTable<string[], ChoiceNames> _choices = new();

    internal IReadOnlyList<string> Choices(string[] keys)
    {
        if (!_choices.TryGetValue(keys, out var names))
            _choices.Add(keys, names = new ChoiceNames(this, keys));
        return names;
    }

    private sealed class ChoiceNames : IReadOnlyList<string>
    {
        private readonly TextTable _table;
        private readonly string[] _keys;

        internal ChoiceNames(TextTable table, string[] keys) => (_table, _keys) = (table, keys);
        public int Count => _keys.Length;
        public string this[int index] => _table[_keys[index]];
        public IEnumerator<string> GetEnumerator()
        {
            foreach (var key in _keys)
                yield return _table[key];
        }
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }

    internal bool Has(string key) => _rows.ContainsKey(key);
    internal bool HasTranslation(string key, string text) => !string.IsNullOrEmpty(text) && Array.IndexOf(_rows[key], text, 1) >= 1;
    internal bool Bilingual(string key, int arguments)
    {
        int chinese = Array.IndexOf(_languages, SimplifiedChinese, 1);
        var row = _rows[key];
        return chinese > 0 && Usable(row[chinese]) && Usable(row[_english]);

        bool Usable(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return false;
            if (arguments == 0)
                return text.IndexOf('{') < 0 && text.IndexOf('}') < 0;
            for (int i = 0; i < arguments; i++)
                if (text.IndexOf("{" + i.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal) < 0)
                    return false;
            return true;
        }
    }

    internal string InLanguage(string key, string language) => Cell(key, Column(language));
    internal IEnumerable<string> Languages
    {
        get
        {
            for (int i = 1; i < _languages.Length; i++)
                yield return _languages[i];
        }
    }
}

/// <summary>带词条键的房规标题或说明。用 <see cref="TextTable.Label"/> 创建。</summary>
public readonly struct Caption
{
    internal const int MaxTagLength = 192;
    private const int MaxArguments = 3;
    internal readonly string Value;
    private readonly string _key;
    private readonly TextTable _table;
    private readonly object[] _arguments;

    internal Caption(string value) => (Value, _table, _key, _arguments) = (value, null, null, null);
    internal Caption(TextTable table, string key, object[] arguments)
    {
        _table = table;
        _key = key;
        _arguments = arguments ?? throw new ArgumentNullException(nameof(arguments));
        Value = arguments.Length == 0 ? table[key] : table.Format(key, arguments);
    }

    public override string ToString() => Value;

    // 仅采集时编码。默认表省略表名，附表用稳定名称。只传数字和一层无参数词条。
    // 保留旧重载给只使用本模块词表的调用方。房规采集若带 aliases，会按实际词表反查稳定别名。
    internal string Tag(TextTable primary, bool note = true) => Tag(primary, null, note);

    internal string Tag(TextTable primary, IReadOnlyDictionary<string, TextTable> aliases, bool note = true)
    {
        if (_table == null || !ValidName(_table.Name) || !ValidName(_key) || _arguments.Length > (note ? MaxArguments : 0))
            return null;
        string token = _table == primary ? _key : Alias(_table, aliases) + ":" + _key;
        foreach (var item in _arguments)
        {
            if (item is Caption child && child.Tag(primary, aliases, false) is string nested)
                token += ",$" + nested;
            else if (item is sbyte or byte or short or ushort or int or uint or long or ulong or float or double or decimal)
            {
                string argument = Convert.ToString(item, CultureInfo.InvariantCulture);
                if (!TryNumber(argument, out _))
                    return null;
                token += "," + argument;
            }
            else
                return null;
        }
        return token.Length <= MaxTagLength ? token : null;
    }

    private static string Alias(TextTable table, IReadOnlyDictionary<string, TextTable> aliases)
    {
        if (aliases != null)
            foreach (var pair in aliases)
                if (ReferenceEquals(pair.Value, table))
                    return pair.Key;
        return table.Name;
    }

    private static bool TryNumber(string text, out decimal value)
    {
        value = 0;
        return text.Length <= 16 && decimal.TryParse(text, NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign,
            CultureInfo.InvariantCulture, out value) && value.ToString(CultureInfo.InvariantCulture) == text;
    }

    private static bool ValidName(string value)
    {
        if (string.IsNullOrEmpty(value) || value.Length > 128)
            return false;
        foreach (char c in value)
            if (c is not (>= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '.' or '_' or '-'))
                return false;
        return true;
    }

    internal static string Localize(Dictionary<string, TextTable> tables, string tag, string original, bool note) =>
        Resolve(tables, tag, original, note, compact: false);

    internal static string ExpandNote(Dictionary<string, TextTable> tables, string tag) =>
        Resolve(tables, tag, null, note: true, compact: true);

    private static string Resolve(Dictionary<string, TextTable> tables, string tag, string original, bool note, bool compact)
    {
        if (string.IsNullOrEmpty(tag) || tag.Length > MaxTagLength)
            return null;
        // 大多数行没有参数。只比较已指定的那一行，避免为每个控件拆分和格式化文本。
        if (tag.IndexOf(',') < 0)
            return Find(tag, out var source, out var name) && (compact || source.HasTranslation(name, original))
                ? source[name] : null;
        if (!note)
            return null;
        string[] parts = tag.Split(',');
        if (parts.Length > MaxArguments + 1 || !Find(parts[0], out var table, out var key, parts.Length - 1))
            return null;
        var values = new object[parts.Length - 1];
        var names = new (TextTable Table, string Key)[values.Length];
        string template = table[key];
        for (int i = 0; i < values.Length; i++)
        {
            // String.Format 容许多余参数。附带本机模板不会使用的参数时保留原文。
            if (template.IndexOf("{" + i.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal) < 0)
                return null;
            string arg = parts[i + 1];
            if (arg.StartsWith("$", StringComparison.Ordinal))
            {
                if (!Find(arg.Substring(1), out names[i].Table, out names[i].Key))
                    return null;
            }
            else if (TryNumber(arg, out decimal number))
                values[i] = number;
            else
                return null;
        }

        // 只核对指定键对应的译文。不同表里的相同键可以有不同含义。
        try
        {
            if (compact)
            {
                // 缺少参数或任一语言的格式不合法时，发送端保留原文，客机拒绝缺正文的坏行。
                _ = Render("Chinese (Simplified)");
                _ = Render("English");
                return Render();
            }
            foreach (var language in table.Languages)
                if (Render(language) == original)
                    return Render();
        }
        catch (FormatException) { }
        return null;

        bool Find(string address, out TextTable owner, out string id, int arguments = 0)
        {
            owner = null;
            int sep = address.IndexOf(':');
            id = address.Substring(sep + 1);
            string alias = sep < 0 ? "" : address.Substring(0, sep);
            return (sep < 0 || ValidName(alias)) && ValidName(id) && tables.TryGetValue(alias, out owner) &&
                owner.Has(id) && (!compact || owner.Bilingual(id, arguments));
        }

        // 核对房主原文只读指定列。实际显示时，嵌套的职业名也要经过附表的本机补字。
        string Render(string language = null)
        {
            for (int i = 0; i < values.Length; i++)
                if (names[i].Table != null)
                    values[i] = language == null ? names[i].Table[names[i].Key] : names[i].Table.InLanguage(names[i].Key, language);
            return string.Format(CultureInfo.InvariantCulture, language == null ? template : table.InLanguage(key, language), values);
        }
    }
}
