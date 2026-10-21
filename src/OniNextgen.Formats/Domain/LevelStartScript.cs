using System.Text;
using System.Text.RegularExpressions;

namespace OniNextgen.Formats.Domain;

/// <summary>One literal <c>env_show GROUP 0|1</c> statement.</summary>
public readonly record struct EnvShow(int Group, bool Visible);

/// <summary>
/// The script group visibility a level starts with (docs/formats/collision.md §4.1). Rule: in the level's BSL
/// <c>func main</c>, take the statements directly in its body (brace depth 1; anything inside if/else or other nested
/// blocks is ignored) up to the first top-level <c>sleep</c>, and apply every literal <c>env_show &lt;int&gt; &lt;0|1&gt;</c>
/// among them in order. Groups whose last such statement is 0 are hidden at the start. Used only when scripts are off
/// (<c>--no-scripts</c>, the free viewer): with scripts, <c>main</c> runs its <c>env_show</c> statements itself.
/// </summary>
public sealed partial class LevelStartScript
{
    public static readonly LevelStartScript None = new(null, Array.Empty<EnvShow>());

    private LevelStartScript(string? sourcePath, IReadOnlyList<EnvShow> statements)
    {
        SourcePath = sourcePath;
        Statements = statements;
        var visible = new Dictionary<int, bool>();
        foreach (var s in statements) visible[s.Group] = s.Visible;
        HiddenGroups = visible.Where(kv => !kv.Value).Select(kv => kv.Key).ToHashSet();
    }

    /// <summary>The file holding <c>func main</c>; null when no main script was found.</summary>
    public string? SourcePath { get; }

    public IReadOnlyList<EnvShow> Statements { get; }

    public IReadOnlySet<int> HiddenGroups { get; }

    /// <summary>Parses BSL text; without a <c>func main</c> nothing is hidden.</summary>
    public static LevelStartScript Parse(string text, string? sourcePath = null)
    {
        var code = StripComments(text);
        var header = MainHeader().Match(code);
        if (!header.Success) return new LevelStartScript(sourcePath, Array.Empty<EnvShow>());

        var statements = new List<EnvShow>();
        foreach (var statement in TopLevelStatements(code, header.Index + header.Length))
        {
            if (SleepStatement().IsMatch(statement)) break;
            var m = EnvShowStatement().Match(statement);
            if (m.Success) statements.Add(new EnvShow(int.Parse(m.Groups[1].Value), m.Groups[2].Value == "1"));
        }
        return new LevelStartScript(sourcePath, statements);
    }

    /// <summary>
    /// Finds the level's main script: the folder <c>IGMD/&lt;level name&gt;</c> (ONLV name, case-insensitive) under the
    /// GameDataFolder, then the first <c>*.bsl</c> in name order that defines <c>func main</c>. <see cref="None"/> if there is none.
    /// </summary>
    public static LevelStartScript Find(string gameDataFolder, string levelName)
    {
        var igmd = Path.Combine(gameDataFolder, "IGMD");
        if (!Directory.Exists(igmd)) return None;
        var folder = Directory.GetDirectories(igmd)
            .FirstOrDefault(d => string.Equals(Path.GetFileName(d), levelName, StringComparison.OrdinalIgnoreCase));
        if (folder is null) return None;
        foreach (var file in Directory.GetFiles(folder, "*.bsl").OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
        {
            var text = File.ReadAllText(file, Encoding.Latin1);
            if (MainHeader().IsMatch(StripComments(text))) return Parse(text, file);
        }
        return None;
    }

    /// <summary>Removes '#' comments (outside double-quoted strings).</summary>
    private static string StripComments(string text)
    {
        var result = new StringBuilder(text.Length);
        bool inString = false, inComment = false;
        foreach (char c in text)
        {
            if (c == '\n') { inComment = false; inString = false; }
            else if (inComment) continue;
            else if (c == '"') inString = !inString;
            else if (c == '#' && !inString) { inComment = true; continue; }
            result.Append(c);
        }
        return result.ToString();
    }

    /// <summary>The statements at brace depth 1 of the block starting at <paramref name="start"/>, split at newlines and ';'.</summary>
    private static IEnumerable<string> TopLevelStatements(string code, int start)
    {
        var current = new StringBuilder();
        int depth = 1;
        bool inString = false;
        for (int i = start; i < code.Length && depth > 0; i++)
        {
            char c = code[i];
            if (c == '"') inString = !inString;
            bool brace = !inString && c is '{' or '}';
            bool separator = !inString && c is '\n' or ';';
            if (depth == 1 && (brace || separator))
            {
                if (current.ToString().Trim() is { Length: > 0 } s) yield return s;
                current.Clear();
            }
            if (brace)
            {
                depth += c == '{' ? 1 : -1;
                continue;
            }
            if (depth == 1 && (inString || c is not ('\n' or ';'))) current.Append(c);
        }
        if (current.ToString().Trim() is { Length: > 0 } last) yield return last;
    }

    [GeneratedRegex(@"\bfunc\s+(?:[A-Za-z_]\w*\s+)?main\s*\([^)]*\)\s*\{")]
    private static partial Regex MainHeader();

    [GeneratedRegex(@"^sleep\b")]
    private static partial Regex SleepStatement();

    [GeneratedRegex(@"^env_show\s*\(?\s*(-?\d+)\s*,?\s*([01])\s*\)?$")]
    private static partial Regex EnvShowStatement();
}
