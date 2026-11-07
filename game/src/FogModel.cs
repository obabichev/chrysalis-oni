using System;
using OniNextgen.Simulation;

namespace OniNextgen.Game;

/// <summary>
/// How the level's fog is drawn (<c>[video] fog</c>, docs/formats/environment.md "Fog and draw distance"):
/// <see cref="Original"/> follows the original's curve (thick soon after its start, a long thin tail to the far plane);
/// <see cref="Modern"/> is Godot's plain depth fog between the same start and end distances; <see cref="Off"/> draws none.
/// </summary>
public enum FogMode { Original, Modern, Off }

/// <summary>
/// What the renderer is given for a <see cref="FogState"/>: whether fog is on, its colour (0–1, as the scripts set it),
/// Godot's depth fog parameters (distances in Oni units: begin, end, the curve's exponent, the density = the most fog,
/// reached at the end) and the far clip plane (Oni units). Godot's depth fog is
/// <c>pow(smoothstep(Begin, End, distance), Curve) × Density</c> (<see cref="DepthFog.GodotAmount"/>).
/// </summary>
public readonly record struct FogLook(bool Enabled, float Red, float Green, float Blue, float Begin, float End, float Curve, float Density, float Far);

/// <summary>
/// The original's fog in distances (docs/formats/environment.md "Fog and draw distance", [L]): the engine projects every
/// vertex itself and hands the card its screen depth, the perspective depth z = (f + n)/(f − n) − 2fn / ((f − n) d) for a
/// view depth d, with the near plane n = 2 units and the far plane f = <c>gs_farclipplane_set</c> (10000 before any call);
/// the card's linear fog then runs in that depth from <c>gl_fog_start</c> to <c>gl_fog_end</c>. Linear in z is
/// hyperbolic in distance: the fog starts at <see cref="Distance"/>(start), rises steeply and reaches the end value
/// (1 = the far plane) slowly. The card mixes in display (gamma) space, Godot in linear light: the fit compares what the
/// screen shows toward a dark fog colour, (1 − Godot's amount)^(1/2.2) against 1 − the original's amount.
/// Pure C# so the tests can compile it.
/// </summary>
public static class DepthFog
{
    /// <summary>The original's near clip plane (units).</summary>
    public const float NearPlane = 2f;

    /// <summary>The display gamma the original mixed in (<see cref="DepthFog"/>).</summary>
    public const float Gamma = 2.2f;

    /// <summary>The farthest the draw distance setting goes: 4 × the level's far plane.</summary>
    public const float MaxDrawDistance = 4f;

    /// <summary>The screen depth (−1 at the near plane, 1 at the far plane) of view depth <paramref name="distance"/>.</summary>
    public static float Depth(float distance, float far) =>
        (far + NearPlane) / (far - NearPlane) - 2 * far * NearPlane / ((far - NearPlane) * distance);

    /// <summary>The view depth whose screen depth is <paramref name="depth"/> (the near plane for −1 or less, infinity for its asymptote).</summary>
    public static float Distance(float depth, float far)
    {
        float a = (far + NearPlane) / (far - NearPlane), b = 2 * far * NearPlane / (far - NearPlane);
        if (depth <= -1) return NearPlane;
        return a - depth <= 1e-9f ? float.PositiveInfinity : b / (a - depth);
    }

    /// <summary>The original's fog amount (0–1, in display space) at view depth <paramref name="distance"/>.</summary>
    public static float Amount(float distance, float start, float end, float far)
    {
        if (end <= start) return Depth(distance, far) >= start ? 1 : 0;
        return Math.Clamp((Depth(distance, far) - start) / (end - start), 0, 1);
    }

    /// <summary>Godot's depth fog amount at <paramref name="distance"/> for <paramref name="look"/>.</summary>
    public static float GodotAmount(float distance, FogLook look)
    {
        float t = Math.Clamp((distance - look.Begin) / (look.End - look.Begin), 0, 1);
        return MathF.Pow(t * t * (3 - 2 * t), look.Curve) * look.Density;
    }

    /// <summary>The amount to ask a linear-light mix for so the screen shows display-space amount <paramref name="amount"/> (toward a dark colour).</summary>
    public static float LinearLight(float amount) => 1 - MathF.Pow(1 - amount, Gamma);

    /// <summary>
    /// The renderer's fog for <paramref name="fog"/>: off for <see cref="FogMode.Off"/>; otherwise the begin and end are the
    /// original's start and end distances (the end at most the far plane, where the fog then stops short of full) and,
    /// for <see cref="FogMode.Original"/>, the curve is the exponent that keeps Godot's curve closest to the original's
    /// (<see cref="Fit"/>); <see cref="FogMode.Modern"/> keeps Godot's own curve (1). The draw distance
    /// (1 = the original's far plane, up to <see cref="MaxDrawDistance"/>) moves the far plane and every fog distance
    /// out by the same factor.
    /// </summary>
    public static FogLook Look(FogState fog, FogMode mode, float drawDistance)
    {
        float k = Math.Clamp(float.IsFinite(drawDistance) ? drawDistance : 1, 1, MaxDrawDistance);
        float far = MathF.Max(fog.FarClip, NearPlane * 2);
        var (begin, end, curve, density) = Fit(fog.Start, fog.End, far, mode == FogMode.Original);
        return new FogLook(mode != FogMode.Off, fog.Color.X, fog.Color.Y, fog.Color.Z, begin * k, end * k, curve, density, far * k);
    }

    /// <summary>
    /// Godot's depth fog parameters for the original's start, end and far plane (distances in units). The begin is the
    /// original's start distance. <paramref name="original"/>: the end and the curve exponent that bring what the screen
    /// shows closest to the original toward a dark fog colour, i.e. the smallest largest difference between
    /// (1 − Godot's amount)^(1/2.2) and 1 − the original's amount over the start to the far plane (sampled densely near
    /// the start, where the original rises steepest); the end is searched between 0.15 and 2 × the original's range and
    /// the exponent between 0.02 and 3. Otherwise (Godot's own curve) the end is the original's end and the curve 1. The
    /// density is the most fog, the original's amount at its end (in linear light for <paramref name="original"/>).
    /// </summary>
    public static (float Begin, float End, float Curve, float Density) Fit(float start, float end, float far, bool original)
    {
        float begin = Distance(start, far);
        float stop = end >= 1 ? far : MathF.Min(Distance(end, far), far);
        if (!float.IsFinite(begin) || begin >= far) return (far, far + 1, 1, 0);   // no fog this side of the far plane
        if (stop <= begin + 0.01f) stop = begin + 0.01f;
        float top = Amount(stop, start, end, far);
        if (!original) return (begin, stop, 1, top);
        float density = LinearLight(top);
        if (density <= 0) return (begin, stop, 1, 0);
        Span<float> at = stackalloc float[Samples], want = stackalloc float[Samples];
        for (int i = 0; i < Samples; i++)
        {
            float u = (i + 1f) / Samples;
            at[i] = begin + (far - begin) * u * u;
            want[i] = 1 - Amount(at[i], start, end, far);
        }
        float bestEnd = stop, bestCurve = 1, bestError = float.MaxValue;
        foreach (float k in EndFactors)
        {
            float to = begin + (stop - begin) * k;
            // A coarse sweep over the exponent (log-spaced), then a finer one around the best of this end.
            float curve = 1, error = float.MaxValue;
            for (int pass = 0; pass < 2; pass++)
            {
                float lo = pass == 0 ? MathF.Log(0.02f) : MathF.Log(curve) - 0.13f, hi = pass == 0 ? MathF.Log(3f) : MathF.Log(curve) + 0.13f;
                int steps = pass == 0 ? 20 : 12;
                for (int s = 0; s <= steps; s++)
                {
                    float c = MathF.Exp(lo + (hi - lo) * s / steps), e = ScreenError(at, want, begin, to, c, density, error);
                    if (e < error) (curve, error) = (c, e);
                }
            }
            if (error < bestError) (bestEnd, bestCurve, bestError) = (to, curve, error);
        }
        return (begin, bestEnd, bestCurve, density);
    }

    /// <summary>The largest on-screen difference (toward black) of Godot's curve from <paramref name="want"/>, stopping once past <paramref name="limit"/>.</summary>
    private static float ScreenError(ReadOnlySpan<float> at, ReadOnlySpan<float> want, float begin, float end, float curve, float density, float limit)
    {
        float error = 0;
        for (int i = 0; i < at.Length && error < limit; i++)
        {
            float t = Math.Clamp((at[i] - begin) / (end - begin), 0, 1);
            float shown = MathF.Pow(MathF.Max(0, 1 - MathF.Pow(t * t * (3 - 2 * t), curve) * density), 1 / Gamma);
            error = MathF.Max(error, MathF.Abs(shown - want[i]));
        }
        return error;
    }

    /// <summary>On-screen difference (toward black) of <paramref name="look"/> from the original at <paramref name="distance"/>.</summary>
    public static float ScreenDifference(float distance, FogLook look, float start, float end) =>
        MathF.Abs(MathF.Pow(MathF.Max(0, 1 - GodotAmount(distance, look)), 1 / Gamma) - (1 - Amount(distance, start, end, look.Far)));

    private static readonly float[] EndFactors = { 0.15f, 0.2f, 0.25f, 0.3f, 0.4f, 0.5f, 0.6f, 0.75f, 0.9f, 1f, 1.25f, 1.5f, 2f };

    private const int Samples = 40;

    /// <summary><c>[video] fog</c>: <c>original</c> (or anything else), <c>modern</c>, <c>off</c>.</summary>
    public static FogMode ParseMode(string? text) => text?.Trim().ToLowerInvariant() switch
    {
        "modern" => FogMode.Modern,
        "off" => FogMode.Off,
        _ => FogMode.Original,
    };

    public static string ModeName(FogMode mode) => mode switch
    {
        FogMode.Modern => "modern",
        FogMode.Off => "off",
        _ => "original",
    };

    /// <summary>The next mode of the developer key (original → modern → off → original).</summary>
    public static FogMode Next(FogMode mode) => (FogMode)(((int)mode + 1) % 3);

    /// <summary><c>[video] draw_distance</c> within 1–<see cref="MaxDrawDistance"/> (garbage: 1, the original).</summary>
    public static float ClampDrawDistance(double value) => double.IsFinite(value) ? (float)Math.Clamp(value, 1, MaxDrawDistance) : 1;

    /// <summary>The next draw distance of the developer key (1 → 2 → 4 → 1).</summary>
    public static float NextDrawDistance(float k) => k < 2 ? 2 : k < MaxDrawDistance ? MaxDrawDistance : 1;
}
