using System;
using System.Numerics;

namespace OniNextgen.Game.Controls;

/// <summary>
/// The crosshair and camera framing of the barrel ray (weapons.md R-Crosshair, R-BarrelFraming). The crosshair is
/// drawn where the drawn gun's barrel ray hits, projected to the screen (<see cref="Project"/>), as in Oni. The camera
/// then turns a little so that point tends to the screen centre: the wanted turn is the angle from the mouse's aim
/// direction to the barrel hit, taken fully within <see cref="FullWithin"/>, let go linearly up to
/// <see cref="ReleaseAt"/>. A barrel swung past that, or by a melee move or a reload, leaves the camera where it is for
/// up to <see cref="HoldSeconds"/>, then it goes back to the mouse's aim. The applied turn follows the wanted one through
/// two exponential stages at <see cref="Rate"/> per second, so it starts gently, a moment late, without a jerk, and the
/// barrel's sway in a run or a hit point jumping between near and far walls hardly shows. The turn rotates the rendered view only:
/// the aim ray (the mouse's yaw and pitch, Konoko's aim) never sees it, so the barrel hit cannot chase its own camera
/// (no feedback; the turn is bounded by <see cref="ReleaseAt"/>). Directions are camera-local: X right, Y up, −Z
/// forward (Godot). Pure C# (System.Numerics, no Godot types) so the tests can compile it.
/// </summary>
public sealed class BarrelFraming
{
    /// <summary>Below this angle (radians) between the aim direction and the barrel hit the whole angle is turned out.</summary>
    public const float FullWithin = 10 * MathF.PI / 180;

    /// <summary>From this angle (radians) on the camera does not follow the barrel.</summary>
    public const float ReleaseAt = 15 * MathF.PI / 180;

    /// <summary>How fast each of the two smoothing stages closes its gap (per second: 1 − e^(−rate·dt) of it each frame).</summary>
    public const float Rate = 3f;

    /// <summary>How long a swung barrel leaves the camera where it is (seconds): longer than a combo's single blow.</summary>
    public const float HoldSeconds = 1f;

    /// <summary>The applied turn: yaw (to the left, about camera-local Y) and pitch (up, about camera-local X), radians.</summary>
    public Vector2 Turn { get; private set; }

    private Vector2 _target, _smoothed;
    private float _held;

    /// <summary>Back to the plain view at once (reset, respawn, a cutscene camera).</summary>
    public void Clear()
    {
        Turn = _target = _smoothed = Vector2.Zero;
        _held = 0;
    }

    private static bool SwungFar(Vector3? local) =>
        local is { } d && d.LengthSquared() >= 1e-12f && MathF.Acos(Math.Clamp(-Vector3.Normalize(d).Z, -1, 1)) >= ReleaseAt;

    /// <summary>
    /// The wanted turn for the barrel hit seen along <paramref name="local"/> (from the camera, in the unturned camera's
    /// frame): its yaw and pitch, scaled by the weight (1 within <see cref="FullWithin"/> of forward, 0 from
    /// <see cref="ReleaseAt"/>); zero when there is none.
    /// </summary>
    public static Vector2 Wanted(Vector3? local)
    {
        if (local is not { } d || d.LengthSquared() < 1e-12f) return Vector2.Zero;
        d = Vector3.Normalize(d);
        float off = MathF.Acos(Math.Clamp(-d.Z, -1, 1));
        if (off >= ReleaseAt) return Vector2.Zero;
        float weight = off <= FullWithin ? 1 : (ReleaseAt - off) / (ReleaseAt - FullWithin);
        float yaw = MathF.Atan2(-d.X, -d.Z), pitch = MathF.Atan2(d.Y, MathF.Sqrt(d.X * d.X + d.Z * d.Z));
        return new Vector2(yaw, pitch) * weight;
    }

    /// <summary>
    /// One frame of <paramref name="seconds"/>: the applied turn moves toward <see cref="Wanted"/>(<paramref name="local"/>);
    /// with <paramref name="swinging"/> (a melee move or a reload) or a barrel past <see cref="ReleaseAt"/>, the wanted turn
    /// stays as it was for <see cref="HoldSeconds"/>.
    /// </summary>
    public Vector2 Update(Vector3? local, float seconds, bool swinging = false)
    {
        if (seconds <= 0) return Turn;
        if (swinging || SwungFar(local)) _held += seconds;
        else _held = 0;
        if (_held == 0 || _held > HoldSeconds) _target = Wanted(swinging ? null : local);
        float step = 1 - MathF.Exp(-Rate * seconds);
        _smoothed += (_target - _smoothed) * step;
        Turn += (_smoothed - Turn) * step;
        return Turn;
    }

    /// <summary>R-OurSight: a weapon whose class names no crosshair texture (w4, w5, w6, w9, w11) draws our own reticle.</summary>
    public static bool DrawsOurSight(bool dataHasCrosshair) => !dataHasCrosshair;

    /// <summary>
    /// R-Crosshair: where <paramref name="local"/> (a point in camera space: X right, Y up, −Z forward) shows on a
    /// <paramref name="viewport"/>-sized screen (pixels, origin top left) for a vertical field of view of
    /// <paramref name="fovYDegrees"/> (Godot's Camera3D with the height kept); null when it is behind the camera.
    /// </summary>
    public static Vector2? Project(Vector3 local, float fovYDegrees, Vector2 viewport)
    {
        if (local.Z > -1e-4f || viewport.Y <= 0) return null;
        float t = MathF.Tan(fovYDegrees * MathF.PI / 360), aspect = viewport.X / viewport.Y;
        float x = local.X / -local.Z / (t * aspect), y = local.Y / -local.Z / t;
        return new Vector2((x + 1) / 2 * viewport.X, (1 - y) / 2 * viewport.Y);
    }
}
