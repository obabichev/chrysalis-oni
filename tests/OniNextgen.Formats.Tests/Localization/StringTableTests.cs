using System.Buffers.Binary;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using OniNextgen.Game.Localization;

namespace OniNextgen.Formats.Tests.Localization;

/// <summary>
/// Our own string tables (milestone 6, the ruling "String tables"): the parser, lookups and formatting, the language
/// default, and the shipped table, fonts and licence in the repository.
/// </summary>
public class StringTableTests
{
    [Fact]
    public void Parses_keys_with_english_and_russian()
    {
        var table = StringTable.Parse("menu.quit\tQuit\tВыход\ndeath.title\tMission failed\tЗадание провалено\n");
        Assert.Equal(new[] { "death.title", "menu.quit" }, table.Keys.Order(StringComparer.Ordinal));
        Assert.True(table.Has("menu.quit"));
        Assert.False(table.Has("menu.other"));
        Assert.Equal("Quit", table.Get("menu.quit", Language.En));
        Assert.Equal("Выход", table.Get("menu.quit", Language.Ru));
    }

    [Fact]
    public void Comments_and_blank_lines_are_skipped()
    {
        var warnings = new List<string>();
        var table = StringTable.Parse("﻿# a comment\n\n   \r\nmenu.quit\tQuit\tВыход\r\n# another\tcomment\twith tabs\n", warnings.Add);
        Assert.Equal(new[] { "menu.quit" }, table.Keys);
        Assert.Equal("Выход", table.Get("menu.quit", Language.Ru));
        Assert.Empty(warnings);
    }

    [Fact]
    public void Escaped_newline_and_tab_are_unescaped()
    {
        var table = StringTable.Parse("help.text\tOne\\nTwo\\tthree \\\\n\tОдин\\nДва\n");
        Assert.Equal("One\nTwo\tthree \\n", table.Get("help.text", Language.En));
        Assert.Equal("Один\nДва", table.Get("help.text", Language.Ru));
    }

    [Fact]
    public void A_missing_key_returns_a_marker_and_warns_once()
    {
        var warnings = new List<string>();
        var table = StringTable.Parse("menu.quit\tQuit\tВыход\n", warnings.Add);
        Assert.Equal("⟦menu.nothing⟧", table.Get("menu.nothing", Language.En));
        Assert.Equal("⟦menu.nothing⟧", table.Get("menu.nothing", Language.Ru));
        Assert.Equal("⟦menu.nothing⟧", table.Format("menu.nothing", Language.En, 3));
        Assert.Single(warnings);
        Assert.Contains("menu.nothing", warnings[0]);
    }

    [Fact]
    public void Duplicate_key_warns_and_the_first_wins()
    {
        var warnings = new List<string>();
        var table = StringTable.Parse("menu.quit\tQuit\tВыход\nmenu.quit\tLeave\tУйти\n", warnings.Add);
        Assert.Equal("Quit", table.Get("menu.quit", Language.En));
        Assert.Single(warnings);
        Assert.Contains("line 2", warnings[0]);
        Assert.Contains("menu.quit", warnings[0]);
    }

    [Theory]
    [InlineData("menu.quit\tQuit")]
    [InlineData("menu.quit\tQuit\tВыход\textra")]
    [InlineData("menu.quit Quit Выход")]
    [InlineData("\tQuit\tВыход")]
    public void A_row_without_three_columns_warns_and_is_skipped(string row)
    {
        var warnings = new List<string>();
        var table = StringTable.Parse("menu.ok\tOK\tОК\n" + row + "\n", warnings.Add);
        Assert.Equal(new[] { "menu.ok" }, table.Keys);
        Assert.Single(warnings);
        Assert.Contains("line 2", warnings[0]);
    }

    [Fact]
    public void Format_fills_placeholders_with_the_invariant_culture()
    {
        var table = StringTable.Parse("hud.scale\tScale {0:0.0} of {1}\tМасштаб {0:0.0} из {1}\n");
        var before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("ru-RU");
            Assert.Equal("Scale 1.5 of 2000", table.Format("hud.scale", Language.En, 1.5, 2000));
            Assert.Equal("Масштаб 1.5 из 2000", table.Format("hud.scale", Language.Ru, 1.5, 2000));
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [Fact]
    public void A_broken_placeholder_warns_and_shows_the_text()
    {
        var warnings = new List<string>();
        var table = StringTable.Parse("menu.bad\tLevel {1}\tУровень {1}\n", warnings.Add);
        Assert.Equal("Level {1}", table.Format("menu.bad", Language.En, 3));
        Assert.Single(warnings);
    }

    [Theory]
    [InlineData("ru", Language.Ru)]
    [InlineData("RU", Language.Ru)]
    [InlineData("ru_RU", Language.Ru)]
    [InlineData("en", Language.En)]
    [InlineData("de", Language.En)]
    [InlineData("", Language.En)]
    [InlineData(null, Language.En)]
    public void Default_language_follows_the_os(string? os, Language expected) => Assert.Equal(expected, StringTable.DefaultFor(os));

    [Theory]
    [InlineData("", null)]
    [InlineData("en", Language.En)]
    [InlineData(" RU ", Language.Ru)]
    [InlineData("fr", null)]
    public void Language_setting_parses_with_empty_as_auto(string value, Language? expected) =>
        Assert.Equal(expected, StringTable.ParseSetting(value));

    [Fact]
    public void Shipped_table_has_every_key_in_both_languages()
    {
        var warnings = new List<string>();
        string path = RepoPath("game", "text", "strings.tsv");
        var table = StringTable.Parse(File.ReadAllText(path), warnings.Add);
        Assert.Empty(warnings);
        Assert.NotEmpty(table.Keys);
        foreach (var key in table.Keys)
        {
            Assert.Matches("^[a-z][a-z0-9_]*(\\.[a-z0-9_]+)+$", key);
            Assert.False(string.IsNullOrWhiteSpace(table.Get(key, Language.En)), key);
            Assert.False(string.IsNullOrWhiteSpace(table.Get(key, Language.Ru)), key);
        }
    }

    [Fact]
    public void Every_key_used_in_game_code_exists()
    {
        var table = StringTable.Parse(File.ReadAllText(RepoPath("game", "text", "strings.tsv")));
        // Keys reach the table through Strings.Get / Strings.Format, or as data (a widget's label key): every string
        // literal that starts with one of the table's first segments ("menu.", "death."…) must be a key.
        var prefixes = table.Keys.Select(k => k[..k.IndexOf('.')]).Distinct().ToList();
        var direct = new Regex("Strings\\.(?:Get|Format)\\(\\s*\"([^\"]+)\"");
        var literal = new Regex("\"((?:" + string.Join("|", prefixes) + ")\\.[a-z0-9_.]+)\"");
        var missing = new List<string>();
        int used = 0;
        foreach (var file in Directory.EnumerateFiles(RepoPath("game", "src"), "*.cs", SearchOption.AllDirectories))
        {
            string code = File.ReadAllText(file);
            foreach (Match match in direct.Matches(code).Concat(literal.Matches(code)))
            {
                used++;
                string key = match.Groups[1].Value;
                if (!table.Has(key)) missing.Add($"{Path.GetFileName(file)}: {key}");
            }
        }
        Assert.True(used > 0);
        Assert.Empty(missing);
    }

    [Theory]
    [InlineData("PTSans-Regular.ttf")]
    [InlineData("PTSans-Bold.ttf")]
    public void Shipped_fonts_cover_latin_and_cyrillic(string file)
    {
        var mapped = TrueTypeCmap.Read(File.ReadAllBytes(RepoPath("game", "fonts", file)));
        var wanted = Enumerable.Range(0x41, 26).Concat(Enumerable.Range(0x61, 26)).Concat(Enumerable.Range(0x410, 0x40))
            .Concat(new[] { 0x401, 0x451, 0x2026, 0x2014, 0x2013, 0xAB, 0xBB, 0xD7 });
        Assert.Empty(wanted.Where(c => !mapped.Contains(c)).Select(c => $"U+{c:X4}"));
    }

    [Fact]
    public void Font_licence_is_the_ofl()
    {
        string text = File.ReadAllText(RepoPath("game", "fonts", "OFL.txt"));
        Assert.Contains("SIL OPEN FONT LICENSE Version 1.1", text);
        Assert.Contains("PT Sans", text);
    }

    private static string RepoPath(params string[] parts) =>
        Path.GetFullPath(Path.Combine(new[] { Here(), "..", "..", ".." }.Concat(parts).ToArray()));

    private static string Here([CallerFilePath] string file = "") => Path.GetDirectoryName(file)!;

    /// <summary>
    /// The code points a TrueType font maps to a glyph: its Windows Unicode <c>cmap</c> subtable (format 12 for the full
    /// range, else format 4 for the BMP), read from the table directory. Enough to check a bundled font's coverage.
    /// </summary>
    private static class TrueTypeCmap
    {
        public static HashSet<int> Read(byte[] font)
        {
            var data = font.AsSpan();
            int tables = BinaryPrimitives.ReadUInt16BigEndian(data[4..]);
            for (int i = 0; i < tables; i++)
            {
                var record = data[(12 + 16 * i)..];
                if (System.Text.Encoding.ASCII.GetString(record[..4]) != "cmap") continue;
                return ReadCmap(data[(int)BinaryPrimitives.ReadUInt32BigEndian(record[8..])..]);
            }
            throw new InvalidDataException("no cmap table");
        }

        private static HashSet<int> ReadCmap(ReadOnlySpan<byte> cmap)
        {
            int count = BinaryPrimitives.ReadUInt16BigEndian(cmap[2..]);
            int format4 = -1, format12 = -1;
            for (int i = 0; i < count; i++)
            {
                var record = cmap[(4 + 8 * i)..];
                int platform = BinaryPrimitives.ReadUInt16BigEndian(record), encoding = BinaryPrimitives.ReadUInt16BigEndian(record[2..]);
                int offset = (int)BinaryPrimitives.ReadUInt32BigEndian(record[4..]);
                if (platform != 3) continue;
                if (encoding == 10) format12 = offset;
                else if (encoding == 1) format4 = offset;
            }
            var mapped = new HashSet<int>();
            if (format12 >= 0)
            {
                var table = cmap[format12..];
                int groups = (int)BinaryPrimitives.ReadUInt32BigEndian(table[12..]);
                for (int g = 0; g < groups; g++)
                {
                    var group = table[(16 + 12 * g)..];
                    uint start = BinaryPrimitives.ReadUInt32BigEndian(group), end = BinaryPrimitives.ReadUInt32BigEndian(group[4..]);
                    uint glyph = BinaryPrimitives.ReadUInt32BigEndian(group[8..]);
                    for (uint c = start; c <= end; c++)
                        if (glyph + (c - start) != 0) mapped.Add((int)c);
                }
                return mapped;
            }
            if (format4 < 0) throw new InvalidDataException("no Windows Unicode cmap subtable");
            var t = cmap[format4..];
            int segments = BinaryPrimitives.ReadUInt16BigEndian(t[6..]) / 2;
            int ends = 14, starts = ends + 2 * segments + 2, deltas = starts + 2 * segments, ranges = deltas + 2 * segments;
            for (int s = 0; s < segments; s++)
            {
                int end = BinaryPrimitives.ReadUInt16BigEndian(t[(ends + 2 * s)..]);
                int start = BinaryPrimitives.ReadUInt16BigEndian(t[(starts + 2 * s)..]);
                int delta = BinaryPrimitives.ReadInt16BigEndian(t[(deltas + 2 * s)..]);
                int rangeAt = ranges + 2 * s, range = BinaryPrimitives.ReadUInt16BigEndian(t[rangeAt..]);
                for (int c = start; c <= end && c != 0xFFFF; c++)
                {
                    int glyph = range == 0 ? (c + delta) & 0xFFFF : BinaryPrimitives.ReadUInt16BigEndian(t[(rangeAt + range + 2 * (c - start))..]);
                    if (range != 0 && glyph != 0) glyph = (glyph + delta) & 0xFFFF;
                    if (glyph != 0) mapped.Add(c);
                }
            }
            return mapped;
        }
    }

    /// <summary>
    /// The loader's seam (the game passes Godot's FileAccess, which reads res:// inside an exported .pck): the reader's
    /// text is parsed; an unreadable file (null) or a reader that throws gives an empty table and a warning naming it.
    /// </summary>
    [Fact]
    public void Load_reads_through_the_given_reader_and_survives_a_missing_file()
    {
        var warnings = new List<string>();
        var table = StringTable.Load(() => "menu.quit\tQuit\tВыход\n", "res://text/strings.tsv", warnings.Add);
        Assert.Equal("Quit", table.Get("menu.quit", Language.En));
        Assert.Empty(warnings);

        var missing = StringTable.Load(() => null, "res://text/strings.tsv", warnings.Add);
        Assert.Empty(missing.Keys);
        Assert.Contains(warnings, w => w.Contains("res://text/strings.tsv"));

        warnings.Clear();
        var failing = StringTable.Load(() => throw new IOException("denied"), "res://text/strings.tsv", warnings.Add);
        Assert.Empty(failing.Keys);
        Assert.Contains(warnings, w => w.Contains("denied"));
    }
}
