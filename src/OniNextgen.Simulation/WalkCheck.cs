using System.Numerics;

namespace OniNextgen.Simulation;

/// <summary>
/// The automated walk check of a scripted Play run (spec §5): records every tick and decides whether the run passed.
/// Pass: the capsule never overlaps level geometry, every tick on the ground has a floor at the feet, the run ends on a
/// floor, and (when measured) the frame rate is at least 60.
/// </summary>
public sealed class WalkCheck
{
    public const float MinimumFps = 60;

    /// <summary>The overlap test uses a capsule this much smaller on every side, so resting contact does not count.</summary>
    public const float ContactTolerance = 0.1f;

    /// <summary>A run that moved less than this (horizontally, in units) did not run: input never reached her.</summary>
    public const float MinimumTravel = 30;

    /// <summary>A run that expects a jump needs at least this many ticks in the air.</summary>
    public const int MinimumAirTicks = 20;

    private Vector3? _start;
    private readonly bool _expectJump;

    /// <param name="expectJump">The script jumps, so the run must leave the ground (the stairs climb does not).</param>
    public WalkCheck(bool expectJump = true) => _expectJump = expectJump;

    public int Ticks { get; private set; }

    /// <summary>Ticks whose capsule overlapped level geometry.</summary>
    public int InsideTicks { get; private set; }

    /// <summary>Ticks on the ground with no floor within 0.05 units of the feet.</summary>
    public int UnsupportedTicks { get; private set; }

    public int AirTicks { get; private set; }

    /// <summary>The longest fall (apex to landing), in units.</summary>
    public float LongestFall { get; private set; }

    /// <summary>Horizontal distance from the first recorded position to the last, in units.</summary>
    public float Travel { get; private set; }

    /// <summary>Height gained from the first recorded position to the last (negative: lower), in units.</summary>
    public float Climb { get; private set; }

    /// <summary>Call after every tick.</summary>
    public void Record(CharacterController c, ICollisionWorld world)
    {
        _start ??= c.PreviousPosition;
        Ticks++;
        var shape = c.Shape;
        var inner = new CharacterShape(shape.Radius - ContactTolerance, shape.Bottom + ContactTolerance, shape.Top - ContactTolerance);
        if (!world.Fits(c.Position, inner)) InsideTicks++;
        if (!c.OnFloor) AirTicks++;
        else if (world.FindFloor(c.Position, 0.05f, 0.05f) is null) UnsupportedTicks++;
        if (c.OnFloor && c.LastFallHeight > LongestFall) LongestFall = c.LastFallHeight;
        var d = c.Position - _start.Value;
        Travel = new Vector2(d.X, d.Z).Length();
        Climb = d.Y;
    }

    /// <summary>Why the run failed; empty when it passed. <paramref name="fps"/> null means not measured (headless).</summary>
    public IReadOnlyList<string> Failures(bool endedOnFloor, double? fps)
    {
        var failures = new List<string>();
        if (Ticks == 0) failures.Add("no ticks ran");
        if (InsideTicks > 0) failures.Add($"inside level geometry for {InsideTicks} ticks");
        if (UnsupportedTicks > 0) failures.Add($"no floor under the feet for {UnsupportedTicks} ticks on the ground");
        if (Ticks > 0 && Travel < MinimumTravel) failures.Add($"did not move: travelled {Travel:0.0} units, needs {MinimumTravel:0}");
        if (_expectJump && Ticks > 0 && AirTicks < MinimumAirTicks) failures.Add($"did not jump: {AirTicks} ticks in the air, needs {MinimumAirTicks}");
        if (!endedOnFloor) failures.Add("did not end on a floor");
        if (fps is { } f && f < MinimumFps) failures.Add($"{f:0} FPS");
        return failures;
    }

    public string Summary(bool endedOnFloor, double? fps)
    {
        var failures = Failures(endedOnFloor, fps);
        string verdict = failures.Count == 0 ? "ok" : "FAILED (" + string.Join("; ", failures) + ")";
        return $"{verdict} · {Ticks} ticks · travelled {Travel:0.0} units · climbed {Climb:0.0} · {AirTicks} ticks in the air · longest fall {LongestFall:0.0} · " +
               $"{InsideTicks} inside · {UnsupportedTicks} unsupported · {(endedOnFloor ? "ended on a floor" : "ended in the air")} · " +
               $"fps {(fps is { } v ? v.ToString("0") : "n/a")}";
    }
}
