using System.Text;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Formats.Domain;

/// <summary>R-TextEncoding: which single-byte code page the user's text uses.</summary>
public static class TextEncodings
{
    static TextEncodings() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    public static Encoding Windows1251 => Encoding.GetEncoding(1251);
    public static Encoding Windows1252 => Encoding.GetEncoding(1252);

    /// <summary>
    /// Windows-1251 when more than half of the samples' non-ASCII bytes lie in 0xC0–0xFF (Cyrillic letters), else
    /// Windows-1252; a non-empty <paramref name="overrideName"/> (a code page name such as <c>windows-1251</c> or
    /// <c>utf-8</c>, or a number) wins.
    /// </summary>
    public static Encoding Detect(IEnumerable<byte[]> samples, string? overrideName = null)
    {
        if (!string.IsNullOrWhiteSpace(overrideName))
            return int.TryParse(overrideName, out int codePage) ? Encoding.GetEncoding(codePage) : Encoding.GetEncoding(overrideName.Trim());
        long high = 0, letters = 0;
        foreach (var sample in samples)
            foreach (var b in sample)
            {
                if (b < 0x80) continue;
                high++;
                if (b >= 0xC0) letters++;
            }
        return letters * 2 > high ? Windows1251 : Windows1252;
    }
}

/// <summary>
/// The text a level can show (sound.md §5): messages and subtitles from level0's SUBT tables, the level's text consoles
/// and objective pages, decoded with one encoding. Only text the level references is loaded (AE's English IGSt
/// additions in level0 are not).
/// </summary>
public sealed class GameText
{
    private readonly IReadOnlyList<(string Key, string Text)> _subtitles;
    private readonly Dictionary<string, string> _messages;
    private readonly Dictionary<string, TextConsole> _consoles;

    public GameText(Encoding encoding, IReadOnlyList<SubtitleEntry> subtitles, IReadOnlyList<SubtitleEntry> messages,
        IEnumerable<TextConsole> consoles, ObjectivePages? objectives, IReadOnlyList<LoadIssue>? issues = null)
    {
        Encoding = encoding;
        _subtitles = subtitles.Select(e => (e.Key, encoding.GetString(e.Text))).ToList();
        _messages = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var m in messages) _messages.TryAdd(m.Key, encoding.GetString(m.Text));
        _consoles = new Dictionary<string, TextConsole>(StringComparer.OrdinalIgnoreCase);
        foreach (var c in consoles) _consoles.TryAdd(c.Name, c);
        Objectives = objectives;
        Issues = issues ?? Array.Empty<LoadIssue>();
        SubtitleCount = _subtitles.Count;
        MessageCount = messages.Count;
    }

    public static GameText Empty { get; } = new(TextEncodings.Windows1252, Array.Empty<SubtitleEntry>(),
        Array.Empty<SubtitleEntry>(), Array.Empty<TextConsole>(), null);

    public Encoding Encoding { get; }
    public ObjectivePages? Objectives { get; }
    public IReadOnlyList<LoadIssue> Issues { get; }
    public int SubtitleCount { get; }
    public int MessageCount { get; }
    public IReadOnlyCollection<TextConsole> Consoles => _consoles.Values;

    /// <summary>A SUBTmessages text by exact key, ignoring case (R-Message).</summary>
    public string? Message(string key) => _messages.GetValueOrDefault(key);

    /// <summary>The subtitle of a dialogue line (sound.md §5.1), or null.</summary>
    public string? Subtitle(string lineName) => SubtitleIndex(lineName) is int i and >= 0 ? _subtitles[i].Text : null;

    /// <summary>The SUBTsubtitles key a dialogue line resolves to, or null.</summary>
    public string? SubtitleKey(string lineName) => SubtitleIndex(lineName) is int i and >= 0 ? _subtitles[i].Key : null;

    public TextConsole? Console(string name) => _consoles.GetValueOrDefault(name);

    /// <summary>Every decoded string of the level (subtitles, messages, console and objective paragraphs), for the glyph check.</summary>
    public IEnumerable<string> AllText =>
        _subtitles.Select(s => s.Text).Concat(_messages.Values)
            .Concat(_consoles.Values.SelectMany(c => c.Pages).Concat(Objectives?.Pages ?? Array.Empty<TextPage>())
                .SelectMany(p => p.Text.Concat(p.Hint)).Select(p => p.Text));

    /// <summary>
    /// The first key in file order that the line name starts with, ignoring case, after dropping the name's first
    /// character when the key starts with a digit (<c>c01_01_01Griffin</c> → <c>01_01_01</c>).
    /// </summary>
    private int SubtitleIndex(string lineName)
    {
        for (int i = 0; i < _subtitles.Count; i++)
        {
            string key = _subtitles[i].Key;
            if (key.Length == 0) continue;
            var name = char.IsAsciiDigit(key[0]) ? lineName.AsSpan(Math.Min(1, lineName.Length)) : lineName.AsSpan();
            if (name.StartsWith(key, StringComparison.OrdinalIgnoreCase)) return i;
        }
        return -1;
    }
}

public static class GameTextLoader
{
    /// <summary>The level0 tables (sound.md §5.1).</summary>
    public const string SubtitlesName = "SUBTsubtitles", MessagesName = "SUBTmessages";

    /// <summary>
    /// Reads level0's SUBT tables, detects the encoding over their text (or takes <paramref name="encodingOverride"/>),
    /// then decodes the level file's TxtC consoles and its OPge objectives. Lenient unless
    /// <see cref="LoadOptions.Strict"/>: a table or record that fails to read is an issue and is left out.
    /// </summary>
    public static GameText Load(GameData data, int level, string? encodingOverride = null, LoadOptions? options = null)
    {
        options ??= new LoadOptions();
        var issues = new List<LoadIssue>();
        using var files = data.OpenLevel(level);

        T Lenient<T>(Func<T> read, T fallback, string what)
        {
            try
            {
                return read();
            }
            catch (OniFormatException ex) when (!options.Strict)
            {
                issues.Add(new LoadIssue($"{what}: {ex.Message}"));
                return fallback;
            }
        }

        IReadOnlyList<SubtitleEntry> Table(string name) =>
            data.Globals.TryFind(name, out int index)
                ? Lenient(() => Subt.Read(new InstanceRef(data.Globals, index), files), Array.Empty<SubtitleEntry>(), name)
                : Array.Empty<SubtitleEntry>();

        var subtitles = Table(SubtitlesName);
        var messages = Table(MessagesName);
        var encoding = TextEncodings.Detect(subtitles.Concat(messages).Select(e => e.Text), encodingOverride);

        var consoles = new List<TextConsole>();
        ObjectivePages? objectives = null;
        foreach (var d in files.Level.Instances)
        {
            if (d.IsPlaceholder) continue;
            var instance = new InstanceRef(files.Level, d.Index);
            if (d.Tag == TextRecords.TxtC)
            {
                if (Lenient(() => TextRecords.ReadConsole(instance, files, encoding), null, d.Name ?? "TxtC") is { } console)
                    consoles.Add(console);
            }
            else if (d.Tag == TextRecords.OPge && objectives is null)
                objectives = Lenient(() => TextRecords.ReadObjectives(instance, files, encoding), null, d.Name ?? "OPge");
        }
        return new GameText(encoding, subtitles, messages, consoles, objectives, issues);
    }
}
