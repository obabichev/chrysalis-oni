using System.Text;

namespace OniNextgen.Scripting;

/// <summary>The parsed scripts of one level folder; files that failed to parse are missing and have their errors in <see cref="Diagnostics"/>.</summary>
public sealed record ScriptLoad(string Folder, IReadOnlyList<ScriptFile> Files, IReadOnlyList<BslDiagnostic> Diagnostics);

/// <summary>
/// R-BslFolder: a level's scripts are every <c>.bsl</c> file of <c>IGMD/&lt;level name&gt;</c>, the folder matched
/// case-insensitively (level 18 names <c>tctf_II</c>, the folder is <c>tctf_ii</c>), files in ordinal-ignore-case order.
/// A file that fails to lex or parse is reported and skipped alone (the original also dropped the files after it).
/// </summary>
public static class ScriptFolder
{
    /// <summary>The level's script folder, or null when the data has none.</summary>
    public static string? Find(string gameDataFolder, string levelName)
    {
        var igmd = Child(gameDataFolder, "IGMD");
        return igmd is null ? null : Child(igmd, levelName);
    }

    private static string? Child(string folder, string name)
    {
        if (!Directory.Exists(folder)) return null;
        return Directory.GetDirectories(folder)
            .Where(d => string.Equals(Path.GetFileName(d), name, StringComparison.OrdinalIgnoreCase))
            .OrderBy(d => d, StringComparer.Ordinal)
            .FirstOrDefault();
    }

    /// <summary>Parses every script of the folder; diagnostics name files as <c>&lt;folder&gt;/&lt;file&gt;</c>.</summary>
    public static ScriptLoad Load(string folder) =>
        Load(folder, Path.GetFileName(Path.TrimEndingDirectorySeparator(folder)), Directory.GetFiles(folder)
            .Where(f => f.EndsWith(".bsl", StringComparison.OrdinalIgnoreCase))
            .OrderBy(f => Path.GetFileName(f), StringComparer.OrdinalIgnoreCase));

    /// <summary>Parses the given scripts in order (a level's story files, which may come from several folders); diagnostics name files as <c>&lt;label&gt;/&lt;file&gt;</c>.</summary>
    public static ScriptLoad Load(string folder, string label, IEnumerable<string> paths)
    {
        var files = new List<ScriptFile>();
        var diagnostics = new List<BslDiagnostic>();
        foreach (var path in paths)
        {
            var result = BslParser.Parse(File.ReadAllText(path, Encoding.Latin1), $"{label}/{Path.GetFileName(path)}");
            diagnostics.AddRange(result.Diagnostics);
            if (result.File is { } parsed) files.Add(parsed);
        }
        return new ScriptLoad(folder, files, diagnostics);
    }
}
