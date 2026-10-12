using Godot;

namespace OniNextgen.Game;

/// <summary>
/// The third-person camera of Play (spec §3.3): it orbits a point above Konoko, a spring arm (a sphere cast from the
/// target toward the camera) shortens when level geometry is behind it, and the target follows her smoothly. Mouse look
/// is applied directly (no smoothing). Yaw follows Godot's convention: the camera looks along (−sin yaw, 0, −cos yaw).
/// </summary>
public partial class PlayCamera : Node3D
{
    public const float MinPitch = -1.3f, MaxPitch = 0.7f;
    public const float MinDistance = 1f, MaxDistance = 8f;
    public const float MouseSensitivity = 0.003f;

    /// <summary>How fast the orbit point catches up with the target, per second (horizontal, vertical).</summary>
    public const float FollowRate = 18f, FollowRateVertical = 10f;

    private readonly SpringArm3D _arm = new()
    {
        Name = "SpringArm",
        Shape = new SphereShape3D { Radius = 0.25f },
        CollisionMask = LevelBuilder.LevelLayer,
        Margin = 0.05f,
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
    public float ArmLength => _arm.GetHitLength();

    public override void _Ready()
    {
        AddChild(_arm);
        _arm.AddChild(_camera);
        Apply();
    }

    /// <summary>Puts the camera behind a character facing <paramref name="facing"/> (Oni yaw: forward = (sin, 0, cos)).</summary>
    public void Reset(Vector3 target, float facing)
    {
        // The camera looks along (−sin yaw, −cos yaw); looking along her forward (sin f, cos f) means yaw = f + π.
        Orbit(facing + Mathf.Pi, -0.25f, 3.5f);
        Position = target;
        _placed = true;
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
            return;
        }
        float h = 1 - Mathf.Exp(-FollowRate * (float)delta), v = 1 - Mathf.Exp(-FollowRateVertical * (float)delta);
        Position = new Vector3(Mathf.Lerp(Position.X, target.X, h), Mathf.Lerp(Position.Y, target.Y, v), Mathf.Lerp(Position.Z, target.Z, h));
    }

    /// <summary>Excludes the character's own body from the spring arm's cast.</summary>
    public void IgnoreBody(CollisionObject3D body) => _arm.AddExcludedObject(body.GetRid());

    private void Apply()
    {
        Rotation = new Vector3(Pitch, Yaw, 0);
        _arm.SpringLength = Distance;
    }
}
