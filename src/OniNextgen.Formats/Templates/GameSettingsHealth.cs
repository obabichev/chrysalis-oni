using OniNextgen.Formats.Container;

namespace OniNextgen.Formats.Templates;

/// <summary>One point of the health colour ramp: a health fraction and its ARGB colour.</summary>
public readonly record struct HealthRampPoint(float Fraction, uint Argb);

/// <summary>
/// The health and hypo numbers of the game settings (docs/formats/hud.md §1.1): the boosted-health limit (× the
/// maximum), the hypo's heal (× the maximum) and over-health boost, the over-hypo damage base and maximum, and the health
/// colour ramp the HUD and the hit particles use.
/// </summary>
public sealed record HealthSettings(float BoostedHealth, float HypoAmount, float HypoBoost, float OverhypoBase, float OverhypoMax,
    IReadOnlyList<HealthRampPoint> Ramp)
{
    /// <summary>The values of both data sets, for worlds without data.</summary>
    public static readonly HealthSettings Default = new(2, 0.25f, 1, 1.5f, 2.3f, new HealthRampPoint[]
    {
        new(0, 0xFFFF0000), new(0.65999997f, 0xFFFFFF00), new(0.97999996f, 0xFF13A12B), new(1, 0xFF00FF00),
    });

    /// <summary>
    /// The ramp's colour (ARGB) at <paramref name="fraction"/> = health / maximum: linear between the two points around it,
    /// each channel rounded; the end colours outside the ramp.
    /// </summary>
    public uint ColourAt(float fraction)
    {
        if (Ramp.Count == 0) return 0xFFFFFFFF;
        if (fraction <= Ramp[0].Fraction) return Ramp[0].Argb;
        for (int i = 1; i < Ramp.Count; i++)
        {
            if (fraction > Ramp[i].Fraction) continue;
            var (a, b) = (Ramp[i - 1], Ramp[i]);
            float t = b.Fraction > a.Fraction ? (fraction - a.Fraction) / (b.Fraction - a.Fraction) : 1;
            uint result = 0;
            for (int shift = 0; shift < 32; shift += 8)
            {
                float ca = (a.Argb >> shift) & 0xFF, cb = (b.Argb >> shift) & 0xFF;
                result |= (uint)Math.Clamp((int)MathF.Round(ca + (cb - ca) * t), 0, 255) << shift;
            }
            return result;
        }
        return Ramp[^1].Argb;
    }
}

/// <summary>
/// <c>ONGSgame_settings</c> health part: 0x08 float boosted health, 0x0C hypo amount, 0x10 hypo boost, 0x14 / 0x18 over-hypo
/// damage base and maximum, 0x1C uint32 ramp point count (at most 16), 0x20 float[16] fractions, 0x60 uint32[16] ARGB colours.
/// </summary>
public static class GameSettingsHealth
{
    public const int MaxRampPoints = 16;

    public static HealthSettings Read(InstanceFile level0)
    {
        if (!level0.TryFind(GameSettingsSounds.InstanceName, out int index))
            throw new OniFormatException(level0.FileName, $"{GameSettingsSounds.InstanceName} is missing");
        var r = new InstanceReader(new InstanceRef(level0, index), GameSettingsSounds.Id);
        uint count = r.ReadUInt32(0x1C);
        if (count > MaxRampPoints) throw r.Error(0x1C, $"{count} health colour points, at most {MaxRampPoints}");
        var ramp = new HealthRampPoint[count];
        for (int i = 0; i < count; i++) ramp[i] = new HealthRampPoint(r.ReadSingle(0x20 + 4 * i), r.ReadUInt32(0x60 + 4 * i));
        return new HealthSettings(r.ReadSingle(0x08), r.ReadSingle(0x0C), r.ReadSingle(0x10), r.ReadSingle(0x14), r.ReadSingle(0x18), ramp);
    }
}
