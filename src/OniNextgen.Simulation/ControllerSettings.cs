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

    /// <summary>
    /// R-LandReach: falling, a floor under the foot square up to this far above the feet catches her and she lands on it
    /// (the original bumps a falling character up to 6 units onto a floor its foot square touches [L]).
    /// </summary>
    public float LandReach { get; init; } = 6f;

    /// <summary>R-Capsule: capsule top = this × the current pelvis height (Konoko: 17.1 tall at pelvis 9.32).</summary>
    public float HeightPerPelvis { get; init; } = 1.85f;

    /// <summary>R-Turn: degrees per tick while moving (720°/s) and while turning in place (540°/s).</summary>
    public float TurnRateMoving { get; init; } = 12f;
    public float TurnRateStanding { get; init; } = 9f;

    /// <summary>R-FaceTurn: degrees per tick she turns toward her facing (combat stance: the camera heading; 900°/s, Oni turned with the mouse).</summary>
    public float FaceTurnRate { get; init; } = 15f;

    /// <summary>R-MouseTurn: standing, a mouse turn plays the standing turn while the facing is more than this off (degrees).</summary>
    public float MouseTurnAngle { get; init; } = 2f;

    /// <summary>R-Turn: from standing, a turn of more than this plays the turn-in-place animation first…</summary>
    public float TurnInPlaceAngle { get; init; } = 100f;

    /// <summary>…until the facing is within this of the wanted direction.</summary>
    public float StartAngle { get; init; } = 30f;

    /// <summary>
    /// R-Buffer: a jump or crouch press stays wanted on the press tick and for this many ticks after it, so a press made up
    /// to this many ticks before an animation ends is still served; starting the move (or a plain crouch) uses it up.
    /// </summary>
    public int InputBufferTicks { get; init; } = 8;

    /// <summary>R-Sprint: releasing and pressing a direction again within this many ticks starts a sprint.</summary>
    public int SprintTapTicks { get; init; } = 15;

    /// <summary>The class's body size (midpoint of its ONCC range); scales root motion and pelvis heights.</summary>
    public float BodyScale { get; init; } = 1f;

    /// <summary>R-Random: seed of the per-character random choice among equal candidates.</summary>
    public int Seed { get; init; } = 1;

    public AirPhysics Air { get; init; } = AirPhysics.Konoko;

    /// <summary>
    /// R-FlipPhysics option: a flip restarts the jump-hold lift once per jump ("higher and farther", tutorial). Off: the
    /// flip only tucks the body and the capsule (the faithful default, spec §7 item 7).
    /// </summary>
    public bool FlipLift { get; init; }
}
