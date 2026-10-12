using System.Numerics;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Formats.Domain;

/// <summary>
/// The level triangles characters collide with, in engine space (<see cref="OniSpace"/>), three corners per triangle.
/// <see cref="QuadCount"/> counts the quads that went in.
/// </summary>
public sealed record LevelCollision(Vector3[] Faces, int QuadCount)
{
    public static readonly LevelCollision Empty = new(Array.Empty<Vector3>(), 0);

    public int TriangleCount => Faces.Length / 3;
}

/// <summary>Builds a level's character collision mesh from its quads (docs/formats/collision.md §4, spec M3 §8.1).</summary>
public static class LevelCollisionBuilder
{
    /// <summary>
    /// A quad collides with characters unless it has one of these flags (mask 0x880F) or is a bare Invisible quad
    /// (<see cref="IsBareInvisible"/>). Invisible blockers stay in (blocker boxes, stair ramps); visible
    /// NoCharacterCollision quads (stair treads, console detail) stay out.
    /// </summary>
    public const GunkFlags NoCharacterCollision = GunkFlags.DoorFrame | GunkFlags.Ghost | GunkFlags.StairsUp
        | GunkFlags.StairsDown | GunkFlags.NoCollision | GunkFlags.NoCharacterCollision;

    /// <summary>Flags that keep an Invisible quad in the character collision mesh (blocker boxes, ramps, AI patches).</summary>
    public const GunkFlags InvisibleBlocker = GunkFlags.NoObjectCollision | GunkFlags.Stairs | GunkFlags.Impassable;

    public static bool Collides(GunkFlags flags) => (flags & NoCharacterCollision) == 0 && !IsBareInvisible(flags);

    /// <summary>
    /// Invisible without NoObjectCollision, Stairs or Impassable. Level 1's training script makes the player cross three
    /// such quads (quad 927 across the start hall, the two forcefield planes), so the original does not let them block
    /// characters; all 219 such quads in the 14 levels carry exactly this flag set (docs/formats/collision.md §4.1).
    /// </summary>
    public static bool IsBareInvisible(GunkFlags flags) =>
        (flags & GunkFlags.Invisible) != 0 && (flags & InvisibleBlocker) == 0;

    /// <summary>
    /// Triangulates the colliding quads exactly like the render geometry (Triangle flag → corners 0, 1, 2; otherwise
    /// (0, 1, 2) and (0, 2, 3), same winding). Quads with out-of-range point indices are left out; the render geometry
    /// reports them.
    /// </summary>
    public static LevelCollision Build(EnvironmentData env)
    {
        var faces = new List<Vector3>();
        int quads = 0;
        foreach (var quad in env.Quads)
        {
            if (!Collides(quad.Flags)) continue;
            int corners = (quad.Flags & GunkFlags.Triangle) != 0 ? 3 : 4;
            bool valid = true;
            for (int c = 0; c < corners; c++) valid &= (uint)quad.Point(c) < (uint)env.Points.Length;
            if (!valid) continue;
            quads++;
            AddTriangle(faces, env, quad, 0, 1, 2);
            if (corners == 4) AddTriangle(faces, env, quad, 0, 2, 3);
        }
        return new LevelCollision(faces.ToArray(), quads);
    }

    private static void AddTriangle(List<Vector3> faces, EnvironmentData env, GunkQuad quad, int a, int b, int c)
    {
        if (OniSpace.ReverseWinding) (b, c) = (c, b);
        faces.Add(OniSpace.ToEngine(env.Points[quad.Point(a)]));
        faces.Add(OniSpace.ToEngine(env.Points[quad.Point(b)]));
        faces.Add(OniSpace.ToEngine(env.Points[quad.Point(c)]));
    }
}
