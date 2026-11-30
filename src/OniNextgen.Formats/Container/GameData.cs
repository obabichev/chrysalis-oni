using System.Text.RegularExpressions;

namespace OniNextgen.Formats.Container;

public enum DataEdition
{
    Vanilla,
    AnniversaryEdition,
}

/// <summary>An Oni GameDataFolder: discovers levelN_Final.dat files and keeps level0_Final open.</summary>
public sealed class GameData : IDisposable
{
    private static readonly Regex LevelFile =
        new(@"^level(\d+)_final\.dat$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private readonly Dictionary<int, string> _files;

    private GameData(string folder, DataEdition edition, Dictionary<int, string> files, InstanceFile globals)
    {
        Folder = folder;
        Edition = edition;
        _files = files;
        Globals = globals;
        LevelNumbers = files.Keys.Where(n => n != 0).OrderBy(n => n).ToList();
    }

    public string Folder { get; }
    public DataEdition Edition { get; }
    public IReadOnlyList<int> LevelNumbers { get; }
    public InstanceFile Globals { get; }

    /// <summary>Accepts a GameDataFolder, or an Oni root containing AE/GameDataFolder (preferred) or GameDataFolder.</summary>
    public static string ResolveFolder(string path) =>
        TryResolveFolder(path) ?? throw new OniFormatException(path,
            "no level0_Final.dat here or in AE/GameDataFolder or GameDataFolder; choose your Oni folder or its GameDataFolder");

    /// <summary><see cref="ResolveFolder"/> without the exception: null when <paramref name="path"/> holds no Oni data.</summary>
    public static string? TryResolveFolder(string path)
    {
        foreach (var candidate in new[] { path, Path.Combine(path, "AE", "GameDataFolder"), Path.Combine(path, "GameDataFolder") })
        {
            try
            {
                if (Directory.Exists(candidate) && FindLevelFiles(candidate).ContainsKey(0))
                    return candidate;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // an unreadable folder holds no data we can use
            }
        }
        return null;
    }

    public static GameData Open(string folder)
    {
        if (!Directory.Exists(folder))
            throw new OniFormatException(folder, "folder does not exist");
        var files = FindLevelFiles(folder);
        if (!files.TryGetValue(0, out var level0))
            throw new OniFormatException(folder, "level0_Final.dat not found; this is not an Oni GameDataFolder");
        var globals = InstanceFile.Open(level0);
        try
        {
            bool ae = Directory.EnumerateFiles(folder).Any(f =>
                string.Equals(Path.GetFileName(f), "installed_mods.xml", StringComparison.OrdinalIgnoreCase));
            return new GameData(folder, ae ? DataEdition.AnniversaryEdition : DataEdition.Vanilla, files, globals);
        }
        catch
        {
            globals.Dispose();
            throw;
        }
    }

    public string FilePath(int number) =>
        _files.TryGetValue(number, out var path)
            ? path
            : throw new ArgumentOutOfRangeException(nameof(number), number, "no such level file");

    public LevelFiles OpenLevel(int number)
    {
        if (number == 0)
            throw new ArgumentOutOfRangeException(nameof(number), "level0 holds shared data, not a level");
        return new LevelFiles(InstanceFile.Open(FilePath(number)), Globals);
    }

    /// <summary>
    /// Like <see cref="OpenLevel"/>, but 0 is allowed and gives level0 on its own (Level and Globals are both level0;
    /// disposing the result leaves level0 open). Characters live in level0 in AE and in the level files in vanilla.
    /// </summary>
    public LevelFiles OpenFiles(int number) => number == 0 ? new LevelFiles(Globals, Globals) : OpenLevel(number);

    public void Dispose() => Globals.Dispose();

    private static Dictionary<int, string> FindLevelFiles(string folder)
    {
        var result = new Dictionary<int, string>();
        foreach (var file in Directory.EnumerateFiles(folder))
        {
            var match = LevelFile.Match(Path.GetFileName(file));
            if (match.Success && int.TryParse(match.Groups[1].Value, out int n))
                result.TryAdd(n, file);
        }
        return result;
    }
}
