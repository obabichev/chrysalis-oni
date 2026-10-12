using System.Numerics;

namespace OniNextgen.Simulation;

/// <summary>
/// One tick of player input (spec §3.1). <see cref="Direction"/> is where the player wants to go on the ground, in Oni
/// world axes (x, z), length 0 to 1; zero means no move. The buttons are held states; the controller finds presses itself.
/// </summary>
public readonly record struct MovementIntent(Vector2 Direction, bool Walk = false, bool Sprint = false, bool Jump = false,
    bool Crouch = false)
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
