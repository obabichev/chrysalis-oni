using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Simulation;

/// <summary>
/// What the movement rules need of one animation (docs/formats/movement.md §1–2): its lookup key, timing, atomic range,
/// shortcuts and root motion. <see cref="Source"/> is the decoded animation used for posing; unit tests leave it null.
/// </summary>
public sealed class MoveAnimation
{
    /// <summary>The TRAM name, e.g. TRAMKONOKOrun_lt.</summary>
    public required string Name { get; init; }
    public required AnimationType Type { get; init; }
    public required AnimationState FromState { get; init; }
    public required AnimationState ToState { get; init; }
    public AnimationVarient Varient { get; init; }

    /// <summary>The collection weight of the primary key (shortcut keys always weigh 100).</summary>
    public int Weight { get; init; } = 100;
    public required int FrameCount { get; init; }

    /// <summary>Frames in [AtomicStart, AtomicEnd] cannot be interrupted; "none" is stored as 1..0, "all" as 0..65535.</summary>
    public int AtomicStart { get; init; } = 1;
    public int AtomicEnd { get; init; }

    /// <summary>Blend length (frames) into whatever follows through a primary key; 0 = the default.</summary>
    public int EndInterpolation { get; init; }
    public IReadOnlyList<TramShortcut> Shortcuts { get; init; } = Array.Empty<TramShortcut>();

    /// <summary>Horizontal root move from frame f to f + 1 in the character frame (+Z forward, +X left), one per frame.</summary>
    public required Vector2[] Velocities { get; init; }

    /// <summary>Pelvis height above the floor point, one per frame.</summary>
    public required float[] Heights { get; init; }
    public AnimationFlags Flags { get; init; }
    public Animation? Source { get; init; }

    public string ShortName => Name.StartsWith("TRAM", StringComparison.Ordinal) ? Name[4..] : Name;

    public bool IsAtomicAt(int frame) => frame >= AtomicStart && frame <= AtomicEnd;

    public static MoveAnimation FromAnimation(Animation animation, int weight)
    {
        var h = animation.Header;
        return new MoveAnimation
        {
            Name = animation.Name,
            Type = h.Type,
            FromState = h.FromState,
            ToState = h.ToState,
            Varient = h.Varient,
            Weight = weight,
            FrameCount = animation.FrameCount,
            AtomicStart = h.AtomicStart,
            AtomicEnd = h.AtomicEnd,
            EndInterpolation = h.EndInterpolation,
            Shortcuts = animation.Gameplay.Shortcuts,
            Velocities = animation.Velocities,
            Heights = animation.Heights ?? new float[animation.FrameCount],
            Flags = h.Flags,
            Source = animation,
        };
    }

    public override string ToString() => ShortName;
}
