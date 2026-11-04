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
/// </summary>
public readonly record struct MovementIntent(Vector2 Direction, bool Walk = false, bool Sprint = false, bool Jump = false,
    bool Crouch = false, Vector2? Face = null, bool MouseTurn = false, bool FreeMove = false, bool AnySideStart = false)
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

/// <summary>A move or attack direction relative to the character's facing (throws-and-inputs.md §3).</summary>
public enum MoveDirection { None, Forward, Back, Left, Right }

public static class MoveDirections
{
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
        const float side = 67.5f * MathF.PI / 180f;
        if (a <= side) return MoveDirection.Forward;
        if (a >= MathF.PI - side) return MoveDirection.Back;
        return angle > 0 ? MoveDirection.Left : MoveDirection.Right;
    }
}
