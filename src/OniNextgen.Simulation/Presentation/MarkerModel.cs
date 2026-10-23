using System.Numerics;

namespace OniNextgen.Simulation.Presentation;

/// <summary>
/// Where the objective marker goes this frame (R-Marker): its centre on screen, whether that is the target's own projected
/// point (else it is clamped to the screen's inset ellipse, pointing at the target with <see cref="ArrowAngle"/>, radians,
/// 0 = right, clockwise), its alpha and the distance label.
/// </summary>
public readonly record struct MarkerPlacement(Vector2 Position, bool OnScreen, float ArrowAngle, float Alpha, string Distance);

/// <summary>
/// R-Marker [R, modern]: a Genshin-style objective marker. Over the target while it is on screen; otherwise clamped to an
/// ellipse inset by 8 % of the width and 10 % of the height, along the screen direction from the centre to the target
/// (mirrored when the target is behind the camera), with an arrow pointing outward. Fully visible from twice the
/// target's distance on, fading linearly to nothing at it (where the compass shows the full circle). A new target pulses
/// the icon (scale 1 → 1.3 → 1 every half second, three times).
/// </summary>
public static class MarkerModel
{
    public const float InsetX = 0.08f, InsetY = 0.10f;

    /// <summary>The target distance used when <c>target_set</c> gave none (units).</summary>
    public const float DefaultDistance = 30;

    /// <summary>How far above the flag the marker floats (units).</summary>
    public const float Height = 10;

    /// <summary>The pulse: three beats of half a second.</summary>
    public const float PulseSeconds = 0.5f, PulseScale = 0.3f;
    public const int PulseBeats = 3;

    /// <summary>Oni units per metre in the label (10 units = 1 m).</summary>
    public const float UnitsPerMetre = 10;

    /// <summary>
    /// The placement for a target projected to <paramref name="projected"/> on a screen of <paramref name="screen"/> pixels
    /// (<paramref name="behind"/>: the target is behind the camera, the projection then points the wrong way), at
    /// <paramref name="distance"/> units from the player, the target's own distance being <paramref name="minDistance"/>.
    /// </summary>
    public static MarkerPlacement Place(Vector2 screen, Vector2 projected, bool behind, float distance, float minDistance)
    {
        var centre = screen / 2;
        float a = screen.X / 2 - InsetX * screen.X, b = screen.Y / 2 - InsetY * screen.Y;
        // A target near the camera plane projects to infinity or NaN: treat it as straight behind (the ellipse's bottom).
        if (!float.IsFinite(projected.X) || !float.IsFinite(projected.Y)) (projected, behind) = (centre, true);
        var offset = projected - centre;
        if (behind) offset = -offset;
        float ellipse = offset.LengthSquared() < 1e-6f ? 0 : MathF.Sqrt(offset.X * offset.X / (a * a) + offset.Y * offset.Y / (b * b));
        bool inside = !behind && projected.X >= 0 && projected.Y >= 0 && projected.X <= screen.X && projected.Y <= screen.Y && ellipse <= 1;
        Vector2 position;
        if (inside) position = projected;
        else if (ellipse < 1e-6f) position = centre + new Vector2(0, b);   // straight behind: the bottom of the ellipse
        else position = centre + offset / ellipse;
        var outward = position - centre;
        float angle = outward.LengthSquared() < 1e-6f ? MathF.PI / 2 : MathF.Atan2(outward.Y, outward.X);
        return new MarkerPlacement(position, inside, angle, Alpha(distance, minDistance), Metres(distance));
    }

    /// <summary>1 from twice <paramref name="minDistance"/> on, linear down to 0 at it.</summary>
    public static float Alpha(float distance, float minDistance)
    {
        float d = minDistance > 0 ? minDistance : DefaultDistance;
        return Math.Clamp((distance - d) / d, 0, 1);
    }

    /// <summary>The distance label: units / 10, rounded ("12 m").</summary>
    public static string Metres(float distance)
    {
        int metres = (int)MathF.Round(distance / UnitsPerMetre, MidpointRounding.AwayFromZero);
        if (metres >= 0 && metres < MetreTexts.Length) return MetreTexts[metres] ??= $"{metres} m";   // no string per frame
        return $"{metres} m";
    }

    private static readonly string?[] MetreTexts = new string?[1000];

    /// <summary>The icon's scale <paramref name="seconds"/> after the target changed.</summary>
    public static float PulseAt(float seconds)
    {
        if (seconds < 0 || seconds >= PulseSeconds * PulseBeats) return 1;
        float phase = seconds % PulseSeconds / PulseSeconds;
        return 1 + PulseScale * MathF.Sin(MathF.PI * phase);
    }
}
