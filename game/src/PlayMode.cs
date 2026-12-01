using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Godot;
using OniNextgen.Formats.Domain;
using OniNextgen.Game.Menus;
using OniNextgen.Game.Saves;
using OniNextgen.Scripting;
using OniNextgen.Simulation;
using OniTexture = OniNextgen.Formats.Domain.Texture;

namespace OniNextgen.Game;

/// <summary>
/// Play (milestone 3 spec §3.4, milestone 4 spec §3.2): a <see cref="CombatWorld"/> in a loaded level, with Konoko under
/// the player's brain (keyboard and mouse, or an <see cref="InputScript"/>) and any sparring partners. The world steps
/// once per physics tick (60 Hz); rendering interpolates between the last two ticks. A scripted run also records a
/// <see cref="WalkCheck"/> of the player. Milestone 4b: the data set's <see cref="Armory"/> runs the world's particles,
/// the level's placed weapons and power-ups lie in it, the player and the partners carry their starting weapons; the
/// player aims along the camera's centre ray and the <see cref="WeaponHud"/> shows her crosshair, laser and ammo.
/// Milestone 5a: the fight is a <see cref="LevelWorld"/>'s, which runs the level's scripts (unless they are off) and
/// owns the switchable pieces; it starts once the level's collision is in the physics space, and every physics tick
/// steps it and copies the pieces that changed to the built level.
/// Milestone 5a Task 30: the keys of the rulings "Use key" and "Other keys" (Ctrl and Tab go to the world raw; O shows
/// the objective, L the labels, backquote the script console; Esc or Enter skip a cutscene), the camera director's pose
/// as the view outside follow mode (the camera follows <see cref="LevelWorld.CameraStar"/>), the skip (R-SKIP-RUN,
/// R-SKIP-BUDGET: a fade to black over <see cref="SkipFadeTicks"/> ticks, then whole ticks for <see cref="SkipTiming.BudgetMs"/>
/// of wall time per rendered frame, with the 3D view, the vsync and the frame limit off and <see cref="SkipNotice"/> on the black,
/// until the span ends, then a fade back in), and the events
/// Main turns into autosave files and level transitions (<see cref="Autosaved"/>, <see cref="LevelWon"/>; <see cref="CheckpointSaved"/> for the
/// development runs' continues).
/// Milestone 6 Task 10: what Play is for (<see cref="Kind"/>): the sandbox keys (the sparring keys, B, F5) work only in
/// the Training Room and developer runs; a level opening shown by Movies ignores the player's game input, ends when its
/// opening is over (<see cref="OpeningWatch"/>) or on Esc, Enter or the pad's Start or Back, and raises
/// <see cref="CutsceneEnded"/>.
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

    /// <summary>R-SKIP-RUN: the skip's fade to black and back, in physics ticks each.</summary>
    public const int SkipFadeTicks = 20;

    /// <summary>Ours (spec §6): a story game's death fades to black over this long, then she comes back (<see cref="DeathFaded"/>).</summary>
    public const float DeathFadeSeconds = 1f;

    /// <summary>
    /// Ticks the world stands still after a restore, so the shapes the pieces switched reach the physics space, and the sound player hears the
    /// resync once (on the first of them). Measured in Task 12 with <c>saves-check</c>: with 0, 109 windows of vanilla levels 3 and 8 (21 of them
    /// saved with a door moving) replayed with no parting on the first ticks, so the physics needs none; but with 0 the resync is never read and
    /// what was sounding stays silent, so the sound needs 1. 4 changed nothing. Kept at 2 (an option: 1).
    /// </summary>
    public const int RestoreSettleTicks = 2;

    private enum SkipPhase { None, FadeOut, Running, FadeIn }

    private WeaponRack _rack = new();
    private bool _pendingRack;
    private readonly List<FighterView> _views = new();
    private readonly Dictionary<Fighter, FighterView> _viewOf = new();   // the HUD's head lookup, every frame
    private readonly Dictionary<Character, CharacterAssets> _assets = new();
    private readonly Dictionary<string, CombatClass> _classes = new(StringComparer.Ordinal);
    private readonly Dictionary<WorldItem, ItemView> _items = new();
    private IReadOnlyList<CharacterPlacement> _placements = Array.Empty<CharacterPlacement>();
    private WeaponAssets _weaponAssets = new(Armory.Empty);
    private ParticleView? _particles;
    private DecalView? _decals;

    /// <summary>An unsupported particle action is logged once per action, not once per level.</summary>
    private static readonly HashSet<string> LoggedParticleWarnings = new();

    /// <summary>--impact-storm: shots a second from the player, for the decal budget's measurements (<see cref="ImpactStorm"/>).</summary>
    public int ImpactStormRate { get; set; }

    private ImpactStorm? _storm;
    private int _stormFrames;
    private double _stormDecalMs;
    private LevelObjectsView? _objects;
    private Node3D? _corpses;
    private SoundPlayer _sound = null!;
    private HudLayer _hudLayer = null!;
    private ChallengeHud _challengeHud = null!;
    private TextConsoleScreen _consoleScreen = null!;
    private SplashScreen _splashScreen = null!;
    private DeathScreen _deathScreen = null!;
    private bool _modalShown, _deathShown, _wonRaised;

    /// <summary>
    /// Controls held when a screen closed (the key that closed it among them): ignored until released, so closing a
    /// text console with Space or Right, or a splash with a click, never jumps, strafes or attacks.
    /// </summary>
    private readonly HashSet<string> _swallowed = new();
    private ScriptConsole _console = null!;
    private CharacterLabels _labels = null!;
    private AiDebugOverlay _aiDebug = null!;
    private ColorRect _skipFade = null!;
    private SkipPhase _skip;
    private int _skipFrames, _skipTicks;
    private bool _skipRequested;
    private readonly Stopwatch _skipClock = new(), _skipRunClock = new();
    private ulong _skipRanFrame = ulong.MaxValue;
    private SkipTiming _skipTiming = new();
    private bool _skip3dOff;
    private SkipNoteView _skipNote = null!;
    private Checkpoint? _lastContinue;
    private string? _playthroughStatus;
    private PlayCamera _camera = null!;
    private FogView? _fog;
    private FogMode _fogMode;
    private float _drawDistance = 1;
    private PlayerSetup? _setup;
    private LevelWorld? _levelWorld;
    private CombatWorld? _world;
    private GodotCollisionWorld? _collision;
    private BuiltLevel? _built;
    private Fighter? _player;
    private Dictionary<OniTexture, ImageTexture> _textures = new();
    private System.Numerics.Vector3 _startAt;
    private InputScript? _script;
    private int _scriptTick;
    private int _spawnTicks;
    private bool _started, _lit;
    private bool _fireClicked, _altFireClicked, _punchClicked, _kickClicked;
    private WeaponHud? _hud;
    private string? _pendingDuel;
    private bool _pendingDuelAi;
    private (string Class, string Weapon, string? PartnerWeapon, int Partners, int? AiCombat)? _pendingRange;
    // A scripted duel or range turns the camera to the nearest of these every tick (there is no target lock).
    private List<Fighter> _scriptTargets = new();

    // A scripted range's mouse correction toward the barrel's error (radians of yaw kept; the share of the error per tick).
    private float _scriptBarrelYaw;
    private const float ScriptAimGain = 0.3f;
    private bool _rangeHoldsFire;

    /// <summary>Raised once, on the tick the input script ends.</summary>
    public event Action? ScriptFinished;

    /// <summary>Raised when the duel's partner cannot be spawned (unknown class, no room in front of Konoko).</summary>
    public event Action<string>? DuelFailed;

    /// <summary>The duel check of a scripted duel (<c>--duel</c> with <c>--input</c>), once its partner stands.</summary>
    public DuelCheck? Duel { get; private set; }

    /// <summary>--partner-health: a duel or range partner starts at this percentage of its maximum (screenshots of R-HealthFlash).</summary>
    public int? PartnerHealthPercent { get; set; }

    /// <summary>
    /// A <c>--duel-ai</c> partner's health (5b-3, Task 10): enough for the duel's 21-second script to meet its defence (the
    /// classes' 25–40 end the duel within seconds).
    /// </summary>
    public const int DuelAiHealth = 400;

    /// <summary>Raised when a range cannot begin (unknown weapon or class, no room ahead of Konoko).</summary>
    public event Action<string>? RangeFailed;

    /// <summary>The range check of a scripted range (<c>--range</c> with <c>--input</c>), once its partners stand.</summary>
    public RangeCheck? Range { get; private set; }

    /// <summary>How far ahead of Konoko the range's partners stand (units).</summary>
    public const float RangeDistance = 40;

    /// <summary>The spare clips or cells Konoko gets for a range.</summary>
    public const int RangeSpares = 3;

    /// <summary>
    /// A range partner's health: enough to outlast Konoko's first magazine of any weapon (a striker has 40, one w8_mbo
    /// shot takes more), so it is still there to shoot back once the range is engaged.
    /// </summary>
    public const int RangePartnerHealth = 500;

    /// <summary>A level is in Play (its world may still wait for the physics space to start).</summary>
    public bool Active => _levelWorld is not null;

    /// <summary>The sparring partners' class list and settings (the level's placed classes).</summary>
    public SparringRoster Roster { get; private set; } = new(Array.Empty<string>());

    /// <summary>Raised when the roster's selection or settings change (the sparring panel follows it).</summary>
    public event Action? RosterChanged;

    /// <summary>True while a settings panel needs the free mouse: world clicks neither take it back nor punch or kick.</summary>
    public bool MouseFree { get; set; }

    /// <summary>The world freezes (F8 free camera, the level picker, a scripted screenshot).</summary>
    public bool Paused { get; set; }

    /// <summary>
    /// Milestone 6 (the ruling "Pause, Esc and Start"): Play started from the menus. Esc without a skip offer and the
    /// pad's Start raise <see cref="PauseRequested"/> (Main opens the pause menu); otherwise Esc goes on to Main as before
    /// (the developer picker) and Start does nothing.
    /// </summary>
    public bool PauseMenuEnabled { get; set; }

    /// <summary>
    /// Raised by Esc (no skip offered, none running) or the pad's Start while <see cref="PauseMenuEnabled"/>; also when the
    /// pad she plays with is unplugged (milestone 6, Review Focus 5: <see cref="Menus.PauseGate.PauseOnPadLost"/>).
    /// </summary>
    public event Action? PauseRequested;

    /// <summary>The last input came from a gamepad (the pad's device id), not from the keyboard or the mouse.</summary>
    public bool PadInUse => _padDevice is not null;

    private int? _padDevice;

    /// <summary>
    /// What Play is for (milestone 6; set before <see cref="Start"/>): a story game, the Training Room, a movie (a level's
    /// opening) or a developer run (the default: <c>--level</c>, <c>--dev</c> and every check).
    /// </summary>
    public PlayModeKind Kind { get; set; } = PlayModeKind.Developer;

    /// <summary>The sandbox keys (the sparring keys, B's weapon rack, F5's respawn, F10's panel) work: the Training Room and developer runs.</summary>
    public bool SandboxKeys => Kind is PlayModeKind.Training or PlayModeKind.Developer;

    /// <summary>
    /// A movie (<see cref="PlayModeKind.Movie"/>) is over, once: its opening ended (<see cref="OpeningWatch"/>: the
    /// cutscene, the level's end, the time limit, or no opening at all) or the player left it (Esc, Enter, the pad's Start
    /// or Back). Main returns to Movies.
    /// </summary>
    public event Action? CutsceneEnded;

    private OpeningWatch? _opening;
    private bool _movieEnded;

    /// <summary>A story game's death has faded to black (the world stood still meanwhile). Main brings her back: never the death screen, which only developer runs keep.</summary>
    public event Action? DeathFaded;

    private bool _deathFading, _deathFadeDone, _holdBlack;
    private float _deathFade;

    /// <summary>
    /// A snapshot could not be restored into the world built for it (<see cref="StartRestored"/>): its bytes are wrong, or it is of another version. The world
    /// stays frozen with no player until Main starts another; the file is kept.
    /// </summary>
    public event Action<SnapshotException>? RestoreFailed;

    private Snapshot? _restoring;
    private int _settleTicks;

    /// <summary>The first tick after which this world found her dead (null: not yet). A death soon after a restore says the file was a bad moment.</summary>
    public int? DiedAt { get; private set; }

    /// <summary>A snapshot was restored into the new world (<see cref="StartRestored"/>), which stands with her in it.</summary>
    public event Action? Restored;

    /// <summary>Spec §5: an autosave was captured after a tick of a story game (its kind says why). Main writes it on a task.</summary>
    public event Action<Snapshot, AutosaveKind>? Autosaved;

    /// <summary>One per world: <see cref="Start"/> makes a new one, so each level gets its start save.</summary>
    private AutosavePolicy _autosave = new();

    /// <summary>A script's save has not been taken yet (the menu run's <c>wait autosave</c>).</summary>
    public bool AutosavePending => _levelWorld is { Flow.SaveDue: true } || _autosave.ScriptPending;

    /// <summary>
    /// Spec §5.3: the pause menu's quit may write a suspend save now: a story world she stands in alive, with no cutscene (as the pause gate sees one:
    /// a cutscene, or her input off, as in level 1's opening; or the letterbox), modal screen, fade or skip, not lost or won, and not settling after a restore.
    /// </summary>
    public bool CanSuspend => Kind == PlayModeKind.Story && _started && _player is { Alive: true } && _settleTicks == 0 && !_deathFading && !SkipInProgress
                              && _levelWorld is { Outcome: LevelOutcome.Playing, Modal: null } world && !world.Cutscene.InCutscene && !world.Cutscene.Fading
                              && !world.Cutscene.LetterboxOn && world.InputLock.InputEnabled;

    /// <summary>Spec §6.1: applied to the player right after <see cref="LevelWorld.Start"/>, at her start. Set after <see cref="Start"/>, whose <see cref="Stop"/> clears it.</summary>
    public CarryRecord? StartCarry { get; set; }

    /// <summary>The death screen offers "Quit to main menu" (<see cref="DeathQuitChosen"/>): Play started from the menus.</summary>
    public bool OffersQuit { get; set; }

    /// <summary>The death screen's "Quit to main menu".</summary>
    public event Action? DeathQuitChosen;

    /// <summary>What Play is doing, for <see cref="Menus.PauseGate"/> (Main adds whether a level is loading).</summary>
    public Menus.PlayState State => new(Active, Loading: false, SkipOffered: _levelWorld?.Cutscene.CanSkip == true, SkipRunning: SkipInProgress,
        ScreenOpen: ScreenOpen, Dying: _levelWorld?.Outcome == LevelOutcome.Lost,
        Cutscene: Kind == PlayModeKind.Movie || _levelWorld is { } world && (world.Cutscene.InCutscene || !world.InputLock.InputEnabled));

    public CombatWorld? World => _world;

    /// <summary>The level world: scripts, pieces, the fight (null outside Play).</summary>
    public LevelWorld? Level => _levelWorld;

    /// <summary><c>--script-check</c>: recorded after every step.</summary>
    public ScriptCheck? ScriptCheck { get; set; }

    /// <summary><c>--challenge-check</c>: the check driver, called after each world step (challenge spec §5).</summary>
    public ChallengeCheck? ChallengeCheck { get; set; }

    /// <summary>The data set's weapons, particle classes and impact tables (<see cref="Armory.Empty"/> until set).</summary>
    public Armory Armory => _weaponAssets.Armory;
    public WeaponAssets WeaponAssets => _weaponAssets;
    public Fighter? Player => _player;
    public PlayerBrain? Brain => _levelWorld?.PlayerBrain;
    public CharacterController? Controller => _player?.Controller;
    public PlayerSetup? Setup => _setup;
    public PlayCamera Camera => _camera;

    /// <summary>The world environment the level's fog is drawn in (Main's; none: no fog, the camera's far plane unchanged).</summary>
    public Godot.Environment? WorldEnvironment { get; set; }

    /// <summary>The fog mode (<c>[video] fog</c>, Page Up): applies at once to the level being played.</summary>
    public FogMode FogMode
    {
        get => _fogMode;
        set
        {
            _fogMode = value;
            if (_fog is not null) _fog.Mode = value;
        }
    }

    /// <summary>The draw distance × the level's far plane (<c>[video] draw_distance</c>, Page Down): applies at once.</summary>
    public float DrawDistance
    {
        get => _drawDistance;
        set
        {
            _drawDistance = DepthFog.ClampDrawDistance(value);
            if (_fog is not null) _fog.DrawDistance = _drawDistance;
        }
    }

    /// <summary>
    /// The Godot side of the fog against the world's (the script check's test, review M8): null when the environment and
    /// the play camera show what <see cref="DepthFog.Look"/> says for the world's fog (depth fog, the sky unfogged, the
    /// fitted begin, end, curve and density, the far plane), else what differs.
    /// </summary>
    public string? FogMismatch()
    {
        if (_levelWorld is not { } world || WorldEnvironment is not { } env) return null;
        var want = DepthFog.Look(world.Fog, world.Options.Scripts ? _fogMode : FogMode.Off, _drawDistance);
        var wrong = new List<string>();
        if (Math.Abs(_camera.View.Far - want.Far * OniSpace.Scale) > 1e-3f) wrong.Add($"camera far {_camera.View.Far} m, want {want.Far * OniSpace.Scale}");
        bool on = want.Enabled && want.Density > 0;
        if (env.FogEnabled != on) wrong.Add($"fog enabled {env.FogEnabled}, want {on}");
        if (on)
        {
            if (env.FogMode != Godot.Environment.FogModeEnum.Depth) wrong.Add($"fog mode {env.FogMode}");
            if (env.FogSkyAffect != 0) wrong.Add($"sky affect {env.FogSkyAffect}");
            if (Math.Abs(env.FogDepthBegin - want.Begin * OniSpace.Scale) > 1e-3f || Math.Abs(env.FogDepthEnd - want.End * OniSpace.Scale) > 1e-3f ||
                Math.Abs(env.FogDepthCurve - want.Curve) > 1e-4f || Math.Abs(env.FogDensity - want.Density) > 1e-4f)
                wrong.Add($"depth fog {env.FogDepthBegin}–{env.FogDepthEnd} m curve {env.FogDepthCurve} density {env.FogDensity}, want {want.Begin * OniSpace.Scale}–{want.End * OniSpace.Scale} {want.Curve} {want.Density}");
            if (env.FogLightColor != new Color(want.Red, want.Green, want.Blue)) wrong.Add($"fog colour {env.FogLightColor}");
        }
        return wrong.Count == 0 ? null : string.Join("; ", wrong);
    }

    /// <summary>The fog and far plane drawn now (null outside Play).</summary>
    public FogLook? Fog => _fog?.Look;
    public WalkCheck? Check { get; private set; }
    public InputScript? Script => _script;

    /// <summary>
    /// B: every real weapon, full, with two spares each, laid in a row in front of Konoko (<see cref="WeaponRack"/>; the
    /// previous rack's items still lying are taken away first). Not to be confused with <see cref="Armory"/>, the data
    /// set's weapon classes.
    /// </summary>
    public void LayOutWeapons()
    {
        if (_world is null || _player is null) return;
        _rack.Lay(_world, Armory, _player);
    }

    /// <summary><c>--armory</c>: <see cref="LayOutWeapons"/> once Konoko stands on the floor.</summary>
    public void LayOutWeaponsWhenPlaced() => _pendingRack = true;

    /// <summary><c>--exec</c>: BSL lines run as console lines before the world tick each names (after main).</summary>
    public IReadOnlyList<(int Tick, string Line)> ExecLines { get; set; } = Array.Empty<(int, string)>();

    /// <summary><c>--keep-modals=consoles</c>: splash screens close at once, text consoles stay (screenshots).</summary>
    public bool KeepConsolesOnly { get; set; }

    /// <summary>Scripted mouse look: this much mouse motion (pixels) every rendered frame (<c>--look</c>), or null.</summary>
    public Vector2? ScriptedLook { get; set; }

    public override void _Ready()
    {
        _camera = new PlayCamera { Name = GodotNames.Of("PlayCamera") };
        AddChild(_camera);
        _hud = new WeaponHud(this);
        _sound = new SoundPlayer { Name = GodotNames.Of("Sound") };
        AddChild(_sound);
        _hudLayer = new HudLayer { Name = GodotNames.Of("Hud") };
        AddChild(_hudLayer);
        _hudLayer.AddChild(_challengeHud = new ChallengeHud { Name = GodotNames.Of("ChallengeHud") });
        // The modal screens (milestone 5a): over the HUD, under the debug overlay's own layer.
        var screens = new CanvasLayer { Name = GodotNames.Of("Screens"), Layer = 20 };
        AddChild(screens);
        screens.AddChild(_consoleScreen = new TextConsoleScreen { Name = GodotNames.Of("TextConsole") });
        screens.AddChild(_splashScreen = new SplashScreen { Name = GodotNames.Of("Splash") });
        screens.AddChild(_deathScreen = new DeathScreen { Name = GodotNames.Of("Death") });
        screens.AddChild(_console = new ScriptConsole { Name = GodotNames.Of("ScriptConsole"), World = () => _levelWorld });
        _console.Toggled += () => ScreensChanged?.Invoke();
        _consoleScreen.Hud = _hudLayer;
        _hudLayer.WeaponArt = t => _weaponAssets.TextureOf(t);
        _hudLayer.HeadOf = HeadOf;
        // The skip's black (R-SKIP-RUN): over the HUD (which draws nothing while skipping), under the screens.
        var fade = new CanvasLayer { Name = GodotNames.Of("SkipFade"), Layer = 10 };
        AddChild(fade);
        fade.AddChild(_skipFade = new ColorRect
        {
            Color = new Color(0, 0, 0, 0), AnchorRight = 1, AnchorBottom = 1, MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false,
        });
        fade.AddChild(_skipNote = new SkipNoteView
        {
            Name = GodotNames.Of("SkipNote"), AnchorRight = 1, AnchorBottom = 1, MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false,
        });
        AddChild(_labels = new CharacterLabels { Name = GodotNames.Of("Labels"), Visible = false });
        AddChild(_aiDebug = new AiDebugOverlay { Name = GodotNames.Of("AiDebug"), Visible = false });
        Input.JoyConnectionChanged += OnJoyConnectionChanged;
    }

    /// <summary>L: the character labels (<see cref="CharacterLabel"/>) are shown.</summary>
    public bool LabelsVisible
    {
        get => _labels.Visible;
        set => _labels.Visible = value;
    }

    /// <summary>F11, <c>--ai-debug</c>: the AI debug overlay (vision cones, noise rings, AI lines; <see cref="AiDebugOverlay"/>) is shown.</summary>
    public bool AiDebugVisible
    {
        get => _aiDebug.Visible;
        set => _aiDebug.Visible = value;
    }

    /// <summary>Raised after a tick in which <c>save_game</c> stored a continue (<see cref="LevelFlow.Continue"/>; development runs only, <see cref="LevelWorldOptions.ScriptSavePoints"/>).</summary>
    public event Action<Checkpoint>? CheckpointSaved;

    /// <summary>Raised when the level world fails to start (a bug or unexpected data; Main shows the error).</summary>
    public event Action<string>? StartFailed;

    /// <summary>Raised once when the level is won (<see cref="LevelOutcome.Won"/>; Main loads the next level).</summary>
    public event Action? LevelWon;

    /// <summary>A skip is fading out, running or fading in.</summary>
    public bool SkipInProgress => _skip != SkipPhase.None;

    /// <summary>
    /// <c>--playthrough</c> (Task 31): the run that gives the player's input before every world step (Main keeps it
    /// across the level transition); its status changes are printed with the tick.
    /// </summary>
    public Playthrough? Playthrough { get; set; }

    /// <summary>Raised once when <see cref="Playthrough"/> has finished or failed (it then gives no more input).</summary>
    public event Action? PlaythroughEnded;

    /// <summary>The text, HUD and cutscene presentation (milestone 5a).</summary>
    public HudLayer Hud => _hudLayer;

    /// <summary>A modal or death screen is up: it has the keys and the mouse.</summary>
    public bool ScreenOpen => _consoleScreen.Visible || _splashScreen.Visible || _deathScreen.Visible || _console.Visible;

    /// <summary>Raised when a screen opens or closes (the mouse is freed or captured again).</summary>
    public event Action? ScreensChanged;

    /// <summary>The death screen's choice (developer runs): true = retry from the last save point stored, false = restart the level.</summary>
    public event Action<bool>? DeathChosen;

    /// <summary>The level's sounds (milestone 5a): attached while a level world plays.</summary>
    public SoundPlayer Sound => _sound;

    /// <summary>Quitting during Play frees the fighters and the collision world's shapes before Godot checks for leaks.</summary>
    public override void _ExitTree()
    {
        Input.JoyConnectionChanged -= OnJoyConnectionChanged;
        Stop();
    }

    /// <summary>What she plays with: a pad's button or a stick past half its travel makes it that pad; a key, a click or a mouse move the keyboard and mouse.</summary>
    public override void _Input(InputEvent e)
    {
        if (e is InputEventJoypadButton { Pressed: true } || e is InputEventJoypadMotion motion && Math.Abs(motion.AxisValue) >= 0.5f) _padDevice = e.Device;
        else if (e is InputEventKey { Pressed: true } or InputEventMouseButton { Pressed: true }) _padDevice = null;
        else if (e is InputEventMouseMotion mouse && mouse.Relative.LengthSquared() > 16) _padDevice = null;
    }

    /// <summary>
    /// A pad was unplugged: when it was the one in use, Play from the menus asks for the pause menu (when the pause may
    /// open). Plugging one in changes nothing until it sends an input.
    /// </summary>
    private void OnJoyConnectionChanged(long device, bool connected)
    {
        if (connected) return;
        bool inUse = _padDevice == (int)device;
        if (inUse) _padDevice = null;
        if (PauseMenuEnabled && Menus.PauseGate.PauseOnPadLost(State, inUse)) PauseRequested?.Invoke();
    }

    /// <summary>
    /// The data set's armory with its Godot assets, and the level's character placements (the partners' starting
    /// weapons); call before <see cref="Start"/>, which builds the world on the armory's particle library.
    /// </summary>
    public void SetArmory(WeaponAssets assets, IReadOnlyList<CharacterPlacement> placements)
    {
        _weaponAssets = assets;
        _placements = placements;
    }

    /// <summary>
    /// Plays <paramref name="data"/> (its player start is required) as a <see cref="LevelWorld"/> with
    /// <paramref name="options"/> (the player start may move: <see cref="LevelWorldOptions.PlayerStart"/>). The world
    /// starts (the player spawns, <c>main</c> runs) on the first physics tick that finds the floor under the start.
    /// <paramref name="orbit"/>: yaw relative to her facing, pitch (degrees), distance (m).
    /// </summary>
    public void Start(LevelData data, LevelWorldOptions options, Dictionary<OniTexture, ImageTexture> textures, InputScript? script,
        float[]? orbit = null, BuiltLevel? level = null)
    {
        Stop();
        _autosave = new AutosavePolicy();
        _setup = data.Player ?? throw new ArgumentException($"level {data.Number} has no usable player start", nameof(data));
        _textures = textures;
        _built = level;
        // A new world starts unshaded (R-Shade): drop a previous world's env_shade on the same built level.
        _shadeVersion = 0;
        if (level is not null) foreach (var key in level.PieceMeshes.Keys) level.SetPieceShade(key, null);
        _collision = new GodotCollisionWorld(this, level);
        _camera.IgnoreBody(_collision.Body);
        _camera.Space = () => _collision?.Direct;
        _hudLayer.Space = () => _collision?.Direct;
        _levelWorld = new LevelWorld(data, _collision, _collision, options);
        _levelWorld.Log.Output = line => GD.Print(line);
        if (options.Trace) _levelWorld.DebugPrinted += line => GD.Print($"dprint {line}");
        _world = _levelWorld.Combat;
        _rack = new WeaponRack();
        _particles = new ParticleView(_world.Particles, _weaponAssets, this, _collision);
        foreach (string warning in (data.Particles ?? Armory.Particles).Warnings)
            if (warning.StartsWith("particle action", StringComparison.Ordinal) && LoggedParticleWarnings.Add(warning)) GD.Print(warning);
        // Every texture and mesh uploaded now, not on the first shot: the level's classes (the armory's and its
        // environment particles').
        _particles.Prewarm((data.Particles ?? Armory.Particles).Classes);
        _decals = new DecalView(_levelWorld.EnvironmentParticles, _world.Particles, data.Level.Environment, _weaponAssets, this);
        _objects = new LevelObjectsView { Name = GodotNames.Of("LevelObjects") };
        AddChild(_objects);
        _objects.Build(_levelWorld, textures);
        _objects.SetVolumesVisible(level?.CollisionVisible == true);
        BuildCorpses(data);
        _sound.Attach(_levelWorld);
        _script = script;
        _scriptTick = 0;
        Check = script is null ? null : new WalkCheck(expectJump: script.Text.Contains("jump", StringComparison.Ordinal));
        Paused = false;
        _started = false;
        _spawnTicks = 0;
        SetSkip(SkipPhase.None);
        _skipRequested = _wonRaised = false;
        _lastContinue = null;
        _opening = Kind == PlayModeKind.Movie ? new OpeningWatch() : null;
        _movieEnded = false;
        var (at, facing) = options.PlayerStart ?? (_setup.Placement.Position, _setup.Facing);
        _startAt = at;
        _camera.Reset(Target(at), facing);
        if (orbit is [var yaw, var pitch, var distance])
            _camera.Orbit(_camera.Yaw + Mathf.DegToRad(yaw), Mathf.DegToRad(pitch), distance);
        _camera.Current = true;
        // The level's fog and far plane (docs/formats/environment.md "Fog and draw distance"): drawn from the first frame
        // after main has run (Render), never the engine's load-time values the original never shows.
        _fog = WorldEnvironment is { } environment ? new FogView(environment, _camera.View) { Mode = _fogMode, DrawDistance = _drawDistance } : null;
        SyncPieces();
    }

    /// <summary>
    /// As <see cref="Start"/>, then the first physics tick restores <paramref name="snapshot"/> instead of starting the level (spec §4.2):
    /// the pieces are pushed, the doors snapped, the camera put back and what was sounding cued. <see cref="RestoreSettleTicks"/> ticks
    /// then pass with the world still, so the shapes the pieces switched reach the physics space.
    /// </summary>
    public void StartRestored(LevelData data, LevelWorldOptions options, Dictionary<OniTexture, ImageTexture> textures, BuiltLevel? level, Snapshot snapshot)
    {
        Start(data, options, textures, null, null, level);
        _restoring = snapshot;
    }

    /// <summary>
    /// Set after <see cref="Start"/>: the view stays black until this world has begun and settled. <see cref="Stop"/> takes the black away, and <see cref="_Process"/>
    /// draws nothing before she stands, so without it a few frames would show the level without her.
    /// </summary>
    public void HoldBlack()
    {
        _holdBlack = true;
        _skipFade.Color = Colors.Black;
        _skipFade.Visible = true;
    }

    public Snapshot CaptureNow() => _levelWorld!.Capture(BuildInfo.Label, _camera.HostState());

    /// <summary>
    /// Spec §8.8: one throw-away capture of the world just made, while the loading screen is still up, so the first autosave of the level does
    /// not pay for compiling the capture's code and growing the writers' buffer. Prints what it cost.
    /// </summary>
    /// <summary>
    /// Prepares every class the level may show (placed, legacy, and the costumes and upgrades R-Class can draw) behind the
    /// loading screen, so a drawn class no placement names doesn't upload its textures on the frame it first appears.
    /// </summary>
    public void WarmClasses()
    {
        if (_levelWorld is null) return;
        var clock = Stopwatch.StartNew();
        foreach (var c in _levelWorld.Data.Classes.OrderBy(e => e.Key, StringComparer.Ordinal)) AssetsOf(c.Value.Character);
        GD.Print($"classes: {_levelWorld.Data.Classes.Count} warmed in {clock.Elapsed.TotalMilliseconds:0.0} ms");
    }

    public void WarmCapture()
    {
        if (_levelWorld is null) return;
        var clock = Stopwatch.StartNew();
        _levelWorld.Capture(BuildInfo.Label, _camera.HostState());
        GD.Print($"capture: warmed in {clock.Elapsed.TotalMilliseconds:0.0} ms");
    }

    /// <summary>The check's capture: timed (the capture alone, on the main thread, as an autosave's), and its size noted.</summary>
    private Snapshot TimedCapture()
    {
        var clock = Stopwatch.StartNew();
        var snapshot = CaptureNow();
        SaveCosts.CaptureMs.Add(clock.Elapsed.TotalMilliseconds);
        SaveCosts.Bytes.Add(snapshot.Sections.Sum(s => s.Bytes.Length));
        return snapshot;
    }

    /// <summary>
    /// After a stepped frame: the check's moment (a window opens or closes; a closed one restores in place for its replay), or
    /// <c>--save-every</c>'s. Only while the level plays: a won or lost world is never restored (Main moves on from it).
    /// </summary>
    private void AfterSaveCheck()
    {
        var world = _levelWorld!;
        if (SaveCheck is { Replaying: false } check)
        {
            // A won or lost world takes no new window; an open one closes with this tick (its replay ends won or lost as the run did).
            bool open = check.Tape is not null;
            if (check.AfterRunTick(world, TimedCapture, line => GD.Print(line), last: world.Outcome != LevelOutcome.Playing) is { } saved)
                RestoreInPlace(saved, InPlace.Check);
            else if (!open && check.Tape is not null)
            {
                // The save is taken: from here the run goes on in a new physics space, as its restore will, after as many of the space's own steps
                // (the restore's reset comes on its BeginLevel frame, which is a settle tick).
                _collision!.ResetSpace();
                _settleTicks = RestoreSettleTicks - 1;
            }
            return;
        }
        if ((SaveEvery ?? ResetEvery) is not { } every || world.Outcome != LevelOutcome.Playing || world.Cutscene.Skipping) return;
        if (_nextSaveAt < 0) _nextSaveAt = every;
        if (world.Tick < _nextSaveAt) return;
        _nextSaveAt = world.Tick + every;
        if (SaveEvery is null)
        {
            // --reset-every: what a restore here would do to the physics, and nothing else (the twin of saves-check's save moment above).
            _collision!.ResetSpace();
            _settleTicks = RestoreSettleTicks - 1;
            return;
        }
        // Through the bytes, as a file would be.
        RestoreInPlace(Snapshot.Parse(TimedCapture().ToBytes()), InPlace.Every);
    }

    /// <summary>The world being played is taken over by <paramref name="snapshot"/> restored into a new one, over the same level, as a death's restore is.</summary>
    private void RestoreInPlace(Snapshot snapshot, InPlace why)
    {
        var clock = Stopwatch.StartNew();
        _replayIndex = 0;
        var world = _levelWorld!;
        // The check's restores reuse the built level, whose pieces already show the world being left: every one is made the opposite of
        // what that world has (shown and solid becomes hidden and passable), so the restore must push each piece itself, or the replay
        // parts at once (Task 12's fix round: a restore without PieceSwitch.MarkAllChanged otherwise passed).
        if (_built is { } built)
            foreach (var key in built.PieceShapes.Keys) built.SetPiece(key, !world.Pieces.Visible(key), !world.Pieces.Solid(key));
        StartRestored(world.Data, world.Options, _textures, _built, snapshot);
        _inPlace = why;
        _restoreMs = clock.Elapsed.TotalMilliseconds;   // the rest is BeginLevel's, on the next frame
    }

    /// <summary>One frame of the check's replay: the tape's ticks of that frame, then what the host does after ticks.</summary>
    private void StepReplay(SaveCheck check)
    {
        var world = _levelWorld!;
        check.ReplayFrame(world, _replayIndex);
        // The run's camera followed her input's yaw and the recoil (RunPlaythrough, after Step): so does the replay's, for the run to go on from.
        _camera.Orbit(world.PlayerBrain.Input.CameraYaw, _camera.Pitch, _camera.Distance);
        if (_player is { AimKick: > 0 } p) _camera.Turn(0, -p.AimKick);
        AfterTicks();
        if (!check.AfterReplayTick(world, _replayIndex, TimedCapture, line => GD.Print(line)))
        {
            _replayIndex++;
            return;
        }
        _replayIndex = 0;
        Playthrough?.Rebind(world);
    }

    /// <summary>The classes a sparring partner can be (the level's placed classes, loaded with their animations).</summary>
    public void SetClasses(IReadOnlyList<CombatClass> classes)
    {
        _classes.Clear();
        foreach (var c in classes) _classes[c.Name] = c;
        Roster = new SparringRoster(classes.Select(c => c.Name).ToList(), _setup?.Character.ClassName, PartnerWeapons(Armory));
        RosterChanged?.Invoke();
    }

    /// <summary>
    /// The weapons a partner can be given: the armory's real ones (spec §7.1: not w10_sni, never used, nor w12_ba2, the
    /// Wave Motion Cannon's beam), in weapon number order.
    /// </summary>
    public static IReadOnlyList<string> PartnerWeapons(Armory armory) => armory.RealWeapons;

    /// <summary>The spare clips or cells a partner given a weapon by name gets (R-AIWeapon reloads with them).</summary>
    public const int PartnerSpares = 2;

    /// <summary>
    /// G: a sparring partner of the roster's class in front of Konoko (or where there is room), facing her, on team
    /// Syndicate (hostile to Konoko, R-Teams), armed by <paramref name="weapon"/> (else the roster's choice): null is the
    /// class's starting weapon in this level, <see cref="SparringRoster.NoWeapon"/> unarmed; <paramref name="distance"/>
    /// units away, with <paramref name="health"/> (null: the class's). Null when there is no class or no room.
    /// </summary>
    public Fighter? SpawnPartner(string? className = null, string? weapon = null, float distance = SparringRoster.SpawnDistance,
        int? health = null)
    {
        if (_world is null || _player is null) return null;
        if ((className ?? Roster.Selected) is not { } name || !_classes.TryGetValue(name, out var combatClass)) return null;
        if (SparringRoster.SpawnPoint(_world, _player, distance) is not { } spot) return null;
        var to = _player.Ground - new System.Numerics.Vector2(spot.X, spot.Z);
        var settings = Roster.NextSettings();
        var partner = AddFighter(combatClass, spot, MathF.Atan2(to.X, to.Y), new SparringBrain(settings), Teams.Syndicate, health);
        ArmPartner(partner, weapon ?? settings.Weapon);
        return partner;
    }

    /// <summary>
    /// A partner's weapon (milestone 4b spec §3.2): null = the weapon, magazine and spares of the first placement of its
    /// class in this level that carries one (unarmed when none does); <see cref="SparringRoster.NoWeapon"/> = unarmed;
    /// a weapon name = that weapon, full, with <see cref="PartnerSpares"/> spares of its kind.
    /// </summary>
    private void ArmPartner(Fighter partner, string? weapon)
    {
        if (weapon is null)
        {
            if (_placements.FirstOrDefault(p => p.ClassName == partner.Name && p.HasWeapon && Armory.Find(p.Weapon) is not null)
                is { } placement)
                Armory.Equip(partner, placement, player: false);
        }
        else if (weapon != SparringRoster.NoWeapon && Armory.Find(weapon) is { } weaponClass)
        {
            partner.Arm(Armory.Create(weapon));
            partner.Inventory.Uncapped = true;
            if (weaponClass.UsesCells) partner.Inventory.Cells = PartnerSpares;
            else partner.Inventory.Clips = PartnerSpares;
        }
    }

    /// <summary>
    /// X: removes every sparring partner the partner, duel and range tools spawned (and their bodies). Level and script
    /// characters stay: removing them behind the scripts' back would leave tasks waiting on them for ever.
    /// </summary>
    public void ClearPartners()
    {
        if (_world is null) return;
        foreach (var f in SparringRoster.Partners(_world.Fighters, _player, f => _levelWorld?.Characters.Of(f) is not null))
            RemoveFighter(f);
    }

    /// <summary>Applies the roster's passive mode and aggression to every partner (each keeps its own seed).</summary>
    public void UpdatePartners()
    {
        if (_world is not null)
            foreach (var f in _world.Fighters)
                if (f.Brain is SparringBrain brain) brain.Settings = Roster.Settings with { Seed = brain.Settings.Seed };
        RosterChanged?.Invoke();
    }

    /// <summary>
    /// <c>--duel</c>: a partner of <paramref name="className"/> is spawned in front of Konoko once she stands on the floor;
    /// a scripted run then records a <see cref="DuelCheck"/>. <paramref name="ai"/> (<c>--duel-ai</c>, 5b-3): the partner
    /// is a <see cref="MeleeBrain"/> with the class's MELE profile in this level (<see cref="MeleeBrain.ProfileFor"/>).
    /// </summary>
    public void StartDuel(string className, bool ai = false)
    {
        _pendingDuel = className;
        _pendingDuelAi = ai;
    }

    /// <summary>
    /// <c>--range</c>: once Konoko stands on the floor she is given <paramref name="weapon"/> (one shot short of full,
    /// <see cref="RangeSpares"/> spares) and <paramref name="partners"/> sparring partners of <paramref name="className"/>
    /// (with <see cref="RangePartnerHealth"/>) stand <see cref="RangeDistance"/> ahead (then to her sides), armed with
    /// <paramref name="partnerWeapon"/> or the same weapon; a scripted run then records a <see cref="RangeCheck"/> (heavy
    /// fire with more than one partner), its partners holding their fire until she has reloaded and fired.
    /// </summary>
    public void StartRange(string className, string weapon, string? partnerWeapon, int partners, int? aiCombat = null) =>
        _pendingRange = (className, weapon, partnerWeapon, partners, aiCombat);

    /// <summary>The weapon the range's gun-AI partners hold (5b-4; null: no such partner).</summary>
    public string? RangePartnerWeapon { get; private set; }

    public void Stop()
    {
        _pendingDuel = null;
        _pendingDuelAi = false;
        _pendingRange = null;
        _pendingRack = false;
        ScriptCheck = null;
        _scriptTargets = new List<Fighter>();
        Duel = null;
        Range = null;
        _rangeHoldsFire = false;
        _sound.Detach();
        _consoleScreen.Hide();
        _splashScreen.Hide();
        _deathScreen.Hide();
        _console.Close();
        _modalShown = _deathShown = _wonRaised = false;
        _restoring = null;   // a restore must not outlive the world it was for
        _inPlace = InPlace.None;
        DiedAt = null;
        _settleTicks = 0;
        StartCarry = null;
        _deathFading = _deathFadeDone = _holdBlack = false;
        _deathFade = 0;
        _swallowed.Clear();
        SetSkip(SkipPhase.None);
        _skipRequested = false;
        _skipFade.Visible = false;
        _lastContinue = null;
        _opening = null;
        _labels.Sync(null, 1);
        _aiDebug.Sync(null, 1);
        _built?.SyncNavigation(null, -1);
        _hudLayer.Sync(null, 1);
        foreach (var view in _views) view.Free();
        _views.Clear();
        _viewOf.Clear();
        foreach (var item in _items.Values) item.Free();
        _items.Clear();
        _particles?.Free();
        _particles = null;
        _fog?.Detach();
        _fog = null;
        _decals?.Free();
        _decals = null;
        _objects?.QueueFree();
        _objects = null;
        _corpses?.QueueFree();
        _corpses = null;
        _assets.Clear();
        _collision?.Free();
        _collision = null;
        _built = null;
        _levelWorld = null;
        _world = null;
        _player = null;
        _setup = null;
        _script = null;
        Check = null;
        _camera.Current = false;
        _hud?.Hide();
    }

    /// <summary>
    /// The play camera orbits Konoko at <paramref name="yawDegrees"/> from behind her (her facing now), pitch
    /// <paramref name="pitchDegrees"/>, <paramref name="distance"/> metres (<c>--freeze-orbit</c> on a frozen scripted run).
    /// </summary>
    public void OrbitPlayer(float yawDegrees, float pitchDegrees, float distance)
    {
        if (_player is null) return;
        _camera.Orbit(_player.Facing + Mathf.Pi + Mathf.DegToRad(yawDegrees), Mathf.DegToRad(pitchDegrees), distance);
    }

    /// <summary>F5: Konoko again at the player start (or the --spawn spot) with full health; the fight goes on.</summary>
    public void RespawnPlayer()
    {
        if (_levelWorld is null || _player is null) return;
        RemoveView(_player);
        _player = _levelWorld.RespawnPlayer()!;
        AddView(_player, _setup!.Character);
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
    public Fighter AddFighter(CombatClass combatClass, System.Numerics.Vector3 position, float facing, IBrain brain, int team,
        int? health = null)
    {
        var fighter = _world!.Spawn(FighterSetup.From(combatClass), position, facing, brain, team, health, SpawnSearch);
        AddView(fighter, combatClass.Character);
        return fighter;
    }

    public void RemoveFighter(Fighter fighter)
    {
        _world?.Remove(fighter);
        RemoveView(fighter);
    }

    private void RemoveView(Fighter fighter)
    {
        var view = _views.FirstOrDefault(v => v.Fighter == fighter);
        if (view is null) return;
        view.Free();
        _views.Remove(view);
        _viewOf.Remove(fighter);
    }

    /// <summary>
    /// The level's static body joins the physics space with the scene: the world starts (Konoko spawns on the floor
    /// below her start, <c>main</c> runs) once a floor is found there, or after <see cref="SpawnTicks"/> ticks (she then
    /// falls). False while it waits.
    /// </summary>
    /// <summary>Ours (spec §6): a restore within a level should take at most this; above it a loading screen shows, and that is reported to the user.</summary>
    public const double RestoreTargetSeconds = 3.0;

    /// <summary>
    /// <c>--restore-bench</c>: how long one rebuild of the scene over the loaded level takes, up to the first tick of the new world.
    /// Set before <see cref="Start"/>; the line is printed after the new world's first tick and its first <see cref="SyncViews"/>.
    /// </summary>
    public Stopwatch? RestoreBenchClock { get; set; }

    /// <summary>
    /// <c>--saves</c> (Task 12, spec §8.5): the check rides along the run. At its save moments the world is captured and a window
    /// runs taped; then the snapshot is restored in place (<see cref="StartRestored"/>, a new collision world over the same built
    /// level) and the tape replays frame by frame, the harness waiting; then the harness goes on in the restored world.
    /// </summary>
    public SaveCheck? SaveCheck { get; set; }

    /// <summary><c>--save-every</c> (spec §8.6): the world is captured and restored in place every this many ticks, with no replay; the harness goes on in it.</summary>
    public int? SaveEvery { get; set; }

    /// <summary>
    /// <c>--reset-every</c>: the plain twin of <see cref="SaveEvery"/> for saves-check's end-to-end pairs. At the same moments the physics space
    /// is made anew and the restore's settle ticks pass, so both runs ask Godot's collision with the same history (GodotCollisionWorld.ResetSpace).
    /// </summary>
    public int? ResetEvery { get; set; }

    /// <summary>The restores <see cref="SaveEvery"/> made.</summary>
    public int SaveEveryRestores { get; private set; }

    /// <summary>What the check's captures and restores cost: milliseconds on the main thread, and the snapshots' sizes in bytes.</summary>
    public (List<double> CaptureMs, List<int> Bytes, List<double> RestoreMs) SaveCosts { get; } = (new(), new(), new());

    private enum InPlace { None, Check, Every }

    // Why the restore under way is one (none: a game's restore, Main's); the replay's next frame; the next --save-every tick.
    private InPlace _inPlace;
    private int _replayIndex, _nextSaveAt = -1, _physicsFrame;
    private double _restoreMs;
    private int _soundWatch = -1;

    // The begun world's warm-up capture is made once per game: what it warms is the code, which stays warm.
    private bool _warmedBegun;

    private bool BeginLevel()
    {
        if (_collision!.FindFloor(_startAt, 25, SpawnSearch) is null && ++_spawnTicks < SpawnTicks) return false;
        // Set first: a start that throws must not be retried every tick (the world refuses a second start).
        _started = true;
        var beginClock = Stopwatch.StartNew();
        bool restored = false, restoring = _restoring is not null;
        try
        {
            if (_restoring is { } snapshot)
            {
                _levelWorld!.Restore(snapshot);
                _autosave.Restored(_levelWorld.Tick);
                _restoring = null;
                _levelWorld.ResyncSounds();
                _settleTicks = RestoreSettleTicks;
                _player = _levelWorld.Player ?? throw new SnapshotException($"level {_levelWorld.Data.Number}: a snapshot without a player");
                // The pivot is where she stands, not at the player start Start put it: it must not glide across the level.
                _camera.Reset(Target((_levelWorld.CameraStar ?? _player).Position), _player.Facing);
                // The pieces first: the camera's arm sweeps the level as it is put back, and the built level may still show the world left behind.
                SyncPieces();
                _camera.RestoreHost(snapshot.Section("HOST"));
                // The check's restores: the camera must say back what it was given (a broken restore of it shows nowhere else): its yaw, pitch,
                // distance and aim blend exactly. Its side offset only as far as its arm then fits: the arm is swept from where she stands, not
                // from the pivot the follow lag had at the save, so a wall beside her may hold it shorter (vanilla level 18: 0.44 saved, 0.40 back).
                if (_inPlace != InPlace.None && !PlayCamera.SameHost(snapshot.Section("HOST"), _camera.HostState()))
                {
                    static string Floats(byte[] b) => string.Join(",", Enumerable.Range(0, b.Length / 4).Select(i => BitConverter.ToSingle(b, i * 4).ToString("R", System.Globalization.CultureInfo.InvariantCulture)));
                    GD.Print($"saves bad tick={_levelWorld.Tick} at=restore reason=host saved={Floats(snapshot.Section("HOST"))} now={Floats(_camera.HostState())}");
                    SaveCheck?.CountMismatch();
                }
                restored = true;
            }
            else
            {
                _levelWorld!.Start();
                _holdBlack = false;
                if (StartCarry is { } carry && _levelWorld.Player is { } carrier) _levelWorld.Flow.Apply(carry.AtStart(carrier.Position, carrier.Facing));
                StartCarry = null;
            }
            _lastContinue = _levelWorld.Flow.Continue;
            _player = _levelWorld.Player ?? throw new InvalidOperationException($"level {_levelWorld.Data.Number}: no player spawned");
        }
        catch (SnapshotException e) when (_inPlace != InPlace.None)
        {
            // The check's own restore failed: that is the check failing, not a damaged file to pass over.
            _player = null;
            SaveCheck?.Abandon(_levelWorld, e.Message.Replace(' ', '_'), line => GD.Print(line));
            GD.PushError($"saves: a restore in place failed at tick {_levelWorld?.Tick}: {e.Message}");
            _inPlace = InPlace.None;
            StartFailed?.Invoke(e.Message);
            return false;
        }
        catch (Exception e) when (RestoreChoice.OnFailure(e, restoring, _inPlace != InPlace.None) == StartFailure.PassOver)
        {
            // A damaged file, another version, or a restore that threw anything else (a build skew in some State): Main passes the file over and goes on
            // to the next in its order, then the level's start. Not a failure of the level. The unexpected kinds keep their stack in the log.
            if (e is not SnapshotException) GD.PushError($"saves: a restore threw {e}");
            _player = null;
            RestoreFailed?.Invoke(e as SnapshotException ?? new SnapshotException($"the restore threw {e.GetType().Name}: {e.Message}"));
            return false;
        }
        catch (Exception e)
        {
            GD.PushError(e.ToString());
            _holdBlack = false;
            _skipFade.Visible = false;   // the error shows over it
            _player = null;   // the world stays frozen (no player) until Main leaves the level
            StartFailed?.Invoke(e.Message);
            return false;
        }
        AddView(_player, _setup!.Character);
        SyncPieces();
        if (restored) _collision!.ResetSpace();   // a space of its own, as saves-check's run has from its save on (GodotCollisionWorld.ResetSpace)
        // The check's restores: the built level (reused, its pieces made the opposite of the world left behind: RestoreInPlace) must now
        // show and collide as the restored world's pieces say, every one.
        if (restored && _inPlace != InPlace.None && _built is { } shown)
        {
            var pieces = _levelWorld!.Pieces;
            var wrong = shown.PieceShapes.Keys.Concat(shown.PieceMeshes.Keys).Distinct().Where(k => !shown.Shows(k, pieces.Visible(k), pieces.Solid(k))).ToList();
            if (wrong.Count > 0)
            {
                GD.Print($"saves bad tick={_levelWorld.Tick} at=restore reason=pieces count={wrong.Count} first={wrong[0]}");
                SaveCheck?.CountMismatch();
            }
        }
        if (restored)
        {
            // Everything shows as it was at once: a save with a modal up runs no tick, so nothing would make the other fighters' views until it closes.
            SyncViews();
            _objects?.SnapAll();
            foreach (var view in _views) view.Snap(_collision!);
        }
        var start = _player.Controller;
        var data = _levelWorld.Data;
        GD.Print($"play: {_setup.Character.ClassName} at {start.Position} facing {Mathf.RadToDeg(start.Facing):0.#}°, " +
                 $"{_setup.Moves.Animations.Count} movement animations, {_player.Weapon?.Class.Name ?? "unarmed"}, " +
                 $"{_world!.Items.Count} items{(_script is null ? "" : $", script of {_script.TotalTicks} ticks")}, " +
                 (_levelWorld.Options.Scripts
                     ? $"scripts {data.Scripts?.Files.Count ?? 0} files, {_levelWorld.Scripts.FunctionNames.Count} functions, " +
                       $"{_levelWorld.Scripts.Tasks.Count} tasks after main"
                     : "scripts off"));
        if (data.ScriptsReplacedMod is { } mod)
            GD.Print($"play: this install's IGMD/{System.IO.Path.GetFileName(data.Scripts?.Folder)} holds the AE installer mod '{mod}'; " +
                     "running the level's story scripts from the installer's core packages instead");
        if (RestoreBenchClock is not null) BenchRestoreWork();
        // Spec §8.8: the world has begun, with its fighters and particles: one more throw-away capture on this frame, which builds the level
        // anyway, so the code of every part of a capture is ready before the first autosave (the loading screen's warms only what an unbegun
        // world has).
        if (!_warmedBegun)
        {
            _warmedBegun = true;
            WarmCapture();
        }
        if (_inPlace != InPlace.None)
        {
            SaveCosts.RestoreMs.Add(_restoreMs + beginClock.Elapsed.TotalMilliseconds);
            // The resync's starts are heard on the settle frame's read, at the restored tick; none of them again on the next (carried item 11).
            _sound.Starts = new List<(int, string)>();
            _soundWatch = _levelWorld.Tick;
            if (_inPlace == InPlace.Every)
            {
                SaveEveryRestores++;
                Playthrough?.Rebind(_levelWorld);   // the check's replay rebinds when it is done
            }
            _inPlace = InPlace.None;
            return true;
        }
        if (restored) Restored?.Invoke();
        return true;
    }

    /// <summary>
    /// <c>--restore-bench</c>: what a restore adds to the plain start, as far as it can be done without a snapshot: every placed
    /// character spawned in the new world (their views and classes are made by the first <see cref="SyncViews"/>), and every
    /// piece given to the Godot collision and the built level, as <c>PieceSwitch.MarkAllChanged</c> and the drain will.
    /// </summary>
    private void BenchRestoreWork()
    {
        foreach (var p in _levelWorld!.Data.Placements.Where(p => !p.IsPlayer)) _levelWorld.Characters.Spawn(p.Name, force: true);
        var pieces = _levelWorld.Pieces;
        _benchPieces = 0;
        foreach (var piece in pieces.Pieces.All)
        {
            _collision!.SetPiece(piece.Key, pieces.Visible(piece.Key), pieces.Solid(piece.Key));
            _built?.SetPiece(piece.Key, pieces.Visible(piece.Key), pieces.Solid(piece.Key));
            _benchPieces++;
        }
    }

    private int _benchPieces;

    /// <summary>After the first views are made: the bench's line.</summary>
    private void PrintRestoreBench()
    {
        if (RestoreBenchClock is not { } bench) return;
        GD.Print($"restore-bench level={_levelWorld!.Data.Number} scene_ms={bench.Elapsed.TotalMilliseconds:0} fighters={_world!.Fighters.Count} views={_views.Count} " +
                 $"classes_prepared={_assets.Count} pieces={_benchPieces} target_s={RestoreTargetSeconds} (no GPU uploads headless: a floor)");
        RestoreBenchClock = null;
    }

    /// <summary>F9: the trigger-volume boxes with the collision view (Play only).</summary>
    public void SetVolumesVisible(bool visible) => _objects?.SetVolumesVisible(visible);

    /// <summary>The pieces whose state changed (scripts, doors, glass) are shown, hidden, made solid or passable in the built level.</summary>
    private void SyncPieces()
    {
        if (_levelWorld is null) return;
        var pieces = _levelWorld.Pieces;
        foreach (var key in pieces.DrainChanged()) _built?.SetPiece(key, pieces.Visible(key), pieces.Solid(key));
        // R-Shade: env_shade's flat shades, re-applied after a change (they are few and rare: cutscenes and level starts).
        var scenery = _levelWorld.Scenery;
        if (_built is null || scenery.ShadeVersion == _shadeVersion) return;
        _shadeVersion = scenery.ShadeVersion;
        foreach (var (group, shade) in scenery.GroupShades)
        foreach (var key in pieces.Pieces.InGroup(group))
            _built.SetPieceShade(key, new Color(shade.X, shade.Y, shade.Z));
    }

    private int _shadeVersion;

    /// <summary>A view for every fighter that has none (characters the scripts spawn), and none for those that left.</summary>
    private void SyncViews()
    {
        var fighters = _world!.Fighters;
        foreach (var view in _views.Where(v => !fighters.Contains(v.Fighter)).ToList())
        {
            view.Free();
            _views.Remove(view);
            _viewOf.Remove(view.Fighter);
        }
        foreach (var fighter in fighters)
            if (_views.All(v => v.Fighter != fighter) && _levelWorld!.Data.Classes.TryGetValue(fighter.Name, out var combatClass))
                AddView(fighter, combatClass.Character);
    }

    /// <summary>
    /// The level's pre-placed corpses (CRSA; level 1: the dead agent in bay 3, level 2: two bodies) lie where the data
    /// poses them for the whole level: they hold the corpse ring's fixed slots, which dying characters never recycle
    /// (scripted-characters.md §10.2).
    /// </summary>
    private void BuildCorpses(LevelData data)
    {
        _corpses = new Node3D { Name = GodotNames.Of("Corpses") };
        AddChild(_corpses);
        int index = 0;
        foreach (var corpse in data.Characters.Corpses.Placed)
        {
            index++;
            if (corpse.BonePose is not { } pose || !data.CorpseClasses.TryGetValue(corpse.ClassName, out var character)) continue;
            _corpses.AddChild(CharacterBuilder.InstantiateCorpse(AssetsOf(character), pose, $"corpse{index}_{corpse.ClassName}"));
        }
    }

    private CharacterAssets AssetsOf(Character character)
    {
        if (!_assets.TryGetValue(character, out var assets))
        {
            _assets[character] = assets = CharacterBuilder.Prepare(character, _textures);
            assets.SetLit(_lit);
        }
        return assets;
    }

    private void AddView(Fighter fighter, Character character)
    {
        var assets = AssetsOf(character);
        var made = new FighterView(fighter, assets, _weaponAssets, this);
        _views.Add(made);
        _viewOf[fighter] = made;
    }

    public override void _PhysicsProcess(double delta)
    {
        _physicsFrame++;
        if (_levelWorld is null || _world is null || _collision is null || Paused) return;
        if (!_started && !BeginLevel()) return;
        if (_player is null) return;
        if (_levelWorld.Tape is { } tape) tape.Frame = _physicsFrame;
        if (_settleTicks > 0)
        {
            // What was sounding is cued (LevelWorld.ResyncSounds); the sound player reads it once, here, with the listener where she is. A modal may keep
            // the first step away for as long as the player likes, and a resync's cues are gone by the first step's reader.
            if (_settleTicks == RestoreSettleTicks)
            {
                SyncListener(1);
                _sound.AfterTick();
            }
            if (--_settleTicks == 0) _holdBlack = false;
            return;
        }
        if (_deathFading)
        {
            StepDeathFade(delta);
            return;
        }
        if (SaveCheck is { Replaying: true } replaying)
        {
            StepReplay(replaying);
            return;
        }
        if (_pendingDuel is { } duel)
        {
            _pendingDuel = null;
            // The duel check is hand to hand: its partner is unarmed whatever the class carries in the level.
            if (SpawnPartner(duel, SparringRoster.NoWeapon, health: _pendingDuelAi ? DuelAiHealth : null) is { } partner)
            {
                if (PartnerHealthPercent is { } percent) partner.SetHealth(Math.Max(1, partner.MaxHealth * percent / 100));
                var profile = _pendingDuelAi ? MeleeBrain.ProfileFor(_levelWorld.Data, duel) : null;
                if (_pendingDuelAi)
                {
                    // 5b-3: an AI partner fights with its class's MELE profile (ruling "Duel check").
                    var kit = profile is null ? null : MeleeKits.For(profile, partner.Moves, message => GD.Print($"duel-ai: {message}"));
                    var ai = new MeleeBrain(kit, Roster.NextSettings().Seed, new MeleeSettings(_levelWorld.Difficulty));
                    ai.Melee.Ground = new MeleeGround(_world.Level, _levelWorld.Nav.Available ? _levelWorld.Nav : null);
                    partner.Brain = ai;
                    GD.Print($"duel-ai: '{duel}' fights with MELE {(profile is null ? "none" : $"{profile.Id} {profile.Name}")}");
                }
                if (_script is not null)
                {
                    LookAt(partner);
                    Duel = new DuelCheck(_player, partner) { Profile = profile };
                }
            }
            else
            {
                DuelFailed?.Invoke(_classes.ContainsKey(duel)
                    ? $"no room for a '{duel}' partner in front of the player start"
                    : $"'{duel}' is not placed in this level (classes: {string.Join(", ", _classes.Keys)})");
            }
        }
        if (_pendingRack)
        {
            _pendingRack = false;
            LayOutWeapons();
        }
        if (_pendingRange is { } range)
        {
            _pendingRange = null;
            if (BeginRange(range.Class, range.Weapon, range.PartnerWeapon, range.Partners, range.AiCombat) is { } failure)
                RangeFailed?.Invoke(failure);
        }
        var player = _player;
        var brain = _levelWorld.PlayerBrain;
        if (_script is not null && _scriptTargets.Where(f => f.Alive)
                .OrderBy(f => System.Numerics.Vector2.Distance(f.Ground, player.Ground)).FirstOrDefault() is { } aim)
        {
            // There is no target lock: a scripted duel or range aims the camera at its nearest living partner every tick,
            // as a player aims with the mouse, so the combat stance and the shots face it.
            // With the shoulder offset (R-ShoulderCam) it turns so the centre ray, not the pivot's line, crosses him.
            var to = aim.Ground - _player.Ground;
            if (to.LengthSquared() > 1e-6f) _camera.Orbit(_camera.YawToward(Target(aim.Position)) + _scriptBarrelYaw, _camera.Pitch, _camera.Distance);
            // A range run aims as a player watching the crosshair (R-Crosshair): the shots leave along the barrel
            // (R-AimPoint), so the mouse is moved by part of the barrel's error to his chest each tick (this also pulls
            // R-Recoil's aim kick down). Its yaw part is kept as an offset to the turn above.
            if (Range is not null && player.Barrel() is { } barrel)
            {
                Span<Sphere> spheres = stackalloc Sphere[OniNextgen.Formats.Templates.Bones.Count];
                aim.Shape.Spheres(aim.Controller, spheres);
                var chest = spheres[(int)OniNextgen.Formats.Templates.Bone.Chest].Center - barrel.Origin;
                if (chest.LengthSquared() > 1e-4f)
                {
                    var d = barrel.Direction;
                    chest = System.Numerics.Vector3.Normalize(chest);
                    float yaw = Mathf.Wrap(MathF.Atan2(-chest.X, -chest.Z) - MathF.Atan2(-d.X, -d.Z), -Mathf.Pi, Mathf.Pi);
                    float pitch = MathF.Asin(Math.Clamp(chest.Y, -1, 1)) - MathF.Asin(Math.Clamp(d.Y, -1, 1));
                    _scriptBarrelYaw = Mathf.Clamp(_scriptBarrelYaw + ScriptAimGain * yaw, -0.5f, 0.5f);
                    _camera.Orbit(_camera.Yaw + ScriptAimGain * yaw, _camera.Pitch + ScriptAimGain * pitch, _camera.Distance);
                }
            }
        }
        // The weapon aims where the camera's centre ray first meets the level or a character (R-AimPoint).
        var aimRay = _camera.CentreRay();
        if (_script is not null)
        {
            brain.Input = _script.Controls(_scriptTick, _camera.Yaw) with { Aim = aimRay };
            if (_script.Holds(_scriptTick, "objective")) _levelWorld.Text.ShowObjective();   // the O key
        }
        else if (_console.Visible || Kind == PlayModeKind.Movie) brain.Input = new PlayerInput(0, 0, _camera.Yaw, Aim: aimRay);   // typing (or a movie) moves nobody
        else
        {
            _swallowed.RemoveWhere(action => !Input.IsActionPressed(PlayInput.Name(action)));
            var held = PlayInput.Read(_camera.Yaw, aimRay, _fireClicked, _altFireClicked, _punchClicked, _kickClicked, _swallowed);
            brain.Input = MouseFree ? held.WithoutAttacks() : held;   // the F10 panel frees the mouse: a click there never attacks
        }
        _fireClicked = _altFireClicked = _punchClicked = _kickClicked = false;
        // R-SKIP-RUN: while the skip fades out or runs, the world steps only inside RunSkip (and the input script waits).
        if (_skip is SkipPhase.FadeOut or SkipPhase.Running)
        {
            StepSkip();
            return;
        }
        if (_skip == SkipPhase.FadeIn && ++_skipFrames >= SkipFadeTicks) SetSkip(SkipPhase.None);
        if (ShowModal())
        {
            // A skip asked for before the screen opened belongs to the cutscene that was offered then, not to a later
            // one after the screen (its keys never reach here while it is open).
            _skipRequested = false;
            return;
        }
        foreach (var (tick, line) in ExecLines)
            if (tick == _levelWorld.Tick)
            {
                var (ok, error) = HarnessActions.On(_levelWorld).Console(line);   // taped: a check's replay does it again
                GD.Print($"exec tick {tick}: {line}{(ok ? "" : $": {error}")}");
            }
        if (Playthrough is { } run && !RunPlaythrough(run, aimRay)) return;
        bool scripted = _script?.Skips(_scriptTick) == true;
        bool skip = _skipRequested || scripted;
        _skipRequested = false;
        if (skip && _levelWorld.Cutscene.RequestSkip())
        {
            // Esc, Enter or the script's skip: the cues go silent at once, the picture fades to black first. The
            // script's skip step is used up (its tick counts), so it does not ask again when the skip ends.
            SetSkip(SkipPhase.FadeOut);
            _skipFrames = _skipTicks = 0;
            _skipClock.Restart();
            GD.Print($"skip: requested at tick {_levelWorld.Tick}");
            if (scripted && ++_scriptTick == _script!.TotalTicks) ScriptFinished?.Invoke();
            return;
        }
        var world0 = _levelWorld;
        _levelWorld.Step();
        // R-Recoil: a RecoilAffectsAiming weapon's shots raise her aim for good, as if the mouse had moved up.
        if (_player.AimKick > 0) _camera.Turn(0, -_player.AimKick);
        AfterTicks();
        ScriptCheck?.Record();
        Check?.Record(_player.Controller, _collision);
        Duel?.Record(_world, _collision);
        Range?.Record(_world);
        if (_rangeHoldsFire && Range is { Engaged: true })
        {
            _rangeHoldsFire = false;
            UpdatePartners();   // the roster's settings again: they fight
            foreach (var f in _world!.Fighters)
                if (f.Brain is GunBrain gun) gun.HoldFire = false;
        }
        if (_script is not null && ++_scriptTick == _script.TotalTicks) ScriptFinished?.Invoke();
        if (ReferenceEquals(_levelWorld, world0)) AfterSaveCheck();
    }

    /// <summary>
    /// The playthrough's input for this tick (its console lines, gotos and skips happen now); false when it has ended
    /// (finished or failed): the world is not stepped any more and <see cref="PlaythroughEnded"/> is raised once.
    /// </summary>
    private bool RunPlaythrough(Playthrough run, AimRay aim)
    {
        var world = _levelWorld!;
        int before = world.Tick;
        if (run.Driver is { Walk: true, CameraProbe: null } walker)
        {
            walker.CameraProbe = CameraProbe;
            walker.TraceWalks = WalkTrace;
            walker.StartOnly = WalkStartOnly;
        }
        var input = run.Next(world, _camera.Yaw);
        if (world.Tick != before) AfterTicks();   // a skip ran ticks unseen
        if (run.Status != _playthroughStatus)
        {
            _playthroughStatus = run.Status;
            GD.Print($"playthrough: level {world.Data.Number} tick {world.Tick} " +
                     $"({world.Player?.Controller.Animation.ShortName ?? "-"}): {run.Status}");
        }
        if (run.Finished || run.Failed)
        {
            Playthrough = null;
            PlaythroughEnded?.Invoke();
            return false;
        }
        world.PlayerBrain.Input = (input ?? new PlayerInput(0, 0, _camera.Yaw)) with { Aim = input?.Aim ?? aim };
        // The route's camera is the view's (its turns and the camera behind her after a goto), as the mouse would be.
        if (input is { } given) _camera.Orbit(given.CameraYaw, _camera.Pitch, _camera.Distance);
        return true;
    }

    /// <summary>
    /// The walk harness's camera check at a start (ObjectiveDriver.Walk): the arm's length against the wanted distance, whether the
    /// segment from her chest to the orbit point and from there to the camera crosses level geometry (a view from inside a wall),
    /// in Oni units against the play collision world.
    /// </summary>
    /// <summary>--walk-trace: the walk harness traces its walks (ObjectiveDriver.TraceWalks).</summary>
    public bool WalkTrace { get; set; }

    /// <summary>--walk-start: the walk harness checks the level's start and ends (ObjectiveDriver.StartOnly).</summary>
    public bool WalkStartOnly { get; set; }

    private string CameraProbe(Fighter her)
    {
        if (_collision is null) return "camera=-";
        var scale = OniSpace.Scale;
        var pivot = _camera.GlobalPosition / scale;
        var eye = _camera.View.GlobalPosition / scale;
        var p = new System.Numerics.Vector3(pivot.X, pivot.Y, pivot.Z);
        var e = new System.Numerics.Vector3(eye.X, eye.Y, eye.Z);
        var chest = her.Position + new System.Numerics.Vector3(0, her.Controller.Shape.Top * 0.6f, 0);
        ICollisionWorld level = _collision;
        var toPivot = level.Cast(chest, p);
        var toEye = level.Cast(p, e);
        static string What(SurfaceHit hit, System.Numerics.Vector3 from, System.Numerics.Vector3 to) =>
            string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{hit.Texture ?? "?"} {System.Numerics.Vector3.Distance(from, to) * hit.Fraction:0.0} along");
        string arm = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{_camera.ArmLength / scale:0.0}/{_camera.Distance / scale:0.0}");
        return $"camera={(toPivot is null && toEye is null ? "clear" : "blocked")} arm={arm}" +
               (toPivot is { } a ? $" (her chest to the orbit point crosses {What(a, chest, p)})" : "") +
               (toEye is { } b ? $" (the orbit point to the camera crosses {What(b, p, e)})" : "");
    }

    /// <summary>
    /// One physics tick of a skip (R-SKIP-RUN, R-SKIP-BUDGET): the fade to black, then, on the first physics tick of each
    /// rendered frame, whole world ticks while <see cref="SkipTiming.BudgetMs"/> of wall time lasts (a frame that runs late
    /// catches up with more physics ticks, which run none), until the cutscene system ends the skip; then the fade back in.
    /// The log line says where the wall time went (<see cref="SkipTiming.Line"/>).
    /// </summary>
    private void StepSkip()
    {
        var world = _levelWorld!;
        if (_skip == SkipPhase.FadeOut)
        {
            if (++_skipFrames >= SkipFadeTicks) SetSkip(SkipPhase.Running);
            return;
        }
        if (Engine.GetProcessFrames() == _skipRanFrame) return;
        _skipRanFrame = Engine.GetProcessFrames();
        var clock = Stopwatch.StartNew();
        double budget = _skipTiming.BudgetMs;
        int ticks = world.RunSkip(() => clock.Elapsed.TotalMilliseconds < budget);
        double tickMs = clock.Elapsed.TotalMilliseconds;
        _skipTicks += ticks;
        if (ticks > 0) AfterTicks();
        _skipTiming.Frame(tickMs, clock.Elapsed.TotalMilliseconds - tickMs, _skipRunClock.Elapsed.TotalMilliseconds);
        if (world.Cutscene.Skipping) return;
        GD.Print($"skip: {_skipTicks} ticks to tick {world.Tick}, stopped by {world.Cutscene.SkipStoppedBy}, " +
                 $"{_skipClock.ElapsedMilliseconds} ms with the fade-out; {_skipTiming.Line(_skipTicks)}");
        SetSkip(SkipPhase.FadeIn);
        _skipFrames = 0;
    }

    /// <summary>
    /// The skip's phase. While the ticks run unseen the 3D view is off (the black covers it: nothing to draw), the views
    /// are not synced (<see cref="Render"/>), and the display's vsync and frame limit are off (a frame that waits for the
    /// display waits with nothing to show; R-SKIP-BUDGET), back as they were when the ticks end; the note's clock starts.
    /// </summary>
    private void SetSkip(SkipPhase phase)
    {
        bool unseen = phase == SkipPhase.Running;
        if (unseen && _skip != SkipPhase.Running)
        {
            _skipRunClock.Restart();
            _skipTiming = new SkipTiming();
            _skipRanFrame = ulong.MaxValue;
        }
        _skip = phase;
        if ((unseen || _skip3dOff) && IsInsideTree())
        {
            GetViewport().Disable3D = unseen;
            _skip3dOff = unseen;
        }
        UnpaceSkip(unseen);
        if (_collision is not null) _collision.RememberFloors = unseen;
        if (!unseen) _skipNote.Running = null;
    }

    /// <summary>
    /// R-SKIP-BUDGET: while the ticks run unseen the window's vsync and <see cref="Engine.MaxFps"/> are off, so a frame's ticks
    /// are not followed by a wait for the display (at 60 Hz a frame of 30 ms of ticks waited up to 17 ms more); afterwards
    /// both are as they were (the settings' values, VideoApplier). Headless there is no display to wait for.
    /// </summary>
    private void UnpaceSkip(bool unpaced)
    {
        if (unpaced == _skipPacing.HasValue) return;
        if (unpaced)
        {
            if (DisplayServer.GetName() == "headless") return;
            _skipPacing = (DisplayServer.WindowGetVsyncMode(), Engine.MaxFps);
            DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
            Engine.MaxFps = 0;
            return;
        }
        var (vsync, maxFps) = _skipPacing!.Value;
        _skipPacing = null;
        DisplayServer.WindowSetVsyncMode(vsync);
        Engine.MaxFps = maxFps;
    }

    /// <summary>The window's vsync and frame limit while a skip has them off (<see cref="UnpaceSkip"/>); null otherwise.</summary>
    private (DisplayServer.VSyncMode Vsync, int MaxFps)? _skipPacing;

    /// <summary>The world stands still under the fade (as under a modal); at its end <see cref="DeathFaded"/> is raised, once.</summary>
    private void StepDeathFade(double delta)
    {
        if (_deathFadeDone) return;
        _deathFade += (float)delta;
        if (_deathFade < DeathFadeSeconds) return;
        _deathFadeDone = true;
        GD.Print($"death: faded at tick {_levelWorld!.Tick}");
        DeathFaded?.Invoke();
    }

    /// <summary>
    /// After one or more world ticks: the views and the sound player read the world (the sound player follows the
    /// ambients itself after a skipped span), the pieces and character views follow it, a stored continue raises
    /// <see cref="CheckpointSaved"/>, the challenge check reads the tick, a lost level starts the death fade in a story game or a challenge (<see cref="DeathFaded"/>) and opens the death screen elsewhere, a won one raises <see cref="LevelWon"/>.
    /// </summary>
    private void AfterTicks()
    {
        if (ImpactStormRate > 0 && _world is not null && _player is not null)
            (_storm ??= new ImpactStorm(_world, _player, ImpactStormRate)).Fire();
        var world = _levelWorld!;
        _objects?.AfterTick();
        _sound.AfterTick();
        SyncPieces();
        SyncViews();
        PrintRestoreBench();
        foreach (var view in _views) view.AfterTick(_collision!);
        if (!ReferenceEquals(world.Flow.Continue, _lastContinue))
        {
            _lastContinue = world.Flow.Continue;
            if (_lastContinue is { } saved) CheckpointSaved?.Invoke(saved);
        }
        if (_opening is { } opening && opening.Update(new OpeningState(world.Tick, world.Cutscene.InCutscene, world.Cutscene.LetterboxOn,
                world.InputLock.InputEnabled, world.Camera.Mode == CameraMode.Follow, world.Outcome == LevelOutcome.Playing)))
            EndMovie($"its opening ended at tick {world.Tick} ({opening.EndedBy})");
        if (Kind == PlayModeKind.Movie) return;   // a movie neither dies nor wins: it ends (above)
        ChallengeCheck?.AfterTick(world);
        if (DiedAt is null && world.Player is { Alive: false }) DiedAt = world.Tick;
        if (world.Outcome == LevelOutcome.Lost && !_deathShown)
        {
            _deathShown = true;
            if (Kind is PlayModeKind.Story or PlayModeKind.Challenge) _deathFading = true;   // a challenge's results come after the fade (challenge spec §4)
            else
            {
                _deathScreen.Open(() => Choose(true), () => Choose(false), OffersQuit ? ChooseQuit : null);
                ScreensChanged?.Invoke();
            }
        }
        if (world.Outcome == LevelOutcome.Won && !_wonRaised)
        {
            _wonRaised = true;
            LevelWon?.Invoke();
        }
        if (Kind == PlayModeKind.Story && ReferenceEquals(world, _levelWorld)) Autosave(world);
        if (_sound.Starts is { } starts && world.Tick > _soundWatch) ReportResync(starts, world);
    }

    /// <summary>
    /// After an in-place restore's first ticks (carried item 11): what the sound player started on the restored tick (the resync: what was sounding
    /// at the save) and on the ticks after, up to now. Two things would make a sound heard twice: a resync cue still in the world after the first
    /// step (<c>stale</c>: its cues are stamped the tick before, and that step drops them), or a sound the player holds itself (a script slot, a
    /// placed volume) started again (<c>again</c>). Both must be 0. A cued slot restarted on the next tick is the world's own cue, as in the run.
    /// </summary>
    private void ReportResync(List<(int Tick, string Name)> starts, LevelWorld world)
    {
        _sound.Starts = null;
        var resync = starts.Where(s => s.Tick == _soundWatch).Select(s => s.Name).ToList();
        var next = starts.Where(s => s.Tick > _soundWatch).Select(s => s.Name).ToList();
        int again = next.Count(n => resync.Contains(n) && (n.StartsWith("script:", StringComparison.Ordinal) || n.StartsWith("placed:", StringComparison.Ordinal)));
        int stale = world.Sound.Cues.Count(c => c.Tick < _soundWatch);
        GD.Print($"saves sound tick={_soundWatch} to={world.Tick} resync={resync.Count} next={next.Count} again={again} stale={stale}" +
                 (next.Count > 0 ? $" names={string.Join(",", next.Distinct())}" : ""));
    }

    /// <summary>Spec §5: the moments that are due and the first safe tick. The capture is here, on the main thread; the write is Main's, on a task (§8.8).</summary>
    private void Autosave(LevelWorld world)
    {
        if (_autosave.Decide(world) is not { } kind) return;
        var clock = Stopwatch.StartNew();
        var snapshot = CaptureNow();
        GD.Print($"autosave: {kind} level {world.Data.Number} tick {world.Tick}, capture {clock.Elapsed.TotalMilliseconds:0.0} ms");
        Autosaved?.Invoke(snapshot, kind);   // Main writes it and shows the checkpoint message (Hud.ShowCheckpoint)
    }

    /// <summary>The movie is over (<see cref="CutsceneEnded"/>, once).</summary>
    private void EndMovie(string why)
    {
        if (_movieEnded) return;
        _movieEnded = true;
        GD.Print($"movie: level {_levelWorld?.Data.Number}: {why}");
        CutsceneEnded?.Invoke();
    }

    private void ChooseQuit()
    {
        ScreensChanged?.Invoke();
        DeathQuitChosen?.Invoke();
    }

    private void Choose(bool retry)
    {
        ScreensChanged?.Invoke();
        DeathChosen?.Invoke(retry);
    }

    /// <summary>
    /// R-BslModal: a modal screen the scripts opened shows (unless the world dismisses them itself, as batch runs do);
    /// the world stands still until it closes and <see cref="LevelWorld.DismissModal"/> lets the script go on. True
    /// while one is up (the scripted input still counts its ticks, so a screenshot can show it).
    /// </summary>
    private bool ShowModal()
    {
        var world = _levelWorld!;
        if (world.Modal is not { } modal || world.Options.AutoDismissModals) return false;
        if (KeepConsolesOnly && modal.Kind != ModalKind.TextConsole && !_modalShown)
        {
            world.DismissModal();   // --keep-modals=consoles: a splash screen closes at once
            return false;
        }
        if (_modalShown)
        {
            if (_script is not null && ++_scriptTick == _script.TotalTicks) ScriptFinished?.Invoke();
            return true;
        }
        _modalShown = true;
        _hudLayer.Sync(world, 1);   // the screens' pictures are the level's named textures
        void Closed()
        {
            _modalShown = false;
            SwallowHeldControls();
            _skipRequested = false;
            if (ReferenceEquals(world, _levelWorld)) world.DismissModal();
            ScreensChanged?.Invoke();
        }
        if (modal.Kind == ModalKind.TextConsole && modal.Console is { } console) _consoleScreen.Open(console, Closed);
        else _splashScreen.Open(_hudLayer.Named("TXMB" + modal.Texture), Closed);
        ScreensChanged?.Invoke();
        return true;
    }

    /// <summary>Every control held now is ignored until it is released (<see cref="_swallowed"/>).</summary>
    private void SwallowHeldControls()
    {
        foreach (string action in PlayInput.Controls)
            if (Input.IsActionPressed(PlayInput.Name(action))) _swallowed.Add(action);
    }

    public override void _Process(double delta)
    {
        _challengeHud.Director = _levelWorld?.Challenge;
        if (_player is null) return;
        // The sound stands still with the world: Esc's picker or F8's free camera (Paused), or a scripts' modal screen.
        _sound.Frozen = Paused || _modalShown;
        if (ScriptedLook is { } look && !Paused) _camera.Look(look);
        // The right stick (milestone 6, the ruling "Mouse and pad look"): the look_* actions' raw strength through PlayCamera's dead zone and speed.
        if (!Paused && _script is null && _camera.Current && !ScreenOpen && Kind != PlayModeKind.Movie)
            _camera.PadLook(new Vector2(Input.GetActionRawStrength(PlayInput.Name(PlayInput.LookRight)) - Input.GetActionRawStrength(PlayInput.Name(PlayInput.LookLeft)),
                Input.GetActionRawStrength(PlayInput.Name(PlayInput.LookDown)) - Input.GetActionRawStrength(PlayInput.Name(PlayInput.LookUp))), delta);
        if (Range is { } check && _world is not null && !Paused && DisplayServer.GetName() != "headless")
            check.RecordFps(Engine.GetFramesPerSecond(), _world.Particles.Particles.Count);
        // The world stands still under the death fade and while it settles, as when paused: no running fraction between two ticks that do not advance.
        Render(Paused || _deathFading || _settleTicks > 0 ? 1 : (float)Engine.GetPhysicsInterpolationFraction(), delta);
    }

    /// <summary>
    /// Mouse look and zoom while playing interactively; a click takes back a mouse released by focus loss, otherwise
    /// the left, middle and right buttons fire, fire the secondary mode and kick, and F punches (latched, so a press
    /// shorter than a tick still counts); F5 respawns; B lays out the weapon rack; O shows the objective, L the labels,
    /// backquote the script console; Esc or Enter skip when a skip is offered (else Esc is left to Main). Milestone 6
    /// Task 10: F5, B and the sparring keys only where <see cref="SandboxKeys"/>; a movie takes only Esc, Enter, Start and Back.
    /// Milestone 6: the inputs are the player's bindings (the pad's Back skips too); Esc and the pad's Start are the fixed
    /// <see cref="PlayInput.Pause"/>: Esc skips when a skip is offered, otherwise both ask for the pause menu in Play from
    /// the menus (else Esc goes on to Main and Start does nothing).
    /// </summary>
    public override void _UnhandledInput(InputEvent e)
    {
        if (_player is null || Paused || _script is not null || !_camera.Current || ScreenOpen) return;
        if (Kind == PlayModeKind.Movie)
        {
            // A level opening as a movie (milestone 6): no game input; Esc, Enter or the pad's Start or Back leave it.
            if (!e.Hits(PlayInput.Pause) && !e.Hits(PlayInput.Skip)) return;
            EndMovie("left by the player");
            GetViewport().SetInputAsHandled();
            return;
        }
        bool captured = Input.MouseMode == Input.MouseModeEnum.Captured;
        if (e.Hits(PlayInput.Pause))
        {
            // R-ObjectiveClose: Esc (or Start) closes the objective page first; the game goes on as it was.
            if (_levelWorld is { Cutscene.HudHidden: false } shown && shown.Text.CloseObjective()) { }
            else if (e is InputEventKey && _levelWorld is { Cutscene.CanSkip: true } && !SkipInProgress) _skipRequested = true;
            else if (PauseMenuEnabled && !SkipInProgress) PauseRequested?.Invoke();
            else return;
        }
        else if (e is InputEventMouseMotion motion && captured) _camera.Look(motion.Relative);
        else if (e.Hits(PlayInput.ZoomIn)) _camera.Zoom(-1);
        else if (e.Hits(PlayInput.ZoomOut)) _camera.Zoom(1);
        else if (MouseFree && e is InputEventMouseButton) return;
        else if (e is InputEventMouseButton { Pressed: true } && !captured) Input.MouseMode = Input.MouseModeEnum.Captured;
        else if (e.Hits(PlayInput.Fire)) _fireClicked = true;
        else if (e.Hits(PlayInput.AltFire)) _altFireClicked = true;
        else if (e.Hits(PlayInput.Punch)) _punchClicked = true;
        else if (e.Hits(PlayInput.Kick)) _kickClicked = true;
        else if (e.Hits(PlayInput.Respawn) && SandboxKeys) RespawnPlayer();
        else if (e.Hits(PlayInput.TestHeal) && _player is { Alive: true } hurt) hurt.SetHealth(hurt.MaxHealth);
        else if (e.Hits(PlayInput.WeaponRack) && SandboxKeys) LayOutWeapons();
        else if (e.Hits(PlayInput.Objective)) _levelWorld?.Text.ToggleObjective();
        else if (e.Hits(PlayInput.Labels)) LabelsVisible = !LabelsVisible;
        else if (e.Hits(PlayInput.ScriptConsoleKey)) _console.Open();
        else if (e.Hits(PlayInput.Skip))
        {
            // Enter (or its rebinding) and the pad's Back skip when a skip is offered.
            if (_levelWorld is not { Cutscene.CanSkip: true } || SkipInProgress) return;
            _skipRequested = true;
        }
        else if (!SandboxKeys || !HandleSparringKey(e)) return;   // the sandbox keys: the Training Room and developer runs only
        GetViewport().SetInputAsHandled();
    }

    /// <summary>
    /// Arms Konoko and spawns the range's partners (<see cref="StartRange"/>); the reason when it cannot: an unknown
    /// weapon, a class the level does not place, or no room for every partner.
    /// </summary>
    private string? BeginRange(string className, string weapon, string? partnerWeapon, int count, int? aiCombat)
    {
        var player = _player!;
        foreach (var name in new[] { weapon, partnerWeapon })
            if (name is not null && Armory.Find(name) is null)
                return $"no weapon '{name}' (weapons: {string.Join(", ", PartnerWeapons(Armory))})";
        if (!_classes.ContainsKey(className))
            return $"'{className}' is not placed in this level (classes: {string.Join(", ", _classes.Keys)})";
        // One shot short of full, so the range begins with a reload (a weapon that cannot reload starts full).
        var weaponClass = Armory.Find(weapon)!;
        var data = weaponClass.Data;
        bool reloads = (data.Flags & Formats.Templates.WeaponFlags.BarabbasWeapon) == 0;
        var held = new Weapon(weaponClass, reloads ? data.MaxShots - Weapon.UsedAmmo(data, 0) : data.MaxShots);
        player.Arm(held);
        if (held.Class.UsesCells) player.Inventory.Cells = RangeSpares;
        else player.Inventory.Clips = RangeSpares;
        if (aiCombat is not null)
            RangePartnerWeapon = partnerWeapon ??= _levelWorld!.Data.Placements.Where(p => p.ClassName == className && p.Weapon.Length > 0)
                .GroupBy(p => p.Weapon).OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal).FirstOrDefault()?.Key;
        var partners = new List<Fighter>();
        for (int i = 0; i < count; i++)
            if (SpawnPartner(className, partnerWeapon ?? weapon, RangeDistance, RangePartnerHealth) is { } partner)
            {
                if (PartnerHealthPercent is { } percent) partner.SetHealth(Math.Max(1, partner.MaxHealth * percent / 100));
                partners.Add(partner);
                if (aiCombat is { } id)
                {
                    var combat = _levelWorld!.Data.CombatProfile(id, message => GD.Print($"range-ai: {message}"));
                    var melee = MeleeBrain.ProfileFor(_levelWorld.Data, className);
                    var kit = melee is null ? null : MeleeKits.For(melee, partner.Moves, message => GD.Print($"range-ai: {message}"));
                    partner.Brain = new GunBrain(combat, kit, Roster.NextSettings().Seed, _levelWorld.Difficulty) { HoldFire = _script is not null };
                    GD.Print($"range-ai: '{className}' fights with CMBT {combat.Id} {combat.Name}");
                }
            }
        if (partners.Count < count) return $"room for {partners.Count} of {count} '{className}' partners around the player start";
        if (_script is null) return null;
        LookAt(partners[0]);
        Range = new RangeCheck(player, partners, heavyFire: count > 1);
        // The partners hold their fire (passive) until she has reloaded and fired (RangeCheck.Engaged).
        foreach (var partner in partners)
            if (partner.Brain is SparringBrain brain) brain.Settings = brain.Settings with { Passive = true };
        _rangeHoldsFire = true;
        return null;
    }

    /// <summary>
    /// A scripted duel or range: the camera turns to <paramref name="partner"/> (it may stand to a side when something
    /// blocks the front); from then on it aims at the nearest living partner.
    /// </summary>
    private void LookAt(Fighter partner)
    {
        var to = partner.Ground - _player!.Ground;
        _camera.Reset(Target(_player.Position), MathF.Atan2(to.X, to.Y));
        _scriptTargets = _world!.Fighters.Where(f => f != _player).ToList();
        _scriptBarrelYaw = 0;
    }

    /// <summary>The sparring keys (G spawn, X clear, [ ] class, P passive, − = aggression); true when one was pressed.</summary>
    public bool HandleSparringKey(InputEvent e)
    {
        if (e.Hits(PlayInput.SparSpawn)) SpawnPartner();
        else if (e.Hits(PlayInput.SparClear)) ClearPartners();
        else if (e.Hits(PlayInput.SparPrevious)) Roster.Next(-1);
        else if (e.Hits(PlayInput.SparNext)) Roster.Next(1);
        else if (e.Hits(PlayInput.SparPassive)) Roster.SetPassive(!Roster.Settings.Passive);
        else if (e.Hits(PlayInput.SparCalmer)) Roster.SetAggression(Roster.Settings.Aggression - 0.25f);
        else if (e.Hits(PlayInput.SparFiercer)) Roster.SetAggression(Roster.Settings.Aggression + 0.25f);
        else return false;
        UpdatePartners();
        return true;
    }

    /// <summary>
    /// The overlay lines: movement, then combat (health, current attack, stance, last hit), the weapon (state, aim
    /// target, last shot taken), the particles, then sparring.
    /// </summary>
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
                          $" · arm {_camera.ArmLength:0.0}/{_camera.Distance:0.0} m (side {_camera.SideOffset:0.00}){(Paused ? " · paused" : "")}";
            string attack = c.Animation.IsAttack ? c.Animation.ShortName : "-";
            string last = p.LastHit is { } h
                ? $"{h.Attack.ShortName} {h.Attacker.Name} → {h.Victim.Name}: {h.Outcome.ToString().ToLowerInvariant()}, {h.Damage} dmg" +
                  (h.Reaction is { } r ? $", {r}" : "")
                : "-";
            var partners = _world!.Fighters.Where(f => f != p).ToList();
            string sparring = $"sparring: {partners.Count(f => f.Alive)} up, {partners.Count(f => !f.Alive)} down · next {Roster.Selected ?? "-"} " +
                              $"({(Roster.Settings.Passive ? "passive" : $"aggression {Roster.Settings.Aggression:0.##}")}) · " +
                              "G spawn · [ ] class · P passive · −/= aggression · X clear · F10 panel";
            var brain = _levelWorld!.PlayerBrain;
            string aimed = brain.AimTarget is { } target ? $"{target.Name}#{target.Id}" : "-";
            string shot = p.LastShot is { } s
                ? $"{s.ParticleClass} {s.Owner?.Name ?? "?"} → {s.Victim.Name}: {s.Damage} dmg{(s.Reaction is { } sr ? $", {sr}" : s.Overlay ? ", overlay" : "")}"
                : "-";
            string weapon = $"weapon: {p.WeaponState} · aim {aimed} · last shot {shot} · " +
                            "LMB fire · MMB fire2 · R reload · Q pick up/holster · E drop · B weapon rack";
            var particles = _world.Particles;
            string shots = $"particles {particles.Particles.Count} (dropped {particles.Dropped}) · drawn {_particles?.Drawn ?? 0} " +
                           $"in {_particles?.DrawCalls ?? 0} draw calls · sound {_sound.Playing}/{SoundPlayer.VoiceCount} voices, " +
                           $"peak {AudioServer.GetBusPeakVolumeLeftDb(0, 0):0} dB";
            var fog = _levelWorld.Fog;
            shots += $" · fog {DepthFog.ModeName(_fogMode)} {fog.Start:0.###}–{fog.End:0.###} far {fog.FarClip:0}" +
                     (_drawDistance > 1 ? $" ×{_drawDistance:0.#}" : "") + (_fog?.Look is { Enabled: true } look ? $" ({look.Begin:0}–{look.End:0} u, curve {look.Curve:0.00})" : "");
            return $"{move}\nfight: health {p.Health}/{p.MaxHealth}{(p.Alive ? "" : " (dead: F5 respawns)")} · attack {attack} · " +
                   $"{(brain.InStance ? "combat stance" : "free movement")} · last hit {last}\n{weapon}\n{shots}\n{sparring}";
        }
    }

    /// <summary>The level scripts: game time, live tasks, errors, stubs used, missing objects and the last <c>dprint</c>.</summary>
    public string? ScriptStatus
    {
        get
        {
            if (_levelWorld is not { } w) return null;
            if (!w.Options.Scripts) return "scripts off (--no-scripts)";
            var log = w.Log;
            return $"scripts: tick {w.Tick} · {w.Scripts.Tasks.Count} tasks · {log.Errors} errors · {log.StubsUsed.Count} stubs used · " +
                   $"{log.MissingObjects.Count} missing · dprint: {w.DebugLine}";
        }
    }

    /// <summary>A line a second during an --impact-storm: what the frame rate was measured with.</summary>
    private void ReportStorm()
    {
        if (_storm is null || _world is null || ++_stormFrames % 60 != 0) return;
        var particles = _world.Particles;
        GD.Print($"storm: frame {_stormFrames} fps {Engine.GetFramesPerSecond():0} particles {particles.Particles.Count} dropped {particles.Dropped} " +
                 $"drawn {_particles?.Drawn ?? 0} calls {_particles?.DrawCalls ?? 0} flare rays {_particles?.FlareTests ?? 0} " +
                 $"impact decals {_decals?.ImpactsShown ?? 0} ({_decals?.ImpactTriangles ?? 0} triangles) of {particles.ImpactDecals.Count}, worst decal sync {_stormDecalMs:0.00} ms");
        _stormDecalMs = 0;
        GD.Print($"storm: process {Performance.GetMonitor(Performance.Monitor.TimeProcess) * 1000:0.0} ms, physics {Performance.GetMonitor(Performance.Monitor.TimePhysicsProcess) * 1000:0.0} ms, " +
                 $"objects {Performance.GetMonitor(Performance.Monitor.RenderTotalObjectsInFrame):0}, primitives {Performance.GetMonitor(Performance.Monitor.RenderTotalPrimitivesInFrame):0}, " +
                 $"calls {Performance.GetMonitor(Performance.Monitor.RenderTotalDrawCallsInFrame):0}; top " + string.Join(", ",
                     particles.Particles.GroupBy(p => p.Class.Name).OrderByDescending(g => g.Count()).Take(6).Select(g => $"{g.Key} {g.Count()}")));
    }

    private void Render(float alpha, double delta)
    {
        var p = _player!;
        var world = _levelWorld!;
        if (_skip == SkipPhase.Running)
        {
            // R-SKIP-RUN: nothing but the black and its note is seen; the views catch up when the skip ends.
            RenderSkipFade(world);
            _skipNote.Running = _skipRunClock.Elapsed.TotalSeconds;
            return;
        }
        var camera = _camera.Current ? _camera.View : GetViewport().GetCamera3D();
        bool directed = world.Camera.Mode != CameraMode.Follow;
        float headScale = world.HeadScale;   // R-BigHead
        foreach (var view in _views)
            // A wall right behind her pulls the camera into her body: hide her rather than show her insides.
            view.Render(alpha, delta, camera, view.Fighter != p || directed || _camera.ArmLength >= HideWithin,
                world.Overrides.BodyRotation(view.Fighter), headScale);
        RenderItems(alpha);
        _built?.AnimatedTextures.Apply(_world!.Particles.Ticks);
        long decalStart = System.Diagnostics.Stopwatch.GetTimestamp();
        _decals?.Sync();
        _stormDecalMs = Math.Max(_stormDecalMs, System.Diagnostics.Stopwatch.GetElapsedTime(decalStart).TotalMilliseconds);
        ReportStorm();
        _objects?.Sync(alpha);
        _camera.Aiming = p.Armed && p.Alive;   // R-ShoulderCam: over the shoulder while a weapon is drawn
        // R-Focus: the camera follows the camera star (chr_focus), Konoko unless a script chose another.
        _fog?.Apply(world.Fog, world.Options.Scripts);
        var star = world.CameraStar ?? p;
        _camera.Follow(Target(star.Controller.InterpolatedPosition(alpha)), delta);
        // R-CAM-DIRECTOR: outside follow mode the director's pose is the view; its return to follow (cm_reset) is a cut.
        if (_camera.ApplyDirector(world.Camera, world.Tick, alpha))
        {
            _camera.Reset(Target(star.Position), star.Facing);
            _camera.ApplyDirector(world.Camera, world.Tick, alpha);
        }
        var barrel = PlayerBarrel();
        // R-BarrelFraming: the camera turns a little so the barrel's hit point tends to the centre while she aims; a melee
        // move or a reload swings the gun and the view holds; not while a cutscene camera shows.
        Vector3? framed = null;
        bool swinging = p.Controller.Animation.IsAttack || p.Reloading;
        if (barrel is { } b && p.Alive && !directed && !swinging)
        {
            var h = OniSpace.ToEngine(b.Hit);
            framed = new Vector3(h.X, h.Y, h.Z);
        }
        _camera.Steer(framed, swinging && barrel is not null && p.Alive && !directed, delta);
        // The particles face and ray-test their lens flares (R-Flare) from this frame's view: after the director has
        // placed a cutscene camera, not from the follow camera's arm (level 3's console shots showed the lock lights
        // as seen from where Konoko stood: the far door's lights stayed dark until she came there).
        if (camera is not null) _particles?.Render(alpha, camera, delta);
        SyncListener(alpha);
        RenderHud(barrel);
        _hudLayer.Sync(_camera.Current ? world : null, alpha);
        _labels.Sync(_camera.Current ? world : null, alpha);
        _aiDebug.Sync(world, alpha);
        _built?.SyncNavigation(world.Nav, world.Tick);   // the Shift+F9 view's live overlay (milestone 5b-2)
        RenderSkipFade(world);
    }

    /// <summary>R-SKIP-RUN's black: rising over the fade-out, full while ticks run unseen, falling over the fade-in.</summary>
    private void RenderSkipFade(LevelWorld world)
    {
        float black = _skip switch
        {
            SkipPhase.FadeOut => (_skipFrames + (float)Engine.GetPhysicsInterpolationFraction()) / SkipFadeTicks,
            SkipPhase.Running => 1,
            SkipPhase.FadeIn => 1 - (_skipFrames + (float)Engine.GetPhysicsInterpolationFraction()) / SkipFadeTicks,
            _ => world.Cutscene.Skipping ? 1 : 0,
        };
        if (_deathFading) black = Mathf.Max(black, _deathFade / DeathFadeSeconds);
        if (_holdBlack) black = 1;
        black = Mathf.Clamp(black, 0, 1);
        _skipFade.Visible = black > 0;
        _skipFade.Color = new Color(0, 0, 0, black);
    }

    /// <summary>
    /// R-Listener: Konoko's head and the play camera's facing while the camera follows her; the camera director's pose
    /// while it does not (cutscenes).
    /// </summary>
    private void SyncListener(float alpha)
    {
        var director = _levelWorld!.Camera;
        if (director.Mode != CameraMode.Follow)
        {
            var pose = director.Pose;
            var at = OniSpace.ToEngine(pose.Location);
            var view = new Vector3(pose.View.X, pose.View.Y, pose.View.Z);
            var up = new Vector3(pose.Up.X, pose.Up.Y, pose.Up.Z);
            if (view.LengthSquared() > 1e-8f && up.LengthSquared() > 1e-8f && view.Cross(up).LengthSquared() > 1e-8f)
            {
                _sound.Sync(new Vector3(at.X, at.Y, at.Z), Basis.LookingAt(view, up));
                return;
            }
        }
        var head = OniSpace.ToEngine(_player!.Controller.InterpolatedPosition(alpha));
        float height = SoundPlayer.ListenerHeight * OniSpace.Scale * (_setup?.Character.BodyScale ?? 1);
        _sound.Sync(new Vector3(head.X, head.Y + height, head.Z), _camera.View.GlobalBasis);
    }

    /// <summary>
    /// The weapon HUD from the camera's centre ray as it is now (after the follow): the point it meets and whether that
    /// is a character; hidden while the free camera is the view.
    /// </summary>
    private void RenderHud((AimRay Ray, System.Numerics.Vector3 Hit, Fighter? Character)? barrel)
    {
        if (_hud is null) return;
        var cutscene = _levelWorld?.Cutscene;
        bool hidden = cutscene is null || cutscene.HudHidden || cutscene.Skipping;
        if (!_camera.Current || _world is null || _player is null || hidden)
        {
            _hud.Hide();
            return;
        }
        // R-OurSight: a lobbed shot (the SBG's ball) lands well below the barrel ray: the sight marks where it lands.
        if (barrel is { } b && _player.Weapon?.Class.Data.FiringModes is [{ ProjectileGravity: > 0 } mode, ..])
        {
            var (hit, character) = _world.AimArc(b.Ray, mode.ProjectileSpeed, mode.ProjectileGravity, _player, look: true);
            barrel = (b.Ray, hit, character);
        }
        _hud.Render(_player, barrel, _weaponAssets, _camera.View);
    }

    /// <summary>
    /// R-AimPoint, R-Crosshair: the player's barrel ray as the view shows it (the drawn gun's transform, interpolated;
    /// the simulated grip when no gun mesh is shown), where it first meets the level or a character and that character;
    /// null when no weapon is drawn or it has no shot slot. The same ray (<see cref="Weapon.Barrel"/>) the shots leave on.
    /// </summary>
    private (AimRay Ray, System.Numerics.Vector3 Hit, Fighter? Character)? PlayerBarrel()
    {
        if (_player is not { Armed: true, Weapon: { } weapon } player || _world is null) return null;
        AimRay? ray;
        if (_views.FirstOrDefault(v => v.Fighter == player)?.Weapon.GunTransform is { } g)
        {
            // The gun mesh maps weapon space × 0.1 to the engine: in Oni units the grip is its basis and origin / 0.1.
            var o = g.Origin / OniSpace.Scale;
            var grip = new System.Numerics.Matrix4x4(g.Basis.X.X, g.Basis.X.Y, g.Basis.X.Z, 0, g.Basis.Y.X, g.Basis.Y.Y, g.Basis.Y.Z, 0,
                g.Basis.Z.X, g.Basis.Z.Y, g.Basis.Z.Z, 0, o.X, o.Y, o.Z, 1);
            ray = weapon.Barrel(grip);
        }
        else ray = player.Barrel();
        if (ray is not { } r) return null;
        var (hit, character) = _world.Aim(r, player, look: true);   // a look: it poses nobody (the snapshot holds the spheres)
        return (r, hit, character);
    }

    /// <summary>The head of a fighter's view in engine space (its head part; above the pelvis for a short body), null without a view.</summary>
    private Vector3? HeadOf(Fighter fighter)
    {
        if (!_viewOf.TryGetValue(fighter, out var view) || !view.Built.Root.Visible) return null;
        var parts = view.Built.Parts;
        return parts.Length > HeadPart ? parts[HeadPart].GlobalPosition : view.Built.PelvisPosition + new Vector3(0, 0.7f, 0);
    }

    /// <summary>The head's index among a body's parts (Oni's 19-part bodies: pelvis, legs, mid, chest, neck, head, arms).</summary>
    public const int HeadPart = 10;

    /// <summary>Items lying in the world: a view for each new one, the views of the gone ones freed.</summary>
    private void RenderItems(float alpha)
    {
        foreach (var gone in _items.Keys.Where(i => i.Gone).ToList())
        {
            _items[gone].Free();
            _items.Remove(gone);
        }
        foreach (var item in _world!.Items)
        {
            if (!_items.TryGetValue(item, out var view)) _items[item] = view = new ItemView(item, _weaponAssets, this);
            view.Render(alpha);
        }
    }

    private Vector3 Target(System.Numerics.Vector3 feet)
    {
        var e = OniSpace.ToEngine(feet);
        return new Vector3(e.X, e.Y + CameraTargetHeight * (_setup?.Character.BodyScale ?? 1), e.Z);
    }
}
