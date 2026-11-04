using OniNextgen.Formats.Textures;

namespace OniNextgen.Simulation.Presentation;

/// <summary>How a particle's quad meets what lies behind it (particles.md R-Blend).</summary>
public enum ParticleBlendMode
{
    /// <summary>Adds its light: order does not matter, and it can only brighten.</summary>
    Additive,

    /// <summary>Normal alpha: covers what lies behind it, so it can darken, and must be drawn back to front.</summary>
    Alpha,
}

/// <summary>
/// The blend a particle's texture asks for and the order alpha quads are drawn in, without Godot (particles.md R-Blend).
/// PAR3 has no blend field, so the texture decides, as for decals and level quads. Presentation only.
/// </summary>
public static class ParticleBlend
{
    /// <summary>Drawn after the level's see-through surfaces and decals: smoke does not end up under a decal behind it.</summary>
    public const int AlphaPriority = 1;

    /// <summary>Drawn after the alpha quads: a fire's glow is not dimmed by its own smoke, and no glow flickers as the two swap.</summary>
    public const int AdditivePriority = 2;

    /// <summary>The mode of a texture by its flags; null (it does not exist or did not decode) keeps the white placeholder additive.</summary>
    public static ParticleBlendMode Of(TextureFlags? flags) =>
        flags is { } f && (f & TextureFlags.AdditiveBlend) == 0 ? ParticleBlendMode.Alpha : ParticleBlendMode.Additive;

    /// <summary>
    /// Sorts the first <paramref name="count"/> quads back to front: <paramref name="depths"/> are their distances along the
    /// view (overwritten), <paramref name="order"/> receives their indices, farthest first.
    /// </summary>
    public static void BackToFront(float[] depths, int[] order, int count)
    {
        for (int i = 0; i < count; i++)
        {
            order[i] = i;
            depths[i] = -depths[i];
        }
        Array.Sort(depths, order, 0, count);
    }

    /// <summary>
    /// Godot's <c>sorting_offset</c> that makes a batch whose mesh box is centred on the world origin sort as if it stood at
    /// <paramref name="meanDepth"/> (the mean of its quads' positions dotted with the view direction): Godot sorts by the
    /// distance of the box's centre from the camera plane minus the offset.
    /// </summary>
    public static float SortingOffset(float meanDepth) => -meanDepth;
}
