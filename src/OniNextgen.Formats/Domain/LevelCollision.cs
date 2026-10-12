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
    /// Triangulates the colliding quads exactly like the render geometry (Triangle flag → corners 0, 1, 2; otherwise
    /// (0, 1, 2) and (0, 2, 3), same winding). Quads with out-of-range point indices are left out; the render geometry
    /// reports them. <paramref name="hiddenAtStart"/>: quad indices whose script group the level hides at start. Only
    /// <see cref="GunkFlags.Invisible"/> quads among them are left out: visible ones are drawn, and intro cutscenes show
    /// such groups again before the player gets control (collision.md §4.1), so what is drawn collides.
    /// </summary>
    public static LevelCollision Build(EnvironmentData env, IReadOnlySet<int>? hiddenAtStart = null)
    {
        var faces = new List<Vector3>();
        int quads = 0, hidden = 0;
        for (int index = 0; index < env.Quads.Length; index++)
        {
            var quad = env.Quads[index];
            if (!Collides(quad.Flags)) continue;
            if ((quad.Flags & GunkFlags.Invisible) != 0 && hiddenAtStart?.Contains(index) == true)
            {
                hidden++;
                continue;
            }
            int corners = (quad.Flags & GunkFlags.Triangle) != 0 ? 3 : 4;
            bool valid = true;
            for (int c = 0; c < corners; c++) valid &= (uint)quad.Point(c) < (uint)env.Points.Length;
            if (!valid) continue;
            quads++;
            AddTriangle(faces, env, quad, 0, 1, 2);
            if (corners == 4) AddTriangle(faces, env, quad, 0, 2, 3);
        }
        return new LevelCollision(faces.ToArray(), quads, hidden);
    }

    private static void AddTriangle(List<Vector3> faces, EnvironmentData env, GunkQuad quad, int a, int b, int c)
    {
        if (OniSpace.ReverseWinding) (b, c) = (c, b);
        faces.Add(OniSpace.ToEngine(env.Points[quad.Point(a)]));
        faces.Add(OniSpace.ToEngine(env.Points[quad.Point(b)]));
        faces.Add(OniSpace.ToEngine(env.Points[quad.Point(c)]));
    }
}
