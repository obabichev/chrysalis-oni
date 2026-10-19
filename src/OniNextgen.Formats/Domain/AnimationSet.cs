using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Formats.Domain;

/// <summary>
/// One animation of a class. <see cref="Instance"/> stays valid only while the files it came from are open;
/// decode it with <see cref="AnimationLoader.Load"/>.
/// </summary>
/// <param name="Depth">0 for the class's own collection, 1 for its parent, and so on.</param>
public sealed record AnimationSetEntry(string Name, InstanceRef Instance, TramHeader Header, int Weight,
    string Collection, int Depth)
{
    public AnimationType Type => Header.Type;
    public AnimationState FromState => Header.FromState;
    public AnimationState ToState => Header.ToState;
    public AnimationVarient Varient => Header.Varient;
    public bool IsOverlay => Header.IsOverlay;

    /// <summary>
    /// The victim's animation type of a throw (a ThrowSource entry with a throw part), null for every other entry: part
    /// of the merge key (R-ThrowMerge, docs/formats/weapons.md §4).
    /// </summary>
    public AnimationType? ThrowTarget { get; init; }

    /// <summary>The name without the TRAM prefix, e.g. KONOKOidle1.</summary>
    public string ShortName => Name.StartsWith("TRAM", StringComparison.Ordinal) ? Name[4..] : Name;
}

/// <summary>A class's animations merged through the TRAC parent chain (child first; spec §3.2, docs/formats/animations.md).</summary>
public sealed class AnimationSet
{
    public static readonly AnimationSet Empty = new(Array.Empty<string>(), Array.Empty<AnimationSetEntry>());

    private AnimationSet(IReadOnlyList<string> collections, IReadOnlyList<AnimationSetEntry> entries)
    {
        Collections = collections;
        Entries = entries;
    }

    /// <summary>TRAC names from the class's own collection up to the root.</summary>
    public IReadOnlyList<string> Collections { get; }

    /// <summary>The class's own entries in collection order, then each ancestor's surviving entries.</summary>
    public IReadOnlyList<AnimationSetEntry> Entries { get; }

    /// <summary>
    /// Merges collections given child first. An ancestor's entry is dropped when a nearer collection already has an
    /// entry with the same (from state, type, varient): the child's group replaces the parent's whole group. Throws are
    /// keyed by their target type too (R-ThrowMerge): a nearer plain throw does not hide an ancestor's disarm.
    /// </summary>
    public static AnimationSet Merge(IReadOnlyList<(string Collection, IReadOnlyList<AnimationSetEntry> Entries)> chain)
    {
        var merged = new List<AnimationSetEntry>();
        var taken = new HashSet<(AnimationState, AnimationType, AnimationVarient, AnimationType?)>();
        foreach (var (_, entries) in chain)
        {
            var keys = new HashSet<(AnimationState, AnimationType, AnimationVarient, AnimationType?)>();
            foreach (var entry in entries)
            {
                var key = (entry.FromState, entry.Type, entry.Varient, entry.ThrowTarget);
                if (taken.Contains(key)) continue;
                merged.Add(entry);
                keys.Add(key);
            }
            taken.UnionWith(keys);
        }
        return new AnimationSet(chain.Select(c => c.Collection).ToList(), merged);
    }

    /// <summary>
    /// The class's standing idle (spec §8.8): the first entry with type Stand, from and to state Standing and no
    /// variant. Null when the set has none.
    /// </summary>
    public AnimationSetEntry? FindIdle() => Entries.FirstOrDefault(e =>
        e.Type == AnimationType.Stand && e.FromState == AnimationState.Standing && e.ToState == AnimationState.Standing
        && e.Varient == AnimationVarient.None);

    /// <summary>Finds an entry by full (TRAMKONOKOidle1) or short (KONOKOidle1) name, ignoring case.</summary>
    public AnimationSetEntry? Find(string name) => Entries.FirstOrDefault(e =>
        string.Equals(e.Name, name, StringComparison.OrdinalIgnoreCase)
        || string.Equals(e.ShortName, name, StringComparison.OrdinalIgnoreCase));
}

public static class AnimationSetLoader
{
    /// <summary>Longest parent chain accepted; real chains have at most 4 collections.</summary>
    public const int MaxChain = 16;

    /// <summary>
    /// Follows the parent chain from <paramref name="collection"/>. Unresolved TRAM entries and parents are skipped and
    /// their names added to <paramref name="unresolved"/>; a parent loop is a format error.
    /// </summary>
    public static AnimationSet Load(LevelFiles files, InstanceRef collection, ICollection<string>? unresolved = null)
    {
        var chain = new List<(string, IReadOnlyList<AnimationSetEntry>)>();
        var seen = new HashSet<InstanceRef>();
        InstanceRef? current = collection;
        while (current is { } trac)
        {
            if (!seen.Add(trac) || chain.Count >= MaxChain)
                throw new OniFormatException(trac.File.FileName, "animation collection parent chain loops", trac.Index, trac.Tag, 0x18);
            var record = Trac.Read(trac);
            string name = trac.Descriptor.Name ?? $"{trac.File.FileName} #{trac.Index}";
            var entries = new List<AnimationSetEntry>();
            foreach (var e in record.Entries)
            {
                if (files.Resolve(trac, e.Animation, unresolved) is not { } tram) continue;
                if (tram.Tag != Tram.Id)
                    throw new OniFormatException(trac.File.FileName, $"entry links a {tram.Tag}, expected TRAM", trac.Index, trac.Tag);
                var header = Tram.ReadHeader(tram);
                entries.Add(new AnimationSetEntry(tram.Descriptor.Name ?? $"{tram.File.FileName} #{tram.Index}", tram,
                    header, e.Weight, name, chain.Count)
                {
                    ThrowTarget = (header.Flags & AnimationFlags.ThrowSource) != 0 ? Tram.ReadThrow(tram, header)?.TargetType : null,
                });
            }
            chain.Add((name, entries));
            current = files.Resolve(trac, record.Parent, unresolved);
        }
        return AnimationSet.Merge(chain);
    }
}
