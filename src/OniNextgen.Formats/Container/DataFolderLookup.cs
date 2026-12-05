namespace OniNextgen.Formats.Container;

/// <summary>Which rule of <see cref="DataFolderLookup"/> chose the data folder.</summary>
public enum DataFolderSource
{
    /// <summary>The <c>ONI_DATA</c> environment variable (the checks and developer runs use it).</summary>
    Environment,

    /// <summary>An Oni install around the executable: the build's folder was unzipped into the Oni folder.</summary>
    NextToExecutable,

    /// <summary>The folder chosen earlier with the picker (<c>[data] folder</c> in settings.cfg).</summary>
    Remembered,

    /// <summary>Nothing found: ask the player with the folder picker.</summary>
    Picker,
}

/// <summary>The outcome of <see cref="DataFolderLookup.Find"/>: a folder (null for the picker), its rule, and a note for the player or the log.</summary>
public sealed record DataFolderChoice(string? Folder, DataFolderSource Source, string? Message = null);

/// <summary>
/// Where the game's data comes from (the Windows test build: a folder unzipped into the Oni install). In order:
/// <c>ONI_DATA</c>; an Oni folder (one holding GameDataFolder or AE/GameDataFolder, or GameDataFolder itself) at the
/// executable's folder, its parent or its grandparent — only for an exported build, which passes its folder; the
/// remembered folder, when it still exists; otherwise the picker (with a message when the remembered folder is gone).
/// Pure .NET (no Godot types) so the tests can run it on temporary folders.
/// </summary>
public static class DataFolderLookup
{
    public static DataFolderChoice Find(string? environment, string? executableFolder, string? remembered)
    {
        if (!string.IsNullOrWhiteSpace(environment))
            return new DataFolderChoice(environment, DataFolderSource.Environment);
        if (!string.IsNullOrWhiteSpace(executableFolder) && NearExecutable(executableFolder) is { } found)
            return new DataFolderChoice(found, DataFolderSource.NextToExecutable);
        if (!string.IsNullOrWhiteSpace(remembered))
        {
            if (Directory.Exists(remembered)) return new DataFolderChoice(remembered, DataFolderSource.Remembered);
            return new DataFolderChoice(null, DataFolderSource.Picker,
                $"The Oni folder chosen before is gone:\n{remembered}\n\nChoose your Oni folder (or its GameDataFolder).");
        }
        return new DataFolderChoice(null, DataFolderSource.Picker);
    }

    /// <summary>The executable's folder, its parent and its grandparent, the first holding Oni data (that folder's data folder).</summary>
    public static string? NearExecutable(string executableFolder)
    {
        var dir = new DirectoryInfo(Path.GetFullPath(executableFolder));
        for (int up = 0; up <= 2 && dir is not null; up++, dir = dir.Parent)
            if (GameData.TryResolveFolder(dir.FullName) is { } data) return data;
        return null;
    }

    /// <summary>
    /// The folder the player put the build in: the executable's folder, or for a macOS app bundle
    /// (<c>X.app/Contents/MacOS/x</c>) the folder holding the bundle. A bundle that carries the data itself
    /// (<c>X.app/Contents/Resources/GameDataFolder</c>, the private with-data build) answers with its Resources folder:
    /// macOS runs a downloaded app from a random read-only copy of the bundle alone, so data beside the bundle is lost.
    /// </summary>
    public static string BuildFolder(string executablePath)
    {
        var folder = Path.GetDirectoryName(Path.GetFullPath(executablePath)) ?? executablePath;
        var contents = Path.GetDirectoryName(folder);
        var bundle = contents is null ? null : Path.GetDirectoryName(contents);
        if (Path.GetFileName(folder) == "MacOS" && contents is not null && Path.GetFileName(contents) == "Contents"
            && bundle is not null && bundle.EndsWith(".app", StringComparison.OrdinalIgnoreCase))
        {
            var resources = Path.Combine(contents, "Resources");
            if (GameData.TryResolveFolder(resources) is not null) return resources;
            return Path.GetDirectoryName(bundle) ?? bundle;
        }
        return folder;
    }
}
