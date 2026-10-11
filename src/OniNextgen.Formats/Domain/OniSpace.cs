using System.Numerics;

namespace OniNextgen.Formats.Domain;

/// <summary>
/// How Oni coordinates map to engine coordinates. The values are the starting assumptions; Task 11 checks
/// them visually in the viewer and pins the final values with a test.
/// </summary>
public static class OniSpace
{
    /// <summary>Engine metres per Oni unit.</summary>
    public static readonly float Scale = 0.1f;

    /// <summary>Negate Z (needed if Oni is left-handed; Godot is right-handed, Y-up).</summary>
    public static readonly bool MirrorZ = false;

    /// <summary>Godot treats clockwise triangles as front faces; Oni is assumed counter-clockwise.</summary>
    public static readonly bool ReverseWinding = true;

    /// <summary>Use (u, 1 - v) if textures turn out upside down.</summary>
    public static readonly bool FlipV = false;

    public static Vector3 ToEngine(Vector3 p) => new(p.X * Scale, p.Y * Scale, (MirrorZ ? -p.Z : p.Z) * Scale);

    public static Vector2 ToEngineUv(Vector2 uv) => FlipV ? new Vector2(uv.X, 1 - uv.Y) : uv;
}
