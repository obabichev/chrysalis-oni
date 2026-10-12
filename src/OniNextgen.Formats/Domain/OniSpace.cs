using System.Numerics;

namespace OniNextgen.Formats.Domain;

/// <summary>
/// How Oni coordinates map to engine coordinates. The values were checked visually in the viewer (AE level 1) and are
/// pinned by a test; the evidence is in docs/formats/environment.md, "Coordinates".
/// </summary>
public static class OniSpace
{
    /// <summary>Engine metres per Oni unit.</summary>
    public static readonly float Scale = 0.1f;

    /// <summary>Negate Z. Not needed: Oni data is right-handed like Godot (sign text reads correctly).</summary>
    public static readonly bool MirrorZ = false;

    /// <summary>Godot treats clockwise triangles as front faces; Oni front faces are counter-clockwise.</summary>
    public static readonly bool ReverseWinding = true;

    /// <summary>Use (u, 1 - v). Not needed: Oni texture V has a top origin like Godot.</summary>
    public static readonly bool FlipV = false;

    public static Vector3 ToEngine(Vector3 p) => new(p.X * Scale, p.Y * Scale, (MirrorZ ? -p.Z : p.Z) * Scale);

    public static Vector2 ToEngineUv(Vector2 uv) => FlipV ? new Vector2(uv.X, 1 - uv.Y) : uv;
}
