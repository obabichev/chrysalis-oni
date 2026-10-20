using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Formats.Domain;

/// <summary>
/// What script control reads about a level's characters besides their placements (scripted-characters.md §1): patrol
/// paths by name (<c>ai2_dopath</c>) and by PatrolId (CHAR jobs), neutral behaviours by id, legacy setups by script id
/// (<c>chr_create</c>) and the corpse array.
/// </summary>
public sealed class LevelCharacterData
{
    public required IReadOnlyDictionary<string, PatrolPath> PathsByName { get; init; }
    public required IReadOnlyDictionary<int, PatrolPath> PathsById { get; init; }
    public required IReadOnlyDictionary<int, NeutralBehavior> Neutrals { get; init; }
    public required IReadOnlyDictionary<int, LegacySetup> LegacySetups { get; init; }
    public required CorpseArray Corpses { get; init; }
    public required IReadOnlyList<LoadIssue> Issues { get; init; }

    public static LevelCharacterData Empty { get; } = new()
    {
        PathsByName = new Dictionary<string, PatrolPath>(),
        PathsById = new Dictionary<int, PatrolPath>(),
        Neutrals = new Dictionary<int, NeutralBehavior>(),
        LegacySetups = new Dictionary<int, LegacySetup>(),
        Corpses = CorpseArray.Empty,
        Issues = Array.Empty<LoadIssue>(),
    };
}

public static class LevelCharacterDataLoader
{
    /// <summary>The level BINAs holding the PATR and NEUT object lists.</summary>
    public const string PathBinaryName = "BINACJBOPatrol Path", NeutralBinaryName = "BINACJBONeutral";

    /// <summary>
    /// Reads the level's paths, neutral behaviours, legacy setups (ONLV → AISA) and corpses (ONLV → CRSA). Lenient unless
    /// <see cref="LoadOptions.Strict"/>: a list or record that fails to read is an issue and is left out; a duplicate
    /// name or id is an issue and the first one is kept.
    /// </summary>
    public static LevelCharacterData Load(LevelFiles files, LoadOptions? options = null)
    {
        options ??= new LoadOptions();
        var issues = new List<LoadIssue>();
        string file = files.Level.FileName;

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

        var pathsByName = new Dictionary<string, PatrolPath>(StringComparer.Ordinal);
        var pathsById = new Dictionary<int, PatrolPath>();
        foreach (var path in ReadList(files.Level, PathBinaryName, ScriptCharacterReaders.Path, ScriptCharacterReaders.ReadPath, options, issues))
        {
            if (!pathsByName.TryAdd(path.Name, path)) issues.Add(new LoadIssue($"{file}: duplicate path name {path.Name}"));
            if (!pathsById.TryAdd(path.PatrolId, path)) issues.Add(new LoadIssue($"{file}: duplicate patrol id {path.PatrolId}"));
        }
        var neutrals = new Dictionary<int, NeutralBehavior>();
        foreach (var n in ReadList(files.Level, NeutralBinaryName, ScriptCharacterReaders.Neutral, ScriptCharacterReaders.ReadNeutral, options, issues))
            if (!neutrals.TryAdd(n.NeutralId, n)) issues.Add(new LoadIssue($"{file}: duplicate neutral id {n.NeutralId}"));

        var setups = new Dictionary<int, LegacySetup>();
        var corpses = CorpseArray.Empty;
        var onlvIndex = files.Level.Instances.FirstOrDefault(d => d.Tag == Onlv.Id && !d.IsPlaceholder)?.Index;
        if (onlvIndex is { } index)
        {
            var onlvRef = new InstanceRef(files.Level, index);
            var onlv = Onlv.Read(onlvRef);
            if (Lenient(() => files.Resolve(onlvRef, onlv.LegacySetups), null, "legacy setups (AISA)") is { } aisa)
                foreach (var s in Lenient(() => ScriptCharacterReaders.ReadLegacySetups(aisa, files), Array.Empty<LegacySetup>(), "legacy setups (AISA)"))
                    if (!setups.TryAdd(s.ScriptId, s)) issues.Add(new LoadIssue($"{file}: duplicate legacy script id {s.ScriptId}"));
            if (Lenient(() => files.Resolve(onlvRef, onlv.Corpses), null, "corpses (CRSA)") is { } crsa)
                corpses = Lenient(() => ScriptCharacterReaders.ReadCorpses(crsa, files), corpses, "corpses (CRSA)");
        }

        return new LevelCharacterData
        {
            PathsByName = pathsByName,
            PathsById = pathsById,
            Neutrals = neutrals,
            LegacySetups = setups,
            Corpses = corpses,
            Issues = issues,
        };
    }

    private static IReadOnlyList<T> ReadList<T>(InstanceFile level, string binaryName, Tag type,
        Func<ObjcObject, string, T> read, LoadOptions options, List<LoadIssue> issues)
    {
        if (!level.TryFind(binaryName, out int index)) return Array.Empty<T>();
        var bina = new InstanceRef(level, index);
        string context = $"{level.FileName} #{index} {bina.Tag} {binaryName}";
        var result = new List<T>();
        try
        {
            foreach (var o in Objc.Parse(Bina.ReadData(bina), context).Objects.Where(o => o.Type == type))
            {
                try
                {
                    result.Add(read(o, context));
                }
                catch (OniFormatException ex) when (!options.Strict)
                {
                    issues.Add(new LoadIssue(ex.Message));
                }
            }
        }
        catch (OniFormatException ex) when (!options.Strict)
        {
            issues.Add(new LoadIssue(ex.Message));
        }
        return result;
    }
}
