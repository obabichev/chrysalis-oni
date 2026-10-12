namespace OniNextgen.Simulation;

/// <summary>Tunable constants of the controller, in Oni units and ticks (60 per second). Rule names refer to docs/formats/movement.md.</summary>
public sealed record ControllerSettings
{
    /// <summary>Capsule radius (spec §8.5: about 3–4 units, tuned by feel).</summary>
    public float Radius { get; init; } = 3.5f;

    /// <summary>Floors up to this far above the feet are stepped onto; the capsule floats this high (spec §8.2: about 4).</summary>
    public float StepUp { get; init; } = 4f;

    /// <summary>Floors up to this far below the feet keep the character on the ground; farther down she falls.</summary>
    public float StepDown { get; init; } = 4f;

    /// <summary>R-Capsule: capsule top = this × the current pelvis height (Konoko: 17.1 tall at pelvis 9.32).</summary>
    public float HeightPerPelvis { get; init; } = 1.85f;

    /// <summary>The class's body size (midpoint of its ONCC range); scales root motion and pelvis heights.</summary>
    public float BodyScale { get; init; } = 1f;

    /// <summary>R-Random: seed of the per-character random choice among equal candidates.</summary>
    public int Seed { get; init; } = 1;
}
