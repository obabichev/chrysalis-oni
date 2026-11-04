using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Formats.Domain;

/// <summary>
/// A character class ready to show: body, one texture per part, merged animations and the idle. Textures may be null
/// (missing or undecodable); Idle is null when the collection is unresolved or has no standing idle.
/// </summary>
public sealed class Character
{
    /// <summary>The class name without the ONCC prefix, e.g. konoko_generic.</summary>
    public required string ClassName { get; init; }
    public required InstanceRef Source { get; init; }
    public required Body Body { get; init; }
    public required IReadOnlyList<Texture?> Textures { get; init; }
    public required IReadOnlyList<string?> TextureNames { get; init; }
    public required AnimationSet Animations { get; init; }
    public required Animation? Idle { get; init; }

    /// <summary>Uniform scale: the midpoint of the class's body size range (spec §8.9).</summary>
    public required float BodyScale { get; init; }

    /// <summary>The class's blob shadow (characters.md "Shadow") and its decoded texture (null: it does not load).</summary>
    public OnccShadow Shadow { get; init; } = OnccShadow.None;
    public Texture? ShadowTexture { get; init; }

    public required IReadOnlyList<LoadIssue> Issues { get; init; }
    public required IReadOnlyList<string> UnresolvedPlaceholders { get; init; }

    /// <summary>The idle at frame 0, or the rest pose when there is no idle.</summary>
    public Pose IdlePose => Idle is null ? Pose.Rest : PoseSampler.SampleFrame(Idle, 0);
}

/// <summary>Shares decoded bodies and textures between the characters of one load (many classes reuse them).</summary>
public sealed class CharacterLoadCache
{
    private readonly Dictionary<InstanceRef, Body> _bodies = new();
    private readonly Dictionary<InstanceRef, Texture> _textures = new();

    internal Body Body(LevelFiles files, InstanceRef bodySet)
    {
        if (!_bodies.TryGetValue(bodySet, out var body)) _bodies[bodySet] = body = BodyLoader.Load(files, bodySet);
        return body;
    }

    internal Texture Texture(InstanceRef texture)
    {
        if (!_textures.TryGetValue(texture, out var decoded)) _textures[texture] = decoded = TextureLoader.Load(texture);
        return decoded;
    }
}

public static class CharacterLoader
{
    public const string ClassPrefix = "ONCC";

    /// <summary>The class instance by name (without prefix): first in the level file, then in level0.</summary>
    public static InstanceRef? Find(LevelFiles files, string className)
    {
        string name = ClassPrefix + className;
        if (files.Level.TryFind(name, out int i)) return new InstanceRef(files.Level, i);
        if (files.Globals.TryFind(name, out int g)) return new InstanceRef(files.Globals, g);
        return null;
    }

    public static string ClassName(string instanceName) =>
        instanceName.StartsWith(ClassPrefix, StringComparison.Ordinal) ? instanceName[ClassPrefix.Length..] : instanceName;

    /// <summary>
    /// Builds a character. A missing body is always a format error. Undecodable textures and animation data are issues
    /// in lenient mode and errors in strict mode. Unresolved placeholders (e.g. vanilla level 18's
    /// TRACTanker_animations) are counted, never errors.
    /// </summary>
    public static Character Load(LevelFiles files, InstanceRef classInstance, LoadOptions? options = null,
        CharacterLoadCache? cache = null)
    {
        options ??= new LoadOptions();
        cache ??= new CharacterLoadCache();
        var issues = new List<LoadIssue>();
        var unresolved = new List<string>();
        var record = Oncc.Read(classInstance);
        string className = ClassName(classInstance.Descriptor.Name ?? $"#{classInstance.Index}");

        var body = cache.Body(files, Required.Link(files, classInstance, record.BodySet, "body set (TRBS)"));

        var textureList = Required.Link(files, classInstance, record.BodyTextures, "body textures (TRMA)");
        var links = Trma.Read(textureList);
        if (links.Length != Bones.Count)
            Problem(new OniFormatException(textureList.File.FileName, $"{links.Length} textures, expected {Bones.Count}",
                textureList.Index, textureList.Tag, 0x1E));
        var textures = new Texture?[Bones.Count];
        var names = new string?[Bones.Count];
        for (int i = 0; i < Math.Min(links.Length, Bones.Count); i++)
        {
            names[i] = files.LinkedDescriptor(textureList, links[i])?.Name;
            if (files.Resolve(textureList, links[i], unresolved) is not { } texture) continue;
            try
            {
                textures[i] = cache.Texture(texture);
            }
            catch (OniFormatException ex) when (!options.Strict)
            {
                issues.Add(new LoadIssue(ex.Message));
            }
        }

        var animations = AnimationSet.Empty;
        Animation? idle = null;
        if (files.Resolve(classInstance, record.Animations, unresolved) is { } collection)
        {
            try
            {
                animations = AnimationSetLoader.Load(files, collection, unresolved);
                if (animations.FindIdle() is { } entry) idle = AnimationLoader.Load(entry.Instance);
                else issues.Add(new LoadIssue($"{classInstance}: no standing idle animation in {collection.Descriptor.Name}"));
            }
            catch (OniFormatException ex) when (!options.Strict)
            {
                issues.Add(new LoadIssue(ex.Message));
            }
        }
        else if (record.Animations == 0)
        {
            issues.Add(new LoadIssue($"{classInstance}: no animation collection"));
        }

        float scale = (record.MinBodySize + record.MaxBodySize) / 2;
        if (!float.IsFinite(scale) || scale <= 0)
        {
            Problem(new OniFormatException(classInstance.File.FileName,
                $"body size range {record.MinBodySize}..{record.MaxBodySize} is not positive", classInstance.Index,
                classInstance.Tag, 0xC60));
            scale = 1;
        }

        var shadow = Oncc.ReadShadow(classInstance);
        Texture? shadowTexture = null;
        if (files.Resolve(classInstance, shadow.Texture, unresolved) is { } blob)
        {
            try
            {
                shadowTexture = cache.Texture(blob);
            }
            catch (OniFormatException ex) when (!options.Strict)
            {
                issues.Add(new LoadIssue(ex.Message));
            }
        }

        return new Character
        {
            ClassName = className,
            Source = classInstance,
            Body = body,
            Textures = textures,
            TextureNames = names,
            Animations = animations,
            Idle = idle,
            BodyScale = scale,
            Shadow = shadow,
            ShadowTexture = shadowTexture,
            Issues = issues,
            UnresolvedPlaceholders = unresolved.Distinct().ToList(),
        };

        void Problem(OniFormatException error)
        {
            if (options.Strict) throw error;
            issues.Add(new LoadIssue(error.Message));
        }
    }
}

/// <param name="Level">The file holding the class: 0 for level0_Final, otherwise the level number.</param>
public sealed record CharacterClassEntry(string Name, int Level);

public static class CharacterCatalog
{
    /// <summary>
    /// Every character class once, by name, from the first file that has it (level0 first, then levels in order).
    /// AE keeps all classes in level0; vanilla repeats them per level.
    /// </summary>
    public static IReadOnlyList<CharacterClassEntry> List(GameData data)
    {
        var result = new List<CharacterClassEntry>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (int n in new[] { 0 }.Concat(data.LevelNumbers))
        {
            using var opened = n == 0 ? null : InstanceFile.Open(data.FilePath(n));
            var file = opened ?? data.Globals;
            foreach (var d in file.Instances.Where(d => d.Tag == Oncc.Id && !d.IsPlaceholder && d.Name is not null))
            {
                string name = CharacterLoader.ClassName(d.Name!);
                if (seen.Add(name)) result.Add(new CharacterClassEntry(name, n));
            }
        }
        return result.OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }
}
