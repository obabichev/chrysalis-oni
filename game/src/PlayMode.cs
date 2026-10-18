using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using OniNextgen.Formats.Domain;
using OniNextgen.Simulation;
using OniTexture = OniNextgen.Formats.Domain.Texture;

namespace OniNextgen.Game;

/// <summary>
/// Play (milestone 3 spec §3.4, milestone 4 spec §3.2): a <see cref="CombatWorld"/> in a loaded level, with Konoko under
/// the player's brain (keyboard and mouse, or an <see cref="InputScript"/>) and any sparring partners. The world steps
/// once per physics tick (60 Hz); rendering interpolates between the last two ticks. A scripted run also records a
/// <see cref="WalkCheck"/> of the player.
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

    private readonly PlayerBrain _brain = new();
    private readonly List<FighterView> _views = new();
    private readonly Dictionary<Character, CharacterAssets> _assets = new();
    private PlayCamera _camera = null!;
    private PlayerSetup? _setup;
    private CombatWorld? _world;
    private GodotCollisionWorld? _level;
    private Fighter? _player;
    private Dictionary<OniTexture, ImageTexture> _textures = new();
    private float[]? _spawn;
    private InputScript? _script;
    private int _scriptTick;
    private int _spawnTicks;
    private bool _placed, _lit;
    private bool _punchClicked, _kickClicked;

    /// <summary>Raised once, on the tick the input script ends.</summary>
    public event Action? ScriptFinished;

    public bool Active => _player is not null;

    /// <summary>The world freezes (F8 free camera, the level picker, a scripted screenshot).</summary>
    public bool Paused { get; set; }

    public CombatWorld? World => _world;
    public Fighter? Player => _player;
    public PlayerBrain Brain => _brain;
    public CharacterController? Controller => _player?.Controller;
    public PlayerSetup? Setup => _setup;
    public PlayCamera Camera => _camera;
    public WalkCheck? Check { get; private set; }
    public InputScript? Script => _script;

    /// <summary>R-FlipPhysics option for the player (<c>--flip-lift</c>): a flip restarts the jump-hold lift once per jump.</summary>
    public bool FlipLift { get; set; }

    /// <summary>Scripted mouse look: this much mouse motion (pixels) every rendered frame (<c>--look</c>), or null.</summary>
    public Vector2? ScriptedLook { get; set; }

    public override void _Ready()
    {
        _camera = new PlayCamera { Name = "PlayCamera" };
        AddChild(_camera);
    }

    /// <summary>Quitting during Play frees the fighters and the collision world's shapes before Godot checks for leaks.</summary>
    public override void _ExitTree() => Stop();

    /// <summary>
    /// Spawns the player at the level's player start, or at <paramref name="spawn"/> (x, y, z in Oni units, facing in degrees).
    /// <paramref name="orbit"/>: yaw relative to her facing, pitch (degrees), distance (m).
    /// </summary>
    public void Start(PlayerSetup setup, Dictionary<OniTexture, ImageTexture> textures, InputScript? script, float[]? orbit = null,
        float[]? spawn = null)
    {
        Stop();
        _setup = setup;
        _textures = textures;
        _spawn = spawn;
        _level = new GodotCollisionWorld(this);
        _camera.IgnoreBody(_level.Body);
        _world = new CombatWorld(_level);
        SpawnPlayer();
        _script = script;
        _scriptTick = 0;
        Check = script is null ? null : new WalkCheck(expectJump: script.Text.Contains("jump", StringComparison.Ordinal));
        Paused = false;
        _camera.Reset(Target(_player!.Position), _player.Facing);
        if (orbit is [var yaw, var pitch, var distance])
            _camera.Orbit(_camera.Yaw + Mathf.DegToRad(yaw), Mathf.DegToRad(pitch), distance);
        _camera.Current = true;
        Render(1, 0);
    }

    public void Stop()
    {
        foreach (var view in _views) view.Free();
        _views.Clear();
        _assets.Clear();
        _level?.Free();
        _level = null;
        _world = null;
        _player = null;
        _setup = null;
        _script = null;
        Check = null;
        _camera.Current = false;
    }

    /// <summary>R: Konoko again at the player start (or the --spawn spot) with full health; the fight goes on.</summary>
    public void RespawnPlayer()
    {
        if (_world is null || _player is null) return;
        RemoveFighter(_player);
        SpawnPlayer();
        _camera.Reset(Target(_player.Position), _player.Facing);
    }

    public void SetLit(bool lit)
    {
        _lit = lit;
        foreach (var assets in _assets.Values) assets.SetLit(lit);
    }

    /// <summary>The player and every other fighter, with their character views.</summary>
    public IReadOnlyList<FighterView> Views => _views;

    /// <summary>Adds a fighter of <paramref name="combatClass"/> to the world with a view (sparring partners, duels).</summary>
    public Fighter AddFighter(CombatClass combatClass, System.Numerics.Vector3 position, float facing, IBrain brain, int team)
    {
        var fighter = _world!.Spawn(FighterSetup.From(combatClass), position, facing, brain, team, floorSearch: SpawnSearch);
        AddView(fighter, combatClass.Character);
        return fighter;
    }

    public void RemoveFighter(Fighter fighter)
    {
        _world?.Remove(fighter);
        var view = _views.FirstOrDefault(v => v.Fighter == fighter);
        if (view is null) return;
        view.Free();
        _views.Remove(view);
    }

    private void SpawnPlayer()
    {
        var setup = _setup!;
        var (position, facing) = _spawn is [var x, var y, var z, var degrees]
            ? (new System.Numerics.Vector3(x, y, z), Mathf.DegToRad(degrees))
            : (setup.Placement.Position, setup.Facing);
        // Placed on the floor by the first physics ticks: the level's static body joins the space with the scene.
        var fighter = FighterSetup.From(setup.Class);
        if (FlipLift)
            fighter = new FighterSetup
            {
                Name = fighter.Name, Moves = fighter.Moves, Stats = fighter.Stats, Shape = fighter.Shape,
                Settings = fighter.Settings with { FlipLift = true },
            };
        _player = _world!.Spawn(fighter, position, facing, _brain, team: 0, health: setup.Health, floorSearch: null);
        AddView(_player, setup.Character);
        _spawnTicks = 0;
        _placed = false;
    }

    private void AddView(Fighter fighter, Character character)
    {
        if (!_assets.TryGetValue(character, out var assets))
        {
            _assets[character] = assets = CharacterBuilder.Prepare(character, _textures);
            assets.SetLit(_lit);
        }
        _views.Add(new FighterView(fighter, assets, this));
    }

    public override void _PhysicsProcess(double delta)
    {
        if (_world is null || _player is null || _level is null || Paused) return;
        if (!_placed)
        {
            _placed = _player.Controller.PlaceOnFloor(_level, SpawnSearch) || ++_spawnTicks >= SpawnTicks;
            if (!_placed) return;
        }
        _brain.Input = _script?.Controls(_scriptTick, _camera.Yaw) ?? PlayInput.Read(_camera.Yaw, _punchClicked, _kickClicked);
        _punchClicked = _kickClicked = false;
        _world.Step();
        foreach (var view in _views) view.AfterTick();
        Check?.Record(_player.Controller, _level);
        if (_script is not null && ++_scriptTick == _script.TotalTicks) ScriptFinished?.Invoke();
    }

    public override void _Process(double delta)
    {
        if (_player is null) return;
        if (ScriptedLook is { } look && !Paused) _camera.Look(look);
        Render(Paused ? 1 : (float)Engine.GetPhysicsInterpolationFraction(), delta);
    }

    /// <summary>
    /// Mouse look and zoom while playing interactively; a click takes back a mouse released by focus loss, otherwise
    /// left and right clicks are punches and kicks (latched, so a click shorter than a tick still counts).
    /// </summary>
    public override void _UnhandledInput(InputEvent e)
    {
        if (_player is null || Paused || _script is not null || !_camera.Current) return;
        bool captured = Input.MouseMode == Input.MouseModeEnum.Captured;
        if (e is InputEventMouseMotion motion && captured) _camera.Look(motion.Relative);
        else if (e.IsActionPressed(PlayInput.ZoomIn)) _camera.Zoom(-1);
        else if (e.IsActionPressed(PlayInput.ZoomOut)) _camera.Zoom(1);
        else if (e is InputEventMouseButton { Pressed: true } && !captured) Input.MouseMode = Input.MouseModeEnum.Captured;
        else if (e.IsActionPressed(PlayInput.Punch)) _punchClicked = true;
        else if (e.IsActionPressed(PlayInput.Kick)) _kickClicked = true;
        else if (e.IsActionPressed(PlayInput.Respawn)) RespawnPlayer();
        else return;
        GetViewport().SetInputAsHandled();
    }

    /// <summary>The overlay lines: movement, then combat (health, current attack, lock target, last hit).</summary>
    public string Status
    {
        get
        {
            if (_player is not { } p) return "";
            var c = p.Controller;
            float speed = c.Velocity.Length() * OniSpace.Scale * InputScript.TicksPerSecond;
            string move = $"play: {c.Mode} · {c.Animation.ShortName} {c.PoseFrame + 1}/{c.Animation.FrameCount} · " +
                          $"{(c.OnFloor ? "on floor" : $"in air, {c.VerticalVelocity:0.00} u/tick")} · {speed:0.0} m/s" +
                          (c.Varient != Formats.Templates.AnimationVarient.None ? $" · {c.Varient}" : "") +
                          $" · feet {c.Position.X:0} {c.Position.Y:0.0} {c.Position.Z:0}" +
                          $" · arm {_camera.ArmLength:0.0}/{_camera.Distance:0.0} m{(Paused ? " · paused" : "")}";
            string attack = c.Animation.IsAttack ? c.Animation.ShortName : "-";
            string target = _brain.LockTarget is { } t
                ? $"{t.Name} {System.Numerics.Vector2.Distance(p.Ground, t.Ground):0} u, {t.Health}/{t.MaxHealth}"
                : "none";
            string last = p.LastHit is { } h
                ? $"{h.Attack.ShortName} {h.Attacker.Name} → {h.Victim.Name}: {h.Outcome.ToString().ToLowerInvariant()}, {h.Damage} dmg" +
                  (h.Reaction is { } r ? $", {r}" : "")
                : "-";
            return $"{move}\nfight: health {p.Health}/{p.MaxHealth}{(p.Alive ? "" : " (dead: R respawns)")} · attack {attack} · " +
                   $"lock {target} · last hit {last} · {_world!.Fighters.Count - 1} others";
        }
    }

    private void Render(float alpha, double delta)
    {
        var p = _player!;
        var camera = _camera.Current ? _camera.View : GetViewport().GetCamera3D();
        foreach (var view in _views)
            // A wall right behind her pulls the camera into her body: hide her rather than show her insides.
            view.Render(alpha, delta, camera, view.Fighter != p || _camera.ArmLength >= HideWithin);
        _camera.Follow(Target(p.Controller.InterpolatedPosition(alpha)), delta);
    }

    private Vector3 Target(System.Numerics.Vector3 feet)
    {
        var e = OniSpace.ToEngine(feet);
        return new Vector3(e.X, e.Y + CameraTargetHeight * (_setup?.Character.BodyScale ?? 1), e.Z);
    }
}
