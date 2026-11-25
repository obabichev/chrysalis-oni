using System.Numerics;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Formats.Domain;

/// <summary>
/// The level triangles characters collide with, in engine space (<see cref="OniSpace"/>), three corners per triangle.
/// <see cref="QuadCount"/> counts the quads that went in; <see cref="HiddenAtStart"/> the colliding invisible quads left out
/// because the level's start script hides their group.
/// </summary>
public sealed record LevelCollision(Vector3[] Faces, int QuadCount, int HiddenAtStart = 0)
{
    public static readonly LevelCollision Empty = new(Array.Empty<Vector3>(), 0);

    /// <summary>
    /// The colliding triangles of each switchable piece (left out of <see cref="Faces"/>): door quads unless they carry
    /// NoCharacterCollision (R-DoorQuads; the data flags them NoCollision), other pieces by the usual mask. Their
    /// texture names are null (only shots need them).
    /// </summary>
    public IReadOnlyDictionary<PieceKey, PieceFaces> Pieces { get; init; } = new Dictionary<PieceKey, PieceFaces>();

    /// <summary>
    /// R-OneWayWall: the static invisible one-sided walls (<see cref="LevelCollisionBuilder.IsOneWay"/>), left out of
    /// <see cref="Faces"/> (but counted in <see cref="QuadCount"/>). They stop a character coming at their front only;
    /// from behind she passes (collision.md §4.4).
    /// </summary>
    public Vector3[] OneWayFaces { get; init; } = Array.Empty<Vector3>();

    public int TriangleCount => Faces.Length / 3;
}

/// <summary>
/// The level triangles shots collide with (R-ShotGeometry), in engine space like <see cref="LevelCollision"/>, three
/// corners per triangle, with each triangle's level texture name (without the TXMP prefix, exact case; null when the
/// quad's texture is unknown). The Godot ray reports a face index into these triangles.
/// </summary>
public sealed record ShotCollision(Vector3[] Faces, string?[] FaceTextures)
{
    public static readonly ShotCollision Empty = new(Array.Empty<Vector3>(), Array.Empty<string?>());

    /// <summary>The shot triangles of each switchable piece (left out of <see cref="Faces"/>): every door quad (R-DoorQuads), other pieces by the usual mask.</summary>
    public IReadOnlyDictionary<PieceKey, PieceFaces> Pieces { get; init; } = new Dictionary<PieceKey, PieceFaces>();

    public int TriangleCount => Faces.Length / 3;
}

/// <summary>
/// The level triangles AI sight stops at (R-SightGeometry), in engine space like <see cref="LevelCollision"/>, three
/// corners per triangle: every drawn, non-transparent quad, so AIs see through glass and invisible barriers but not
/// through walls or closed doors. No texture names (a sight hit needs none).
/// </summary>
public sealed record SightCollision(Vector3[] Faces)
{
    public static readonly SightCollision Empty = new(Array.Empty<Vector3>());

    /// <summary>The sight triangles of each switchable piece (left out of <see cref="Faces"/>): every door quad, no glass pane, script groups by the usual mask.</summary>
    public IReadOnlyDictionary<PieceKey, PieceFaces> Pieces { get; init; } = new Dictionary<PieceKey, PieceFaces>();

    public int TriangleCount => Faces.Length / 3;
}

/// <summary>One piece's collision triangles (engine space, three corners each) and each triangle's texture name.</summary>
public sealed record PieceFaces(Vector3[] Faces, string?[] Textures)
{
    public int TriangleCount => Faces.Length / 3;
}

/// <summary>Builds a level's character collision mesh from its quads (docs/formats/collision.md §4, spec M3 §8.1).</summary>
public static class LevelCollisionBuilder
{
    /// <summary>
    /// A quad collides with characters unless it has one of these flags (mask 0x880F). Invisible quads stay in (blocker boxes,
    /// stair ramps); visible NoCharacterCollision quads (stair treads, console detail) stay out.
    /// </summary>
    public const GunkFlags NoCharacterCollision = GunkFlags.DoorFrame | GunkFlags.Ghost | GunkFlags.StairsUp
        | GunkFlags.StairsDown | GunkFlags.NoCollision | GunkFlags.NoCharacterCollision;

    public static bool Collides(GunkFlags flags) => (flags & NoCharacterCollision) == 0;

    /// <summary>
    /// R-OneWayWall (collision.md §4.4): an invisible, one-sided wall (Invisible and Vertical, not TwoSided) is a one-way
    /// gate: it stops characters that come at its front and lets them through from behind, as the original's one-sided
    /// quads do (level 13's dream lab: two such walls across the room, facing away from the player start, are the way to
    /// Muro). Drawn walls and floors stay two-sided (a modern safety: no falling through a shell seen from behind).
    /// </summary>
    public static bool IsOneWay(GunkFlags flags) =>
        (flags & (GunkFlags.Invisible | GunkFlags.Vertical | GunkFlags.TwoSided)) == (GunkFlags.Invisible | GunkFlags.Vertical);

    /// <summary>
    /// R-ShotGeometry: shots pass quads with one of these flags: not drawn (Invisible: character blockers, ramps),
    /// passable (NoCollision) or portals (Ghost, the StairsUp/Down panels; DoorFrame quads always carry one of them).
    /// Everything else stops them, NoCharacterCollision quads included (stair treads, console detail, crates).
    /// </summary>
    public const GunkFlags NoShotCollision = GunkFlags.Ghost | GunkFlags.StairsUp | GunkFlags.StairsDown
        | GunkFlags.NoCollision | GunkFlags.Invisible;

    public static bool StopsShots(GunkFlags flags) => (flags & NoShotCollision) == 0;

    /// <summary>
    /// The shot geometry: the quads that stop shots, triangulated like <see cref="Build"/>, each triangle tagged with its
    /// quad's texture name from <paramref name="textureNames"/> (the level's TXMA names; the TXMP prefix is removed).
    /// Quads with out-of-range point indices are left out.
    /// </summary>
    /// <param name="pieces">When given, the quads of each piece go to <see cref="ShotCollision.Pieces"/>: a door's
    /// quads always stop shots there (R-DoorQuads), other pieces' quads by <see cref="StopsShots"/>.</param>
    public static ShotCollision BuildShots(EnvironmentData env, IReadOnlyList<string?> textureNames, LevelPieces? pieces = null)
    {
        var main = new FaceList();
        var byPiece = new Dictionary<PieceKey, FaceList>();
        for (int index = 0; index < env.Quads.Length; index++)
        {
            var quad = env.Quads[index];
            var piece = pieces?.Of(index);
            bool stops = piece is { Kind: PieceKind.Door } || StopsShots(quad.Flags);
            if (!stops) continue;
            if (!Valid(env, quad)) continue;
            int slot = index < env.QuadTextures.Length ? env.QuadTextures[index] : -1;
            string? texture = (uint)slot < (uint)textureNames.Count ? WithoutPrefix(textureNames[slot]) : null;
            Target(main, byPiece, piece).Add(env, quad, texture);
        }
        return new ShotCollision(main.Faces.ToArray(), main.Textures.ToArray()) { Pieces = Finish(byPiece) };
    }

    /// <summary>
    /// R-SightGeometry: AI sight passes quads with one of these flags: see-through (Transparent: glass, chain-link,
    /// the transparent stair panels), not drawn (Invisible: character blockers, ramps, level 1's force fields) and the
    /// portal panels (Ghost, StairsUp/Down), which are not in the original's octree. The original's sight ray skips
    /// invisible, transparent and broken-glass quads only [L], so drawn NoCollision quads (black fills, cables) stop
    /// sight although shots pass them.
    /// </summary>
    public const GunkFlags NoSightCollision = GunkFlags.Ghost | GunkFlags.StairsUp | GunkFlags.StairsDown
        | GunkFlags.Transparent | GunkFlags.Invisible;

    public static bool BlocksSight(GunkFlags flags) => (flags & NoSightCollision) == 0;

    /// <summary>
    /// The sight geometry: the quads that block sight, triangulated like <see cref="Build"/>. Quads with out-of-range
    /// point indices are left out.
    /// </summary>
    /// <param name="pieces">When given, the quads of each piece go to <see cref="SightCollision.Pieces"/>: a door's quads
    /// always block (a closed door hides what is behind it; the piece switch opens it), a breakable glass pane never
    /// does (broken or not, R-Glass), other pieces' quads by <see cref="BlocksSight"/>.</param>
    public static SightCollision BuildSight(EnvironmentData env, LevelPieces? pieces = null)
    {
        var main = new FaceList();
        var byPiece = new Dictionary<PieceKey, FaceList>();
        for (int index = 0; index < env.Quads.Length; index++)
        {
            var quad = env.Quads[index];
            var piece = pieces?.Of(index);
            bool blocks = piece?.Kind switch
            {
                PieceKind.Door => true,
                PieceKind.Glass => false,
                _ => BlocksSight(quad.Flags),
            };
            if (!blocks || !Valid(env, quad)) continue;
            Target(main, byPiece, piece).Add(env, quad, null);
        }
        return new SightCollision(main.Faces.ToArray()) { Pieces = Finish(byPiece) };
    }

    /// <summary>The texture name as the texture → material table lists it: without the TXMP prefix.</summary>
    private static string? WithoutPrefix(string? name) =>
        name is not null && name.StartsWith("TXMP", StringComparison.Ordinal) ? name[4..] : name;

    /// <summary>
    /// Triangulates the colliding quads exactly like the render geometry (Triangle flag → corners 0, 1, 2; otherwise
    /// (0, 1, 2) and (0, 2, 3), same winding). Quads with out-of-range point indices are left out; the render geometry
    /// reports them. <paramref name="hiddenAtStart"/>: quad indices whose script group the level hides at start. Only
    /// <see cref="GunkFlags.Invisible"/> quads among them are left out: visible ones are drawn, and intro cutscenes show
    /// such groups again before the player gets control (collision.md §4.1), so what is drawn collides.
    /// </summary>
    /// <param name="pieces">When given, the quads of each piece go to <see cref="LevelCollision.Pieces"/> instead
    /// (they are not counted in <see cref="LevelCollision.QuadCount"/>): a door's quads unless NoCharacterCollision
    /// (R-DoorQuads), other pieces' quads by <see cref="Collides"/>. The start-hidden rule then only counts: hiding is
    /// the piece switch's job (<c>PieceSwitch.ApplyStartGroups</c>).</param>
    public static LevelCollision Build(EnvironmentData env, IReadOnlySet<int>? hiddenAtStart = null, LevelPieces? pieces = null)
    {
        var main = new FaceList();
        var oneWay = new FaceList();
        var byPiece = new Dictionary<PieceKey, FaceList>();
        int quads = 0, hidden = 0;
        for (int index = 0; index < env.Quads.Length; index++)
        {
            var quad = env.Quads[index];
            var piece = pieces?.Of(index);
            bool collides = piece is { Kind: PieceKind.Door }
                ? (quad.Flags & GunkFlags.NoCharacterCollision) == 0
                : Collides(quad.Flags);
            if (!collides) continue;
            bool hiddenQuad = (quad.Flags & GunkFlags.Invisible) != 0 && hiddenAtStart?.Contains(index) == true;
            if (hiddenQuad) hidden++;
            if (!Valid(env, quad)) continue;
            if (piece is not null)
            {
                Target(main, byPiece, piece).Add(env, quad, null);
                continue;
            }
            if (hiddenQuad) continue;
            quads++;
            (IsOneWay(quad.Flags) ? oneWay : main).Add(env, quad, null);
        }
        return new LevelCollision(main.Faces.ToArray(), quads, hidden) { Pieces = Finish(byPiece), OneWayFaces = oneWay.Faces.ToArray() };
    }

    private static bool Valid(EnvironmentData env, GunkQuad quad)
    {
        int corners = (quad.Flags & GunkFlags.Triangle) != 0 ? 3 : 4;
        for (int c = 0; c < corners; c++)
            if ((uint)quad.Point(c) >= (uint)env.Points.Length) return false;
        return true;
    }

    private static FaceList Target(FaceList main, Dictionary<PieceKey, FaceList> byPiece, PieceKey? piece)
    {
        if (piece is not { } key) return main;
        if (!byPiece.TryGetValue(key, out var list)) byPiece[key] = list = new FaceList();
        return list;
    }

    private static IReadOnlyDictionary<PieceKey, PieceFaces> Finish(Dictionary<PieceKey, FaceList> byPiece) =>
        byPiece.OrderBy(p => p.Key.Kind).ThenBy(p => p.Key.Id)
            .ToDictionary(p => p.Key, p => new PieceFaces(p.Value.Faces.ToArray(), p.Value.Textures.ToArray()));

    /// <summary>Triangles (three corners each) with one texture per triangle; quads split like the render geometry.</summary>
    private sealed class FaceList
    {
        public readonly List<Vector3> Faces = new();
        public readonly List<string?> Textures = new();

        public void Add(EnvironmentData env, GunkQuad quad, string? texture)
        {
            AddTriangle(env, quad, 0, 1, 2);
            Textures.Add(texture);
            if ((quad.Flags & GunkFlags.Triangle) != 0) return;
            AddTriangle(env, quad, 0, 2, 3);
            Textures.Add(texture);
        }

        private void AddTriangle(EnvironmentData env, GunkQuad quad, int a, int b, int c)
        {
            if (OniSpace.ReverseWinding) (b, c) = (c, b);
            Faces.Add(OniSpace.ToEngine(env.Points[quad.Point(a)]));
            Faces.Add(OniSpace.ToEngine(env.Points[quad.Point(b)]));
            Faces.Add(OniSpace.ToEngine(env.Points[quad.Point(c)]));
        }
    }
}
