using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Formats.Domain;

/// <summary>
/// Textures the presentation finds by name instead of through a link (milestone 5a): the console screens a CONS object
/// names per state (level-objects.md §3.1), the splash screens (<c>TXMB</c>, cutscenes.md §4.7), the portrait inserts
/// (<c>TXMP</c>, §4.4) and the text pages' pictures (<c>TXMP</c> or <c>PSpc</c>, sound.md §5.5). Names are full
/// instance names (tag + name, e.g. <c>TXMP_con_WH7</c>) and are matched ignoring case — the data writes
/// <c>_con_WH7</c> for the instance <c>TXMP_CON_WH7</c> — in the level file first (a placeholder there resolves to
/// level0), then in level0. A <c>TXMB</c> (0x10 int16 width, 0x12 int16 height, 0x1C int32 count, TXMP links from
/// 0x20) is its tiles laid left to right in rows (a row is as high as its first tile), cut to its size; a <c>PSpc</c>
/// (a part specification: 9 corner pairs, its TXMP link at 0x50) is its whole texture. A name found nowhere, an
/// unknown tag or a texture that does not decode is left out (the presentation then draws nothing for it).
/// </summary>
public static class NamedTextures
{
    /// <summary>The big-texture (splash screen) and part-specification (picture) tags.</summary>
    public static readonly Tag BigTexture = Tag.Parse("TXMB"), Part = Tag.Parse("PSpc");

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
        if (tag != Txmp.Id.ToString() && tag != BigTexture.ToString() && tag != Part.ToString()) return null;
        if (Find(files, fullName, level, globals) is not { } instance) return null;
        if (tag == Txmp.Id.ToString()) return TextureLoader.Load(instance);
        if (tag == Part.ToString())
            return files.Resolve(instance, new InstanceReader(instance, Part).ReadInt32(0x50)) is { } texture ? TextureLoader.Load(texture) : null;
        return Mosaic(files, instance);
    }

    /// <summary>A TXMB's tiles put together (see the class comment); null when it has no size or no tile.</summary>
    private static Texture? Mosaic(LevelFiles files, InstanceRef txmb)
    {
        int width, height, count;
        var links = new List<int>();
        {
            var r = new InstanceReader(txmb, BigTexture);
            width = r.ReadUInt16(0x10);
            height = r.ReadUInt16(0x12);
            count = r.ReadArrayCount(0x1C, 0x20, 4);
            for (int i = 0; i < count; i++) links.Add(r.ReadInt32(0x20 + 4 * i));
        }
        if (width == 0 || height == 0) return null;
        var rgba = new byte[width * height * 4];
        int x = 0, y = 0, rowHeight = 0;
        Texture? first = null;
        foreach (int link in links)
        {
            if (y >= height) break;
            if (files.Resolve(txmb, link) is not { } instance) continue;
            var tile = TextureLoader.Load(instance);
            first ??= tile;
            if (x == 0) rowHeight = tile.Height;
            for (int ty = 0; ty < tile.Height && y + ty < height; ty++)
            {
                int columns = Math.Min(tile.Width, width - x);
                if (columns <= 0) break;
                Array.Copy(tile.Rgba, ty * tile.Width * 4, rgba, ((y + ty) * width + x) * 4, columns * 4);
            }
            x += tile.Width;
            if (x >= width)
            {
                x = 0;
                y += rowHeight;
            }
        }
        if (first is null) return null;
        return new Texture(txmb.Descriptor.Name, width, height, rgba, first.Flags, first.HasAlpha);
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
