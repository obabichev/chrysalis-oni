using System.Text.RegularExpressions;

namespace OniNextgen.Formats.Container;

/// <summary>
/// The <c>.bsl</c> files a level's story runs (docs/formats/bsl.md §1, "AE installer mods"). Normally every <c>.bsl</c> of
/// <c>IGMD/&lt;level name&gt;</c>, the folder matched case-insensitively. An Anniversary Edition install can have optional
/// script mods the player picked in the AE installer (e.g. 90225 "Oni Master's Mukade Spasm" for <c>roof</c>,
/// 90226 "Truth of the Uncle" for <c>neuro</c>): the installer clears the level's <c>IGMD</c> folder and copies the mod's
/// scripts in, so the original engine plays the mod instead of the story. For such a level the story's scripts are
/// rebuilt from the installer's own packages instead (<c>AE/AEInstaller/packages</c>): the core packages (number below
/// 10000) that carry scripts for the level, in number order, whole-folder ones first ("Vanilla BSL"), then the core
/// add-ons on top by file name, as the installer does for an unmodded level. When that cannot be rebuilt, the installed
/// folder is used as before.
/// </summary>
public sealed partial record LevelScriptFiles(string Label, IReadOnlyList<string> Files, string? ReplacedMod)
{
    /// <summary>AEI's core packages are numbered below this; higher numbers are optional mods.</summary>
    public const int FirstOptionalPackage = 10000;

    /// <summary>The story scripts of the level, or null when the data has no script folder for it.</summary>
    public static LevelScriptFiles? Find(string gameDataFolder, string levelName)
    {
        var igmd = Child(gameDataFolder, "IGMD");
        var folder = igmd is null ? null : Child(igmd, levelName);
        if (folder is null) return null;
        string label = Path.GetFileName(folder);
        if (InstallerPackages(gameDataFolder) is { } packages
            && packages.LastOrDefault(p => p.Number >= FirstOptionalPackage && !p.Addon && p.Scripts(levelName) is not null) is { } mod)
        {
            var files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var core in packages.Where(p => p.Number < FirstOptionalPackage).OrderBy(p => p.Addon).ThenBy(p => p.Number))
                if (core.Scripts(levelName) is { } scripts)
                    foreach (var file in BslFiles(scripts)) files[Path.GetFileName(file)] = file;
            if (files.Count > 0)
                return new LevelScriptFiles(label, files.OrderBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase).Select(kv => kv.Value).ToList(), mod.Name);
        }
        return new LevelScriptFiles(label, BslFiles(folder).ToList(), null);
    }

    private static IEnumerable<string> BslFiles(string folder) =>
        Directory.GetFiles(folder)
            .Where(f => f.EndsWith(".bsl", StringComparison.OrdinalIgnoreCase))
            .OrderBy(f => Path.GetFileName(f), StringComparer.OrdinalIgnoreCase);

    private sealed record Package(int Number, string Folder, string Name, bool Addon)
    {
        public string? Scripts(string levelName) =>
            Child(Path.Combine(Folder, "bsl"), "common") is { } common ? Child(common, levelName) : null;
    }

    /// <summary>The installed AE installer packages (listed in <c>installed_mods.xml</c>, found in <c>../AEInstaller/packages</c>), by number.</summary>
    private static List<Package>? InstallerPackages(string gameDataFolder)
    {
        var list = Directory.Exists(gameDataFolder)
            ? Directory.GetFiles(gameDataFolder).FirstOrDefault(f => string.Equals(Path.GetFileName(f), "installed_mods.xml", StringComparison.OrdinalIgnoreCase))
            : null;
        var root = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(gameDataFolder)));
        var packagesFolder = root is null ? null : Child(root, "AEInstaller") is { } aei ? Child(aei, "packages") : null;
        if (list is null || packagesFolder is null) return null;
        var mods = ModsBlock().Match(File.ReadAllText(list));
        if (!mods.Success) return null;
        var installed = IntElement().Matches(mods.Groups[1].Value).Select(m => int.Parse(m.Groups[1].Value)).ToHashSet();
        var result = new List<Package>();
        foreach (var dir in Directory.GetDirectories(packagesFolder).OrderBy(d => d, StringComparer.Ordinal))
        {
            var number = PackageNumber().Match(Path.GetFileName(dir));
            if (!number.Success || !installed.Contains(int.Parse(number.Groups[1].Value))) continue;
            string name = Path.GetFileName(dir)[number.Length..];
            bool addon = false;
            var info = Path.Combine(dir, "Mod_Info.cfg");
            if (File.Exists(info))
                foreach (var line in File.ReadLines(info))
                {
                    var kv = InfoLine().Match(line);
                    if (!kv.Success) continue;
                    if (kv.Groups[1].Value.Equals("NameOfMod", StringComparison.OrdinalIgnoreCase)) name = kv.Groups[2].Value.Trim();
                    if (kv.Groups[1].Value.Equals("HasBsl", StringComparison.OrdinalIgnoreCase))
                        addon = kv.Groups[2].Value.Trim().Equals("Addon", StringComparison.OrdinalIgnoreCase);
                }
            result.Add(new Package(int.Parse(number.Groups[1].Value), dir, name, addon));
        }
        result.Sort((a, b) => a.Number.CompareTo(b.Number));
        return result;
    }

    private static string? Child(string folder, string name)
    {
        if (!Directory.Exists(folder)) return null;
        return Directory.GetDirectories(folder)
            .Where(d => string.Equals(Path.GetFileName(d), name, StringComparison.OrdinalIgnoreCase))
            .OrderBy(d => d, StringComparer.Ordinal)
            .FirstOrDefault();
    }

    [GeneratedRegex(@"<mods>(.*?)</mods>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex ModsBlock();

    [GeneratedRegex(@"<int>\s*(\d+)\s*</int>")]
    private static partial Regex IntElement();

    [GeneratedRegex(@"^(\d{5})")]
    private static partial Regex PackageNumber();

    [GeneratedRegex(@"^\s*(\w+)\s*->\s*(.*)$")]
    private static partial Regex InfoLine();
}
