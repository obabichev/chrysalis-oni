using System.Globalization;
using System.Numerics;
using OniNextgen.Formats.Templates;
using OniNextgen.Scripting;

namespace OniNextgen.Simulation;

/// <summary>
/// The level completion harness's player (demo roadmap D2; the playthrough step <c>drive</c>): a developer stand-in that
/// plays any level toward its end with only what a player could do, so the level's own script chain runs. Every
/// <see cref="ActionTicks"/> ticks, while the scripts let her move, it takes the first of:
/// <list type="number">
/// <item>a cutscene that offers a skip is skipped (as Esc);</item>
/// <item>the nearest living character hostile to her (either way, or fighting her) that has been in the world for
/// <see cref="SettleTicks"/> ticks is killed: a shot of hers, from where she stands, takes all its health
/// (damage, so its hurt, defeated and die functions run; an invincible character takes none, an unkillable one is left
/// at 1 health once its defeated function ran; a boss shield takes its share and a force shield absorbs, so these take a run of shots);</item>
/// <item>the LSI lying in the level is picked up: she stands on it and presses the pickup key;</item>
/// <item>the nearest console that is ready (not an alarm) is used: she is moved in front of it and presses the use key;</item>
/// <item>the nearest enabled trigger volume that admits her and has an entry, inside or exit function she has not set off
/// is entered: she is moved onto the highest floor inside it from which her drop crosses no deadly volume (and back out
/// for an exit function). Once nothing happened for <see cref="RevisitAfter"/> ticks she goes back into volumes she set
/// off before, if something happened since (at most <see cref="MaxVisits"/> times each).</item>
/// </list>
/// "Nearest" prefers targets with a walking route from her (the navigation's door rules: a locked door blocks), among
/// the <see cref="RouteCandidates"/> nearest in a straight line; a target reached without one counts as <c>noroute</c>.
/// Deadly functions are never set off: those that lead to <c>lose</c> (volumes, and characters whose death runs one) and,
/// for volumes, those that kill the character that set them off or the player (<see cref="ScriptGraph.KillsCaller"/>: a
/// pit). She cannot be hurt (the harness's one cheat: it tests the scripts, not her survival). Moving her is the
/// stand-in for walking.
/// <para>The level ends when the scripts call <c>win</c>; the next level then runs <see cref="NextLevelTicks"/> ticks
/// (its <c>main</c> and opening), or after the last level the game ends (<see cref="GameEnded"/>). The run stalls when
/// nothing is left to do for <see cref="IdleLimit"/> ticks (countdowns count as something going on), when the scripts
/// keep her from playing for <see cref="BusyLimit"/> ticks, when the level is lost, or after the step's tick limit;
/// <see cref="Stall"/> and <see cref="Details"/> then say what the scripts wait for.</para>
/// </summary>
public sealed class ObjectiveDriver
{
    /// <summary>Ticks between two actions (the scripts react in between).</summary>
    public const int ActionTicks = 20;

    /// <summary>Ticks with nothing to do (and nothing going on) after which the run is a stall.</summary>
    public const int IdleLimit = 7200;

    /// <summary>The most ticks one skip runs at once (a cutscene that never ends would run forever; the world then goes on).</summary>
    public const int SkipTicks = 6000;

    /// <summary>Ticks in a row in a cutscene or without her input after which the run is a stall (a cutscene that never ends).</summary>
    public const int BusyLimit = 18000;

    /// <summary>How long a character must have been in the world before she kills it (its spawn script and intro run first).</summary>
    public const int SettleTicks = 60;

    /// <summary>How long the next level runs once it loaded.</summary>
    public const int NextLevelTicks = 300;

    /// <summary>How long a move to a volume waits for its effect.</summary>
    public const int TryTicks = 30;

    /// <summary>How long a console use (the slide to it and the animation) may take.</summary>
    public const int ConsoleTicks = 150;

    /// <summary>Walk mode: she walks to the spot this far behind a console's marker along its facing (units), then turns to it.</summary>
    public const float ConsoleApproach = 2;

    /// <summary>Walk mode: ticks her own turn to a console may take before the harness turns her.</summary>
    public const int ConsoleTurnTicks = 40;

    private int _consoleTurn;

    /// <summary>How many times she tries a console before giving up on it.</summary>
    public const int ConsoleTries = 3;

    /// <summary>How many of the nearest targets (straight line) are asked for a walking route.</summary>
    public const int RouteCandidates = 8;

    /// <summary>The longest route asked for (units).</summary>
    public const float RouteLimit = 6000;

    private enum Phase { Driving, Won, NextLevel, Done }

    private enum Pending { None, Console, Volume, Item }

    private readonly int _limit;
    private LevelWorld? _world;
    private ScriptGraph? _graph;
    private IReadOnlySet<string> _loses = new HashSet<string>(), _deadly = new HashSet<string>(), _wins = new HashSet<string>();
    private IReadOnlySet<string> _winsDirect = new HashSet<string>();
    // Ticks with nothing to do, whether or not a countdown runs (a sweep's deferred targets wait for this, _idle does not count during a countdown).
    private int _waiting;
    private Phase _phase;
    private int _startTick, _gap, _idle, _busy, _pendingTicks, _nextStart;
    private Pending _pending;
    // The harness's references are ids, so a restored world (a new one) keeps them (Task 12): consoles and volumes by their
    // place in the level's list (a console id may name several), fighters and items by Id.
    private int _console = -1, _volume = -1;
    // Where she stood before she was moved into a volume with an exit function (she goes back there to leave it).
    private Vector3 _before;
    private bool _leaving;
    private readonly Dictionary<int, int> _firstSeen = new();
    private readonly HashSet<int> _spent = new();
    private readonly HashSet<string> _visited = new(StringComparer.Ordinal);
    // A volume's visits: how many, and the progress count when she was last there (she goes back after progress).
    private readonly Dictionary<string, (int Count, int Progress)> _visits = new(StringComparer.Ordinal);
    private readonly HashSet<string> _seenNames = new(StringComparer.Ordinal);
    private int _progress;
    private int _item = -1;
    // The functions started last (tick, name), and the start of the current span without her input with those before it.
    private readonly Queue<(int Tick, string Name)> _recent = new();
    private int _inputOffSince = -1;
    private string _inputOffAfter = "";
    private readonly Dictionary<int, int> _consoleTries = new();
    private readonly HashSet<int> _triedItems = new();
    // Script errors and stubs of the worlds before a restore (Rebind): a restored world's log starts again.
    private int _errorsBefore, _knownBefore;
    private readonly SortedSet<string> _stubsBefore = new(StringComparer.Ordinal);
    private readonly HashSet<string> _fellInto = new(StringComparer.Ordinal);
    private readonly SortedSet<string> _avoided = new(StringComparer.Ordinal), _unenterable = new(StringComparer.Ordinal), _unlandable = new(StringComparer.Ordinal),
        _noRoute = new(StringComparer.Ordinal), _unhurt = new(StringComparer.Ordinal);
    private readonly List<string> _details = new();

    /// <param name="limit">The level's tick limit: past it the run is a stall.</param>
    public ObjectiveDriver(int limit) => _limit = limit;

    /// <summary>The fight sweep (scripts/fights-check.sh): she fights each hostile character for a while before she kills it; the run ends with the level (null: the plain drive).</summary>
    public FightSweep? Sweep { get; init; }

    /// <summary>The level world being played.</summary>
    public LevelWorld? World => _world;

    /// <summary>Ticks with nothing to do after which a sweep ends (it has no stall to report).</summary>
    public const int SweepIdleLimit = 1800;

    /// <summary>The data set's name in the line (<c>ae</c>, <c>vanilla</c>).</summary>
    public string DataSet { get; set; } = "?";

    public int Level { get; private set; }
    public int StartPoint { get; private set; }

    /// <summary>The scripts called <c>win</c>.</summary>
    public bool EndReached { get; private set; }

    /// <summary>The level's ticks until it ended or stalled.</summary>
    public int Ticks { get; private set; }

    /// <summary>What came after the level: <c>N</c>, the next level, (it loaded and ran its opening), <c>menu</c> (the game ended), or null.</summary>
    public string? NextLoaded { get; private set; }

    /// <summary>Why the level did not end (null while it runs or after it ended).</summary>
    public string? Stall { get; private set; }

    public bool Done => _phase == Phase.Done;

    /// <summary>What she does now (the last action), for the run's log.</summary>
    public string Activity { get; private set; } = "starting";

    public int Kills { get; private set; }
    public int Volumes { get; private set; }
    public int ConsolesUsed { get; private set; }
    public int Skips { get; private set; }

    /// <summary>
    /// Falls that would have killed her (more than her class's lethal height) while a cutscene held her, or a skip ran it:
    /// the scripts' doing, never hers, so each is a bug (play-through, AE level 9's first elevator ride). The harness's
    /// player is invincible, so they did not end the run: this count is what shows them.
    /// </summary>
    public int CutsceneFalls { get; private set; }

    private int _fallTick = -1;

    /// <summary>The level's script errors (not the data's known ones) and the known ones.</summary>
    public int Errors { get; private set; }
    public int KnownErrors { get; private set; }

    /// <summary>The next level's script errors during its opening.</summary>
    public int NextErrors { get; private set; }

    /// <summary>Every stub command the level's scripts called.</summary>
    public IReadOnlyList<string> Stubs { get; private set; } = Array.Empty<string>();

    /// <summary>What the stall report found, one line each (the waiting tasks, the end chain's state, …).</summary>
    public IReadOnlyList<string> Details => _details;

    /// <summary>
    /// <c>levels level N SET start=K: end=yes|no ticks=T next=… errors=E known=D stubs=… kills=… volumes=… consoles=…
    /// skips=… noroute=… cutscenefalls=F hash=H stall=…</c> (the stall text last; <c>-</c> when there is none).
    /// </summary>
    public string Line =>
        $"levels level {Level} {DataSet} start={StartPoint}: end={(EndReached ? "yes" : "no")} ticks={Ticks} next={NextLoaded ?? "no"} " +
        $"errors={Errors} known={KnownErrors} nexterrors={NextErrors} stubs={(Stubs.Count == 0 ? "-" : string.Join(",", Stubs))} " +
        $"kills={Kills} volumes={Volumes} consoles={ConsolesUsed} skips={Skips} noroute={_noRoute.Count} cutscenefalls={CutsceneFalls} hash={Hash:x16} stall={Stall ?? "-"}";

    /// <summary>The level world's state hash when it ended or stalled (the same run gives the same hash).</summary>
    public ulong Hash { get; private set; }

    /// <summary>The last level was won: no next level, the game ends at the main menu.</summary>
    public void GameEnded()
    {
        if (_world is null || _phase == Phase.Done) return;
        if (!EndReached) Finish(_world);
        EndReached = true;
        NextLoaded = "menu";
        _phase = Phase.Done;
    }

    /// <summary>Counts a touchdown of the last tick that would have killed her, when a cutscene held her (<see cref="CutsceneFalls"/>).</summary>
    private void WatchFall(LevelWorld world, Fighter her)
    {
        var c = her.Controller;
        if (!c.JustLanded || _fallTick == world.Tick || c.LastFallHeight <= c.Settings.Air.LethalFallHeight) return;
        if (!world.Cutscene.InCutscene && !world.Cutscene.Skipping) return;
        _fallTick = world.Tick;
        CutsceneFalls++;
        _details.Add($"she fell {c.LastFallHeight:0} units in a cutscene to {her.Position.X:0},{her.Position.Y:0},{her.Position.Z:0} at tick {world.Tick} " +
                     $"(lethal; the harness keeps her alive) after {Activity}");
    }

    /// <summary>The player's input for the next tick of <paramref name="world"/> (null: none); skips run their ticks here.</summary>
    public PlayerInput? Next(LevelWorld world, float yaw)
    {
        if (_phase == Phase.Done) return null;
        if (_world is null) Begin(world);
        else if (!ReferenceEquals(world, _world))
        {
            // The level won loaded the next one.
            if (_phase is Phase.Driving or Phase.Won && _world.Outcome == LevelOutcome.Won)
            {
                if (!EndReached) Finish(_world);
                EndReached = true;
                if (Sweep is not null)
                {
                    _phase = Phase.Done;
                    return null;
                }
                _phase = Phase.NextLevel;
                Activity = $"next level {world.Data.Number}";
                _world = world;
                _nextStart = world.Tick;
                NextLoaded = world.Data.Number.ToString(CultureInfo.InvariantCulture);
            }
            else return Stop(world, "the level was replaced by another before its end");
        }
        if (_phase == Phase.NextLevel)
        {
            NextErrors = world.Log.Errors - KnownCount(world);
            if (Walk && _nextEntry is not { Done: true }) return NextEntry(world);
            if (world.Tick - _nextStart >= NextLevelTicks) _phase = Phase.Done;
            return null;
        }
        if (_phase == Phase.Won) return null;
        if (world.Player is not { } her) return Stop(world, "no player");
        WatchFall(world, her);
        var hands = HarnessActions.On(world);
        hands.Invincible(her, Sweep is not { Standing: true });
        // Walk mode: blows do not knock her over either (a knockdown off a catwalk is a fight's outcome, not the route's).
        if (Sweep is { Standing: false } || Walk) hands.Unstoppable(her, true);
        if (Sweep is { StandOver: true }) return Stop(world, "the stand ended");
        foreach (var f in world.Combat.Fighters)
            if (f != her && !_firstSeen.ContainsKey(f.Id))
            {
                _firstSeen[f.Id] = world.Tick;
                _seenNames.Add(world.NameOf(f));
            }
        switch (world.Outcome)
        {
            case LevelOutcome.Won:
                Finish(world);
                EndReached = true;
                _phase = Sweep is null ? Phase.Won : Phase.Done;
                Activity = "won";
                return null;
            case LevelOutcome.Lost:
                if (!her.Alive)
                    _details.Add($"she died at {her.Position.X:0},{her.Position.Y:0},{her.Position.Z:0} inside " +
                                 string.Join(",", world.System<TriggerVolumes>().All.Where(v => v.Contains(her))
                                     .Select(v => $"{v.Name} ({string.Join(",", new[] { v.Entry, v.Inside, v.Exit }.Where(f => f.Length > 0))})")) +
                                 $" after {Activity}");
                return Stop(world, "the level was lost" + (her.Alive ? "" : " (she died)"));
        }
        if (world.Tick - _startTick >= _limit) return Stop(world, $"tick limit {_limit}");
        foreach (var v in world.System<TriggerVolumes>().VolumesOf(her))
            if (Functions(v).Any(_deadly.Contains) && _fellInto.Add(v.Name))
                _details.Add($"she got into deadly volume {v.Name} at tick {world.Tick} at {her.Position.X:0},{her.Position.Y:0},{her.Position.Z:0} (after {Activity}, {her.Controller.Animation.ShortName})");
        var idle = new PlayerInput(0, 0, yaw);
        if (_pending != Pending.None) return Continue(world, her, idle);
        if (world.Cutscene.CanSkip)
        {
            hands.Skip();
            int budget = SkipTicks;
            world.RunSkip(() =>
            {
                WatchFall(world, her);
                return budget-- > 0;
            });
            if (world.Cutscene.Skipping)
                _details.Add($"a cutscene skip ran {SkipTicks} ticks without the cutscene ending (at tick {world.Tick})");
            Skips++;
            Activity = $"skip {Skips}";
            _idle = 0;
            return null;
        }
        if (world.Flow.TimerTicksLeft is not null) _idle = 0;   // a countdown runs: something will happen
        if (world.InputLock.InputEnabled) _inputOffSince = -1;
        else if (_inputOffSince < 0)
        {
            _inputOffSince = world.Tick;
            _inputOffAfter = string.Join(", ", _recent.Select(r => $"{r.Name}@{r.Tick}"));
        }
        bool busy = world.Cutscene.InCutscene || !world.InputLock.InputEnabled || world.Modal is not null || world.Consoles.Using(her)
                    || world.TakeControl || world.PlayerErrand is not null;
        if (busy)
        {
            _idle = 0;
            if (++_busy >= BusyLimit) return Stop(world, $"the scripts kept her from playing for {BusyLimit} ticks ({Busy(world, her)})");
            return idle;
        }
        _busy = 0;
        if (AcceptTalks && Talk(world, her, idle) is { } talk) return talk;
        if (Walk && _start is not { Done: true })
        {
            var input = Start(world, her, idle, "new");
            if (StartOnly && _start is { Done: true }) return Stop(world, "the start was checked (start only)");
            return input;
        }
        if (_walker is not null) return WalkTick(world, her, idle);
        if (Sweep is { Stopping: true } sweep)
        {
            _idle = 0;
            return sweep.Tick(world, her, idle);
        }
        if (_gap > 0)
        {
            _gap--;
            return idle;
        }
        if (Act(world, her)) return idle;
        // Nothing to do: look again after the same gap (the route searches are not free).
        _idle += ActionTicks;
        _waiting += ActionTicks;
        _gap = ActionTicks - 1;
        if (_idle >= (Sweep is null ? IdleLimit : SweepIdleLimit)) return Stop(world, null);
        return idle;
    }

    private void Begin(LevelWorld world)
    {
        _world = world;
        Level = world.Data.Number;
        StartPoint = world.Options.SavePoint;
        _startTick = world.Tick;
        _graph = ScriptGraph.Of(world.Scripts);
        world.Scripts.FunctionEntered += name =>
        {
            if (!ReferenceEquals(_world, world)) return;
            _recent.Enqueue((world.Tick, name));
            while (_recent.Count > RecentFunctions) _recent.Dequeue();
            if (TraceWalks) _walkLines.Add($"walk fn {world.Data.Number} tick={world.Tick} {name}{(world.Player is { } p ? " at=" + P(p.Position) : "")}");
        };
        // Volume functions she must not set off: they lose the level, or kill whoever set them off or her (a pit, a vat).
        // A character's death that would run one of the latter (a bomb that kills her if she stays in the room) is left
        // to happen: the story asks for that kill.
        _loses = _graph.Reaching("lose", named: false);
        _deadly = new HashSet<string>(_loses.Concat(_graph.Reaching(ScriptGraph.KillsCaller, named: false)), StringComparer.Ordinal);
        _wins = _graph.Reaching("win", named: true);
        _winsDirect = _graph.Reaching("win", named: false);
        Sweep?.Attach(world, _graph);
    }

    /// <summary>
    /// A restored world (Task 12: saves-check's restores, <c>--save-every</c>) takes the place of the one being played: the run
    /// goes on in it as if nothing happened. Unlike a new level, nothing starts again; the script errors and stubs of the
    /// world it leaves are kept (a restored world's log starts again, with its load's diagnostics).
    /// </summary>
    public void Rebind(LevelWorld world)
    {
        if (_world is { } old && !ReferenceEquals(old, world))
        {
            _errorsBefore += old.Log.Errors - world.Log.Errors;
            _knownBefore += KnownCount(old) - KnownCount(world);
            _stubsBefore.UnionWith(old.Log.StubsUsed.Keys);
        }
        _world = world;
        world.Scripts.FunctionEntered += name =>
        {
            if (!ReferenceEquals(_world, world)) return;
            _recent.Enqueue((world.Tick, name));
            while (_recent.Count > RecentFunctions) _recent.Dequeue();
        };
        Sweep?.Rebind(world);
    }

    /// <summary>
    /// saves-check only (<c>--saves</c>): she accepts a neutral's conversation, as a player would with the use key, so one is live
    /// at a save on a real level. Off for every other run: the harness's runs stay as they were.
    /// </summary>
    public bool AcceptTalks { get; init; }

    /// <summary>How long she waits for a neutral that comes to talk before she goes on without it (ticks).</summary>
    public const int TalkWaitTicks = 600;

    private int _talkWaited;
    private string? _talkPartner;

    /// <summary>
    /// A neutral comes to talk: she waits for it (at most <see cref="TalkWaitTicks"/> per neutral), faces it once it is near and presses the use
    /// key; while the talk runs she waits. Null: no talk to wait for.
    /// </summary>
    private PlayerInput? Talk(LevelWorld world, Fighter her, PlayerInput idle)
    {
        if (world.Neutrals.Talking) return idle;
        if (world.Neutrals.Partner is not { Fighter: { Alive: true } neutral } partner) return null;
        if (partner.Name != _talkPartner) (_talkPartner, _talkWaited) = (partner.Name, 0);
        if (++_talkWaited > TalkWaitTicks) return null;
        var d = neutral.Position - her.Position;
        if (d.LengthSquared() > NeutralTalk.ManualRange * NeutralTalk.ManualRange) return idle;
        float facing = MathF.Atan2(d.X, d.Z);
        if (MathF.Abs(Consoles.Wrap(facing - her.Facing)) > NeutralTalk.ManualAngle / 2) HarnessActions.On(world).Face(her, facing);
        return world.Tick % 4 < 2 ? idle with { Use = true } : idle;
    }

    /// <summary>
    /// The walk mode (scripts/walk-levels-check.sh, <c>--drive=first --walk</c>): she walks to every target the drive picks
    /// with the player's controls along the navigation's routes (<see cref="HarnessWalker"/>) instead of being moved there; a
    /// target she does not walk to is a gap (<see cref="Gaps"/>), and then she is moved there as before so the rest of the
    /// level is still played. She first stands <see cref="StartSettle"/> ticks at her start once she has control and its
    /// check is taken (<see cref="WalkLines"/>), and again in the next level once the win loaded it (its start as entered from
    /// the previous level). Off: the plain drive, as before.
    /// </summary>
    public bool Walk { get; init; }

    /// <summary>Walk mode: the run ends once the level's start is checked (<c>--walk-start</c>: the start check alone, a minute a level).</summary>
    public bool StartOnly { get; set; }

    /// <summary>Every 30 ticks of a walk a <c>walk trace</c> line (where she is, what the walk does): <c>--walk-trace</c>, for looking into a gap.</summary>
    public bool TraceWalks { get; set; }

    /// <summary>The host's camera check at a start (whether the view is clear of walls), or null (no camera: headless tests).</summary>
    public Func<Fighter, string>? CameraProbe { get; set; }

    /// <summary>How far (units, about three metres) her body must go in a direction for the start check's room to move.</summary>
    public const float StartRoom = 30;

    /// <summary>Ticks she stands at a start, once she has control, before its check (she lands, the camera settles).</summary>
    public const int StartSettle = 30;

    /// <summary>How long the next level may take to give her control before its start is checked anyway (ticks).</summary>
    public const int EntryLimit = 20000;

    /// <summary>A walk mode's start (of the level played, or of the next one): her place when she got control and what was found there.</summary>
    private sealed class StartCheck
    {
        public int Settle;
        public bool Done;
        public Vector3 At;
        public string Text = "";
        public float Travel;
        public bool Moved;   // she was moved by the harness (a gap): the travel is measured up to then
    }

    /// <summary>One walk: the target's name and where she walks, when she is there or it is gone, the old move there (for a gap) and what follows.</summary>
    private sealed record WalkPlan(string Name, Vector3 Goal, Func<bool> Arrived, Func<bool> Gone, Action Teleport, Action Then)
    {
        /// <summary>What the gap's line adds about the target (a volume's height span against her body's).</summary>
        public Func<string>? Note { get; init; }
    }

    private StartCheck? _start, _nextEntry;
    private HarnessWalker? _walker;
    private WalkPlan? _plan;
    private NavPlanner? _doorBlind;
    private int _walkGap;
    private bool _wasOnFloor = true;
    private readonly Queue<Vector3> _trail = new();
    private readonly List<WalkGap> _gaps = new();
    private readonly List<string> _walkLines = new();

    /// <summary>Targets walked to, and walked to after a recovery (a step back, a jump, a new route, a straight run).</summary>
    public int Walked { get; private set; }
    public int WalkedRecovered { get; private set; }

    /// <summary>Consoles at which her own turn did not take and the harness turned her (<see cref="ConsoleTurnTicks"/>).</summary>
    public int ConsoleTurns { get; private set; }

    /// <summary>The targets she did not walk to.</summary>
    public IReadOnlyList<WalkGap> Gaps => _gaps;

    /// <summary>
    /// The walk mode's lines: <c>walk start N SET entry=new|win: ok=yes|no …</c> per start, <c>walk gap N SET tick=T kind=K
    /// target=… from=… at=… goal=… detail=…</c> per gap, <c>walk level N SET start=K: walked=W recovered=R gaps=G kinds=… turned=T</c>.
    /// </summary>
    public IReadOnlyList<string> WalkLines
    {
        get
        {
            var lines = new List<string>(_walkLines);
            if (_start is { Done: true } s) lines.Insert(0, StartLine(Level, "new", s));
            if (_nextEntry is { Done: true } e && NextLoaded is { } next && int.TryParse(next, out int n)) lines.Add(StartLine(n, "win", e));
            foreach (var g in _gaps)
                lines.Add($"walk gap {Level} {DataSet} tick={g.Tick} kind={WalkGap.Name(g.Kind)} target={g.Target.Replace(' ', '_')} from={P(g.From)} at={P(g.At)} goal={P(g.Goal)} detail={g.Detail}");
            var kinds = _gaps.GroupBy(g => WalkGap.Name(g.Kind)).OrderBy(k => k.Key, StringComparer.Ordinal).Select(k => $"{k.Key}:{k.Count()}");
            lines.Add($"walk level {Level} {DataSet} start={StartPoint}: walked={Walked} recovered={WalkedRecovered} gaps={_gaps.Count} kinds={string.Join(",", kinds.DefaultIfEmpty("-"))} turned={ConsoleTurns}");
            return lines;
        }
    }

    private string StartLine(int level, string entry, StartCheck s) =>
        $"walk start {level} {DataSet} entry={entry}: {s.Text} travel={(entry == "new" ? s.Travel.ToString("0", CultureInfo.InvariantCulture) + (s.Moved ? " (until moved)" : "") : "-")}";

    private static string P(Vector3 v) => string.Create(CultureInfo.InvariantCulture, $"{v.X:0},{v.Y:0},{v.Z:0}");

    private static bool Near(Fighter her, Vector3 at, float reach) =>
        new Vector2(at.X - her.Position.X, at.Z - her.Position.Z).Length() <= reach && MathF.Abs(at.Y - her.Position.Y) <= 10 && her.Controller.OnFloor;

    /// <summary>She stands <see cref="StartSettle"/> ticks once she has control at a start, then the start is checked.</summary>
    private PlayerInput? Start(LevelWorld world, Fighter her, PlayerInput idle, string entry)
    {
        var check = entry == "new" ? _start ??= new StartCheck() : _nextEntry ??= new StartCheck();
        if (++check.Settle < StartSettle) return idle;
        check.Done = true;
        check.At = her.Position;
        check.Text = Judge(world, her);
        return idle;
    }

    /// <summary>
    /// A start's check: where the level data puts her (the player placement: its position and facing) and where she is now
    /// (after the opening's scripts and cutscenes), on a floor (one within 2 units below the feet, standing), not inside
    /// geometry (her capsule, a little smaller, fits), not in a volume that kills, and the camera's view (the host's probe).
    /// </summary>
    private string Judge(LevelWorld world, Fighter her)
    {
        var placement = world.Data.Placements.FirstOrDefault(p => p.IsPlayer);
        var c = her.Controller;
        bool floor = c.OnFloor && world.Combat.Level.FindFloor(her.Position, 0.5f, 2) is not null;
        bool fits = world.Combat.Level.Fits(her.Position, c.Shape.Inset(WalkCheck.ContactTolerance));
        var deadly = world.System<TriggerVolumes>().VolumesOf(her).Where(v => Functions(v).Any(_deadly.Contains)).Select(v => v.Name).ToList();
        string camera = CameraProbe?.Invoke(her) ?? "camera=-";
        // On the navigation grid (inside a room), or how far the nearest spot on it is that she can run to.
        string grid = !world.Nav.Available ? "-" : world.Nav.Locator.RoomAt(her.Position) >= 0 ? "yes"
            : HarnessWalker.OnGrid(world, her.Position) is { } spot ? $"near {Vector3.Distance(spot, her.Position):0}" : "no";
        bool cameraOk = !camera.Contains("blocked", StringComparison.Ordinal);
        float moved = placement is null ? 0 : Vector3.Distance(placement.Position, her.Position);
        // Room to move: of eight directions, those in which her body goes StartRoom units without a wall and ends over a floor within
        // her safe drop (asked of the collision world; she is not moved).
        int room = 0;
        float safeDrop = c.Settings.Air.SafeFallHeight;
        for (int k = 0; k < 8; k++)
        {
            float a = k * MathF.PI / 4;
            var step = new Vector3(MathF.Sin(a), 0, MathF.Cos(a)) * StartRoom;
            var end = world.Combat.Level.Move(her.Position, step, c.Shape).Position;
            if (Vector2.Distance(new Vector2(end.X, end.Z), new Vector2(her.Position.X + step.X, her.Position.Z + step.Z)) < 1
                && world.Combat.Level.FindFloor(her.Position + step, c.Shape.Bottom, safeDrop) is not null) room++;
        }
        bool ok = floor && fits && deadly.Count == 0 && cameraOk && her.Alive && room > 0;
        float facing = her.Facing * 180 / MathF.PI;
        return string.Create(CultureInfo.InvariantCulture,
            $"ok={(ok ? "yes" : "no")} tick={world.Tick} placement={(placement is null ? "-" : $"{placement.Name}@{P(placement.Position)}/{placement.FacingDegrees:0}")} " +
            $"at={P(her.Position)}/{(facing < 0 ? facing + 360 : facing):0} moved={moved:0} floor={(floor ? "yes" : "no")} fits={(fits ? "yes" : "no")} " +
            $"deadly={(deadly.Count == 0 ? "-" : string.Join(",", deadly))} room={room}/8 grid={grid} {camera}");
    }

    /// <summary>
    /// The next level in walk mode: its cutscenes are skipped until she has control (at most <see cref="EntryLimit"/> ticks),
    /// then its start is checked as for a new game.
    /// </summary>
    private PlayerInput? NextEntry(LevelWorld world)
    {
        if (world.Player is not { } her || world.Tick - _nextStart >= EntryLimit)
        {
            _nextEntry ??= new StartCheck();
            if (!_nextEntry.Done) (_nextEntry.Done, _nextEntry.Text) = (true, $"ok=no no control within {EntryLimit} ticks");
            return null;
        }
        if (world.Cutscene.CanSkip)
        {
            HarnessActions.On(world).Skip();
            int budget = SkipTicks;
            world.RunSkip(() => budget-- > 0);
            return null;
        }
        if (world.Cutscene.InCutscene || !world.InputLock.InputEnabled || world.Modal is not null || world.TakeControl || world.PlayerErrand is not null) return null;
        HarnessActions.On(world).Invincible(her, true);
        return Start(world, her, new PlayerInput(0, 0, 0), "win");
    }

    /// <summary>Starts a walk to a target (a target without a walking route at all may be a gap at once).</summary>
    private void BeginWalk(LevelWorld world, Fighter her, WalkPlan plan)
    {
        if (_doorBlind is null && world.Nav.Available) _doorBlind = new NavPlanner(world.Nav.Graph, world.Nav.Locator, new DoorBlind());
        _plan = plan;
        _trail.Clear();
        _walker = new HarnessWalker(world, her, plan.Goal, plan.Name, plan.Arrived, plan.Gone,
            () => world.System<TriggerVolumes>().VolumesOf(her).FirstOrDefault(v => Functions(v).Any(_deadly.Contains))?.Name, _doorBlind,
            at => Safe(world, at));
        if (_walker.Outcome == WalkOutcome.Gap) EndWalk(world, her);
    }

    /// <summary>One tick of a walk: kills on the way (as when she stands), her input, and the walk's end.</summary>
    private PlayerInput? WalkTick(LevelWorld world, Fighter her, PlayerInput idle)
    {
        _idle = 0;
        if (++_walkGap >= ActionTicks)
        {
            _walkGap = 0;
            if (Victim(world, her) is { } victim) Shoot(world, her, victim);
        }
        _trail.Enqueue(her.Position);
        while (_trail.Count > 15) _trail.Dequeue();
        var walker = _walker!;
        var input = walker.Step(idle with { CameraYaw = idle.CameraYaw });
        Passed(world, her);
        if (_start is { Moved: false } s)
            s.Travel = MathF.Max(s.Travel, new Vector2(her.Position.X - s.At.X, her.Position.Z - s.At.Z).Length());
        if (TraceWalks && _wasOnFloor && !her.Controller.OnFloor)
            _walkLines.Add($"walk trace {world.Data.Number} tick={world.Tick} {walker.Target.Replace(' ', '_')} left the floor at={P(her.Position)} {her.Controller.Animation.ShortName} forward={input.Forward:0.0} jump={input.Jump} walk={input.Walk} {walker.State}");
        _wasOnFloor = her.Controller.OnFloor;
        if (TraceWalks && walker.Ticks % 30 == 1)
            _walkLines.Add($"walk trace {world.Data.Number} tick={world.Tick} {walker.Target.Replace(' ', '_')} at={P(her.Position)} {her.Controller.Animation.ShortName} {walker.State}");
        if (walker.Outcome == WalkOutcome.Walking)
        {
            Activity = $"walk to {walker.Target}";
            return input;
        }
        EndWalk(world, her);
        return idle with { CameraYaw = input.CameraYaw };
    }

    /// <summary>A walk ended: arrived (the target's action follows), gone (nothing to do), or a gap (recorded; she is moved there as before).</summary>
    private void EndWalk(LevelWorld world, Fighter her)
    {
        var walker = _walker!;
        var plan = _plan!;
        (_walker, _plan) = (null, null);
        switch (walker.Outcome)
        {
            case WalkOutcome.Arrived:
                Walked++;
                if (walker.Tried.Count > 0)
                {
                    WalkedRecovered++;
                    _walkLines.Add($"walk recovered {world.Data.Number} {DataSet} tick={world.Tick} target={walker.Target.Replace(' ', '_')} trouble={P(walker.Trouble ?? her.Position)} goal={P(walker.Goal)} tried={string.Join(",", walker.Tried).Replace(' ', '_')}");
                }
                plan.Then();
                break;
            case WalkOutcome.Gap:
                var gap = walker.Gap!.Value;
                _gaps.Add(plan.Note is { } note ? gap with { Detail = gap.Detail + note() } : gap);
                if (TraceWalks) _walkLines.AddRange(Surroundings(world, her));
                if (_start is not null) _start.Moved = true;
                plan.Teleport();
                plan.Then();
                break;
            default:
                walker.Abandon();
                break;
        }
    }

    /// <summary>
    /// For a trace at a gap: the floor heights around her (relative to her feet, 13 by 13 spots 4 units apart, <c>.</c> none within
    /// 60 below and 40 above) and what a ray at knee and chest height meets in 16 directions within 40 units.
    /// </summary>
    private static IEnumerable<string> Surroundings(LevelWorld world, Fighter her)
    {
        var level = world.Combat.Level;
        var at = her.Position;
        yield return $"walk map {world.Data.Number} at={P(at)} floors (rows z-24..z+24 north up, columns x-24..x+24):";
        for (int j = 6; j >= -6; j--)
        {
            var row = new System.Text.StringBuilder("walk map   ");
            for (int i = -6; i <= 6; i++)
            {
                var spot = at + new Vector3(i * 4, 0, j * 4);
                row.Append(level.FindFloor(spot, 40, 60) is { } y ? $"{y - at.Y,4:0}" : "   .");
            }
            yield return row.ToString();
        }
        foreach (float h in new[] { 5f, 14f })
        {
            var rays = new List<string>();
            for (int k = 0; k < 16; k++)
            {
                float a = k * MathF.PI / 8;
                var from = at + new Vector3(0, h, 0);
                var hit = level.Cast(from, from + new Vector3(MathF.Sin(a), 0, MathF.Cos(a)) * 40);
                rays.Add(hit is { } x ? $"{x.Fraction * 40:0}{(x.Texture is { } t ? ":" + t : "")}" : "-");
            }
            yield return $"walk map   rays at {h:0} (from +z clockwise toward +x): {string.Join(" ", rays)}";
        }
    }

    /// <summary>The volumes she walked through on the way set off what they set off, as for a player: she need not go back into them.</summary>
    private void Passed(LevelWorld world, Fighter her)
    {
        foreach (var v in world.System<TriggerVolumes>().VolumesOf(her))
            if (v.Admits(her) && Functions(v).Any() && !Functions(v).Any(_deadly.Contains) && _visited.Add(Key(v)))
            {
                _visits[Key(v)] = (1, ++_progress);
                Volumes++;
            }
    }

    /// <summary>An overlay that lets every door pass: a route through doors that are locked now tells a locked door from no route.</summary>
    private sealed class DoorBlind : INavOverlay
    {
        public bool MayCross(int connection, Fighter? who) => true;

        public bool SoundPasses(int connection, AiSoundType type, out float factor)
        {
            factor = 1;
            return true;
        }

        public CellBlocked? BlockedFor(int room, Fighter? who) => null;
        public int Version => 0;
    }

    /// <summary>How far the report looks for the scripted AIs near her (units).</summary>
    public const float NearbyDistance = 200;

    /// <summary>How many of the functions started last are kept for the report.</summary>
    public const int RecentFunctions = 8;

    /// <summary>What keeps her from playing (the busy test's parts that hold).</summary>
    private string Busy(LevelWorld world, Fighter her)
    {
        var parts = new List<string>();
        if (world.Cutscene.InCutscene) parts.Add("in a cutscene");
        if (!world.InputLock.InputEnabled) parts.Add($"input off since tick {_inputOffSince}, the functions started last before: {_inputOffAfter}");
        if (world.Modal is not null) parts.Add("a modal screen");
        if (world.Consoles.Using(her)) parts.Add("using a console");
        if (world.TakeControl) parts.Add("the scripts drive her");
        if (world.PlayerErrand is not null) parts.Add("on a scripted walk");
        return string.Join(", ", parts);
    }

    /// <summary>The shot went through a boss shield (R-BossShield) and more of them will bring it down (an unkillable one to 1 health), as for a player.</summary>
    private static bool WornDown(Fighter f) => f.BossShieldUp && !f.Invincible && !f.WeaponImmune && !(f.Unkillable && f.Health <= 1);

    /// <summary>One action, if there is one to take: a kill, a console, a volume (true: it was taken).</summary>
    private bool Act(LevelWorld world, Fighter her)
    {
        if (Victim(world, her) is { } victim)
        {
            if (Sweep?.Begin(world, her, victim.Fighter, at => Safe(world, at)) == true)
            {
                Activity = $"stop at {victim.Name}";
                Acted();
                return true;
            }
            Shoot(world, her, victim);
            Acted();
            return true;
        }
        if (Walk)
        {
            // Walk mode: a target with a walking route first, of any kind (a console behind a door still locked waits while a
            // volume on the way can be walked to: what a player does, and what unlocks the door).
            _walkableOnly = true;
            bool walkable = Targets(world, her);
            _walkableOnly = false;
            if (walkable) return true;
            // None: the nearest target of any kind in a straight line (her way there will be a gap, so the move is short).
            (_peek, _peeked) = (true, (float.PositiveInfinity, -1));
            Targets(world, her);
            (_peek, _onlyKind) = (false, _peeked.Kind);
            bool taken = _onlyKind >= 0 && Targets(world, her);
            _onlyKind = -1;
            return taken;
        }
        return Targets(world, her);
    }

    // Walk mode's first pass: only targets with a walking route are picked. Its second: the kinds are only looked at (_peek: the
    // nearest of each, in a straight line, into _peeked), then only the nearest's kind is picked (_onlyKind). _kind: the kind
    // Targets looks at now (0 the LSI, 1 a console, 2 a volume).
    private bool _walkableOnly, _peek;
    private int _kind, _onlyKind = -1;
    private (float Distance, int Kind) _peeked;

    /// <summary>The LSI, a console or a volume, if there is one to go to (true: she goes).</summary>
    private bool Targets(LevelWorld world, Fighter her)
    {
        var hands = HarnessActions.On(world);
        _kind = 0;
        if (Pick(world, her, world.Combat.Items.Where(i => i is { Gone: false, PowerUp: PowerUpKind.Lsi } && !_triedItems.Contains(i.Id)),
                i => i.Position, i => $"item {i}") is { } item)
        {
            // The LSI (the one item the story asks for): she stands on it and presses the pickup key.
            _triedItems.Add(item.Id);
            Activity = $"pick up {item}";
            int id = item.Id;
            void Teleport()
            {
                hands.Teleport(her, item.Position + Vector3.UnitY);
                hands.Moved(her);
            }
            void Then() => (_pending, _item, _pendingTicks) = (Pending.Item, id, 0);
            if (Walk)
                BeginWalk(world, her, new WalkPlan($"item {item}", item.Position, () => Near(her, item.Position, Pickups.Radius / 2), () => item.Gone, Teleport, Then));
            else
            {
                Teleport();
                Then();
            }
            Acted();
            return true;
        }
        var consoles = world.Consoles.All;
        _kind = 1;
        if (PickIndex(world, her, Enumerable.Range(0, consoles.Count).Where(i => consoles[i] is { Ready: true, IsAlarm: false } c && _consoleTries.GetValueOrDefault(i) < ConsoleTries && !Deferred(c)),
                i => consoles[i].Console.Marker, i => $"console {consoles[i].Id}")
            is { } index)
        {
            var console = consoles[index];
            _consoleTries[index] = _consoleTries.GetValueOrDefault(index) + 1;
            Activity = $"console {console.Id}";
            float facing = console.Console.MarkerFacing;
            var stand = console.Console.Marker - new Vector3(MathF.Sin(facing), 0, MathF.Cos(facing)) * Playthrough.ConsoleDistance;
            // The walk goes to the floor under that spot (the marker is at hand height).
            var standFloor = world.Combat.Level.FindFloor(stand, 2, 40) is { } y ? stand with { Y = y } : stand;
            void Teleport()
            {
                hands.Teleport(her, stand);
                hands.Face(her, facing);
                hands.Moved(her);
            }
            void Then() => (_pending, _console, _pendingTicks, _consoleTurn) = (Pending.Console, index, 0, 0);
            if (Walk)
                BeginWalk(world, her, new WalkPlan($"console {console.Id}", standFloor,
                    () => Near(her, standFloor, 3) || world.Consoles.Usable(her) == console, () => console.Used || !console.Ready, Teleport, Then));
            else
            {
                Teleport();
                Then();
            }
            Acted();
            return true;
        }
        var volumes = world.System<TriggerVolumes>();
        // New volumes first; else, once nothing happened for RevisitAfter ticks, one she set off before progress was made
        // since (a check that may pass now), at most MaxVisits times.
        var fresh = volumes.All.Where(v => Enterable(world, volumes, v, her) && !Deferred(v)).ToList();
        var again = fresh.Count > 0 || _idle < RevisitAfter ? fresh : volumes.All.Where(v => Revisitable(world, volumes, v, her)).ToList();
        _kind = 2;
        if (Pick(world, her, again, Floor, v => $"volume {v.Name}") is { } volume)
        {
            var visits = _visits.GetValueOrDefault(Key(volume));
            if (visits.Count == 0) _progress++;
            _visits[Key(volume)] = (visits.Count + 1, _progress);
            if (Landing(world, volume) is not { } landing)
            {
                // Every spot of its floor drops her into a pit (or into nothing): a player would not go there this way.
                _visited.Add(Key(volume));
                _unlandable.Add(volume.Name);
                return true;
            }
            _visited.Add(Key(volume));
            Activity = $"volume {volume.Name}";
            (_before, _leaving) = (her.Position, false);
            int at = IndexOf(volumes.All, volume);
            void Teleport()
            {
                hands.Teleport(her, landing);
                hands.Moved(her);
            }
            void Then() => (_pending, _volume, _pendingTicks) = (Pending.Volume, at, 0);
            if (Walk)
                BeginWalk(world, her, new WalkPlan($"volume {volume.Name}", landing, () => volumes.VolumesOf(her).Contains(volume), () => !volume.Enabled,
                    Teleport, () =>
                    {
                        if (_trail.Count > 0) _before = _trail.Peek();   // where she was just before she walked in (an exit function walks back there)
                        Then();
                    })
                {
                    Note = () =>
                    {
                        var ys = new[] { 0f, 1f }.SelectMany(x => new[] { 0f, 1f }.SelectMany(y => new[] { 0f, 1f }.Select(z => Vector3.Transform(new Vector3(x, y, z), volume.BoxToWorld).Y))).ToList();
                        return string.Create(CultureInfo.InvariantCulture,
                            $"; the volume spans y {ys.Min():0}..{ys.Max():0}, her body {her.Position.Y + her.Controller.Shape.Bottom:0}..{her.Position.Y + her.Controller.Shape.Top:0}");
                    },
                });
            else
            {
                Teleport();
                Then();
            }
            Acted();
            return true;
        }
        return false;
    }

    /// <summary>She shoots <paramref name="victim"/> from where she stands (moving her next to it got her knocked off roofs into deadly falls).</summary>
    private void Shoot(LevelWorld world, Fighter her, ScriptCharacter victim)
    {
        var to = victim.Fighter.Position - her.Position;
        bool shielded = victim.Fighter.Inventory.Shields > 0;
        HarnessActions.On(world).Shot(victim.Fighter, victim.Fighter.Health + 1, to.LengthSquared() > 1e-6f ? Vector3.Normalize(to) : Vector3.UnitZ);
        Activity = $"kill {victim.Name}";
        if (victim.Fighter.Alive && (shielded || WornDown(victim.Fighter))) _progress++;   // a shield: she keeps shooting
        else if (victim.Fighter.Alive)
        {
            // Unkillable (left at 1 health, its defeated function ran), invincible or weapon-immune: she leaves it be.
            _spent.Add(victim.Fighter.Id);
            if (victim.Fighter.Invincible || victim.Fighter.WeaponImmune) _unhurt.Add(victim.Name);
        }
        else
        {
            Kills++;
            _progress++;
        }
    }

    /// <summary>A sweep leaves what ends the level for last (after <see cref="RevisitAfter"/> ticks with nothing else to do): every other fight first.</summary>
    private bool Deferred(TriggerVolumeState v) => Sweep is not null && _waiting < RevisitAfter && Functions(v).Any(_winsDirect.Contains);

    private bool Deferred(ConsoleState c) => Sweep is not null && _waiting < RevisitAfter
                                             && c.Console.Object.Events.Any(e => e.Type == ObjectEventType.Script && e.Function is { } f && _winsDirect.Contains(f));

    private void Acted()
    {
        _idle = _waiting = 0;
        _gap = ActionTicks;
    }

    /// <summary>A console use or a volume entry under way: the use key, then a wait for its effect.</summary>
    private PlayerInput? Continue(LevelWorld world, Fighter her, PlayerInput idle)
    {
        _pendingTicks++;
        switch (_pending)
        {
            case Pending.Item:
                var item = world.Combat.Items.FirstOrDefault(i => i.Id == _item);
                if (item is not { Gone: false })
                {
                    if (her.Inventory.Lsi) _progress++;
                    _pending = Pending.None;
                    return idle;
                }
                if (_pendingTicks > ConsoleTicks)
                {
                    _details.Add($"item {item} could not be picked up from where it lies");
                    _pending = Pending.None;
                    return idle;
                }
                return her.Controller.OnFloor && _pendingTicks % 4 < 2 ? idle with { Swap = true } : idle;
            case Pending.Console:
                var console = world.Consoles.All[_console];
                if (console.Used)
                {
                    ConsolesUsed++;
                    _progress++;
                    _pending = Pending.None;
                    return idle;
                }
                if (Walk ? _pendingTicks > 2 * ConsoleTicks && !world.Consoles.Using(her) : _pendingTicks > ConsoleTicks)
                {
                    if (_consoleTries[_console] >= ConsoleTries) _details.Add($"console {console.Id} could not be used from in front of it");
                    if (Walk && TraceWalks)
                    {
                        var m = console.Console.Marker;
                        float f = console.Console.MarkerFacing;
                        var d = her.Position - m;
                        _walkLines.Add(string.Create(CultureInfo.InvariantCulture,
                            $"walk console {world.Data.Number} tick={world.Tick} console {console.Id} not used: at={P(her.Position)} marker={P(m)} behind={-(d.X * MathF.Sin(f) + d.Z * MathF.Cos(f)):0.0} side={d.X * MathF.Cos(f) - d.Z * MathF.Sin(f):0.0} dy={d.Y:0.0} facing off={Consoles.Wrap(her.Facing - f) * 180 / MathF.PI:0} {her.Controller.Animation.Type} floor={her.Controller.OnFloor} ready={console.Ready}"));
                    }
                    _pending = Pending.None;
                    return idle;
                }
                if (Walk && !world.Consoles.Using(her) && world.Consoles.Usable(her) != console)
                {
                    // Not in reach yet (she walked to the spot in front of it): she walks to the spot ConsoleApproach units behind its
                    // marker on its line, then turns the way it faces (the camera, as the mouse turns her); a turn that does not
                    // take within ConsoleTurnTicks is done by the harness (as the plain drive faces her), so the console is still used.
                    var m = console.Console.Marker;
                    float f = console.Console.MarkerFacing;
                    var ahead = new Vector2(MathF.Sin(f), MathF.Cos(f));
                    var spot = new Vector2(m.X, m.Z) - ahead * ConsoleApproach;
                    var to = spot - new Vector2(her.Position.X, her.Position.Z);
                    if (to.Length() > 1.5f && _consoleTurn == 0)
                        return idle with { Forward = 1, Walk = true, CameraYaw = HarnessWalker.YawOf(to) };
                    if (++_consoleTurn == ConsoleTurnTicks)
                    {
                        HarnessActions.On(world).Face(her, f);
                        ConsoleTurns++;
                    }
                    return idle with { CameraYaw = HarnessWalker.YawOf(ahead), FaceCamera = true, MouseTurn = true };
                }
                return her.Controller.OnFloor && !world.Consoles.Using(her) && _pendingTicks % 4 < 2 ? idle with { Use = true } : idle;
            default:
                var volumes = world.System<TriggerVolumes>();
                var volume = volumes.All[_volume];
                bool inside = volumes.VolumesOf(her).Contains(volume);
                if (_leaving)
                {
                    // An exit function: done once she is out (or after a while).
                    if (!inside || _pendingTicks > TryTicks) _pending = Pending.None;
                    return idle;
                }
                if (inside || !volume.Enabled)
                {
                    Volumes++;
                    if (inside && ExitFunctions(volume).Any())
                    {
                        _leaving = true;
                        _pendingTicks = 0;
                        var hands = HarnessActions.On(world);
                        var back = _before;
                        void Teleport()
                        {
                            hands.Teleport(her, back);
                            hands.Moved(her);
                        }
                        if (Walk)
                        {
                            // She walks out to where she came from (its exit function fires as she leaves).
                            _pending = Pending.None;
                            BeginWalk(world, her, new WalkPlan($"out of volume {volume.Name}", back, () => !volumes.VolumesOf(her).Contains(volume), () => false,
                                Teleport, () => (_pending, _pendingTicks) = (Pending.Volume, 0)));
                        }
                        else Teleport();
                        return idle;
                    }
                    _pending = Pending.None;
                    return idle;
                }
                if (_pendingTicks > TryTicks)
                {
                    _unenterable.Add(volume.Name);
                    _pending = Pending.None;
                }
                return idle;
        }
    }

    /// <summary>The character she kills next: hostile (or fighting her), alive, settled, not spent, its death not a loss.</summary>
    private ScriptCharacter? Victim(LevelWorld world, Fighter her)
    {
        var candidates = world.Characters.All.Where(c =>
        {
            var f = c.Fighter;
            if (c.Index == 0 || !f.Alive || f == her || _spent.Contains(f.Id) || (f.Invincible || f.WeaponImmune) && _unhurt.Contains(c.Name)) return false;
            if (!_firstSeen.TryGetValue(f.Id, out int seen) || world.Tick - seen < SettleTicks) return false;
            bool hostile = Teams.Hostile(f.Team, her.Team) || Teams.Hostile(her.Team, f.Team)
                           || c.Brain is ScriptedBrain b && (b.Melee.Target == her || b.ForcedTarget == her);
            if (!hostile) return false;
            var scripts = world.ScriptsOf(f);
            if (_loses.Contains(scripts.Die))
            {
                _avoided.Add($"character {c.Name} (its death runs {scripts.Die}, which leads to lose)");
                return false;
            }
            return true;
        });
        return candidates.OrderBy(c => Vector3.DistanceSquared(c.Fighter.Position, her.Position)).ThenBy(c => c.Index).FirstOrDefault();
    }

    /// <summary>
    /// A volume she may set off: enabled, admits her, with an entry or inside function (its own or its parent's) that is
    /// not disabled, does not lead to lose, and that she has not set off from it before; she is not inside it now.
    /// </summary>
    private bool Enterable(LevelWorld world, TriggerVolumes volumes, TriggerVolumeState v, Fighter her)
    {
        if (!v.Enabled || !v.Admits(her) || _visited.Contains(Key(v)) || volumes.VolumesOf(her).Contains(v)) return false;
        var functions = Functions(v).ToList();
        if (functions.Count == 0) return false;
        if (functions.FirstOrDefault(_deadly.Contains) is { } losing)
        {
            _avoided.Add($"volume {v.Name} (its {losing} loses the level or kills her)");
            return false;
        }
        return true;
    }

    /// <summary>How many times she sets off one volume (with the same functions) at most.</summary>
    public const int MaxVisits = 3;

    /// <summary>How long nothing must have happened before she goes back to a volume she set off before (ticks).</summary>
    public const int RevisitAfter = 600;

    /// <summary>A volume she set off before, that she may set off again: progress was made since, it is not used up.</summary>
    private bool Revisitable(LevelWorld world, TriggerVolumes volumes, TriggerVolumeState v, Fighter her)
    {
        if (!_visits.TryGetValue(Key(v), out var visits) || visits.Count >= MaxVisits || visits.Progress >= _progress) return false;
        if (_unlandable.Contains(v.Name) || !v.Enabled || !v.Admits(her) || volumes.VolumesOf(her).Contains(v)) return false;
        return Functions(v).Any() && !Functions(v).Any(_deadly.Contains);
    }

    /// <summary>The volume's entry, inside and exit functions that would fire, its parent's too.</summary>
    private static IEnumerable<string> Functions(TriggerVolumeState v) => EntryFunctions(v).Concat(ExitFunctions(v));

    private static IEnumerable<string> EntryFunctions(TriggerVolumeState v)
    {
        foreach (var w in v.Parent is { } p ? new[] { v, p } : new[] { v })
        {
            if (w.Entry.Length > 0 && (w.Flags & TriggerVolumeFlags.EntryDisabled) == 0) yield return w.Entry;
            if (w.Inside.Length > 0 && (w.Flags & TriggerVolumeFlags.InsideDisabled) == 0) yield return w.Inside;
        }
    }

    private static IEnumerable<string> ExitFunctions(TriggerVolumeState v)
    {
        foreach (var w in v.Parent is { } p ? new[] { v, p } : new[] { v })
            if (w.Exit.Length > 0 && (w.Flags & TriggerVolumeFlags.ExitDisabled) == 0) yield return w.Exit;
    }

    private static string Key(TriggerVolumeState v) =>
        $"{v.Id}|{v.Entry}|{v.Inside}|{v.Exit}|{v.Parent?.Entry}|{v.Parent?.Inside}|{v.Parent?.Exit}";

    /// <summary>The middle of the volume's floor, a unit up (she lands on what is below).</summary>
    private static Vector3 Floor(TriggerVolumeState v) => Vector3.Transform(new Vector3(0.5f, 0, 0.5f), v.BoxToWorld) + Vector3.UnitY;

    /// <summary>The nearest target: among the nearest few in a straight line, the first with a walking route, else the nearest.</summary>
    private T? Pick<T>(LevelWorld world, Fighter her, IEnumerable<T> targets, Func<T, Vector3> at, Func<T, string> name) where T : class
    {
        var list = targets.ToList();
        return PickIndex(world, her, Enumerable.Range(0, list.Count), i => at(list[i]), i => name(list[i])) is { } i ? list[i] : null;
    }

    /// <summary>As <see cref="Pick{T}"/>, over indices (in the order the targets were: that order breaks ties).</summary>
    private int? PickIndex(LevelWorld world, Fighter her, IEnumerable<int> targets, Func<int, Vector3> at, Func<int, string> name)
    {
        if (_onlyKind >= 0 && _kind != _onlyKind) return null;
        var near = targets.Select((t, i) => (t, i, d: Vector3.DistanceSquared(at(t), her.Position)))
            .OrderBy(x => x.d).ThenBy(x => x.i).Take(RouteCandidates).ToList();
        if (near.Count == 0) return null;
        if (_peek)
        {
            if (near[0].d < _peeked.Distance) _peeked = (near[0].d, _kind);
            return null;
        }
        // Walk mode: off the grid, routes are asked from the spot on it she would run to first.
        var from = Walk ? HarnessWalker.OnGrid(world, her.Position) ?? her.Position : her.Position;
        var routed = near.Select(x => (x.t, route: world.Nav.PathDistance(from, at(x.t), RouteLimit, her)))
            .Where(x => x.route is not null).OrderBy(x => x.route).Select(x => (int?)x.t).FirstOrDefault();
        if (routed is { } chosen) return chosen;
        if (_walkableOnly) return null;
        _noRoute.Add(name(near[0].t));
        return near[0].t;
    }

    private static int IndexOf<T>(IReadOnlyList<T> list, T item) where T : class
    {
        for (int i = 0; i < list.Count; i++)
            if (ReferenceEquals(list[i], item)) return i;
        throw new InvalidOperationException("not in the list");
    }

    /// <summary>
    /// Where she lands in a volume: on the highest floor below its top inside it, at the spot nearest its middle of a grid
    /// over it (about <see cref="LandingStep"/> units apart, at most <see cref="LandingSpots"/> spots a side) where her drop
    /// onto that floor crosses no volume she must not set off (a walkway over a vat, not the vat); null when no spot is.
    /// </summary>
    private Vector3? Landing(LevelWorld world, TriggerVolumeState v)
    {
        var size = v.Object.Size;
        int nx = Math.Clamp((int)MathF.Ceiling(size.X / LandingStep), 1, LandingSpots);
        int nz = Math.Clamp((int)MathF.Ceiling(size.Z / LandingStep), 1, LandingSpots);
        var spots = new List<(float X, float Z)>();
        for (int i = 0; i < nx; i++)
            for (int j = 0; j < nz; j++)
                spots.Add(((i + 0.5f) / nx, (j + 0.5f) / nz));
        foreach (var (x, z) in spots.OrderBy(p => (p.X - 0.5f) * (p.X - 0.5f) * size.X * size.X + (p.Z - 0.5f) * (p.Z - 0.5f) * size.Z * size.Z))
        {
            var top = Vector3.Transform(new Vector3(x, 1, z), v.BoxToWorld);
            var bottom = Vector3.Transform(new Vector3(x, 0, z), v.BoxToWorld);
            if (world.Combat.Level.FindFloor(top, 0, top.Y - bottom.Y + 2) is not { } floor) continue;
            var at = new Vector3(top.X, floor + 1, top.Z);
            if (Safe(world, at)) return at;
        }
        return null;
    }

    /// <summary>The landing grid's spacing (units) and its most spots a side.</summary>
    public const float LandingStep = 8;
    public const int LandingSpots = 16;

    /// <summary>How far below a spot a drop is checked for volumes she must not set off.</summary>
    public const float DropCheck = 400;

    /// <summary>Her height for the drop test (feet to the top of her body, as a volume tests her).</summary>
    private const float BodyHeight = 20;

    /// <summary>
    /// Whether from the spot she drops onto a floor (within <see cref="DropCheck"/> units) and her body on the way down
    /// crosses no enabled volume whose functions she must not set off.
    /// </summary>
    private bool Safe(LevelWorld world, Vector3 at)
    {
        if (world.Combat.Level.FindFloor(at, 2, DropCheck) is not { } floor) return false;
        var bottom = new Vector3(at.X, floor, at.Z);
        return !world.System<TriggerVolumes>().All.Any(v => v.Enabled && Functions(v).Any(_deadly.Contains)
                                                           && v.Crosses(at + new Vector3(0, BodyHeight, 0), bottom));
    }

    /// <summary>The level's counts at its end or stall.</summary>
    private void Finish(LevelWorld world)
    {
        Ticks = world.Tick - _startTick;
        KnownErrors = _knownBefore + KnownCount(world);
        Errors = _errorsBefore + world.Log.Errors - KnownErrors;
        Stubs = _stubsBefore.Union(world.Log.StubsUsed.Keys).Order(StringComparer.Ordinal).ToList();
        Hash = world.StateHash();
    }

    private static int KnownCount(LevelWorld world) =>
        world.Log.Diagnostics.Count(d => d.Severity == BslSeverity.Error && ScriptCheck.KnownDataErrors.Any(d.Message.Contains));

    /// <summary>The run stalls: the counts, then what the scripts wait for (<see cref="Stall"/>, <see cref="Details"/>).</summary>
    private PlayerInput? Stop(LevelWorld world, string? why)
    {
        Finish(world);
        _phase = Phase.Done;
        var report = Report(world);
        Stall = why is null ? report : $"{why}; {report}";
        Activity = "stalled";
        return null;
    }

    /// <summary>
    /// What the scripts wait for, most telling first: a script error in a function of the end chain (it ended that
    /// task); the kept tasks in the end chain (stalled in a command, sleeping in a loop), else every kept task; then the
    /// end chain's ways in that did not fire, each with what would enable or spawn it and what sets that off. The details
    /// list every task, every way in, the errors, the stubs the waiting functions call, and the targets she gave up on.
    /// </summary>
    private string Report(LevelWorld world)
    {
        var graph = _graph!;
        var tasks = world.Scripts.Tasks.Where(t => t.Alive).ToList();
        var inChain = tasks.Where(t => t.CallStack.Any(_wins.Contains)).ToList();
        foreach (var t in tasks)
        {
            var called = t.CallStack.SelectMany(graph.CommandsOf).Where(c => world.Commands.Find(c)?.Kind == CommandKind.Stub)
                .Distinct().Order(StringComparer.Ordinal).ToList();
            _details.Add($"task {string.Join(">", t.CallStack)} ({t.Origin}) {Waits(world, t)}{(_wins.Overlaps(t.CallStack) ? " [end chain]" : "")}" +
                         (called.Count > 0 ? $"; stubs in its functions: {string.Join(",", called)}" : ""));
        }
        var errors = world.Log.Diagnostics.Where(d => d.Severity == BslSeverity.Error)
            .Select(d => (Chain: d.Function is { } f && _wins.Contains(f), Text: $"error in {d.Function ?? "?"} at {Short(d.Pos)}: {d.Message}"))
            .Distinct().ToList();
        foreach (var e in errors) _details.Add(e.Text + (e.Chain ? " [end chain: it ended the task]" : ""));
        var ways = WaysIn(world, graph);
        foreach (var way in ways) _details.Add($"end chain way in: {way.Text}");
        foreach (var a in _avoided) _details.Add($"avoided {a}");
        foreach (var u in _unenterable) _details.Add($"volume {u}: moved onto its floor, it did not fire");
        foreach (var u in _unlandable) _details.Add($"volume {u}: no safe spot to land in it (every drop ends in a deadly volume or nowhere)");
        foreach (var n in _noRoute) _details.Add($"no walking route to {n} (moved there anyway)");
        foreach (var u in _unhurt) _details.Add($"character {u} is invincible: left alive");
        if (world.Player is { } her)
            foreach (var c in world.Characters.All.Where(c => c.Index != 0 && c.Fighter.Alive && c.Brain is ScriptedBrain
                                                               && Vector3.Distance(c.Fighter.Position, her.Position) < NearbyDistance)
                         .OrderBy(c => Vector3.Distance(c.Fighter.Position, her.Position)).Take(5))
                _details.Add($"near her: {c.Name} ({Describe(world, c)})");
        if (_inputOffSince >= 0)
            foreach (var c in world.Characters.All.Where(c => c.Index != 0 && _firstSeen.TryGetValue(c.Fighter.Id, out int t) && t >= _inputOffSince - 60))
                _details.Add($"created around when her input went off: {c.Name} ({Describe(world, c)})");
        foreach (var stub in world.Log.StubsUsed.Keys.Order(StringComparer.Ordinal)) _details.Add($"stub called: {stub}");
        var parts = new List<string>();
        foreach (var e in errors.Where(e => e.Chain).Take(2)) parts.Add(e.Text);
        var shown = (inChain.Count > 0 ? inChain : tasks).Take(3).Select(t => $"{t.CallStack[^1]} {Waits(world, t)}").ToList();
        parts.Add(shown.Count > 0 ? "waiting: " + string.Join("; ", shown) : "no script task waits");
        var open = ways.Where(w => w.Open).Take(3).Select(w => w.Text).ToList();
        if (open.Count > 0) parts.Add("end chain: " + string.Join("; ", open));
        else if (ways.Count == 0) parts.Add("end chain: no way in found");
        return string.Join(" | ", parts);
    }

    /// <summary>
    /// What a kept task waits in: the stalled command (with the state of the character it names, if any), or the sleep's
    /// place (a polling loop).
    /// </summary>
    private string Waits(LevelWorld world, ScriptTask t) => t.State switch
    {
        ScriptTaskState.Stalled => $"waits in {t.StalledOn} at {Short(t.Pos)}{CharacterNamed(world, t.StalledOn)}",
        ScriptTaskState.Sleeping or ScriptTaskState.Delayed => $"sleeps at {Short(t.Pos)}",
        _ => $"{t.State.ToString().ToLowerInvariant()} at {Short(t.Pos)}",
    };

    /// <summary>
    /// <c> (NAME: alive, team T, …)</c> for the character a stalled command names (its first argument), or nothing when
    /// it names none.
    /// </summary>
    private string CharacterNamed(LevelWorld world, string? stalledOn)
    {
        if (stalledOn?.Split(' ') is not [_, var name, ..] || name is "0" or "char_0") return "";
        var c = world.Characters.Find(BslValue.Of(name), includeDead: true);
        bool placed = world.Data.Placements.Any(p => p.Name == name);
        if (c is null)
            return _seenNames.Contains(name) ? $" ({name}: gone)"
                : placed ? $" ({name}: not in the world" + Hint("spawned", _graph!.Using("ai2_spawn", name), world, _graph!) + ")"
                : "";
        return $" ({name}: {Describe(world, c)})";
    }

    /// <summary>A character's state for the report: alive or dead, team, flags, what its AI does.</summary>
    private static string Describe(LevelWorld world, ScriptCharacter c)
    {
        var f = c.Fighter;
        if (!f.Alive) return "dead";
        var parts = new List<string> { $"alive, team {Teams.Name(f.Team)}" };
        if (f.Invincible) parts.Add("invincible");
        if (f.Unkillable) parts.Add("unkillable");
        if (c.Brain is ScriptedBrain b)
            parts.Add(b.State.ToString().ToLowerInvariant() + (b.Current is { } path ? $", {path.Activity}" : ""));
        if (world.Player is { } her) parts.Add($"{Vector3.Distance(f.Position, her.Position):0} units from her");
        return string.Join(", ", parts);
    }

    private static string Short(SourcePos pos) => $"{Path.GetFileName(pos.File)}:{pos.Line}";

    /// <summary>
    /// The end chain's ways in (functions that lead to <c>win</c>, also through names handed on): trigger volumes, the
    /// characters whose death or defeat runs one, consoles, the countdown; each with its state now (open: it has not
    /// fired and could), and for a disabled volume or an absent character the functions that would enable or spawn it.
    /// </summary>
    private List<(string Text, bool Open)> WaysIn(LevelWorld world, ScriptGraph graph)
    {
        var ways = new List<(string, bool)>();
        var volumes = world.System<TriggerVolumes>();
        foreach (var v in volumes.All)
        {
            var fns = new[] { v.Entry, v.Inside, v.Exit }.Where(f => f.Length > 0 && _wins.Contains(f)).Distinct().ToList();
            if (fns.Count == 0) continue;
            string state = VolumeState(world, v);
            if (!v.Enabled) state += Hint("enabled", graph.Using("trigvolume_enable", v.Name), world, graph);
            ways.Add(($"volume {v.Name} ({string.Join(",", fns)}) {state}", !state.StartsWith("fired", StringComparison.Ordinal)));
        }
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (name, scripts) in world.Data.Placements.Select(p => (p.Name, p.Scripts))
                     .Concat(world.Data.Characters.LegacySetups.OrderBy(kv => kv.Key).Select(kv => (kv.Key.ToString(CultureInfo.InvariantCulture), kv.Value.Scripts))))
        {
            var fns = new[] { scripts.Die, scripts.Defeated }.Where(f => f.Length > 0 && _wins.Contains(f)).Distinct().ToList();
            if (fns.Count == 0 || !seen.Add(name)) continue;
            var c = world.Characters.Find(BslValue.Of(name), includeDead: true);
            string state = c is null && _seenNames.Contains(name) ? "gone (dead and removed)"
                : c is null
                ? "not in the world" + Hint("spawned", graph.Using("ai2_spawn", name).Union(graph.Using("chr_create", name)), world, graph)
                : !c.Fighter.Alive ? "dead"
                : c.Fighter.Invincible ? "alive, invincible" : c.Fighter.Unkillable ? "alive, unkillable" : "alive";
            ways.Add(($"character {name} ({string.Join(",", fns)}) {state}", state is not ("dead" or "gone (dead and removed)")));
        }
        foreach (var c in world.Consoles.All)
        {
            var fns = c.Console.Object.Events.Where(e => e.Type == ObjectEventType.Script && e.Function is { } f && _wins.Contains(f))
                .Select(e => e.Function!).Distinct().ToList();
            if (fns.Count == 0) continue;
            ways.Add(($"console {c.Id} ({string.Join(",", fns)}) {(c.Used ? "fired" : c.Active ? "active, not used" : "inactive")}", !c.Used));
        }
        if (world.Flow.TimerFunction is { Length: > 0 } timer && _wins.Contains(timer))
            ways.Add(($"countdown ({timer}) {(world.Flow.TimerTicksLeft is null ? "not running" : "running")}", world.Flow.TimerTicksLeft is not null));
        return ways;
    }

    /// <summary>
    /// A volume's state for the report: <c>disabled</c>, <c>fired</c> (she set it off, or its functions are used up),
    /// <c>not for her team</c> (with the mask), <c>avoided</c> (it would kill her), <c>no safe landing</c>, <c>moved
    /// onto its floor, it did not fire</c>, or <c>enabled, not entered</c>.
    /// </summary>
    private string VolumeState(LevelWorld world, TriggerVolumeState v)
    {
        if (!v.Enabled) return "disabled";
        if (_visited.Contains(Key(v)) && !_unenterable.Contains(v.Name) && !_unlandable.Contains(v.Name)) return "fired";
        if (!Functions(v).Any()) return "fired (its functions are used up)";
        if (world.Player is { } her && !v.Admits(her))
            return $"enabled, not for her team (team mask {(v.Parent ?? v).Object.TeamMask & 0xFF:x2}" +
                   (v.Parent is { } parent ? $" of its parent {parent.Name}" : "") +
                   $", her team {her.Team}, her placement's {(int?)world.Data.Placements.FirstOrDefault(p => p.IsPlayer)?.Team})";
        if (Functions(v).Any(_deadly.Contains)) return "avoided (it would lose the level or kill her)";
        if (_unlandable.Contains(v.Name)) return "enabled, no safe spot to land in it";
        if (_unenterable.Contains(v.Name)) return "enabled, moved onto its floor, it did not fire";
        return "enabled, not entered";
    }

    /// <summary>
    /// <c>; enabled by f, g (set off by volume v, …)</c>: the functions that would do it and the ways in that run them
    /// (volumes, characters' deaths, consoles, main); <c>; nothing enables it</c> when no function does.
    /// </summary>
    private string Hint(string verb, IEnumerable<string> functions, LevelWorld world, ScriptGraph graph)
    {
        var list = functions.Distinct().Order(StringComparer.Ordinal).ToList();
        if (list.Count == 0) return $"; nothing {verb} it";
        var callers = new HashSet<string>(list.SelectMany(graph.Callers), StringComparer.Ordinal);
        var by = new List<string>();
        foreach (var v in world.System<TriggerVolumes>().All)
            if (new[] { v.Entry, v.Inside, v.Exit }.Any(callers.Contains)) by.Add($"volume {v.Name}: {VolumeState(world, v)}");
        foreach (var p in world.Data.Placements)
            if (callers.Contains(p.Scripts.Die) || callers.Contains(p.Scripts.Defeated)) by.Add($"death of {p.Name}");
        foreach (var c in world.Consoles.All)
            if (c.Console.Object.Events.Any(e => e.Type == ObjectEventType.Script && e.Function is { } f && callers.Contains(f)))
                by.Add($"console {c.Id}{(c.Active ? "" : " (inactive)")}");
        if (callers.Contains("main")) by.Add("main");
        return $"; {verb} by {string.Join(",", list.Take(3))}" + (by.Count > 0 ? $" (set off by {string.Join(", ", by.Distinct().Take(4))})" : "");
    }

    /// <summary>
    /// A continue for save point <paramref name="point"/> when none is stored (a harness run from a later save point):
    /// where she stands when the scripts save it, the middle of the floor of the first trigger volume whose entry or inside
    /// function leads to that <c>save_game</c>; nothing else is restored (her health stays, she carries nothing). Null
    /// when no volume leads there.
    /// </summary>
    public static Checkpoint? SaveContinue(LevelData data, int point)
    {
        if (data.Scripts is not { } scripts) return null;
        var graph = ScriptGraph.Of(scripts.Files);
        var savers = new HashSet<string>(graph.SaveCalls.Where(s => s.Point == point).SelectMany(s => graph.Callers(s.Function)),
            StringComparer.Ordinal);
        foreach (var obj in data.Objects.Records.TriggerVolumes)
        {
            if (!savers.Contains(obj.Entry) && !savers.Contains(obj.Inside)) continue;
            var v = new TriggerVolumeState(obj);
            return new Checkpoint(data.Number, point, Floor(v), 0, 0, 0, 0, 0, 0, 0, 0, 0, false, 0, Array.Empty<WeaponSlot>(), Ignore: false);
        }
        return null;
    }

    /// <summary>
    /// The harness's start save point: <c>first</c> is the level's start (0), <c>last</c> the highest <c>save_game</c>, a number
    /// that save point (level 1's 1 is the warehouse after the training, a start the level's scripts build in).
    /// </summary>
    public static int StartSavePoint(LevelData data, string which) =>
        which == "last" && data.Scripts is { } scripts ? ScriptGraph.Of(scripts.Files).LastSavePoint
        : int.TryParse(which, NumberStyles.None, CultureInfo.InvariantCulture, out int point) ? point : 0;
}
