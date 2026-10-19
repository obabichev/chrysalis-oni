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
/// R-ShoulderCam (after the M4b feel test): while she has a weapon drawn (<see cref="Aiming"/>) the camera blends over
/// <see cref="AimBlendSeconds"/> to an over-the-shoulder framing: <see cref="ShoulderOffset"/> to the camera's right of
/// the pivot and at most <see cref="AimDistance"/> behind, so she stands left of the screen centre and the crosshair
/// (the centre) is clear of her body. The arm then sweeps sideways from the pivot to the shoulder point first (a wall on
/// the right shortens the offset), then back from there.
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

    /// <summary>R-ShoulderCam: the aim framing's offset to the camera's right of the pivot (metres).</summary>
    public const float ShoulderOffset = 0.6f;

    /// <summary>R-ShoulderCam: the aim framing's distance behind the shoulder point at most (a closer zoom is kept), metres.</summary>
    public const float AimDistance = 2.0f;

    /// <summary>R-ShoulderCam: how long the blend into and out of the aim framing takes (seconds, eased).</summary>
    public const float AimBlendSeconds = 0.25f;

    private readonly PhysicsShapeQueryParameters3D _query = new()
    {
        Shape = new SphereShape3D { Radius = ProbeRadius },
        CollisionMask = LevelBuilder.LevelLayer,
    };
    private readonly Camera3D _camera = new() { Name = "Camera", Near = 0.05f, Far = 2000f, Fov = 70f };
    private bool _placed;
    private float _aimBlend;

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

    /// <summary>How far the camera is from the pivot now (shorter than <see cref="Distance"/> when a wall is behind).</summary>
    public float ArmLength { get; private set; }

    /// <summary>R-ShoulderCam: the player has a weapon drawn; <see cref="Follow"/> blends toward the aim framing while set.</summary>
    public bool Aiming { get; set; }

    /// <summary>R-ShoulderCam: 0 = the plain orbit, 1 = the aim framing (eased; moves only in <see cref="Follow"/>).</summary>
    public float AimBlend => _aimBlend * _aimBlend * (3 - 2 * _aimBlend);

    /// <summary>The camera's offset to its right of the pivot now, after the sideways sweep (metres).</summary>
    public float SideOffset { get; private set; }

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

    /// <summary>
    /// Puts the camera behind a character facing <paramref name="facing"/> (Oni yaw: forward = (sin, 0, cos)), in the
    /// plain orbit (the aim framing blends in again from the next <see cref="Follow"/>).
    /// </summary>
    public void Reset(Vector3 target, float facing)
    {
        // The camera looks along (−sin yaw, −cos yaw); looking along her forward (sin f, cos f) means yaw = f + π.
        _aimBlend = 0;   // R-ShoulderCam: a reset (start, respawn) starts from the plain orbit and blends in again
        Aiming = false;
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

    /// <summary>
    /// Moves the orbit point toward <paramref name="target"/> (exponential smoothing; the first call snaps) and the aim
    /// blend toward <see cref="Aiming"/> (linearly over <see cref="AimBlendSeconds"/>, so it does not depend on the frame rate).
    /// </summary>
    public void Follow(Vector3 target, double delta)
    {
        _aimBlend = Mathf.MoveToward(_aimBlend, Aiming ? 1 : 0, (float)delta / AimBlendSeconds);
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

    /// <summary>
    /// The yaw that puts <paramref name="target"/> (engine space) on the centre ray's vertical plane with the current
    /// side offset (R-ShoulderCam): the camera stands <see cref="SideOffset"/> right of the pivot, so it turns a little
    /// toward its left. The yaw straight at it when the target is inside the offset.
    /// </summary>
    public float YawToward(Vector3 target)
    {
        var to = new Vector2(target.X - GlobalPosition.X, target.Z - GlobalPosition.Z);
        float straight = Mathf.Atan2(-to.X, -to.Y);   // looking along (−sin yaw, −cos yaw)
        float length = to.Length();
        if (length <= SideOffset || length < 1e-4f) return straight;
        // The ray from pivot + right · s along forward passes the target when the target lies s to the right of the
        // pivot's forward line: turn by asin(s / length) toward the camera's left (yaw grows to the left).
        return straight + Mathf.Asin(SideOffset / length);
    }

    /// <summary>Excludes the character's own body from the arm's cast (replaces the body of an earlier Play).</summary>
    public void IgnoreBody(CollisionObject3D body) => _query.Exclude = new Godot.Collections.Array<Rid> { body.GetRid() };

    private void Apply()
    {
        Rotation = new Vector3(Pitch, Yaw, 0);
        UpdateArm();
    }

    /// <summary>
    /// Sweeps the arm's sphere from the orbit point sideways to the shoulder point (+X of the rotated pivot, by the aim
    /// blend; R-ShoulderCam), then from there toward the wanted camera position (+Z), and puts the camera where it stops,
    /// <see cref="Margin"/> short of each hit (Godot SpringArm3D's placement).
    /// </summary>
    private void UpdateArm()
    {
        float blend = AimBlend;
        float side = ShoulderOffset * blend;
        float distance = Mathf.Lerp(Distance, Mathf.Min(Distance, AimDistance), blend);
        float back = distance;
        if (IsInsideTree() && GetWorld3D()?.DirectSpaceState is { } space)
        {
            var pivot = GlobalTransform;
            var shoulder = pivot.Origin;
            if (side > 0)
            {
                // Sideways: a wall on the right shortens the offset (Margin short of it).
                float reach = Sweep(space, shoulder, pivot.Basis.X.Normalized(), side);
                if (reach < side) side = Mathf.Max(reach - Margin, 0);
                shoulder += pivot.Basis.X.Normalized() * side;
            }
            back = Sweep(space, shoulder, pivot.Basis.Z.Normalized(), distance);
        }
        SideOffset = side;
        ArmLength = Mathf.Sqrt(side * side + back * back);
        _camera.Position = new Vector3(side, 0, Mathf.Max(back - Margin, 0));
    }

    /// <summary>How far the arm's sphere gets from <paramref name="from"/> along <paramref name="direction"/>, up to <paramref name="length"/>.</summary>
    private float Sweep(PhysicsDirectSpaceState3D space, Vector3 from, Vector3 direction, float length)
    {
        _query.Transform = new Transform3D(Basis.Identity, from);
        _query.Motion = direction * length;
        float[] fractions = space.CastMotion(_query);
        return fractions.Length == 2 ? length * fractions[0] : length;
    }
}
