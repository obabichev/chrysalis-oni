namespace OniNextgen.Simulation;

/// <summary>The original's distance and loudness curves (sound.md §6.2; R-SndUnits, R-SndVolume), for the sound player.</summary>
public static class SoundMath
{
    /// <summary>R-SndUnits: the data's sound distances are in feet; a foot is three world units.</summary>
    public const float UnitsPerFoot = 3;

    /// <summary>R-SndVolume: the loudest a volume above 1 gets.</summary>
    public const float MaxDecibels = 6;

    /// <summary>R-SndVolume: a volume at or below this is silent.</summary>
    public const float SilentVolume = 0.05f;

    /// <summary>
    /// The distance factor at <paramref name="distance"/> world units: 1 within the full-volume radius, 0 at and beyond
    /// the silent radius, linear between (radii in the data's feet).
    /// </summary>
    public static float DistanceFactor(float distance, float fullFeet, float silentFeet)
    {
        float full = fullFeet * UnitsPerFoot, silent = silentFeet * UnitsPerFoot;
        if (distance <= full) return 1;
        if (distance >= silent) return 0;
        return 1 - (distance - full) / (silent - full);
    }

    /// <summary>
    /// R-SndVolume (the Windows build): a volume v above 0.05 is attenuated by 33.3 dB × (1 − v) (0.5 → −16.65 dB); at
    /// or below 0.05 it is silent (−∞); above 1 it gains, at most +6 dB.
    /// </summary>
    public static float ToDecibels(float volume) =>
        volume <= SilentVolume ? float.NegativeInfinity : MathF.Min(MaxDecibels, -33.3f * (1 - volume));
}
