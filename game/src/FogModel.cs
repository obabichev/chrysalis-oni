using System;
using System.Linq;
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
    /// out by the same factor; with <see cref="FogMode.Off"/> the far plane is always <see cref="MaxDrawDistance"/> × the level's.
    /// </summary>
    public static FogLook Look(FogState fog, FogMode mode, float drawDistance)
    {
        float k = Math.Clamp(float.IsFinite(drawDistance) ? drawDistance : 1, 1, MaxDrawDistance);
        float far = MathF.Max(fog.FarClip, NearPlane * 2);
        var (begin, end, curve, density) = Fit(fog.Start, fog.End, far, mode == FogMode.Original);
        // Off: nothing hides the far plane any more, so it moves out as far as the setting goes (review M5): the roof's
        // 90 m would otherwise end the city in a hard cut against the sky.
        if (mode == FogMode.Off) k = MaxDrawDistance;
        return new FogLook(mode != FogMode.Off, fog.Color.X, fog.Color.Y, fog.Color.Z, begin * k, end * k, curve, density, far * k);
    }

    /// <summary>
    /// Godot's depth fog parameters for the original's start, end and far plane (distances in units). The begin is the
    /// original's start distance. Otherwise (<paramref name="original"/> false, Godot's own curve) the end is the
    /// original's end and the curve 1. <paramref name="original"/>: the original's curve from its start to where it ends
    /// (its end, or the far plane) has one shape for each ratio r = that distance / the start distance (normalised, it
    /// is (1 − start/d) / (1 − 1/r)), so the end (as a fraction of that range) and the exponent come from
    /// <see cref="Shape"/>(r), a table fitted once and interpolated: the drawn fog then follows the inputs continuously,
    /// so a scripted ramp refitted every tick never pops (review I2). The density is the most fog, the original's amount
    /// at its end (in linear light for <paramref name="original"/>).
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
        var (k, curve) = Shape(stop / begin);
        return (begin, begin + (stop - begin) * k, curve, density);
    }

    /// <summary>
    /// The fitted shape for range ratio <paramref name="ratio"/> (clamped to <see cref="MinRatio"/>–<see cref="MaxRatio"/>):
    /// Godot's end as a fraction of the original's range, and the curve exponent; linear in log ratio between the table's
    /// entries.
    /// </summary>
    public static (float End, float Curve) Shape(float ratio)
    {
        var table = ShapeTable.Value;
        double x = (Math.Log(Math.Clamp(ratio, MinRatio, MaxRatio)) - Math.Log(MinRatio)) / (Math.Log(MaxRatio) - Math.Log(MinRatio)) * (table.Length - 1);
        int i = Math.Min((int)x, table.Length - 2);
        double f = x - i;
        // Interpolated in logs: both stay positive and move proportionally.
        return ((float)Math.Exp(table[i].LogEnd * (1 - f) + table[i + 1].LogEnd * f),
                (float)Math.Exp(table[i].LogCurve * (1 - f) + table[i + 1].LogCurve * f));
    }

    /// <summary>The table's range of ratios: every value the data reaches lies inside (2 in dream_lab's 75-unit fog to 100 in its closing-in).</summary>
    public const float MinRatio = 1.05f, MaxRatio = 500f;

    private const int ShapeEntries = 41;

    private static readonly Lazy<(double LogEnd, double LogCurve)[]> ShapeTable = new(BuildShapeTable);

    /// <summary>
    /// The shape table (about 0.1 s, once; Main warms it on a worker thread at start): for each ratio, from the smallest up, the end and exponent minimising
    /// <see cref="ShapeError"/>, each found by a local search started from the previous ratio's answer (it follows one
    /// solution as the ratio grows instead of jumping between rivals), then lightly smoothed.
    /// </summary>
    private static (double LogEnd, double LogCurve)[] BuildShapeTable()
    {
        var table = new (double LogEnd, double LogCurve)[ShapeEntries];
        double logEnd = 0, logCurve = Math.Log(0.4);
        for (int i = 0; i < ShapeEntries; i++)
        {
            double ratio = Math.Exp(Math.Log(MinRatio) + (Math.Log(MaxRatio) - Math.Log(MinRatio)) * i / (ShapeEntries - 1));
            (logEnd, logCurve) = Minimise((e, c) => ShapeError(Math.Exp(e), Math.Exp(c), ratio), logEnd, logCurve);
            table[i] = (logEnd, logCurve);
        }
        for (int pass = 0; pass < 2; pass++)
        {
            var smooth = ((double LogEnd, double LogCurve)[])table.Clone();
            for (int i = 1; i < ShapeEntries - 1; i++)
                smooth[i] = ((table[i - 1].LogEnd + 2 * table[i].LogEnd + table[i + 1].LogEnd) / 4,
                             (table[i - 1].LogCurve + 2 * table[i].LogCurve + table[i + 1].LogCurve) / 4);
            table = smooth;
        }
        return table;
    }

    /// <summary>Normalised distances the shape error samples: log-spaced from 10⁻⁵ of the range (the onset) and evenly over all of it.</summary>
    private static readonly double[] ShapeSamples = Enumerable.Range(0, 41).Select(i => Math.Pow(10, -5 + 5 * i / 40.0))
        .Concat(Enumerable.Range(1, 40).Select(i => i / 40.0)).Distinct().Order().ToArray();

    /// <summary>Normalised distances right past the start where the drawn fog may not set in faster than the original (review I1).</summary>
    private static readonly double[] OnsetSamples = Enumerable.Range(0, 21).Select(i => Math.Pow(10, -6 + 5 * i / 20.0)).ToArray();   // 10⁻⁶–10⁻¹, 4 a decade

    /// <summary>
    /// How far Godot's curve (end <paramref name="end"/> of the range, exponent <paramref name="curve"/>) is from the
    /// original's for range ratio <paramref name="ratio"/>, as shown toward a dark fog colour: the 8-norm of the on-screen
    /// differences (close to the largest, but smooth, so the best end and exponent move smoothly with the ratio), plus a
    /// steep penalty wherever, right past the start, the drawn fog is more than 1.5 × the original's + 0.004: an
    /// exponent far below 0.5 jumps in at the start, a line that moves with the camera.
    /// </summary>
    private static double ShapeError(double end, double curve, double ratio)
    {
        double sum = 0, penalty = 0;
        foreach (double x in ShapeSamples)
        {
            double shown = Math.Pow(Math.Max(0, 1 - Godot(x / end, curve)), 1 / Gamma);
            sum += Math.Pow(Math.Abs(shown - (1 - Normalised(x, ratio))), 8);
        }
        foreach (double x in OnsetSamples)
        {
            double drop = 1 - Math.Pow(Math.Max(0, 1 - Godot(x / end, curve)), 1 / Gamma);
            penalty = Math.Max(penalty, drop - (1.5 * Normalised(x, ratio) + 0.004));   // stricter than the bar (2 × + 0.005) so smoothing keeps under it
        }
        return Math.Pow(sum / ShapeSamples.Length, 1 / 8.0) + 10 * Math.Max(0, penalty);

        static double Godot(double t, double c)
        {
            t = Math.Clamp(t, 0, 1);
            return Math.Pow(t * t * (3 - 2 * t), c);
        }
    }

    /// <summary>The original's amount at normalised distance <paramref name="x"/> (0 = the start, 1 = the end) for range ratio <paramref name="ratio"/>.</summary>
    private static double Normalised(double x, double ratio) => (1 - 1 / (1 + x * (ratio - 1))) / (1 - 1 / ratio);

    /// <summary>A small Nelder–Mead search in two variables from (<paramref name="a"/>, <paramref name="b"/>).</summary>
    private static (double, double) Minimise(Func<double, double, double> f, double a, double b)
    {
        var p = new[] { (a, b), (a + 0.05, b), (a, b + 0.05) };
        var v = p.Select(q => f(q.Item1, q.Item2)).ToArray();
        for (int it = 0; it < 120; it++)
        {
            var order = new[] { 0, 1, 2 }.OrderBy(i => v[i]).ToArray();
            p = order.Select(i => p[i]).ToArray();
            v = order.Select(i => v[i]).ToArray();
            var c = ((p[0].Item1 + p[1].Item1) / 2, (p[0].Item2 + p[1].Item2) / 2);
            (double, double) At(double t) => (c.Item1 + t * (p[2].Item1 - c.Item1), c.Item2 + t * (p[2].Item2 - c.Item2));
            var r = At(-1);
            double fr = f(r.Item1, r.Item2);
            if (fr < v[0])
            {
                var e = At(-2);
                double fe = f(e.Item1, e.Item2);
                (p[2], v[2]) = fe < fr ? (e, fe) : (r, fr);
            }
            else if (fr < v[1]) (p[2], v[2]) = (r, fr);
            else
            {
                var k = At(0.5);
                double fk = f(k.Item1, k.Item2);
                if (fk < v[2]) (p[2], v[2]) = (k, fk);
                else
                    for (int i = 1; i < 3; i++)
                    {
                        p[i] = ((p[0].Item1 + p[i].Item1) / 2, (p[0].Item2 + p[i].Item2) / 2);
                        v[i] = f(p[i].Item1, p[i].Item2);
                    }
            }
        }
        int best = v[0] <= v[1] && v[0] <= v[2] ? 0 : v[1] <= v[2] ? 1 : 2;
        return p[best];
    }

    /// <summary>On-screen difference (toward black) of <paramref name="look"/> from the original at <paramref name="distance"/>.</summary>
    public static float ScreenDifference(float distance, FogLook look, float start, float end) =>
        MathF.Abs(MathF.Pow(MathF.Max(0, 1 - GodotAmount(distance, look)), 1 / Gamma) - (1 - Amount(distance, start, end, look.Far)));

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
