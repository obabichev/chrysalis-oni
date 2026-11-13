using System.Numerics;

namespace OniNextgen.Simulation;

/// <summary>
/// One tick of player input (spec §3.1). <see cref="Direction"/> is where the player wants to go on the ground, in Oni
/// world axes (x, z), length 0 to 1; zero means no move. The buttons are held states; the controller finds presses itself.
/// <see cref="Face"/> is a world direction she keeps facing (the combat stance's camera heading, an AI's target);
/// she then backs away and sidesteps with Oni's own back-run and sidestep animations instead of turning toward the
/// move. Null: she turns toward where she moves (milestone 3). <see cref="MouseTurn"/>: standing with no direction, she
/// turns toward <see cref="Face"/> with the standing-turn animations, as Oni's mouse turned her (R-MouseTurn).
/// <see cref="FreeMove"/> (<see cref="FightMovement"/>, the player's unarmed fight stance): while a direction is held
/// she moves as if there were no <see cref="Face"/>; attacks and crouch escapes still count from it and snap to it.
/// <see cref="AnySideStart"/>: a sidestep starts the way this class's animations start one (R-SideStart).
/// <see cref="Diagonal"/> (the player's brain only, R-DiagonalRun): how her body may leave <see cref="Face"/> for a
/// diagonal move; <see cref="Face"/> itself stays the camera heading every attack, throw and roll counts from.
/// </summary>
public readonly record struct MovementIntent(Vector2 Direction, bool Walk = false, bool Sprint = false, bool Jump = false,
    bool Crouch = false, Vector2? Face = null, bool MouseTurn = false, bool FreeMove = false, bool AnySideStart = false,
    DiagonalMode Diagonal = DiagonalMode.Off)
{
    public static readonly MovementIntent None = default;

    public bool Moving => Direction.LengthSquared() > 1e-4f;

    /// <summary>
    /// Turns forward/right input (−1..1 each, e.g. W/S and D/A) into a world direction relative to a camera whose yaw
    /// follows Godot's convention: the camera looks along (−sin yaw, 0, −cos yaw). Oni and engine axes coincide
    /// (<c>OniSpace.MirrorZ</c> is false), so W is always "into the screen".
    /// </summary>
    public static Vector2 FromCamera(float forward, float right, float cameraYaw)
    {
        var ahead = new Vector2(-MathF.Sin(cameraYaw), -MathF.Cos(cameraYaw));
        var side = new Vector2(MathF.Cos(cameraYaw), -MathF.Sin(cameraYaw));
        var direction = ahead * forward + side * right;
        float length = direction.Length();
        return length > 1 ? direction / length : direction;
    }
}

/// <summary>
/// R-DiagonalRun: <see cref="Off"/>, her body turns to <see cref="MovementIntent.Face"/> as always; <see cref="Run"/>,
/// a forward or back diagonal move turns it toward the move (<see cref="MoveDirections.DiagonalFacing"/>);
/// <see cref="Hold"/> (her trigger held or a shot under way), it stands on <see cref="MovementIntent.Face"/> at once from
/// a diagonal turn, so shots leave toward the screen centre.
/// </summary>
public enum DiagonalMode : byte { Off, Run, Hold }

/// <summary>A move or attack direction relative to the character's facing (throws-and-inputs.md §3).</summary>
public enum MoveDirection { None, Forward, Back, Left, Right }

public static class MoveDirections
{
    /// <summary>
    /// R-DiagonalRun (playtest d8): facing <paramref name="heading"/> (the camera's, in the stance), a move between ahead
    /// and a side (W+A, W+D) turns her body toward it, at most <see cref="MaxDiagonalTurn"/>, so she runs that way with
    /// the forward run (sprint included) instead of running straight ahead; a move between back and a side does the same
    /// with the back run. A sideways move keeps the heading (the sidestep). The aiming screen keeps a drawn weapon on the
    /// camera's aim. Without this the side half of a diagonal was dropped (a diagonal counts as its forward or back part).
    /// </summary>
    public static Vector2 DiagonalFacing(Vector2 heading, Vector2 direction)
    {
        if (direction.LengthSquared() <= 1e-4f || heading.LengthSquared() <= 1e-8f) return heading;
        float yaw = MathF.Atan2(heading.X, heading.Y);
        float angle = MathF.Atan2(direction.X, direction.Y) - yaw;
        while (angle > MathF.PI) angle -= 2 * MathF.PI;
        while (angle <= -MathF.PI) angle += 2 * MathF.PI;
        float a = MathF.Abs(angle);
        float offset;
        if (a <= SideFrom) offset = angle;
        else if (a >= MathF.PI - SideFrom) offset = angle - MathF.CopySign(MathF.PI, angle);
        else return heading;
        offset = Math.Clamp(offset, -MaxDiagonalTurn, MaxDiagonalTurn);
        return new Vector2(MathF.Sin(yaw + offset), MathF.Cos(yaw + offset));
    }

    /// <summary>R-DiagonalRun: the move turns her body off <paramref name="heading"/> (a forward or back diagonal).</summary>
    public static bool TurnsBody(Vector2 heading, Vector2 direction)
    {
        var turned = DiagonalFacing(heading, direction);
        return MathF.Abs(MathF.Atan2(turned.X, turned.Y) - MathF.Atan2(heading.X, heading.Y)) is > 1e-3f and < 2 * MathF.PI - 1e-3f;
    }

    /// <summary>R-DiagonalRun: the most her body turns from the heading for a diagonal move (45°: W+A exactly).</summary>
    public const float MaxDiagonalTurn = MathF.PI / 4;

    /// <summary>A move this far or further from ahead or back counts as sideways (<see cref="Of"/>: 67.5°).</summary>
    private const float SideFrom = 67.5f * MathF.PI / 180f;

    /// <summary>
    /// The facing-relative direction of a world direction (x, z): within 67.5° of the facing is Forward, within 67.5° of
    /// behind is Back, otherwise Left (positive angle, +X when facing +Z) or Right. Diagonals therefore count as their
    /// forward/back component (R-AttackInput); a zero vector is None.
    /// </summary>
    public static MoveDirection Of(Vector2 direction, float facing)
    {
        if (direction.LengthSquared() <= 1e-4f) return MoveDirection.None;
        float angle = MathF.Atan2(direction.X, direction.Y) - facing;
        while (angle > MathF.PI) angle -= 2 * MathF.PI;
        while (angle <= -MathF.PI) angle += 2 * MathF.PI;
        float a = MathF.Abs(angle);
        if (a <= SideFrom) return MoveDirection.Forward;
        if (a >= MathF.PI - SideFrom) return MoveDirection.Back;
        return angle > 0 ? MoveDirection.Left : MoveDirection.Right;
    }
}
