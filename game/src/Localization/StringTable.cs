using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace OniNextgen.Game.Localization;

/// <summary>The languages of our own string tables.</summary>
public enum Language { En, Ru }

/// <summary>
/// Our own English and Russian text for menus and screens (milestone 6, the ruling "String tables"; never a line from
/// the game data). One UTF-8 tab-separated file, <c>key&lt;TAB&gt;en&lt;TAB&gt;ru</c> per row; <c>#</c> comments and
/// blank lines are skipped; <c>\n</c>, <c>\t</c> and <c>\\</c> are unescaped; <c>{0}</c>-style placeholders are filled
/// with the invariant culture. A row without exactly three columns or without a key, and a repeated key, are warned
/// about and skipped (the first row of a key wins); a missing key draws <c>⟦key⟧</c> and warns once. An empty cell
/// falls back to English. Pure C# (no Godot types) so the tests can compile it.
/// </summary>
public sealed class StringTable
{
    private readonly Dictionary<string, (string En, string Ru)> _rows;
    private readonly HashSet<string> _warned = new(StringComparer.Ordinal);
    private readonly Action<string>? _warn;

    private StringTable(Dictionary<string, (string En, string Ru)> rows, Action<string>? warn)
    {
        _rows = rows;
        _warn = warn;
    }

    public IReadOnlyCollection<string> Keys => _rows.Keys;

    public bool Has(string key) => _rows.ContainsKey(key);

    /// <summary>
    /// The table at <paramref name="path"/> through <paramref name="read"/> (the game passes Godot's FileAccess, which
    /// reads <c>res://</c> in the editor and inside an exported .pck): null (unreadable) or an exception gives an empty
    /// table (every text its <c>⟦key⟧</c> marker) and a warning naming the file.
    /// </summary>
    public static StringTable Load(Func<string?> read, string path, Action<string>? warn = null)
    {
        string? text;
        try
        {
            text = read();
        }
        catch (Exception ex)
        {
            warn?.Invoke($"strings: {path}: {ex.Message}");
            return Parse("", warn);
        }
        if (text is null) warn?.Invoke($"strings: {path}: cannot be read");
        return Parse(text ?? "", warn);
    }

    public static StringTable Parse(string tsv, Action<string>? warn = null)
    {
        var rows = new Dictionary<string, (string En, string Ru)>(StringComparer.Ordinal);
        var firstLine = new Dictionary<string, int>(StringComparer.Ordinal);
        string[] lines = tsv.TrimStart('﻿').Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i].TrimEnd('\r');
            int number = i + 1;
            if (line.Trim().Length == 0 || line.StartsWith('#')) continue;
            string[] cells = line.Split('\t');
            if (cells.Length != 3 || cells[0].Trim().Length == 0)
            {
                warn?.Invoke($"strings line {number}: expected key, English and Russian separated by tabs, found {cells.Length} column(s)");
                continue;
            }
            string key = cells[0].Trim();
            if (firstLine.TryGetValue(key, out int first))
            {
                warn?.Invoke($"strings line {number}: duplicate key '{key}' (line {first} wins)");
                continue;
            }
            firstLine[key] = number;
            rows[key] = (Unescape(cells[1]), Unescape(cells[2]));
        }
        return new StringTable(rows, warn);
    }

    /// <summary>The text of <paramref name="key"/> in <paramref name="language"/>; <c>⟦key⟧</c> (warned once) when missing.</summary>
    public string Get(string key, Language language)
    {
        if (!_rows.TryGetValue(key, out var row))
        {
            if (_warned.Add(key)) _warn?.Invoke($"strings: no key '{key}'");
            return $"⟦{key}⟧";
        }
        string text = language == Language.Ru ? row.Ru : row.En;
        return text.Length > 0 ? text : row.En;
    }

    /// <summary><see cref="Get"/> with its placeholders filled (invariant culture); a broken placeholder warns and shows the text as is.</summary>
    public string Format(string key, Language language, params object[] args)
    {
        string text = Get(key, language);
        if (!_rows.ContainsKey(key)) return text;
        try
        {
            return string.Format(CultureInfo.InvariantCulture, text, args);
        }
        catch (FormatException)
        {
            if (_warned.Add(key + "#format")) _warn?.Invoke($"strings: bad placeholder in '{key}' for {args.Length} argument(s)");
            return text;
        }
    }

    /// <summary>The ruling "Language default": Russian when the OS language is Russian, English otherwise.</summary>
    public static Language DefaultFor(string? osLanguage) =>
        osLanguage is not null && osLanguage.StartsWith("ru", StringComparison.OrdinalIgnoreCase) ? Language.Ru : Language.En;

    /// <summary>The <c>[text] language</c> setting: <c>en</c> or <c>ru</c>; anything else (<c>""</c> included) is null = follow the OS.</summary>
    public static Language? ParseSetting(string value) => value.Trim().ToLowerInvariant() switch
    {
        "en" => Language.En,
        "ru" => Language.Ru,
        _ => null,
    };

    private static string Unescape(string cell)
    {
        if (cell.IndexOf('\\') < 0) return cell;
        var text = new StringBuilder(cell.Length);
        for (int i = 0; i < cell.Length; i++)
        {
            char c = cell[i];
            if (c == '\\' && i + 1 < cell.Length)
            {
                char next = cell[++i];
                text.Append(next switch { 'n' => '\n', 't' => '\t', _ => next });
            }
            else
            {
                text.Append(c);
            }
        }
        return text.ToString();
    }
}
