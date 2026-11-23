using Godot;
using OniNextgen.Formats.Domain;
using OniNextgen.Game.Controls;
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
/// (the centre) is clear of her body. The arm then sweeps sideways from the pivot to the shoulder point first, then back
/// from there. A wall on the right pulls the side offset in over <see cref="SideShrinkSeconds"/> (clamped at once only
/// where it would otherwise put the camera in the wall) and it grows back at the aim blend's pace.
/// Milestone 5a (R-CAM-DIRECTOR; the ruling "Camera"): while the level's camera director is not following
/// (<see cref="ApplyDirector"/>), the camera shows the director's pose, interpolated between the last two ticks unless
/// the pose cut, with the director's fixed vertical field of view; the orbit keeps following its target meanwhile, so
/// the return to follow mode is where the gameplay camera would be.
/// Playtest 4 (R-BarrelFraming): <see cref="Steer"/> turns the rendered view a little toward the barrel's hit point; the
/// orbit and <see cref="CentreRay"/> (her aim) never include that turn.
/// </summary>
public partial class PlayCamera : Node3D
{
    public const float MinPitch = -1.3f, MaxPitch = 0.7f;
    public const float MinDistance = 1f, MaxDistance = 8f;
    public const float MouseSensitivity = 0.003f;

    /// <summary>The gameplay camera's vertical field of view (degrees): the default of <see cref="FieldOfView"/>.</summary>
    public const float GameplayFieldOfView = 70f;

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

    /// <summary>
    /// R-ShoulderCam: a wall on the right pulls the side offset in over this long for the full offset (seconds), not in
    /// one frame; it grows back at the aim blend's pace.
    /// </summary>
    public const float SideShrinkSeconds = 0.05f;

    /// <summary>
    /// R-ShoulderCam: how far the applied side offset may lag beyond the sideways sweep's free point while it shrinks
    /// (metres). Less than the probe radius less the margin, so the camera point itself never enters the wall; beyond
    /// it the offset is clamped at once.
    /// </summary>
    public const float SideSlack = ProbeRadius - Margin - 0.05f;

    private readonly PhysicsShapeQueryParameters3D _query = new()
    {
        Shape = new SphereShape3D { Radius = ProbeRadius },
        CollisionMask = LevelBuilder.LevelLayer,
    };
    private readonly Camera3D _camera = new() { Name = GodotNames.Of("Camera"), Near = 0.05f, Far = 2000f, Fov = GameplayFieldOfView };
    private bool _placed;
    private float _fieldOfView = GameplayFieldOfView;
    private float _aimBlend;
    // The applied side offset (smoothed) and the sideways sweep's free distance at the last arm update.
    private float _side, _sideFree = float.MaxValue;
    // The director's pose of the last two ticks (interpolated by the frame's alpha) and whether it is the view now.
    private CameraPose _previousPose, _currentPose;
    private int _poseTick = -1;
    private bool _directed;
    private readonly BarrelFraming _framing = new();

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

    /// <summary>
    /// R-BarrelFraming (<c>[controls] barrel_camera</c>, on by default): the view turns a little toward the barrel's hit
    /// point (<see cref="Steer"/>); off, it stays on the mouse's aim and only the crosshair moves.
    /// </summary>
    public bool FollowBarrel { get; set; } = true;

    /// <summary>R-BarrelFraming: the view's turn off the mouse's aim now (radians: yaw to the left, pitch up).</summary>
    public System.Numerics.Vector2 BarrelTurn => _framing.Turn;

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
        _aimBlend = _side = 0;   // R-ShoulderCam: a reset (start, respawn) starts from the plain orbit and blends in again
        _framing.Clear();
        if (!_directed) _camera.Basis = Basis.Identity;
        Aiming = false;
        Orbit(facing + Mathf.Pi, -0.25f, 3.5f);
        Position = target;
        _placed = true;
        UpdateArm();
    }

    /// <summary>What only the camera knows and the simulation depends on (spec §3): its orbit and framing.</summary>
    public byte[] HostState()
    {
        var o = new System.IO.MemoryStream();
        var w = new System.IO.BinaryWriter(o);
        foreach (float value in new[] { Yaw, Pitch, Distance, _aimBlend, _side }) w.Write(value);
        return o.ToArray();
    }

    /// <summary>
    /// <paramref name="back"/> is what <see cref="HostState"/> says after <see cref="RestoreHost"/>(<paramref name="saved"/>): the yaw, pitch,
    /// distance and aim blend as saved, the side offset no more than saved (the arm may be held shorter where it now fits less).
    /// </summary>
    public static bool SameHost(byte[] saved, byte[] back)
    {
        if (saved.Length < 20) return true;   // none saved: nothing to say back
        if (back.Length != saved.Length || !System.MemoryExtensions.SequenceEqual(new System.ReadOnlySpan<byte>(saved, 0, 16), new System.ReadOnlySpan<byte>(back, 0, 16))) return false;
        return System.BitConverter.ToSingle(back, 16) <= System.BitConverter.ToSingle(saved, 16) + 1e-6f;
    }

    public void RestoreHost(byte[] state)
    {
        if (state.Length < 20) return;
        var r = new System.IO.BinaryReader(new System.IO.MemoryStream(state));
        float yaw = r.ReadSingle(), pitch = r.ReadSingle(), distance = r.ReadSingle();
        _aimBlend = r.ReadSingle();
        _side = r.ReadSingle();
        Orbit(yaw, pitch, distance);
    }

    public void Orbit(float yaw, float pitch, float distance)
    {
        Yaw = Mathf.Wrap(yaw, -Mathf.Pi, Mathf.Pi);
        Pitch = Mathf.Clamp(pitch, MinPitch, MaxPitch);
        Distance = Mathf.Clamp(distance, MinDistance, MaxDistance);
        Apply();
    }

    /// <summary>
    /// Milestone 6 (the ruling "Mouse and pad look"): the mouse look × <see cref="Sensitivity"/> (<c>[controls]
    /// mouse_sensitivity</c>; <see cref="MouseSensitivity"/> is its 1×), the vertical look inverted when
    /// <see cref="InvertY"/>, and the right stick's turn at full deflection (<see cref="PadSpeed"/>, rad/s).
    /// </summary>
    public float Sensitivity { get; set; } = 1;

    public bool InvertY { get; set; }

    public float PadSpeed { get; set; } = Settings.DefaultPadLookSensitivity;

    public void Look(Vector2 mouseDelta) =>
        Turn(mouseDelta.X * MouseSensitivity * Sensitivity, mouseDelta.Y * MouseSensitivity * Sensitivity * (InvertY ? -1 : 1));

    /// <summary>Turns by <paramref name="yaw"/> and <paramref name="pitch"/> radians as the mouse would (positive: right and down).</summary>
    public void Turn(float yaw, float pitch) => Orbit(Yaw - yaw, Pitch - pitch, Distance);

    /// <summary>The right stick's look for one frame of <paramref name="delta"/> seconds (<see cref="PadLookMath"/>); false inside the dead zone.</summary>
    public bool PadLook(Vector2 stick, double delta)
    {
        var turn = PadLookMath.Turn(new System.Numerics.Vector2(stick.X, stick.Y), PadSpeed, InvertY, (float)delta);
        if (turn == System.Numerics.Vector2.Zero) return false;
        Turn(turn.X, turn.Y);
        return true;
    }

    public void Zoom(int steps) => Orbit(Yaw, Pitch, Distance * Mathf.Pow(1.15f, steps));

    /// <summary>
    /// Moves the orbit point toward <paramref name="target"/> (exponential smoothing; the first call snaps) and the aim
    /// blend toward <see cref="Aiming"/> (linearly over <see cref="AimBlendSeconds"/>, so it does not depend on the frame
    /// rate), and the applied side offset toward the wanted one as far as the last sideways sweep allows: inward over
    /// <see cref="SideShrinkSeconds"/>, outward no faster than the aim blend moves it.
    /// </summary>
    public void Follow(Vector3 target, double delta)
    {
        float dt = (float)delta;
        _aimBlend = Mathf.MoveToward(_aimBlend, Aiming ? 1 : 0, dt / AimBlendSeconds);
        float wanted = Mathf.Min(ShoulderOffset * AimBlend, _sideFree);
        _side = wanted < _side
            ? Mathf.MoveToward(_side, wanted, ShoulderOffset / SideShrinkSeconds * dt)
            : Mathf.MoveToward(_side, wanted, 1.5f * ShoulderOffset / AimBlendSeconds * dt);   // smoothstep's steepest slope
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
    /// R-BarrelFraming, every rendered frame after <see cref="Follow"/> and <see cref="ApplyDirector"/>: the view turns
    /// toward <paramref name="barrelHit"/> (engine space; null: back to the mouse's aim) as <see cref="BarrelFraming"/>
    /// says; <paramref name="swinging"/>: a melee move or a reload swings the gun, the view holds. Only the view turns:
    /// <see cref="Yaw"/>, <see cref="Pitch"/> and <see cref="CentreRay"/> (her aim) do not.
    /// </summary>
    public void Steer(Vector3? barrelHit, bool swinging, double delta)
    {
        if (_directed) return;
        System.Numerics.Vector3? local = null;
        if (FollowBarrel && barrelHit is { } hit)
        {
            var d = GlobalBasis.Orthonormalized().Inverse() * (hit - _camera.GlobalPosition);
            local = new System.Numerics.Vector3(d.X, d.Y, d.Z);
        }
        var turn = _framing.Update(local, (float)delta, swinging);
        _camera.Basis = Basis.FromEuler(new Vector3(turn.Y, turn.X, 0));
    }

    /// <summary>
    /// The mouse's aim ray in Oni units (milestone 4b R-AimPoint): from the camera along the orbit's view direction (the
    /// view's own while a cutscene camera shows). R-BarrelFraming's turn of the view is not in it, so the barrel never
    /// chases its own framing.
    /// </summary>
    public AimRay CentreRay()
    {
        var origin = _camera.GlobalPosition / OniSpace.Scale;
        var direction = -(_directed ? _camera.GlobalBasis : GlobalBasis).Z.Normalized();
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

    /// <summary>
    /// R-CAM-DIRECTOR in Play, called every rendered frame after <see cref="Follow"/> with the world's tick count: in
    /// follow mode the camera's pose (Oni space) is reported to <paramref name="director"/>
    /// (<see cref="CameraDirector.ReportFollowPose"/>: a blend out of follow starts there) and the gameplay camera is the
    /// view; otherwise the director's pose is the view, interpolated between the last two ticks by
    /// <paramref name="alpha"/> (snapped when the tick cut, <see cref="CameraDirector.CutThisTick"/>, or ticks were
    /// skipped), with its fixed vertical field of view (<see cref="CameraDirector.FieldOfView"/>: 45°). True on the
    /// frame the director hands the view back to follow mode (the caller snaps the orbit behind the star:
    /// <c>cm_reset</c> is a cut).
    /// </summary>
    public bool ApplyDirector(CameraDirector director, int tick, float alpha)
    {
        if (director.Mode == CameraMode.Follow)
        {
            bool returned = _directed;
            if (_directed)
            {
                _directed = false;
                _framing.Clear();
                _camera.Transform = Transform3D.Identity;
                _camera.Fov = FieldOfView;
                UpdateArm();
            }
            var at = _camera.GlobalPosition / OniSpace.Scale;
            var view = -_camera.GlobalBasis.Z.Normalized();
            var up = _camera.GlobalBasis.Y.Normalized();
            _previousPose = _currentPose = new CameraPose(new System.Numerics.Vector3(at.X, at.Y, at.Z),
                new System.Numerics.Vector3(view.X, view.Y, view.Z), new System.Numerics.Vector3(up.X, up.Y, up.Z));
            _poseTick = tick;
            director.ReportFollowPose(_currentPose);
            return returned;
        }
        if (tick != _poseTick)
        {
            // A new tick: blend from the last tick's pose (the follow pose when the director just took over).
            _previousPose = director.CutThisTick || tick != _poseTick + 1 && _directed ? director.Pose : _currentPose;
            _currentPose = director.Pose;
            _poseTick = tick;
        }
        _directed = true;
        var location = System.Numerics.Vector3.Lerp(_previousPose.Location, _currentPose.Location, alpha);
        var forward = System.Numerics.Vector3.Lerp(_previousPose.View, _currentPose.View, alpha);
        var upward = System.Numerics.Vector3.Lerp(_previousPose.Up, _currentPose.Up, alpha);
        var origin = OniSpace.ToEngine(location);
        var f = new Vector3(forward.X, forward.Y, forward.Z);
        var u = new Vector3(upward.X, upward.Y, upward.Z);
        if (f.LengthSquared() < 1e-8f || u.LengthSquared() < 1e-8f || f.Cross(u).LengthSquared() < 1e-8f) return false;
        _camera.GlobalTransform = new Transform3D(Basis.LookingAt(f.Normalized(), u.Normalized()), new Vector3(origin.X, origin.Y, origin.Z));
        _camera.Fov = director.FieldOfView ?? FieldOfView;
        return false;
    }

    /// <summary>
    /// The gameplay camera's vertical field of view in degrees (milestone 6, <c>[video] fov</c>; set at once, also while a
    /// cutscene camera shows, which keeps its own). A director pose without a field of view uses it too.
    /// </summary>
    public float FieldOfView
    {
        get => _fieldOfView;
        set
        {
            _fieldOfView = value;
            if (!_directed) _camera.Fov = value;
        }
    }

    /// <summary>Excludes the character's own body from the arm's cast (replaces the body of an earlier Play).</summary>
    public void IgnoreBody(CollisionObject3D body) => _query.Exclude = new Godot.Collections.Array<Rid> { body.GetRid() };

    private void Apply()
    {
        Rotation = new Vector3(Pitch, Yaw, 0);
        UpdateArm();
    }

    /// <summary>The physics space the arm sweeps in (Play's collision world's, which may be its own: <see cref="GodotCollisionWorld.ResetSpace"/>); null: the scene's.</summary>
    public System.Func<PhysicsDirectSpaceState3D?>? Space { get; set; }

    /// <summary>
    /// Sweeps the arm's sphere from the orbit point sideways toward the shoulder point (+X of the rotated pivot, the
    /// wanted offset by the aim blend; R-ShoulderCam), then from the free shoulder point toward the wanted camera position
    /// (+Z), and puts the camera where the back sweep stops, <see cref="Margin"/> short of the hit (Godot SpringArm3D's
    /// placement), at the applied side offset: the smoothed one (<see cref="Follow"/>), never more than the wanted one
    /// nor more than <see cref="SideSlack"/> beyond the sideways sweep's free point (clamped at once: never in a wall).
    /// </summary>
    private void UpdateArm()
    {
        float blend = AimBlend;
        float wanted = ShoulderOffset * blend;
        float distance = Mathf.Lerp(Distance, Mathf.Min(Distance, AimDistance), blend);
        float back = distance, free = wanted;
        if (IsInsideTree() && (Space?.Invoke() ?? GetWorld3D()?.DirectSpaceState) is { } space)
        {
            var pivot = GlobalTransform;
            var right = pivot.Basis.X.Normalized();
            if (wanted > 0)
            {
                // Sideways: a wall on the right limits the offset (Margin short of where the sphere touches it).
                float reach = Sweep(space, pivot.Origin, right, wanted);
                if (reach < wanted) free = Mathf.Max(reach - Margin, 0);
            }
            _sideFree = free;
            _side = Mathf.Min(_side, Mathf.Min(wanted, free + SideSlack));
            back = Sweep(space, pivot.Origin + right * Mathf.Min(_side, free), pivot.Basis.Z.Normalized(), distance);
        }
        else _side = Mathf.Min(_side, wanted);
        float side = _side;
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
