using OniNextgen.Formats.Templates;

namespace OniNextgen.Formats.Domain;

/// <summary>What a switchable piece of the level is (ruling "Switchable pieces").</summary>
public enum PieceKind { Door, Group, Glass }

/// <summary>
/// A switchable piece: a door by its DOOR object id (the OBJC id the quads' AGQG object id and ONOA store, not the
/// script door id), a script quad group by its group id, a breakable glass pane by its quad index.
/// </summary>
public readonly record struct PieceKey(PieceKind Kind, int Id)
{
    public override string ToString() => $"{Kind} {Id}";
}

/// <summary>
/// A piece's quads (AKEV indices, ascending), the script group it belongs to (glass panes in a group, and the group
/// piece itself) and whether any of its quads is drawn (<see cref="LevelGeometryBuilder.NotRendered"/>).
/// </summary>
public sealed record LevelPiece(PieceKey Key, int[] Quads, int? Group, bool Drawn);

/// <summary>
/// The level's switchable quads split into pieces (R-DoorQuads, R-EnvShow, R-Glass): one per door, one per script
/// group (without its breakable glass) and one per breakable glass quad. Every other quad belongs to the static level.
/// </summary>
public sealed class LevelPieces
{
    private readonly Dictionary<int, PieceKey> _byQuad = new();
    private readonly Dictionary<PieceKey, LevelPiece> _byKey = new();
    private readonly Dictionary<int, List<PieceKey>> _byGroup = new();

    /// <summary>Pieces in <see cref="All"/>'s order (a group piece before its glass panes).</summary>
    public LevelPieces(IEnumerable<LevelPiece> pieces)
    {
        All = pieces.ToList();
        foreach (var piece in All)
        {
            _byKey.Add(piece.Key, piece);
            foreach (int q in piece.Quads) _byQuad.Add(q, piece.Key);
            if (piece.Group is { } group)
            {
                if (!_byGroup.TryGetValue(group, out var list)) _byGroup[group] = list = new List<PieceKey>();
                list.Add(piece.Key);
            }
        }
        Glass = All.Where(p => p.Key.Kind == PieceKind.Glass).Select(p => p.Key).ToList();
    }

    public static LevelPieces Empty { get; } = new(Array.Empty<LevelPiece>());

    /// <summary>Doors by object id, then groups by id, then glass by quad.</summary>
    public IReadOnlyList<LevelPiece> All { get; }

    /// <summary>Every breakable glass piece.</summary>
    public IReadOnlyList<PieceKey> Glass { get; }

    public LevelPiece? this[PieceKey key] => _byKey.GetValueOrDefault(key);

    /// <summary>The piece a quad belongs to; null for the static level.</summary>
    public PieceKey? Of(int quad) => _byQuad.TryGetValue(quad, out var key) ? key : null;

    /// <summary>A script group's pieces: the group piece (when it has quads besides glass) first, then its glass panes.</summary>
    public IReadOnlyList<PieceKey> InGroup(int group) =>
        _byGroup.TryGetValue(group, out var list) ? list : Array.Empty<PieceKey>();

    public bool IsBreakable(PieceKey key) => key.Kind == PieceKind.Glass && _byKey.ContainsKey(key);
}

public static class LevelPiecesBuilder
{
    /// <summary>The AGQG object type of door quads (object id = 3 &lt;&lt; 24 | DOOR object id).</summary>
    public const int DoorObjectType = 3;

    /// <summary>
    /// Splits the quads: a quad whose AGQG object is a door goes to that door's piece; else a breakable glass quad gets
    /// its own piece (in its group, if any); else a quad in a script group goes to the group's piece.
    /// <paramref name="textureNames"/> are the TXMA names (TXMP prefix included), indexed by the quads' texture slots.
    /// </summary>
    public static LevelPieces Build(EnvironmentData env, IReadOnlyDictionary<int, int> quadGroups,
        IReadOnlyList<string?> textureNames, ImpactData impacts)
    {
        var doors = new SortedDictionary<int, List<int>>();
        var groups = new SortedDictionary<int, List<int>>();
        var glass = new List<LevelPiece>();
        for (int q = 0; q < env.Quads.Length; q++)
        {
            var quad = env.Quads[q];
            if (quad.ObjectId != -1 && (int)((uint)quad.ObjectId >> 24) == DoorObjectType)
            {
                Add(doors, quad.ObjectId & 0xFFFFFF, q);
                continue;
            }
            int slot = q < env.QuadTextures.Length ? env.QuadTextures[q] : -1;
            string? texture = (uint)slot < (uint)textureNames.Count ? textureNames[slot] : null;
            int? group = quadGroups.TryGetValue(q, out int g) ? g : null;
            if (IsBreakable(texture, impacts))
                glass.Add(new LevelPiece(new PieceKey(PieceKind.Glass, q), new[] { q }, group, Drawn(env, q)));
            else if (group is { } id)
                Add(groups, id, q);
        }
        return new LevelPieces(
            doors.Select(kv => Piece(env, new PieceKey(PieceKind.Door, kv.Key), kv.Value, null))
                .Concat(groups.Select(kv => Piece(env, new PieceKey(PieceKind.Group, kv.Key), kv.Value, kv.Key)))
                .Concat(glass));
    }

    /// <summary>
    /// R-Glass: a level texture (TXMP prefix optional, exact case) is breakable when its material is Glass or a
    /// descendant of it, but not Unbreak_Glass or below.
    /// </summary>
    public static bool IsBreakable(string? texture, ImpactData impacts)
    {
        if (texture is null) return false;
        if (texture.StartsWith("TXMP", StringComparison.Ordinal)) texture = texture[4..];
        var seen = new HashSet<string>();
        for (string? m = impacts.MaterialOf(texture); m is not null && seen.Add(m); m = impacts.MaterialParents.GetValueOrDefault(m))
        {
            if (m == "Unbreak_Glass") return false;
            if (m == "Glass") return true;
        }
        return false;
    }

    private static void Add(SortedDictionary<int, List<int>> map, int key, int quad)
    {
        if (!map.TryGetValue(key, out var list)) map[key] = list = new List<int>();
        list.Add(quad);
    }

    private static LevelPiece Piece(EnvironmentData env, PieceKey key, List<int> quads, int? group) =>
        new(key, quads.ToArray(), group, quads.Any(q => Drawn(env, q)));

    private static bool Drawn(EnvironmentData env, int quad) => (env.Quads[quad].Flags & LevelGeometryBuilder.NotRendered) == 0;
}
