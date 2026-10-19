using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Formats.Domain;

/// <summary>
/// One aiming screen (docs/formats/weapons.md §3.2): a pose grid of (<see cref="LeftFrames"/> + 1 +
/// <see cref="RightFrames"/>) columns by (<see cref="UpFrames"/> + 1 + <see cref="DownFrames"/>) rows, frames ordered row by
/// row from high-left to low-right (the centre frame aims straight ahead; the last frame repeats). It answers base
/// animations whose aiming type is <see cref="Type"/> (Anything: every type without a screen of its own) and the
/// screen's varient. Steps are radians per column or row.
/// </summary>
public sealed record AimingScreen(Animation Animation, AnimationType Type, AnimationVarient Varient,
    float LeftStep, float RightStep, int LeftFrames, int RightFrames,
    float DownStep, float UpStep, int DownFrames, int UpFrames)
{
    public int Columns => LeftFrames + 1 + RightFrames;
    public int Rows => UpFrames + 1 + DownFrames;

    /// <summary>The grid frame of a row (0 = highest) and a column (0 = leftmost).</summary>
    public int FrameAt(int row, int column) => row * Columns + column;

    public int CentreFrame => FrameAt(UpFrames, LeftFrames);

    /// <summary>The farthest yaw to the left and to the right, the farthest pitch up and down (radians, all ≥ 0).</summary>
    public float MaxLeft => LeftStep * LeftFrames;
    public float MaxRight => RightStep * RightFrames;
    public float MaxUp => UpStep * UpFrames;
    public float MaxDown => DownStep * DownFrames;
}

public static class AimingScreenLoader
{
    /// <summary>
    /// The class's screens in TRSC order (ONCC 0xC8C), each TRAS with its decoded pose-grid TRAM. A class without a TRSC
    /// has none; unresolved TRAS or TRAM links are skipped and added to <paramref name="unresolved"/>.
    /// </summary>
    public static IReadOnlyList<AimingScreen> Load(LevelFiles files, InstanceRef oncc, ICollection<string>? unresolved = null)
    {
        var record = Oncc.Read(oncc);
        if (files.Resolve(oncc, record.AimingScreens, unresolved) is not { } trsc) return Array.Empty<AimingScreen>();
        if (trsc.Tag != Trsc.Id)
            throw new OniFormatException(oncc.File.FileName, $"aiming screens link a {trsc.Tag}, expected TRSC", oncc.Index, oncc.Tag, 0xC8C);
        var screens = new List<AimingScreen>();
        foreach (int link in Trsc.ReadScreens(trsc))
        {
            if (files.Resolve(trsc, link, unresolved) is not { } tras) continue;
            var t = Tras.Read(tras);
            if (files.Resolve(tras, t.Animation, unresolved) is not { } tram) continue;
            var animation = AnimationLoader.Load(tram);
            screens.Add(new AimingScreen(animation, animation.Header.Type, animation.Header.Varient, t.LeftStep, t.RightStep,
                t.LeftFrames, t.RightFrames, t.DownStep, t.UpStep, t.DownFrames, t.UpFrames));
        }
        return screens;
    }
}
