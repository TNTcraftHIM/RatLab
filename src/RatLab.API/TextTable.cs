using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace RatLab.API;

/// <summary>模组在自己的程序集中维护词表，按本机游戏语言取词。表头使用原版语言名。</summary>
public sealed partial class TextTable
{
    private const string SimplifiedChinese = "Chinese (Simplified)";
    public static string Language => SokLoc.instance != null ? SokLoc.instance.CurrentLanguage : null;

    private readonly Dictionary<string, string[]> _rows = new(StringComparer.Ordinal);
    private readonly string[] _languages;
    private readonly int _english;
    private int _column;
    private string _last;

    public TextTable(Type owner, string name)
    {
        Name = name;
        string resource = $"RatLab.{name}.tsv";
        using var stream = owner.Assembly.GetManifestResourceStream(resource)
            ?? throw new InvalidDataException($"Missing {resource} in {owner.Assembly.GetName().Name}");
        using var lines = new StreamReader(stream);
        _languages = lines.ReadLine()?.Split('\t') ?? Array.Empty<string>();
        _english = Array.IndexOf(_languages, "English");
        if (_english < 1 || _languages[0] != "key")
            throw new InvalidDataException($"Missing key or English column in {resource}");
        _column = _english;
        while (lines.ReadLine() is string line)
        {
            if (line.Length == 0)
                continue;
            var cells = line.Split('\t');
            if (cells.Length != _languages.Length || cells[_english].Length == 0)
                throw new InvalidDataException($"Invalid row {cells[0]} in {resource}");
            _rows.Add(cells[0], cells);
        }
    }

    internal string Name { get; }
    internal bool Contains(string key) => _rows.ContainsKey(key);
    // 每行第一格是键，后面每种语言一格，没翻译的是空的。
    internal IEnumerable<string[]> Rows => _rows.Values;

    private int Column(string language)
    {
        int column = Array.IndexOf(_languages, language, 1);
        if (column < 0 && language == "Chinese (Traditional)")
            column = Array.IndexOf(_languages, SimplifiedChinese, 1);
        return column < 0 ? _english : column;
    }

    partial void PrepareFont();

    private string Cell(string key, int column)
    {
        var row = _rows[key];
        return row[column].Length == 0 ? row[_english] : row[column];
    }

    public string this[string key]
    {
        get
        {
            string language = Language;
            if (_last != language)
            {
                _last = language;
                _column = Column(language);
            }
            if (_languages[_column] == SimplifiedChinese)
                PrepareFont();
            return Cell(key, _column);
        }
    }

    public string Format(string key, params object[] values) =>
        string.Format(CultureInfo.InvariantCulture, this[key], values);
}
