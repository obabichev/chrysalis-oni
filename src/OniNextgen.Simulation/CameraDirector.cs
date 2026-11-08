using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Scripting;

namespace OniNextgen.Simulation;

/// <summary>What the camera does (cutscenes.md §3): follow the star (the host's gameplay camera), blend to a spot, play a camera animation, orbit the star, or stay detached.</summary>
public enum CameraMode { Follow, Interpolate, Animate, Orbit, Detached }

/// <summary>
/// The cutscene camera as world state (R-CAM-DIRECTOR, R-CAM-CMDS; cutscenes.md §3; spec §7.20; the ruling "Camera"),
/// updated once per tick in the Camera phase, after the scripts, characters and objects; Godot copies <see cref="Pose"/>.
/// <list type="bullet">
/// <item><c>cm_interpolate oban n</c>: a blend from the current pose to the OBAN's frame-0 pose over max(n, 1) ticks
/// with the half-sine ease (<see cref="Ease"/>): location and view lerped, the view renormalised, the up vector rebuilt
/// without roll; busy until the blend's last tick. So <c>cm_interpolate A 0</c> is a cut seen the same tick, and a
/// <c>_block</c> move after it starts on the next tick.</item>
/// <item><c>cm_anim spec oban</c> plays the OBAN one frame per tick from frame 0 (the first update shows frame 1, the
/// animation's own up vector is kept; the first argument is ignored); busy until frame FrameCount − 1, then it stays
/// there.</item>
/// <item><c>cm_reset</c>: an instant cut back to follow, not busy. <c>cm_orbit deg [stop]</c>: circles the star (the
/// camera star, <see cref="LevelWorld.CameraStar"/>) at <c>cm_distance</c> and <c>cm_height</c>, starting behind
/// her facing, never busy; it holds when the angle crosses the stop angle or the stop ± 360° [L] (so a stop of 720°
/// holds after one full turn). <c>cm_detach</c>: a one-tick blend to its own pose.</item>
/// <item>The <c>_block</c> forms and <c>cm_wait</c> stall while the camera is busy; a missing OBAN is a missing object
/// (R-MissingIds) and changes nothing.</item>
/// </list>
/// In follow mode <see cref="Pose"/> is what the host last reported (<see cref="ReportFollowPose"/>): a blend out of
/// follow starts there. The pose never feeds back into the world, so only the mode, busy flag and counters are hashed.
/// </summary>
public sealed partial class CameraDirector : ILevelSystem
{
    /// <summary>The vertical field of view outside follow mode (the original's one fixed 45°; spec §7.20).</summary>
    public const float FixedFieldOfView = 45;

    /// <summary>The orbit's downward tilt: the original's unarmed follow canter, in units [L].</summary>
    public const float OrbitCanter = 8;

    public const float DefaultDistance = 33, DefaultHeight = 15;

    private readonly LevelWorld _world;
    private CameraPose _follow = new(Vector3.Zero, -Vector3.UnitZ, Vector3.UnitY);
    private CameraPose _from, _to;
    private int _k, _n;
    private ObjectAnimation? _animation;
    private int _frame;
    private float _speed, _angle, _stop = -1;
    private bool _cut;

    public CameraDirector(LevelWorld world)
    {
        _world = world;
        Pose = _follow;
        world.Variables.Define("cm_distance", BslValue.Of(DefaultDistance));
        world.Variables.Define("cm_height", BslValue.Of(DefaultHeight));
    }

    public CameraMode Mode { get; private set; }

    /// <summary>A blend or camera animation is running (what <c>cm_wait</c> and the <c>_block</c> forms wait for).</summary>
    public bool Busy { get; private set; }

    /// <summary>The camera's location, unit view and unit up direction after the last tick (Oni space).</summary>
    public CameraPose Pose { get; private set; }

    /// <summary>The vertical field of view in degrees outside follow mode; null in follow mode (the gameplay setting).</summary>
    public float? FieldOfView => Mode == CameraMode.Follow ? null : FixedFieldOfView;

    /// <summary>The pose jumped in the last tick (a cut, a reset, the start of a camera animation): the host must not blend to it.</summary>
    public bool CutThisTick { get; private set; }

    /// <summary>R-CAM-CMDS's ease: the blend weight after <paramref name="k"/> of <paramref name="n"/> ticks, (sin(πk/n − π/2) + 1)/2.</summary>
    public static float Ease(int k, int n) => (MathF.Sin(MathF.PI * k / n - MathF.PI / 2) + 1) / 2;

    /// <summary>The follow camera's pose this frame (the host's gameplay camera): what follow mode shows and a blend starts from.</summary>
    public void ReportFollowPose(CameraPose pose)
    {
        _follow = pose;
        if (Mode == CameraMode.Follow) Pose = pose;
    }

    /// <summary><c>cm_interpolate</c>: blend to <paramref name="target"/>'s frame 0 over max(<paramref name="frames"/>, 1) ticks.</summary>
    public void Interpolate(ObjectAnimation target, int frames)
    {
        var to = target.Camera(0);
        Blend(to with { Up = Up(to.View, to.Up) }, frames, CameraMode.Interpolate);
    }

    /// <summary><c>cm_anim</c>: play <paramref name="animation"/> one frame per tick from frame 0.</summary>
    public void Animate(ObjectAnimation animation)
    {
        _animation = animation;
        _frame = 0;
        Mode = CameraMode.Animate;
        Busy = true;
        _cut = true;
    }

    /// <summary><c>cm_reset</c>: an instant cut back to follow mode.</summary>
    public void Reset()
    {
        Mode = CameraMode.Follow;
        Busy = false;
        _animation = null;
        Pose = _follow;
        _cut = true;
    }

    /// <summary><c>cm_orbit</c>: circle the star by <paramref name="degreesPerTick"/>, holding at <paramref name="stopDegrees"/> when given.</summary>
    public void Orbit(float degreesPerTick, float? stopDegrees)
    {
        Mode = CameraMode.Orbit;
        Busy = false;
        _speed = degreesPerTick * MathF.PI / 180;
        _stop = stopDegrees is { } s ? s * MathF.PI / 180 : -1;
        _angle = 0;
    }

    /// <summary><c>cm_detach</c>: freeze where it is (a one-tick blend to its own pose).</summary>
    public void Detach() => Blend(Pose, 1, CameraMode.Detached);

    public void Register(CommandRegistry commands)
    {
        const string Interp = "anim_name:string num_frames:int";
        commands.Register("cm_interpolate", Interp, c => InterpolateCommand(c, block: false));
        commands.Register("cm_interpolate_block", Interp, c => InterpolateCommand(c, block: true));
        const string Anim = "cam_spec:string{\"move\" | \"look\" | \"both\"} anim_name:string";
        commands.Register("cm_anim", Anim, c => AnimCommand(c, block: false));
        commands.Register("cm_anim_block", Anim, c => AnimCommand(c, block: true));
        commands.Register("cm_wait", "", _ => Busy ? CommandResult.Stall : CommandResult.Done());
        commands.Register("cm_reset", "[maxspeed:float | ] [maxFocalAccel:float | ]", _ =>
        {
            Reset();
            return CommandResult.Done();
        });
        const string OrbitSpec = "speed:float [stopangle:float | ]";
        commands.Register("cm_orbit", OrbitSpec, c => OrbitCommand(c, block: false));
        commands.Register("cm_orbit_block", OrbitSpec, c => OrbitCommand(c, block: true));
        commands.Register("cm_detach", "", _ =>
        {
            Detach();
            return CommandResult.Done();
        });
    }

    public void Step(LevelPhase phase)
    {
        if (phase != LevelPhase.Camera) return;
        CutThisTick = _cut;
        _cut = false;
        switch (Mode)
        {
            case CameraMode.Interpolate or CameraMode.Detached:
                if (_k < _n) _k++;
                if (_k >= _n) Busy = false;
                float s = Ease(_k, _n);
                var view = Vector3.Normalize(Vector3.Lerp(_from.View, _to.View, s));
                Pose = new CameraPose(Vector3.Lerp(_from.Location, _to.Location, s), view, Up(view, Pose.Up));
                break;
            case CameraMode.Animate when _animation is { } animation:
                if (_frame < animation.FrameCount - 1) _frame++;
                Pose = animation.Camera(_frame);
                Busy = _frame < animation.FrameCount - 1;
                break;
            case CameraMode.Orbit:
                StepOrbit();
                break;
        }
    }

    public void Hash(StateHasher hasher)
    {
        hasher.Add((int)Mode | (Busy ? 1 << 8 : 0));
        hasher.Add(_k);
        hasher.Add(_n);
        hasher.Add(_animation?.Name);
        hasher.Add(_frame);
        hasher.Add(_angle);
        hasher.Add(_speed);
        hasher.Add(_stop);
    }

    /// <summary>The up vector without roll for a view direction: view × (view.z, 0, −view.x), normalised [L]; <paramref name="fallback"/> when looking straight up or down.</summary>
    private static Vector3 Up(Vector3 view, Vector3 fallback)
    {
        var up = Vector3.Cross(view, new Vector3(view.Z, 0, -view.X));
        return up.LengthSquared() < 1e-12f ? fallback : Vector3.Normalize(up);
    }

    private void Blend(CameraPose to, int frames, CameraMode mode)
    {
        _from = Pose;
        _to = to;
        _k = 0;
        _n = Math.Max(frames, 1);
        _animation = null;
        Mode = mode;
        Busy = true;
        if (_n == 1) _cut = true;
    }

    /// <summary>R-CAM-CMDS's orbit [L]: the angle advances and holds at a crossed stop; the camera sits behind the star's facing turned by it.</summary>
    private void StepOrbit()
    {
        float old = _angle;
        _angle += Math.Clamp(_speed, -2 * MathF.PI, 2 * MathF.PI);
        if (_stop >= 0)
        {
            foreach (float stop in new[] { _stop, _stop + 2 * MathF.PI, _stop - 2 * MathF.PI })
                if (old <= stop && _angle >= stop || old >= stop && _angle <= stop)
                {
                    _angle = _stop;
                    break;
                }
        }
        _angle = Clip(_angle);
        if (_world.CameraStar is not { } star) return;
        float use = Clip(_angle + star.Facing);
        var offset = new Vector3(MathF.Sin(use), 0, MathF.Cos(use)) * Number("cm_distance") - new Vector3(0, OrbitCanter, 0);
        var view = Vector3.Normalize(offset);
        Pose = new CameraPose(star.Position - offset + new Vector3(0, Number("cm_height"), 0), view, Up(view, Pose.Up));
    }

    /// <summary>One turn into [0, 2π) for angles within one turn of it (the original's clip: a single correction).</summary>
    private static float Clip(float a) => a < 0 ? a + 2 * MathF.PI : a >= 2 * MathF.PI ? a - 2 * MathF.PI : a;

    private float Number(string variable)
    {
        var v = _world.Variables[variable];
        return v.Type is BslType.Int or BslType.Bool ? v.Int : v.Float;
    }

    private CommandResult InterpolateCommand(CommandContext call, bool block)
    {
        if (block && Busy) return CommandResult.Stall;
        if (Find(call, call.Str(0)) is { } target) Interpolate(target, call.Int(1));
        return CommandResult.Done();
    }

    private CommandResult AnimCommand(CommandContext call, bool block)
    {
        if (block && Busy) return CommandResult.Stall;
        if (Find(call, call.Str(1)) is { } animation) Animate(animation);
        return CommandResult.Done();
    }

    private CommandResult OrbitCommand(CommandContext call, bool block)
    {
        if (block && Busy) return CommandResult.Stall;
        Orbit(call.Float(0), call.Has(1) ? call.Float(1) : null);
        return CommandResult.Done();
    }

    private ObjectAnimation? Find(CommandContext call, string name)
    {
        if (_world.Data.Objects.Animations.TryGetValue(name, out var animation)) return animation;
        call.Missing("object animation", name);
        return null;
    }
}
