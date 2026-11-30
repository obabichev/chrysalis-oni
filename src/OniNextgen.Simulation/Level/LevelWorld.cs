using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Scripting;

namespace OniNextgen.Simulation;

/// <summary>The parts of a level tick in which level systems step (R-LevelOrder).</summary>
public enum LevelPhase { Timer, Perception, Scripts, Doors, Volumes, CharacterEvents, Objects, Camera, Presentation }

/// <summary>
/// A game system of a level (scenery, doors, trigger volumes, characters, sound state, text, camera, cutscene, level
/// flow…): it registers its script commands, steps in the phases of each tick and adds its state to the state hash.
/// </summary>
public interface ILevelSystem
{
    /// <summary>Registers the system's commands (replacing their stubs); called once, by <see cref="LevelWorld.Add"/>.</summary>
    void Register(CommandRegistry commands);

    /// <summary>Called in every phase of every tick, in the order the systems were added.</summary>
    void Step(LevelPhase phase);

    /// <summary>Adds everything that decides the system's future to the hash.</summary>
    void Hash(StateHasher hasher);

    /// <summary>The system's state for saving, loading and the strict hash (spec §4.1); the field guard fails a system with state and no VisitState.</summary>
    void VisitState(IStateVisitor v) { }
}

/// <summary>A 64-bit FNV-1a hash over the world state (the determinism oracle): ints, floats by their bits, vectors, strings.</summary>
public sealed class StateHasher
{
    private const ulong Prime = 1099511628211;

    public ulong Value { get; private set; } = 14695981039346656037;

    public void Add(int v)
    {
        unchecked
        {
            for (int i = 0; i < 4; i++)
            {
                Value ^= (byte)(v >> (8 * i));
                Value *= Prime;
            }
        }
    }

    public void Add(float v) => Add(BitConverter.SingleToInt32Bits(v));

    public void Add(Vector3 v)
    {
        Add(v.X);
        Add(v.Y);
        Add(v.Z);
    }

    /// <summary>The length (−1 for null), then every character.</summary>
    public void Add(string? s)
    {
        Add(s?.Length ?? -1);
        foreach (char c in s ?? "") Add(c);
    }
}

public enum LevelOutcome { Playing, Won, Lost }

public enum ModalKind { TextConsole, Splash }

/// <summary>
/// A modal screen a script opened (R-BslModal): the world is frozen until it is dismissed; then its task continues. A
/// text console carries its pages (R-TextConsole), a splash screen its texture's name (TXMB).
/// </summary>
public sealed record ModalScreen(ModalKind Kind, string Name, ScriptTask? Task, TextConsole? Console = null, string? Texture = null);

/// <summary>The fog and the far clip plane the scripts set (bsl.md §9): colour 0–1, start and end as fractions of the depth range.</summary>
public readonly record struct FogState(Vector3 Color, float Start, float End, float FarClip)
{
    /// <summary>The engine's values before any script runs.</summary>
    public static readonly FogState Default = new(new Vector3(0.25f), 0.975f, 1f, 10000);
}

/// <summary>How a level world runs.</summary>
public sealed record LevelWorldOptions
{
    /// <summary>The engine variable <c>save_point</c> before <c>main</c> runs (R-BslSave; <c>--from-save</c>).</summary>
    public int SavePoint { get; init; }

    /// <summary>
    /// R-EndRecheck (ours, modern; level-completion.md §5.7): a script that turns off an enabled volume leading to <c>win</c>
    /// gives the check that turned it on another chance. False: the original, where such a level can no longer end.
    /// </summary>
    public bool EndRecheck { get; init; } = true;

    /// <summary>False: no script engine (<c>--no-scripts</c>): <c>main</c> does not run and events start nothing.</summary>
    public bool Scripts { get; init; } = true;

    /// <summary>Trace every task start and end and every command call (<c>--script-trace</c>).</summary>
    public bool Trace { get; init; }

    /// <summary>A modal screen is dismissed at the next step (headless checks, the skip).</summary>
    public bool AutoDismissModals { get; init; }

    /// <summary>The fight's settings (particle seed, the remaster's weapon fade); null: the defaults.</summary>
    public CombatSettings? Combat { get; init; }

    /// <summary>R-FlipPhysics option for the player (<c>--flip-lift</c>).</summary>
    public bool FlipLift { get; init; }

    /// <summary>
    /// R-ManualReload: the player reloads on a press on an empty magazine, as in the original (the AutoReload setting);
    /// false (default): only with the reload key.
    /// </summary>
    public bool AutoReload { get; init; }

    /// <summary>
    /// R-PressWindow: the player's melee presses follow the original (<see cref="MeleeBuffer.Original"/>: an attack press
    /// during a pause is dropped); false (default): <see cref="MeleeBuffer.Modern"/>.
    /// </summary>
    public bool OriginalMeleeBuffer { get; init; }

    /// <summary>Where the player starts instead of her placement (feet in Oni units, facing in radians; <c>--spawn</c>).</summary>
    public (Vector3 Position, float Facing)? PlayerStart { get; init; }

    /// <summary>
    /// <c>save_game</c> stores a continue and sets <c>save_point</c>, as the original did (R-BslSave): only for the development runs that
    /// enter a level's late parts through its save points (<c>--from-save</c>, <c>--drive</c>, <c>--fights</c>, <c>--saves</c>). False
    /// (default, and every story game): <c>save_game</c> only means "autosave here" (mid-level saves spec §7), <c>save_point</c> stays 0.
    /// </summary>
    public bool ScriptSavePoints { get; init; }

    /// <summary>The stored continues (R-BslSave): what <c>save_game</c> writes with <see cref="ScriptSavePoints"/> and the level is entered with. In memory.</summary>
    public ICheckpointStore Checkpoints { get; init; } = new MemoryCheckpointStore();

    /// <summary>The story flags (<see cref="IStoryFlags"/>): a story game's slot, written at once; else in memory.</summary>
    public IStoryFlags StoryFlags { get; init; } = new MemoryCheckpointStore();

    /// <summary>
    /// The difficulty column the world plays at (milestone 6, R-Difficulty; the save slot's, or <c>--difficulty</c>):
    /// <see cref="LevelWorld.Difficulty"/> holds its factors.
    /// </summary>
    public Difficulty Difficulty { get; init; } = Difficulty.Normal;

    /// <summary>
    /// R-Class's game seed (ai.md §1.3): mixed into the seed of the costume and upgrade draws, so each new game wears its own costumes. A story game's is
    /// its save slot's, drawn at New Game (also with <c>--level --slot=K</c>); 0 (default: every development run and check without a slot, unless <c>--costume-seed</c>) is the fixed seed of before, by
    /// the level number alone. A restore takes the draws' stream from the snapshot, so this matters only for a level's start.
    /// </summary>
    public int CostumeSeed { get; init; }
}

/// <summary>
/// A level in play (milestone 5a spec §3, R-LevelOrder): the <see cref="CombatWorld"/>, the script engine with its
/// command registry and engine variables, the switchable pieces, and the level systems, stepped in one deterministic
/// 60 Hz tick: nothing while a modal screen is open → Timer → input (the host sets <see cref="PlayerBrain"/>'s input
/// before the step) → Perception (the AIs perceive the world as the last tick left it; ruling "Perception phase") → the
/// brains think → the script scheduler at game time <see cref="Tick"/>, then the Scripts phase
/// → Doors → Volumes → the fighters act (move, shoot, particles, hits, items) → the tick's character events run their
/// hurt, die and defeated scripts, then the CharacterEvents phase → Objects → Camera → Presentation → the tick count
/// advances. <c>main</c> runs in <see cref="Start"/>, before tick 0, at game time 0.
/// </summary>
public sealed partial class LevelWorld
{
    /// <summary>How far below a spawn point the floor is looked for, in units.</summary>
    public const float SpawnSearch = 50f;

    private readonly List<ILevelSystem> _systems = new();
    private readonly Dictionary<ObjectEventType, List<Action<ObjectEvent, Fighter?>>> _eventHandlers = new();
    private readonly Dictionary<Fighter, (string Name, CharacterScripts Scripts)> _characters = new();
    private Fighter? _star;
    private IBrain? _errandDriver;
    private float _fogTarget, _fogDelta;
    private int _fogTicks;
    private bool _started;
    private readonly ChallengeDirector? _challenge;

    public LevelWorld(LevelData data, ICollisionWorld collision, ILevelPieces pieces, LevelWorldOptions options)
    {
        Data = data;
        Options = options;
        _autoReload = options.AutoReload;
        _originalMeleeBuffer = options.OriginalMeleeBuffer;
        Combat = new CombatWorld(collision, options.Combat, data.Particles ?? data.Armory.Particles);
        Log = new ScriptLog { Tracing = options.Trace };
        if (data.DifficultyColumns.TryGetValue(options.Difficulty, out var factors)) Difficulty = factors;
        else
        {
            Difficulty = data.DifficultyColumns.GetValueOrDefault(Formats.Templates.Difficulty.Normal, DifficultyFactors.Normal);
            Log.Report(new BslDiagnostic(BslSeverity.Warning, new SourcePos("difficulty", 0),
                $"difficulty {options.Difficulty} is not in the level's settings; playing at Normal"));
        }
        Scripts = new ScriptEngine(Commands, Variables, Log);
        Pieces = new PieceSwitch(data.Level.Pieces, pieces);
        Pieces.SolidChanged += WakeBodiesNear;
        // R-EnvShow: with scripts, main's env_show statements hide the start groups; without them (or without a script
        // folder) the start rule of LevelStartScript does (ruling "--no-scripts").
        if (!options.Scripts || data.Scripts is null) Pieces.ApplyStartGroups(data.Level.StartScript.HiddenGroups);
        CommandStubs.Register(Commands);
        BasicCommands.Register(this);
        Add(Lifecycle = new CharacterLifecycle(this));
        // The sound state clears the last tick's cues in the Timer phase, before any other system cues.
        Add(Sound = new SoundState(this));
        Combat.Sounds = Sound;
        Add(EnvironmentParticles = new EnvironmentParticles(this));
        Add(Scenery = new Scenery(this));
        Combat.Particles.Environment = Scenery;
        Add(Doors = new Doors(this, unlockAll: !options.Scripts || data.Scripts is null));
        // R-Nav: right after the doors, whose links it builds on; it resets its budget and refreshes in the Timer phase.
        Add(Nav = new NavSystem(this));
        // R-Hearing: before the AI systems, so the Perception phase hands them this tick's noises first.
        Add(Noise = new AiNoiseChannel(this));
        Add(Characters = new ScriptCharacters(this));
        Nav.Watch(Characters);
        // Every created AI gets the scripted brain (also those created inside Start, before main runs).
        Add(Brains = new ScriptedBrains(this));
        Characters.BrainFactory = c => new ScriptedBrain(this, c, new SparringSettings { Seed = c.Index });
        // Ruling "Perception phase": after the noise channel, so the AIs hear the noises it has just handed over.
        Add(Ai = new AiSystem(this));
        Add(Overrides = new CharacterOverrides(this));
        Add(new TriggerVolumes(this));
        Add(new LaserTriggers(this));
        Add(Turrets = new Turrets(this));
        // The use key's systems step in the Objects phase in this order: a use started by the key slides from the next tick.
        Add(Consoles = new Consoles(this));
        Add(Neutrals = new NeutralTalk(this));
        Add(Use = new UseAction(this));
        Add(Camera = new CameraDirector(this));
        Add(GameSounds = new GameSounds(this));
        // After the game sounds: the Presentation phase reads the tick's dialogue cues for the subtitles.
        Add(Text = new TextState(this));
        Add(Flow = new LevelFlow(this));
        // Last: a skip that stops in a tick gives its sound back only after every other system has cued.
        Add(Cutscene = new Cutscene(this));
        // A challenge level (challenge spec §2): its wave director instead of the scripts, after every story system.
        if (data.Challenge is { } challenge) Add(_challenge = new ChallengeDirector(this, challenge));
        // After everything: reads what the tick did (spec §5.2).
        Add(new FightWatch(this));
    }

    public LevelData Data { get; }

    public Turrets Turrets { get; }
    public LevelWorldOptions Options { get; }

    /// <summary>
    /// R-ManualReload now: starts as <see cref="LevelWorldOptions.AutoReload"/>; the Gameplay tab changes it over Play
    /// (milestone 6 final review), and the player's <see cref="Fighter.ReloadRule"/> follows at once (and on a respawn).
    /// </summary>
    public bool AutoReload
    {
        get => _autoReload;
        set
        {
            _autoReload = value;
            if (Player is { } player) player.ReloadRule = PlayerReloadRule;
        }
    }

    private bool _autoReload;

    private ReloadRule PlayerReloadRule => _autoReload ? ReloadRule.Original : ReloadRule.Manual;

    /// <summary>
    /// R-PressWindow now: starts as <see cref="LevelWorldOptions.OriginalMeleeBuffer"/>; the Gameplay tab changes it over
    /// Play, and the player's <see cref="Fighter.MeleeBuffer"/> follows at once (and on a respawn).
    /// </summary>
    public bool OriginalMeleeBuffer
    {
        get => _originalMeleeBuffer;
        set
        {
            _originalMeleeBuffer = value;
            if (Player is { } player) player.MeleeBuffer = PlayerMeleeBuffer;
        }
    }

    private bool _originalMeleeBuffer;

    private MeleeBuffer PlayerMeleeBuffer => _originalMeleeBuffer ? MeleeBuffer.Original : MeleeBuffer.Modern;

    /// <summary>
    /// The factors of <see cref="LevelWorldOptions.Difficulty"/> (R-Difficulty): the column of <see cref="LevelData.DifficultyColumns"/>,
    /// or Normal's with one warning when the data lacks it. Every reader of a difficulty factor reads it here.
    /// </summary>
    public DifficultyFactors Difficulty { get; }
    public CombatWorld Combat { get; }
    public CommandRegistry Commands { get; } = new();
    public EngineVariables Variables { get; } = new();
    public ScriptLog Log { get; }
    public ScriptEngine Scripts { get; }

    /// <summary>The switchable pieces; the host copies <see cref="PieceSwitch.DrainChanged"/> to its view every frame.</summary>
    public PieceSwitch Pieces { get; }

    /// <summary>The player's brain: the host sets its input before every step.</summary>
    public PlayerBrain PlayerBrain { get; } = new();

    /// <summary>Konoko (null before <see cref="Start"/> or when the level has no usable player start).</summary>
    public Fighter? Player { get; private set; }

    /// <summary>The game time: ticks stepped since the start (the scheduler's <see cref="ScriptEngine.Now"/> in the step).</summary>
    public int Tick { get; private set; }

    public LevelOutcome Outcome { get; set; }
    public ModalScreen? Modal { get; private set; }

    /// <summary>Whether the cutscene bars are up (<see cref="Simulation.Cutscene.LetterboxOn"/>, set by the cutscene system).</summary>
    public bool Letterbox { get; set; }

    public FogState Fog { get; internal set; } = FogState.Default;

    /// <summary>
    /// R-BigHead: how much bigger every character's head is drawn: <see cref="BasicCommands.BigHeadAmount"/> (4, the
    /// original's <c>chr_big_head_amount</c>) while the <c>chr_big_head</c> flag is set, else 1 [L]. The original scales the head part's matrix by it, about the head's
    /// own origin; ours does it in the character views only (the hit spheres keep their size). Level 13 sets the flag
    /// when its four <c>mini_strike</c> strikers are dead and clears it when the 120-second timer it starts runs out.
    /// </summary>
    public float HeadScale => Variables.TryGet(BasicCommands.BigHead, out var on) && on.AsBool ? BasicCommands.BigHeadAmount : 1;

    /// <summary>The last <c>dprint</c> or <c>dmsg</c> line (the debug overlay shows it).</summary>
    public string DebugLine { get; internal set; } = "";

    /// <summary>Raised with every <c>dprint</c> and <c>dmsg</c> line.</summary>
    public event Action<string>? DebugPrinted;

    public IReadOnlyList<ILevelSystem> Systems => _systems;

    /// <summary>The corpse ring and the bodies' fate (R-Death); the first system of every level.</summary>
    public CharacterLifecycle Lifecycle { get; }

    /// <summary>Dialogue, script ambients and music, and the tick's sound cues (R-Dialogue; the ruling "Audio split").</summary>
    public SoundState Sound { get; }

    /// <summary>The game's own sounds: animations, footsteps, pain, doors, laser triggers (sound.md §7).</summary>
    public GameSounds GameSounds { get; }

    /// <summary>The consoles: acceptance, use, activation and their commands (R-Console).</summary>
    public Consoles Consoles { get; }

    /// <summary>Neutral character interactions (R-Neutral).</summary>
    public NeutralTalk Neutrals { get; }

    /// <summary>The player's use key and its prompt (the ruling "Use key").</summary>
    public UseAction Use { get; }

    /// <summary>The cutscene camera: follow, blends, camera animations, orbit (R-CAM-DIRECTOR); stepped in the Camera phase.</summary>
    public CameraDirector Camera { get; }

    /// <summary>Messages, subtitles, objectives, the compass target, the HUD switches and the modal text screens (R-Message, R-Objective).</summary>
    public TextState Text { get; }

    /// <summary>The cutscene state, letterbox, fades, portrait inserts and the skip (R-CUTSCENE, R-FADE, R-INSERTS, R-SKIP-RUN).</summary>
    public Cutscene Cutscene { get; }

    /// <summary>Save points, <c>win</c>/<c>lose</c> and the countdown (R-BslSave); the countdown steps in the Timer phase.</summary>
    public LevelFlow Flow { get; }

    /// <summary>The environment particles by tag (R-Particles).</summary>
    public EnvironmentParticles EnvironmentParticles { get; }

    /// <summary>Quad groups, breakable glass and the animated objects (R-EnvShow, R-Glass, R-Scenery); the particles' environment.</summary>
    public Scenery Scenery { get; }

    /// <summary>The doors (R-DoorTiming; ruling "--no-scripts": without scripts every door starts unlocked).</summary>
    public Doors Doors { get; }

    /// <summary>Navigation: the room graph, the dynamic overlay, the search budget and path distances (R-Nav).</summary>
    public NavSystem Nav { get; }

    /// <summary>The AI noises (R-Hearing): made during a tick, heard in the next tick's Perception phase.</summary>
    public AiNoiseChannel Noise { get; }

    /// <summary>The characters the scripts know, their commands and the item and input commands (R-Spawn, R-Name, R-Keys).</summary>
    public ScriptCharacters Characters { get; }

    /// <summary>What <c>lock_keys</c> and <c>input</c> let through of the player's controls; applied before the brains think.</summary>
    public InputLock InputLock { get; } = new();

    /// <summary>The scripted brains' commands and their unstick log (R-Path, R-Alarm).</summary>
    public ScriptedBrains Brains { get; }

    /// <summary>The AIs' perception: hits, noises and looks become knowledge in the Perception phase (R-Vision, R-Hearing).</summary>
    public AiSystem Ai { get; }

    /// <summary>
    /// <c>ai2_allpassive</c>: no scripted brain thinks. One switch with a cutscene's passivity: <c>begin_cutscene</c>
    /// (without <c>ai</c>) turns it on, <c>end_cutscene</c> off (level-completion.md B3).
    /// </summary>
    public bool AllPassive { get; set; }

    /// <summary>No scripted brain thinks and no new neutral talk starts (<see cref="AllPassive"/>).</summary>
    public bool AiPassive => AllPassive;

    /// <summary>Scripted animations, waits, environment animations, the camera's star and the takeover (R-Animate, R-WaitAnim, R-Focus).</summary>
    public CharacterOverrides Overrides { get; }

    /// <summary>The wave director of a challenge level (challenge spec §2); null in every story level.</summary>
    public ChallengeDirector? Challenge => _challenge;

    /// <summary>
    /// R-Focus: the character the camera follows (<c>chr_focus</c>); the player (null before <see cref="Start"/>) unless
    /// a script chose another that is still in the world.
    /// </summary>
    public Fighter? CameraStar
    {
        get => _star is { } star && Combat.Fighters.Contains(star) ? star : Player;
        set => _star = value == Player ? null : value;
    }

    /// <summary><c>ai2_takecontrol</c>: the player's input is ignored (the AI movement system would drive her).</summary>
    public bool TakeControl { get; set; }

    /// <summary>
    /// <c>ai2_movetoflag</c> on the player under <c>ai2_takecontrol 1</c> [L]: her route to a flag (a path follower with a
    /// route follower of its own) that drives her (<see cref="Fighter.Driver"/>) while set; it ends on arrival (or when
    /// the point is skipped after its path errors), with <c>ai2_takecontrol 0</c> or a new order. Null: none.
    /// </summary>
    public PathFollower? PlayerErrand { get; private set; }

    /// <summary>
    /// Sends the player along a route to <paramref name="flag"/> (turning to its facing there with
    /// <paramref name="face"/>), replacing an errand she has; while another driver holds her (a film, a console) the
    /// order is dropped. The script command checks <see cref="TakeControl"/>.
    /// </summary>
    public void MovePlayerTo(FlagObject flag, bool face)
    {
        DropPlayerErrand();
        if (Player is not { } player || player.Driver is not null) return;
        var errand = new PathFollower(ScriptedBrain.FlagPath(flag, face), Data.Objects.Flags);
        WatchErrand(errand);
        PlayerErrand = errand;
        player.Driver = ErrandDriver();
    }

    /// <summary>The player's errand reports to the brains' logs (also for one a load makes).</summary>
    private void WatchErrand(PathFollower errand)
    {
        if (Player is { } player && Characters.Of(player) is { } character)
        {
            errand.PathSkipped += (path, index) => Brains.ReportPathError(character, path, index);
            errand.WallRun += () => Brains.ReportWallRun(character, errand.Activity);
        }
    }

    /// <summary>The one closure that drives her on an errand; <see cref="DropPlayerErrand"/> knows it by identity.</summary>
    private IBrain ErrandDriver() => _errandDriver ??= new DelegateBrain((_, self) => PlayerErrandIntent(self));

    /// <summary>Ends the player's errand (<c>ai2_takecontrol 0</c>, a respawn); she stands until her controls move her.</summary>
    internal void DropPlayerErrand()
    {
        PlayerErrand = null;
        if (Player is { } player && _errandDriver is not null && player.Driver == _errandDriver) player.Driver = null;
    }

    private CombatIntent PlayerErrandIntent(Fighter self)
    {
        if (PlayerErrand is not { } errand) return CombatIntent.None;
        var move = errand.Step(this, self);
        if (errand.Finished) DropPlayerErrand();
        return new CombatIntent(move);
    }

    /// <summary>The system of type <typeparamref name="T"/>.</summary>
    /// <exception cref="InvalidOperationException">No such system was added.</exception>
    public T System<T>() where T : ILevelSystem =>
        _systems.OfType<T>().FirstOrDefault() ?? throw new InvalidOperationException($"no {typeof(T).Name} in this level");

    /// <summary>Adds a system (before <see cref="Start"/>, so <c>main</c> finds its commands); it registers its commands now.</summary>
    public void Add(ILevelSystem system)
    {
        _systems.Add(system);
        system.Register(Commands);
    }

    /// <summary>
    /// Starts the level: the placed weapons and power-ups, the player at her start on her placement's team, then (with scripts)
    /// every initially present placement (R-Spawn; their spawn scripts run on the first tick), the script files are
    /// loaded (their load diagnostics logged) and <c>main</c> runs at game time 0.
    /// <c>save_point</c> already holds <see cref="LevelWorldOptions.SavePoint"/>.
    /// </summary>
    public void Start()
    {
        if (_started) throw new InvalidOperationException("the level has already started");
        _started = true;
        _ = Data.AnimationTable;   // built now, so the first capture costs no more than the others
        LevelItems.Populate(Combat, Data.Weapons, Data.PowerUps, Data.Armory);
        Player = SpawnPlayer();
        if (Player is not null) Player.Spared = HasNoControl;
        if (!Options.Scripts || Data.Scripts is not { } load) return;
        if (Player is not null) Characters.CreateInitial();
        foreach (var d in load.Diagnostics) Log.Report(d);
        Scripts.Load(load.Files);
        Scripts.Now = Tick;
        if (Scripts.HasFunction("main")) Scripts.RunMain();
    }

    /// <summary>A cutscene holds, or a script has taken her input: no blow or shot hurts her (<see cref="Fighter.Spared"/>).</summary>
    private bool HasNoControl() => Cutscene.InCutscene || !InputLock.InputEnabled;

    /// <summary>Konoko again at her start with full health (F5 in Play); her old body leaves the world.</summary>
    public Fighter? RespawnPlayer()
    {
        DropPlayerErrand();
        if (Player is { } old)
        {
            Combat.Remove(old);
            _characters.Remove(old);
        }
        Player = SpawnPlayer();
        if (Player is not null) Player.Spared = HasNoControl;
        return Player;
    }

    /// <summary>
    /// R-BodyRest: how far around a switched piece's box (units) a dead body counts its still ticks again: the floor under
    /// it, or a wall it leans on, may have gone or come.
    /// </summary>
    public const float WakeMargin = 30f;

    /// <summary>R-BodyRest: a piece became solid or passable; the dead bodies within <see cref="WakeMargin"/> of it wake.</summary>
    private void WakeBodiesNear(PieceKey key)
    {
        if (!Data.Level.Collision.Pieces.TryGetValue(key, out var faces) || faces.Faces.Length == 0) return;
        // The piece's box in engine space (a switch is rare and a piece has few triangles: not kept).
        var min = new Vector3(float.MaxValue);
        var max = new Vector3(float.MinValue);
        foreach (var p in faces.Faces)
        {
            min = Vector3.Min(min, p);
            max = Vector3.Max(max, p);
        }
        var margin = new Vector3(WakeMargin * OniSpace.Scale);
        foreach (var f in Combat.Fighters)
        {
            if (f.Alive) continue;
            var at = OniSpace.ToEngine(f.Position);
            if (Vector3.Clamp(at, min - margin, max + margin) == at) f.Wake();
        }
    }

    /// <summary>R-LevelOrder: one tick (nothing while a modal screen is open, unless modals are dismissed automatically).</summary>
    public void Step()
    {
        Tape?.Record(Tick, PlayerBrain.Input, Camera.FollowPose);
        long began = Stepped is null ? 0 : global::System.Diagnostics.Stopwatch.GetTimestamp();
        if (Modal is not null)
        {
            if (!Options.AutoDismissModals) return;
            DismissModal();
            if (Modal is not null) return;
        }
        Run(LevelPhase.Timer);
        PlayerBrain.Input = InputLock.Filter(PlayerBrain.Input);
        // R-LessonControls: while a script waits for one of her moves she faces the camera heading, as Oni's mouse made her.
        if (Overrides.PlayerLesson) PlayerBrain.Input = PlayerBrain.Input with { FaceCamera = true };
        if (TakeControl) PlayerBrain.Input = new PlayerInput(0, 0, PlayerBrain.Input.CameraYaw);
        Run(LevelPhase.Perception);
        Combat.Think();
        if (Options.Scripts)
        {
            Scripts.Now = Tick;
            Scripts.Step();
        }
        Run(LevelPhase.Scripts);
        Run(LevelPhase.Doors);
        Run(LevelPhase.Volumes);
        Combat.Act();
        RunCharacterEvents();
        Run(LevelPhase.CharacterEvents);
        Run(LevelPhase.Objects);
        Run(LevelPhase.Camera);
        StepFog();
        Run(LevelPhase.Presentation);
        Tick++;
        Stepped?.Invoke(global::System.Diagnostics.Stopwatch.GetTimestamp() - began);
    }

    /// <summary>
    /// Spec §8.5: while a check tapes a stretch, every tick's input and the harness's own changes (<see cref="HarnessActions"/>).
    /// Null otherwise; no save holds it.
    /// </summary>
    public SaveTape? Tape { get; set; }

    /// <summary>After every tick, with what it cost (<see cref="System.Diagnostics.Stopwatch"/> ticks): the fight sweep's eyes. Never changes the world.</summary>
    public Action<long>? Stepped { get; set; }

    /// <summary>
    /// R-SKIP-RUN: while a skip runs (<see cref="Simulation.Cutscene.RequestSkip"/>) and <paramref name="budgetLeft"/> says
    /// so (asked before each tick; the host's ≈12 ms of wall time per frame), whole ticks are stepped as usual; the
    /// cutscene system stops the skip after the tick that reaches its end. Returns the ticks run.
    /// </summary>
    public int RunSkip(Func<bool> budgetLeft)
    {
        int ticks = 0;
        while (Cutscene.Skipping && budgetLeft())
        {
            if (Modal is not null)
            {
                Cutscene.StopSkipAtModal();
                Tape?.Log(new HarnessAction(Tick, HarnessKind.Skip, 0, default, 0, "modal"));   // no tick ran: the replay must do it too
                break;
            }
            Step();
            ticks++;
        }
        return ticks;
    }

    /// <summary>Opens a modal screen (R-BslModal): the opening command stalls; the world stops stepping.</summary>
    public void OpenModal(ModalScreen screen) => Modal = screen;

    /// <summary>Closes the modal screen; its stalled task calls its command again at once and continues before the next tick.</summary>
    public void DismissModal()
    {
        if (Modal is not { } modal) return;
        Modal = null;
        if (modal.Task is { } task) Scripts.Resume(task);
    }

    /// <summary>
    /// R-BslEvents: the one way the engine calls a script function: <paramref name="function"/> starts as a new task
    /// with the character's name (<see cref="NameOf"/>) or <c>none</c>. Nothing happens with scripts off or no function
    /// set. A function the scripts lack is a missing object (R-MissingIds: the data names a few, e.g. level 1's
    /// <c>spawn_dummy2</c>); one whose first parameter does not take the name is an argument mismatch (an error).
    /// Returns the kept task.
    /// </summary>
    public ScriptTask? RunEvent(string function, Fighter? who, string origin = "event")
    {
        if (!Options.Scripts || string.IsNullOrEmpty(function)) return null;
        if (!Scripts.HasFunction(function))
        {
            Log.Missing("function", function, new SourcePos(origin, 0));
            return null;
        }
        return Scripts.Start(function, who is null ? "none" : NameOf(who), origin);
    }

    /// <summary>
    /// Runs an object's event list (doors, consoles, laser triggers; level-objects.md §3.2) in order for
    /// <paramref name="who"/>: a Script event starts its function (<see cref="RunEvent"/>); the other types go to the
    /// handlers systems registered with <see cref="OnObjectEvent"/>.
    /// </summary>
    public void RunEvents(IEnumerable<ObjectEvent> events, Fighter? who, string origin)
    {
        foreach (var e in events)
        {
            if (e.Type == ObjectEventType.Script) RunEvent(e.Function ?? "", who, origin);
            else if (_eventHandlers.TryGetValue(e.Type, out var handlers))
                foreach (var handler in handlers) handler(e, who);
        }
    }

    /// <summary>A system handles one type of object event (laser triggers: ActivateTrigger and DeactivateTrigger).</summary>
    public void OnObjectEvent(ObjectEventType type, Action<ObjectEvent, Fighter?> handler)
    {
        if (!_eventHandlers.TryGetValue(type, out var list)) _eventHandlers[type] = list = new();
        list.Add(handler);
    }

    /// <summary>Gives a fighter the name scripts know it by and its character scripts (die, hurt, defeated, …).</summary>
    public void Register(Fighter fighter, string name, CharacterScripts scripts) => _characters[fighter] = (name, scripts);

    /// <summary>The name scripts know the fighter by (its class name when it was never registered).</summary>
    /// <summary>The fighter left the world (<see cref="ScriptCharacters.Delete(ScriptCharacter)"/>): its name and scripts go.</summary>
    internal void Unregister(Fighter fighter) => _characters.Remove(fighter);

    public string NameOf(Fighter fighter) => _characters.TryGetValue(fighter, out var c) ? c.Name : fighter.Name;

    public CharacterScripts ScriptsOf(Fighter fighter) => _characters.TryGetValue(fighter, out var c) ? c.Scripts : CharacterScripts.None;

    /// <summary>
    /// The world's state: tick, outcome, modal, every fighter, item and live particle count, the attack tokens (5b-3), the
    /// script tasks, the engine variables, the fog, every piece's hide reasons, then each system's own state (the scripted
    /// brains' with their melee bodies).
    /// </summary>
    public ulong StateHash()
    {
        var h = new StateHasher();
        h.Add(Tick);
        h.Add((int)Outcome);
        h.Add(Modal?.Name);
        foreach (var f in Combat.Fighters)
        {
            h.Add(f.Id);
            h.Add(f.Team);
            h.Add(f.Health);
            h.Add(f.PendingHypo);
            h.Add(f.Inventory.Shields);
            h.Add(f.Inventory.Cloaks);
            h.Add(f.Position);
            h.Add(f.Facing);
            h.Add(f.Controller.Animation.Name);
            h.Add(f.Controller.Frame);
            h.Add(f.Resting ? 1 : 0);   // R-BodyRest
        }
        foreach (var item in Combat.Items)
        {
            h.Add(item.Id);
            h.Add(item.Position);
        }
        h.Add(Combat.Particles.Particles.Count);
        Combat.MeleeTokens.Hash(h);
        foreach (var task in Scripts.Tasks)
        {
            h.Add(task.Id);
            h.Add(task.Function);
            h.Add((int)task.State);
            h.Add(task.WakeTick);
            h.Add(task.Pos.Line);
        }
        foreach (var name in Variables.Names.Order(StringComparer.Ordinal))
        {
            h.Add(name);
            h.Add(Variables[name].Text);
        }
        h.Add(Fog.Color);
        h.Add(Fog.Start);
        h.Add(Fog.End);
        h.Add(Fog.FarClip);
        foreach (var piece in Pieces.Pieces.All) h.Add((int)Pieces.Reasons(piece.Key));
        foreach (var system in _systems) system.Hash(h);
        return h.Value;
    }

    /// <summary><c>gl_fog_start_changeto</c>: the fog start moves to <paramref name="target"/> in equal steps over <paramref name="ticks"/> ticks (at once for 0).</summary>
    internal void ChangeFogStart(float target, int ticks)
    {
        if (ticks <= 0)
        {
            _fogTicks = 0;
            SetFogStart(target);
            return;
        }
        _fogTarget = target;
        _fogDelta = (target - Fog.Start) / ticks;
        _fogTicks = ticks;
    }

    internal void Print(string line)
    {
        DebugLine = line;
        DebugPrinted?.Invoke(line);
    }

    private void StepFog()
    {
        if (_fogTicks <= 0) return;
        SetFogStart(--_fogTicks == 0 ? _fogTarget : Fog.Start + _fogDelta);
    }

    /// <summary>The variable follows (its change handler sets <see cref="Fog"/>).</summary>
    private void SetFogStart(float value) => Variables.TrySet("gl_fog_start", BslValue.Of(value), out _);

    private void Run(LevelPhase phase)
    {
        foreach (var system in _systems) system.Step(phase);
    }

    /// <summary>
    /// R-Hurt, R-Death: the tick's hurt, die and defeated scripts, in event order (the fighters raise Hurt and Defeated
    /// once per character and Died once per death).
    /// </summary>
    private void RunCharacterEvents()
    {
        foreach (var e in Combat.CharacterEvents.ToList())
        {
            var scripts = ScriptsOf(e.Fighter);
            var (function, origin) = e.Kind switch
            {
                CharacterEventKind.Hurt => (scripts.Hurt, "hurt"),
                CharacterEventKind.Died => (scripts.Die, "die"),
                _ => (scripts.Defeated, "defeated"),
            };
            RunEvent(function, e.Fighter, origin);
        }
    }

    /// <summary>
    /// The IsPlayer placement (or <see cref="LevelWorldOptions.PlayerStart"/>), armed as placed, on the floor below, on the
    /// placement's team (RogueKonoko in levels 11, 13 and 14; level-completion.md B1).
    /// </summary>
    private Fighter? SpawnPlayer()
    {
        var placement = Data.Placements.FirstOrDefault(p => p.IsPlayer);
        if (placement is null || !Data.Setups.TryGetValue(placement.ClassName, out var setup)) return null;
        if (Options.FlipLift) setup = setup with { Settings = setup.Settings with { FlipLift = true } };
        var (position, facing) = Options.PlayerStart ?? (placement.Position, placement.FacingDegrees * MathF.PI / 180f);
        PlayerBrain.Reset();
        var player = Combat.Spawn(setup, position, facing, PlayerBrain, (int)placement.Team,
            DifficultyRules.ScaleHealth(setup.Stats.Health + placement.AdditionalHealth, Difficulty.PlayerHealth), SpawnSearch);
        player.ReloadRule = PlayerReloadRule;   // R-ManualReload
        player.MeleeBuffer = PlayerMeleeBuffer;   // R-PressWindow
        Data.Armory.Equip(player, placement, player: true);
        Register(player, placement.Name, placement.Scripts);
        Characters.AdoptPlayer(player, placement);
        return player;
    }
}
