using Godot;
using OniNextgen.Formats.Domain;
using OniNextgen.Simulation;

namespace OniNextgen.Game;

/// <summary>
/// The third-person camera of Play (spec §3.3): it orbits a point above Konoko, a spring arm (a sphere cast from the
/// target toward the camera) shortens when level geometry is behind it, and the target follows her smoothly. Mouse look
/// is applied directly (no smoothing). Yaw follows Godot's convention: the camera looks along (−sin yaw, 0, −cos yaw).
/// The arm is cast every rendered frame, after each follow step and each rotation (not Godot's SpringArm3D, which
/// resolves at the 60 Hz physics rate and so lags the per-frame pivot and mouse look into walls for a frame).
/// </summary>
public partial class PlayCamera : Node3D
{
    public const float MinPitch = -1.3f, MaxPitch = 0.7f;
    public const float MinDistance = 1f, MaxDistance = 8f;
    public const float MouseSensitivity = 0.003f;

    /// <summary>How fast the orbit point catches up with the target, per second (horizontal, vertical).</summary>
    public const float FollowRate = 18f, FollowRateVertical = 10f;

    /// <summary>The arm's sphere radius and how far the camera stays in front of what the sphere hit (metres).</summary>
    public const float ProbeRadius = 0.25f, Margin = 0.05f;

    private readonly PhysicsShapeQueryParameters3D _query = new()
    {
        Shape = new SphereShape3D { Radius = ProbeRadius },
        CollisionMask = LevelBuilder.LevelLayer,
    };
    private readonly Camera3D _camera = new() { Name = "Camera", Near = 0.05f, Far = 2000f, Fov = 70f };
    private bool _placed;

    public float Yaw { get; private set; }
    public float Pitch { get; private set; } = -0.25f;
    public float Distance { get; private set; } = 3.5f;

    public bool Current
    {
        get => _camera.Current;
        set => _camera.Current = value;
    }

    /// <summary>The camera itself (for its global pose).</summary>
    public Camera3D View => _camera;

    /// <summary>How far the spring arm is extended now (shorter than <see cref="Distance"/> when a wall is behind).</summary>
    public float ArmLength { get; private set; }

    public override void _Ready()
    {
        AddChild(_camera);
        Apply();
    }

    /// <summary>Releases the arm's query and sphere when the viewer quits (see <see cref="GodotCollisionWorld.Free"/>).</summary>
    public override void _ExitTree()
    {
        _query.Shape?.Dispose();
        _query.Dispose();
    }

    /// <summary>Puts the camera behind a character facing <paramref name="facing"/> (Oni yaw: forward = (sin, 0, cos)).</summary>
    public void Reset(Vector3 target, float facing)
    {
        // The camera looks along (−sin yaw, −cos yaw); looking along her forward (sin f, cos f) means yaw = f + π.
        Orbit(facing + Mathf.Pi, -0.25f, 3.5f);
        Position = target;
        _placed = true;
        UpdateArm();
    }

    public void Orbit(float yaw, float pitch, float distance)
    {
        Yaw = Mathf.Wrap(yaw, -Mathf.Pi, Mathf.Pi);
        Pitch = Mathf.Clamp(pitch, MinPitch, MaxPitch);
        Distance = Mathf.Clamp(distance, MinDistance, MaxDistance);
        Apply();
    }

    public void Look(Vector2 mouseDelta) =>
        Orbit(Yaw - mouseDelta.X * MouseSensitivity, Pitch - mouseDelta.Y * MouseSensitivity, Distance);

    public void Zoom(int steps) => Orbit(Yaw, Pitch, Distance * Mathf.Pow(1.15f, steps));

    /// <summary>Moves the orbit point toward <paramref name="target"/> (exponential smoothing; the first call snaps).</summary>
    public void Follow(Vector3 target, double delta)
    {
        if (!_placed)
        {
            Position = target;
            _placed = true;
        }
        else
        {
            float h = 1 - Mathf.Exp(-FollowRate * (float)delta), v = 1 - Mathf.Exp(-FollowRateVertical * (float)delta);
            Position = new Vector3(Mathf.Lerp(Position.X, target.X, h), Mathf.Lerp(Position.Y, target.Y, v),
                Mathf.Lerp(Position.Z, target.Z, h));
        }
        UpdateArm();
    }

    /// <summary>
    /// The camera's centre ray in Oni units (milestone 4b R-AimPoint): from the camera along its view direction, where
    /// the crosshair sits.
    /// </summary>
    public AimRay CentreRay()
    {
        var origin = _camera.GlobalPosition / OniSpace.Scale;
        var direction = -_camera.GlobalBasis.Z.Normalized();
        return new AimRay(new System.Numerics.Vector3(origin.X, origin.Y, origin.Z),
            new System.Numerics.Vector3(direction.X, direction.Y, direction.Z));
    }

    /// <summary>Excludes the character's own body from the arm's cast (replaces the body of an earlier Play).</summary>
    public void IgnoreBody(CollisionObject3D body) => _query.Exclude = new Godot.Collections.Array<Rid> { body.GetRid() };

    private void Apply()
    {
        Rotation = new Vector3(Pitch, Yaw, 0);
        UpdateArm();
    }

    /// <summary>
    /// Sweeps the arm's sphere from the orbit point toward the wanted camera position (+Z of the rotated pivot) and puts
    /// the camera where it stops, <see cref="Margin"/> short of the hit (Godot SpringArm3D's placement).
    /// </summary>
    private void UpdateArm()
    {
        float length = Distance;
        if (IsInsideTree() && GetWorld3D()?.DirectSpaceState is { } space)
        {
            var pivot = GlobalTransform;
            _query.Transform = new Transform3D(Basis.Identity, pivot.Origin);
            _query.Motion = pivot.Basis.Z.Normalized() * Distance;
            float[] fractions = space.CastMotion(_query);
            if (fractions.Length == 2) length = Distance * fractions[0];
        }
        ArmLength = length;
        _camera.Position = new Vector3(0, 0, Mathf.Max(length - Margin, 0));
    }
}
