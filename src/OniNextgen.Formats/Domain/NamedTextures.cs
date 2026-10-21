using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Formats.Domain;

/// <summary>
/// Textures the presentation finds by name instead of through a link (milestone 5a): the console screens a CONS object
/// names per state (level-objects.md §3.1). Names are full instance names (tag + name, e.g. <c>TXMP_con_WH7</c>) and are
/// matched ignoring case — the data writes <c>_con_WH7</c> for the instance <c>TXMP_CON_WH7</c> — in the level file
/// first (a placeholder there resolves to level0), then in level0. A name found nowhere, an unknown tag or a texture
/// that does not decode is left out (the presentation then draws nothing for it).
/// </summary>
public static class NamedTextures
{
    /// <summary>The textures of <paramref name="fullNames"/> that exist, keyed by the name as asked (case ignored).</summary>
    public static IReadOnlyDictionary<string, Texture> Load(LevelFiles files, IEnumerable<string> fullNames)
    {
        var result = new Dictionary<string, Texture>(StringComparer.OrdinalIgnoreCase);
        var level = Index(files.Level);
        var globals = ReferenceEquals(files.Level, files.Globals) ? level : Index(files.Globals);
        foreach (string name in fullNames)
        {
            if (name.Length <= 4 || result.ContainsKey(name)) continue;
            try
            {
                if (Decode(files, name, level, globals) is { } texture) result[name] = texture;
            }
            catch (OniFormatException)
            {
                // Undecodable: left out like a missing name.
            }
        }
        return result;
    }

    /// <summary>The instance named <paramref name="fullName"/> (case ignored): the level's (placeholders resolved), else level0's.</summary>
    public static InstanceRef? Find(LevelFiles files, string fullName) => Find(files, fullName, Index(files.Level), Index(files.Globals));

    private static InstanceRef? Find(LevelFiles files, string fullName, Dictionary<string, int> level, Dictionary<string, int> globals)
    {
        if (level.TryGetValue(fullName, out int i) && files.ResolvePlaceholder(new InstanceRef(files.Level, i)) is { } local)
            return local;
        if (globals.TryGetValue(fullName, out int g) && !files.Globals.Instances[g].IsPlaceholder) return new InstanceRef(files.Globals, g);
        return null;
    }

    private static Texture? Decode(LevelFiles files, string fullName, Dictionary<string, int> level, Dictionary<string, int> globals)
    {
        string tag = fullName[..4];
        if (tag != Txmp.Id.ToString()) return null;
        return Find(files, fullName, level, globals) is { } txmp ? TextureLoader.Load(txmp) : null;
    }

    /// <summary>Every named instance of a file by name, case ignored (the first of names that differ only in case).</summary>
    private static Dictionary<string, int> Index(InstanceFile file)
    {
        var index = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var instances = file.Instances;
        for (int i = 0; i < instances.Count; i++)
            if (instances[i].Name is { } name) index.TryAdd(name, i);
        return index;
    }
}
