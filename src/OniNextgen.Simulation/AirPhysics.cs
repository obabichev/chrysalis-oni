using OniNextgen.Formats.Templates;

namespace OniNextgen.Simulation;

/// <summary>
/// A class's air constants from its ONCC (docs/formats/movement.md §5.1), in Oni units and ticks. Defaults are
/// Konoko's (AE = vanilla).
/// </summary>
public sealed record AirPhysics(float Gravity, float JumpVelocity, float MaxFallSpeed, float JetpackAcceleration,
    int JetpackTicks, float SafeFallHeight, float LethalFallHeight)
{
    public static readonly AirPhysics Konoko = new(0.06f, 1.1f, -4f, 0.03f, 20, 45f, 135f);

    public static AirPhysics From(OnccAir air) => new(air.JumpGravity, air.JumpStartVelocity, air.MaxVelocity,
        air.JetpackAcceleration, air.JetpackTimer, air.MaxNoDamageFallingHeight, air.MaxDamageFallingHeight);
}
