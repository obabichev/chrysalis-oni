using System.Numerics;

namespace OniNextgen.Simulation.Presentation;

/// <summary>
/// How a sprite drawn in its particle's own frame lays its texture (particles.md R-SpriteTexture) [L]: the original
/// spans the quad along two axes of the particle's orientation, the texture's U growing along the first and its V
/// (from the image's top row, v = 0, to its bottom row) along the second. A Flat sprite uses the particle's X and Z, so
/// the image's top edge lies toward the particle's −Z: level 1's training arrows (an arrow pointing to the image top)
/// point along the dash track only this way.
/// </summary>
public static class SpriteAxes
{
    /// <summary>A Flat sprite's texture axes in the world: U along the particle's +X, V along its +Z.</summary>
    public static (Vector3 U, Vector3 V) Flat(Quaternion orientation) =>
        (Vector3.Transform(Vector3.UnitX, orientation), Vector3.Transform(Vector3.UnitZ, orientation));

    /// <summary>Where a Flat sprite's image top points: the particle's −Z.</summary>
    public static Vector3 FlatTop(Quaternion orientation) => -Flat(orientation).V;
}
