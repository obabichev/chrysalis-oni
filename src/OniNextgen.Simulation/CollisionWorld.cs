using System.Numerics;
using OniNextgen.Formats.Domain;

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

/// <summary>
/// The first level surface a segment touches (<see cref="ICollisionWorld.Cast"/>): the point and the surface normal
/// facing the segment's start (Oni units, world space), the fraction of the segment travelled (0 = at its start, also
/// when it starts inside geometry), the hit triangle's level texture (name without the TXMP prefix, exact case, for
/// the texture → material table; null when unknown) and the switchable piece it belongs to (null: the static level).
/// </summary>
public readonly record struct SurfaceHit(Vector3 Point, Vector3 Normal, float Fraction, string? Texture, PieceKey? Piece = null);

/// <summary>
/// Where the level's switchable pieces (doors, script groups, glass panes) are switched on and off (ruling "Switchable
/// pieces", <see cref="PieceSwitch"/>): collision worlds use <c>solid</c>, views use <c>visible</c>.
/// </summary>
public interface ILevelPieces
{
    void SetPiece(PieceKey key, bool visible, bool solid);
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

    /// <summary>
    /// The first hit of the segment from <paramref name="from"/> to <paramref name="to"/> against the shot geometry
    /// (R-ShotGeometry: what is drawn and solid, not the invisible character blockers), null when it hits nothing.
    /// Characters are never hit (their bone spheres are tested separately).
    /// </summary>
    SurfaceHit? Cast(Vector3 from, Vector3 to);

    /// <summary>
    /// The first hit of the segment against the sight geometry (R-SightGeometry: what AI sight stops at; glass and
    /// invisible barriers let it pass, walls and closed doors do not), null when it hits nothing. Characters are never
    /// hit. Worlds without a separate sight set fall back to <see cref="Cast"/>.
    /// </summary>
    SurfaceHit? CastSight(Vector3 from, Vector3 to) => Cast(from, to);

    /// <summary>
    /// <see cref="CastSight"/> as the eye sees it (R-Flare): a quad turned away from <paramref name="from"/> stops
    /// nothing, as the drawn level culls its back faces (a cutscene camera may stand behind a wall and look through
    /// it). Worlds without face sides fall back to <see cref="CastSight"/>.
    /// </summary>
    SurfaceHit? CastView(Vector3 from, Vector3 to) => CastSight(from, to);
}
