using System;
using System.Collections.Generic;
using Godot;
using OniNextgen.Formats.Domain;
using OniNextgen.Simulation;
using OniTexture = OniNextgen.Formats.Domain.Texture;

namespace OniNextgen.Game;

/// <summary>
/// Play (spec §3.4): Konoko under the movement controller in a loaded level. The controller steps once per physics tick
/// (60 Hz) with input from the input map (<see cref="PlayInput"/>) or from an <see cref="InputScript"/>; rendering
/// interpolates between the last two ticks. A scripted run also records a <see cref="WalkCheck"/>.
/// </summary>
public partial class PlayMode : Node3D
{
    /// <summary>The orbit point, in metres above the feet (above the pelvis), times the body scale.</summary>
    public const float CameraTargetHeight = 1.45f;

    /// <summary>When the spring arm is shorter than this (metres), the camera is inside Konoko and she is hidden.</summary>
    public const float HideWithin = 0.6f;

    /// <summary>How far below the placement the spawn looks for a floor, in units.</summary>
    public const float SpawnSearch = 50f;

    /// <summary>Physics ticks to wait for the level's static body before giving up on the floor (she then falls).</summary>
    private const int SpawnTicks = 10;

    private PlayCamera _camera = null!;
    private PlayerSetup? _setup;
    private CharacterController? _controller;
    private CharacterPoser? _poser;
    private GodotCollisionWorld? _world;
    private BuiltCharacter? _built;
    private InputScript? _script;
    private int _scriptTick;
    private int _spawnTicks;
    private bool _placed;

    /// <summary>Raised once, on the tick the input script ends.</summary>
    public event Action? ScriptFinished;

    public bool Active => _controller is not null;

    /// <summary>The character freezes (F8 free camera, the level picker, a scripted screenshot).</summary>
    public bool Paused { get; set; }

    public CharacterController? Controller => _controller;
    public PlayerSetup? Setup => _setup;
    public PlayCamera Camera => _camera;
    public WalkCheck? Check { get; private set; }
    public InputScript? Script => _script;

    /// <summary>Scripted mouse look: this much mouse motion (pixels) every rendered frame (<c>--look</c>), or null.</summary>
    public Vector2? ScriptedLook { get; set; }

    public override void _Ready()
    {
        _camera = new PlayCamera { Name = "PlayCamera" };
        AddChild(_camera);
    }

    /// <summary>
    /// Spawns the player at the level's player start, or at <paramref name="spawn"/> (x, y, z in Oni units, facing in degrees).
    /// <paramref name="orbit"/>: yaw relative to her facing, pitch (degrees), distance (m).
    /// </summary>
    public void Start(PlayerSetup setup, Dictionary<OniTexture, ImageTexture> textures, InputScript? script, float[]? orbit = null,
        float[]? spawn = null)
    {
        Stop();
        _setup = setup;
        _controller = spawn is [var x, var y, var z, var facing]
            ? setup.CreateController(new System.Numerics.Vector3(x, y, z), Mathf.DegToRad(facing))
            : setup.CreateController();
        _world = new GodotCollisionWorld(this);
        _camera.IgnoreBody(_world.Body);
        _poser = new CharacterPoser(_controller);
        _built = CharacterBuilder.Instantiate(CharacterBuilder.Prepare(setup.Character, textures));
        _built.Root.Name = "Player";
        AddChild(_built.Root);
        _script = script;
        _scriptTick = 0;
        _spawnTicks = 0;
        _placed = false;
        Check = script is null ? null : new WalkCheck(expectJump: script.Text.Contains("jump", StringComparison.Ordinal));
        Paused = false;
        _camera.Reset(Target(_controller.Position), _controller.Facing);
        if (orbit is [var yaw, var pitch, var distance])
            _camera.Orbit(_camera.Yaw + Mathf.DegToRad(yaw), Mathf.DegToRad(pitch), distance);
        _camera.Current = true;
        Render(1, 0);
    }

    public void Stop()
    {
        _built?.Root.QueueFree();
        _world?.Free();
        _built = null;
        _world = null;
        _controller = null;
        _poser = null;
        _setup = null;
        _script = null;
        Check = null;
        _camera.Current = false;
    }

    public void SetLit(bool lit) => _built?.Assets.SetLit(lit);

    public override void _PhysicsProcess(double delta)
    {
        if (_controller is null || _world is null || _poser is null || Paused) return;
        if (!_placed)
        {
            // The level's static body joins the physics space with the scene; give it a few ticks before deciding she falls.
            _placed = _controller.PlaceOnFloor(_world, SpawnSearch) || ++_spawnTicks >= SpawnTicks;
            if (!_placed) return;
        }
        var intent = _script?.At(_scriptTick, _camera.Yaw) ?? PlayInput.Read(_camera.Yaw);
        _controller.Step(intent, _world);
        _poser.Update(_controller);
        Check?.Record(_controller, _world);
        if (_script is not null && ++_scriptTick == _script.TotalTicks) ScriptFinished?.Invoke();
    }

    public override void _Process(double delta)
    {
        if (_controller is null) return;
        if (ScriptedLook is { } look) _camera.Look(look);
        Render(Paused ? 1 : (float)Engine.GetPhysicsInterpolationFraction(), delta);
    }

    /// <summary>Mouse look and zoom while playing interactively; a click takes back a mouse released by focus loss.</summary>
    public override void _UnhandledInput(InputEvent e)
    {
        if (_controller is null || Paused || _script is not null || !_camera.Current) return;
        if (e is InputEventMouseMotion motion && Input.MouseMode == Input.MouseModeEnum.Captured) _camera.Look(motion.Relative);
        else if (e.IsActionPressed(PlayInput.ZoomIn)) _camera.Zoom(-1);
        else if (e.IsActionPressed(PlayInput.ZoomOut)) _camera.Zoom(1);
        else if (e is InputEventMouseButton { Pressed: true } && Input.MouseMode != Input.MouseModeEnum.Captured)
            Input.MouseMode = Input.MouseModeEnum.Captured;
        else return;
        GetViewport().SetInputAsHandled();
    }

    /// <summary>The overlay line: movement state, animation and frame, floor contact, speed.</summary>
    public string Status
    {
        get
        {
            if (_controller is not { } c) return "";
            float speed = c.Velocity.Length() * OniSpace.Scale * InputScript.TicksPerSecond;
            return $"play: {c.Mode} · {c.Animation.ShortName} {c.PoseFrame + 1}/{c.Animation.FrameCount} · " +
                   $"{(c.OnFloor ? "on floor" : $"in air, {c.VerticalVelocity:0.00} u/tick")} · {speed:0.0} m/s" +
                   (c.Varient != Formats.Templates.AnimationVarient.None ? $" · {c.Varient}" : "") +
                   $" · feet {c.Position.X:0} {c.Position.Y:0.0} {c.Position.Z:0}" +
                   $" · arm {_camera.ArmLength:0.0}/{_camera.Distance:0.0} m{(Paused ? " · paused" : "")}";
        }
    }

    private void Render(float alpha, double delta)
    {
        var c = _controller!;
        var feet = OniSpace.ToEngine(c.InterpolatedPosition(alpha));
        _built!.Root.Position = new Vector3(feet.X, feet.Y, feet.Z);
        _built.Root.Quaternion = new Quaternion(Vector3.Up, c.InterpolatedFacing(alpha));
        _built.Apply(_poser!.Interpolated(alpha));
        _camera.Follow(Target(c.InterpolatedPosition(alpha)), delta);
        // A wall right behind her pulls the camera into her body: hide her rather than show her insides.
        _built.Root.Visible = _camera.ArmLength >= HideWithin;
    }

    private Vector3 Target(System.Numerics.Vector3 feet)
    {
        var e = OniSpace.ToEngine(feet);
        return new Vector3(e.X, e.Y + CameraTargetHeight * (_setup?.Character.BodyScale ?? 1), e.Z);
    }
}
