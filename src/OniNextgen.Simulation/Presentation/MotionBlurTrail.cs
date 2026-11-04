using OniNextgen.Formats.Templates;

namespace OniNextgen.Simulation.Presentation;

/// <summary>
/// R-MotionBlur (animations.md, 37 TRAMs: heavy attacks, inferred from the data): while an animation's frame lies in a
/// record's [Start, End), every Interval frames each masked bone leaves a copy of itself where it is; a copy lasts Lifetime
/// ticks, its opacity falling from Alpha / 255 to nothing. (Interval 6 with Lifetime 30 gives five spaced copies; Interval 1
/// with Lifetime 6 a short smear. Read as a count of copies, as "copies" could be, 30 would trail for three seconds.)
/// </summary>
public static class MotionBlurTrail
{
    /// <summary>Whether the record leaves copies at this frame of its animation.</summary>
    public static bool Due(in TramMotionBlur record, int frame) =>
        frame >= record.Start && frame < record.End && (frame - record.Start) % Math.Max((int)record.Interval, 1) == 0;

    /// <summary>A copy's opacity <paramref name="age"/> ticks after it was left (0 once its lifetime is over).</summary>
    public static float Opacity(in TramMotionBlur record, float age) =>
        record.Lifetime == 0 ? 0 : Math.Clamp(1 - age / record.Lifetime, 0, 1) * record.Alpha / 255f;
}
