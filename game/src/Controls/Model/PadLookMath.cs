using System;
using System.Numerics;

namespace OniNextgen.Game.Controls;

/// <summary>
/// The right stick turning the play camera (milestone 6, the ruling "Mouse and pad look"): a radial dead zone of
/// <see cref="DeadZone"/> (a resting stick drifts a little; radial, so a diagonal is not cut to an axis), the travel
/// past it rescaled to 0–1 so the turn starts from zero, and full travel turning <c>radiansPerSecond</c> along the
/// stick's direction (a square gate's corners are not faster). The result is a turn "as the mouse": X right, Y down,
/// in radians for this frame; <c>invertY</c> flips the pitch only. Pure C# (System.Numerics, no Godot types) so the
/// tests can compile it.
/// </summary>
public static class PadLookMath
{
    public const float DeadZone = 0.15f;

    public static Vector2 Turn(Vector2 stick, float radiansPerSecond, bool invertY, float deltaSeconds)
    {
        float length = stick.Length();
        if (length <= DeadZone || deltaSeconds <= 0 || !float.IsFinite(length)) return Vector2.Zero;
        float travel = Math.Min(1, (length - DeadZone) / (1 - DeadZone));
        var turn = stick / length * (travel * radiansPerSecond * deltaSeconds);
        return new Vector2(turn.X, invertY ? -turn.Y : turn.Y);
    }
}
