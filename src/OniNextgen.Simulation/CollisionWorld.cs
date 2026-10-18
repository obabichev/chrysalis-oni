using System.Numerics;

namespace OniNextgen.Simulation;

/// <summary>
/// The character's collision volume relative to its feet (the floor point), in Oni units: a vertical capsule of
/// <see cref="Radius"/> from <see cref="Bottom"/> to <see cref="Top"/> above the feet. The bottom floats at the step-up
/// height, so ledges lower than that pass under it and the floor probe steps onto them (R-Step).
/// </summary>
public readonly record struct CharacterShape(float Radius, float Bottom, float Top)
{
    /// <summary>The shape shrunk by <paramref name="by"/> on every side: tests with it let touching surfaces pass.</summary>
    public CharacterShape Inset(float by) => new(Radius - by, Bottom + by, Top - by);
}

/// <summary>Where a move ended, and what stopped it.</summary>
public readonly record struct CollisionMove(Vector3 Position, bool HitWall, bool HitCeiling, bool HitFloor);

/// <summary>
/// All the controller knows about level geometry (spec §3.1). Positions are feet positions in Oni units. Implementations:
/// <see cref="BoxCollisionWorld"/> for the tests, the viewer's Godot physics world for the game.
/// </summary>
public interface ICollisionWorld
{
    /// <summary>Moves the shape by <paramref name="delta"/>, sliding along whatever it touches.</summary>
    CollisionMove Move(Vector3 feet, Vector3 delta, CharacterShape shape);

    /// <summary>
    /// The highest walkable floor (at most 60° steep) under the 3×3-unit square at the feet whose height lies in
    /// [feet.Y − <paramref name="below"/>, feet.Y + <paramref name="above"/>]; null when there is none.
    /// </summary>
    float? FindFloor(Vector3 feet, float above, float below);

    /// <summary>True when the shape at <paramref name="feet"/> overlaps no geometry.</summary>
    bool Fits(Vector3 feet, CharacterShape shape);
}
