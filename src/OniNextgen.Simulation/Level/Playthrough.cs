using System.Globalization;
using System.Numerics;
using OniNextgen.Formats.Templates;
using OniNextgen.Scripting;

namespace OniNextgen.Simulation;

/// <summary>
/// A scripted playthrough (spec Done-when 3; the ruling "Playthrough route"): our own step file, naming only identifiers
/// of the level (trigger volumes, flags, consoles, characters, objective numbers, function names), drives the player
/// through a level with input-script fragments and console lines as cheats, across the level transition. One step per
/// line; <c>#</c> starts a comment; <c>stage NAME</c> starts a stage (the line counts stages). Steps:
/// <list type="bullet">
/// <item><c>wait CONDITION [within TICKS]</c>: no buttons until the condition holds; it fails after TICKS (default
/// <see cref="DefaultTimeout"/>) ticks. Conditions: <c>volume NAME</c> (the player is inside the trigger volume),
/// <c>objective N</c> (the current objective), <c>function NAME</c> (the script function started, as a task or a call,
/// since the last wait on anything else or skip: the steps between, such as the <c>goto</c> that triggers it, count, and
/// so do the function waits in a row after one trigger; an entry from before that does not), <c>dead NAME</c> (the character is dead or gone), <c>alive NAME</c>, <c>level N</c>
/// (the level being played), <c>ticks N</c> (N ticks pass), <c>modal</c>, <c>nomodal</c>, <c>input</c> (the scripts let
/// her move: <c>input 1</c>, no cutscene), <c>skippable</c> (a skip is offered), <c>stalled COMMAND</c> (a script task
/// waits in that command, e.g. <c>chr_wait_animtype</c>: the lesson is ready for the move; not the stall the last such
/// wait saw), <c>enabled VOLUME</c> (the trigger volume is enabled), <c>active CONSOLE</c> (the console can be used:
/// active and not used), <c>aware CHARACTER KEYWORD</c> (the scripted AI's awareness, alert or state: see
/// <see cref="AwareKeywords"/>; false while the character is gone, dead or not a scripted AI), <c>gun CHARACTER KEYWORD</c> (<see cref="GunKeywords"/>), <c>route CHARACTER
/// done</c> (milestone 5b-2: the scripted AI walks no order any more: no path but its job, no pursuit errand, no alarm
/// run, and no <c>nopath</c> line for it since the wait began), <c>route CHARACTER nopath</c> (a <c>nopath</c> line for
/// it since the wait began), <c>thrown CHARACTER</c> (milestone 5b-3: someone throws the character now), <c>hud SIDE</c>
/// (the HUD's <c>left</c> or <c>right</c> dial is on: <c>ui_show_element</c>), <c>drawn</c> and <c>holstered</c> (the
/// player holds a drawn weapon, carries one holstered).</item>
/// <item><c>hold CHARACTER KEYWORD for TICKS</c>: a watch that starts now and lasts TICKS ticks while the steps after it
/// run: the run fails, naming the hold's line, on the first tick the condition (as <c>wait aware</c>) does not hold, and
/// it finishes only when every hold has run out. <c>hold CHARACTER friendlyfire none for TICKS</c> (5b-4): no shot of it hurts a friend of it. <c>hold CHARACTER attackers at most N for TICKS</c> (milestone 5b-3):
/// the same watch over <see cref="ScriptedBrains.Attackers"/> (the scripted AIs attacking the character hand to hand
/// now) being at most N.</item>
/// <item><c>input SCRIPT</c>: an <see cref="InputScript"/> fragment, directions relative to her facing when it starts.</item>
/// <item><c>place NAME X Y Z</c>: the character goes to that point at once (as a teleport).</item>
/// <item><c>brawl character NAME for TICKS</c>: she fights it with blows only until it is dead, defeated or a cutscene begins; the time running out or her death fails the run. Knocked off where it stands, she is put back where she last stood while she falls (a player would have retried).</item>
/// <item><c>shoot character NAME for TICKS</c>: she aims and fires at the character as long as she has rounds, as at a pane.</item>
/// <item><c>turn DEGREES</c>: the mouse turns the camera (positive: left) until the next input step; while the scripts
/// lock the movement keys this turns her (R-MouseTurn).</item>
/// <item><c>console LINE</c>: one line of BSL run as a console line (a cheat); an error fails the run.</item>
/// <item><c>goto flag ID</c>, <c>goto volume NAME</c>, <c>goto console ID</c>, <c>goto character NAME</c>,
/// <c>goto point X Y Z [FACING]</c>: the player is moved there (a cheat): onto the flag facing its way, to the middle of
/// the volume's floor, in front of the console's marker facing it, <see cref="CharacterDistance"/> units in front of the
/// living character facing it, or to the point (Oni units, e.g. where an item lies; facing FACING degrees, the CHAR
/// convention, when given); the camera turns behind her and
/// the step ends when she stands on a floor (within <see cref="GotoTimeout"/> ticks).</item>
/// <item><c>shoot glass FIRST LAST [within TICKS]</c>: with a weapon drawn, she aims at each intact breakable pane of
/// the quad groups FIRST…LAST in turn (the camera turned toward it, then by part of the barrel's error to it each tick,
/// as a player watching the crosshair) and pulls the trigger, once the barrel is on it, at most every
/// <see cref="ShotInterval"/> ticks until none is intact or the magazine is empty.</item>
/// <item><c>use</c>: Ctrl for two ticks. <c>skip</c>: waits (as a wait) until a skip is offered, then skips the span
/// (<see cref="Cutscene.RequestSkip"/>, <see cref="LevelWorld.RunSkip"/>). <c>dismiss</c>: closes a modal screen.</item>
/// <item><c>drive [within TICKS]</c> (demo roadmap D2, the level completion harness): the <see cref="ObjectiveDriver"/>
/// plays the level toward its end (default limit <see cref="DriveTimeout"/> ticks), then the next level's opening;
/// a stall ends the step too (the run finishes; <see cref="Driver"/> says how it went). <c>drive walk [within TICKS]</c>:
/// the same with <see cref="ObjectiveDriver.Walk"/> (she walks to each target; scripts/walk-levels-check.sh).</item>
/// </list>
/// The host calls <see cref="Next"/> before every world step (a level reached by <c>win</c> is a new world; the run
/// goes on in it) and uses the input it returns (null: none).
/// </summary>
public sealed class Playthrough
{
    /// <summary>How long a wait (or a skip waiting for its span) may take, in ticks, unless it says <c>within</c>.</summary>
    public const int DefaultTimeout = 3600;

    /// <summary>How long a <c>drive</c> may play its level, in ticks, unless it says <c>within</c> (30 minutes of game time).</summary>
    public const int DriveTimeout = 108000;

    /// <summary><c>shoot</c>: ticks between trigger pulls (a semi-automatic pistol fires once per pull).</summary>
    public const int ShotInterval = 20;

    /// <summary>
    /// While <c>wait thrown</c> waits and she lies on the floor she presses forward for 3 ticks once in this many, so she
    /// gets up as a player would (<see cref="Defending"/>; low techniques may keep her down otherwise; final review (a)).
    /// </summary>
    public const int GetUpTicks = 60;

    /// <summary><c>shoot</c>: where she aims from, above her feet (units).</summary>
    public const float EyeHeight = 15;

    /// <summary>How long a <c>goto</c> waits for her to stand on a floor at the target (ticks).</summary>
    public const int GotoTimeout = 120;

    /// <summary>How far in front of a character <c>goto character</c> puts her (units: within reach of a punch).</summary>
    public const float CharacterDistance = 9;

    /// <summary>How far in front of a console's marker <c>goto console</c> puts her (units; R-Console accepts −2 to 10).</summary>
    public const float ConsoleDistance = 4;

    /// <summary>
    /// The keywords of <c>wait aware</c> and <c>hold</c> (ai-check, milestone 5b-1): the awareness mark (<c>unaware</c>:
    /// none, <c>suspicious</c>: "?" or "!", <c>alerted</c>: "!"; a glance that turns into a fight within a tick or two
    /// still meets a wait for suspicious), the alert level (<c>lull</c> … <c>high</c>: at least), the state
    /// (<c>combat</c>, <c>job</c>, <c>glance</c>, <c>pursuit</c>, <c>panic</c>: is).
    /// </summary>
    public static readonly IReadOnlyList<string> AwareKeywords = new[]
    {
        "unaware", "suspicious", "alerted", "lull", "low", "medium", "high", "combat", "job", "glance", "pursuit", "panic", "alarm",
    };

    /// <summary>
    /// <c>wait gun CHARACTER KEYWORD</c> (5b-4): <c>fired</c>, <c>reloaded</c>: its gun body pulled, its magazine
    /// was refilled since the wait began; <c>dodged</c>: it has dodged (an input step comes before this wait); <c>armed</c>, <c>unarmed</c>: it holds a drawn weapon, none; <c>shoot</c>: it holds and
    /// fires now (a charge at its stop too); <c>charge</c>, <c>stare</c>, <c>nogun</c>: its combat mode now; <c>melee</c>: it fights hand to hand; <c>getgun</c>: it
    /// runs for a gun now. False while the character is gone, dead or not a scripted AI.
    /// </summary>
    public static readonly IReadOnlyList<string> GunKeywords = new[]
    {
        "fired", "reloaded", "dodged", "armed", "unarmed", "shoot", "charge", "stare", "melee", "nogun", "getgun",
        "shell", "advance", "stomp", "thunderbolt", "fireball", "teleport", "hurther",
    };

    /// <summary>How near a <c>brawl</c> step comes before it strikes.</summary>
    private const float BrawlReach = 14;

    /// <summary>She counts as having fallen off when this far below what she fights.</summary>
    private const float BrawlFall = 40;

    private enum Kind { Wait, Input, Console, Goto, Use, Skip, Dismiss, Turn, Shoot, ShootAt, Hold, Drive, Brawl, Place }

    private sealed record Step(int Line, string Stage, Kind Kind, string[] Args, int Timeout, InputScript? Input = null)
    {
        public override string ToString() => $"line {Line} ({Stage})";
    }

    private static readonly HashSet<string> Conditions = new(StringComparer.Ordinal)
    {
        "volume", "objective", "function", "dead", "alive", "level", "ticks", "modal", "nomodal", "input", "skippable", "stalled",
        "enabled", "active", "aware", "route", "thrown", "gun", "hud", "drawn", "holstered",
    };

    /// <summary>The keywords of <c>wait route</c> (milestone 5b-2, the ai-check's navigation stages).</summary>
    public static readonly IReadOnlyList<string> RouteKeywords = new[] { "done", "nopath" };

    private readonly List<Step> _steps;
    // The functions entered, with the step running when they were (a function wait counts those from _since on: the
    // last wait on something else than a function, or skip).
    private readonly Dictionary<string, int> _entered = new(StringComparer.Ordinal);
    /// <summary><c>brawl</c>: where she last stood on a floor at the height of what she fights (null: not yet).</summary>
    private Vector3? _brawlSafe;

    /// <summary><c>brawl</c>: where she stood on a floor at the last tick (null: in the air).</summary>
    private Vector3? _brawlStood;

    private int _index, _stepTicks, _ticks, _errors, _since, _pathErrorsBefore, _gunPulls, _gunMagazine, _brawlFalls;
    private readonly HashSet<string> _friendlyBefore = new();
    private float _yaw;
    // shoot: the aim's turn off the line to the pane (yaw left, pitch up, radians), the player's mouse correction.
    private float _aimYaw, _aimPitch;
    private int _nextShot, _steady;

    /// <summary>
    /// <c>shoot</c>: the trigger waits until the barrel has been this close to the pane (radians) for
    /// <see cref="SteadyTicks"/> ticks, as a player waits for the crosshair to settle.
    /// </summary>
    private const float OnTarget = 0.035f;

    private const int SteadyTicks = 10;

    /// <summary><c>shoot</c>: the share of the barrel's error to the pane the aim takes out each tick.</summary>
    private const float AimGain = 0.3f;
    private string? _lastStall;
    private LevelWorld? _world;
    private readonly SortedSet<string> _stubs = new(StringComparer.Ordinal), _missing = new(StringComparer.Ordinal);
    private readonly List<string> _skips = new();
    // The running holds: the step and the run tick (Ticks) until which it must hold.
    private readonly List<(Step Step, int Until)> _holds = new();

    private Playthrough(List<Step> steps, int stages)
    {
        _steps = steps;
        Stages = stages;
    }

    /// <summary>How many stages the file has.</summary>
    public int Stages { get; }

    /// <summary>The stages whose steps have all been done.</summary>
    public int StagesDone => _index >= _steps.Count
        ? Stages
        : _steps.Take(_index).Select(s => s.Stage).Distinct().Count(stage => stage != _steps[_index].Stage);

    /// <summary>Every step has been done.</summary>
    public bool Finished { get; private set; }

    /// <summary>A step failed (<see cref="Status"/> says which and why); the run stops giving input.</summary>
    public bool Failed { get; private set; }

    /// <summary>The step being run, or the failure.</summary>
    public string Status { get; private set; } = "not started";

    /// <summary>The data set's name in <see cref="Line"/> (e.g. <c>ae</c>).</summary>
    public string DataSet { get; set; } = "?";

    /// <summary>Every world tick the run has seen (all levels).</summary>
    public int Ticks => _ticks;

    /// <summary>The script errors of every level played so far.</summary>
    public int Errors => _errors + (_world?.Log.Errors ?? 0);

    /// <summary>The stub commands the scripts called, over every level played (the frozen allow-list of levels 1–2).</summary>
    public IReadOnlyCollection<string> StubsUsed => _stubs.Union(_world?.Log.StubsUsed.Keys ?? Enumerable.Empty<string>()).ToList();

    /// <summary>The missing objects the scripts named (R-MissingIds), over every level played.</summary>
    public IReadOnlyCollection<string> Missing => _missing.Union(_world?.Log.MissingObjects.Keys ?? Enumerable.Empty<string>()).ToList();

    /// <summary>What each <c>skip</c> step ran into: <c>line N: T ticks, stopped by X</c>.</summary>
    public IReadOnlyList<string> Skips => _skips;

    /// <summary>
    /// The check's line: <c>playthrough level 1 SET: stages S/S level 2 opening reached at tick T errors=E stubs=… missing=…</c>
    /// (T counts every world tick of the run), or the failure in place of the opening.
    /// </summary>
    public string Line
    {
        get
        {
            string outcome = Failed ? $"FAILED {Status}" : Finished ? $"level {_world?.Data.Number} opening reached at tick {_ticks}" : $"running {Status}";
            return $"playthrough level {FirstLevel} {DataSet}: stages {StagesDone}/{Stages} {outcome} errors={Errors} " +
                   $"stubs={(StubsUsed.Count == 0 ? "-" : string.Join(",", StubsUsed.OrderBy(s => s, StringComparer.Ordinal)))} " +
                   $"missing={(Missing.Count == 0 ? "-" : string.Join(",", Missing.OrderBy(s => s, StringComparer.Ordinal)))}";
        }
    }

    /// <summary>The <c>drive</c> step's player (null until a drive step runs).</summary>
    public ObjectiveDriver? Driver { get; private set; }

    /// <summary>The last level was won and the game ended (the host has no next level): a running drive finishes.</summary>
    public void GameEnded() => Driver?.GameEnded();

    /// <summary>The level the run started in.</summary>
    public int FirstLevel { get; private set; }

    /// <exception cref="FormatException">An unknown step or condition, a bad number or input script; the message names the line.</exception>
    public static Playthrough Parse(string text)
    {
        var steps = new List<Step>();
        string stage = "start";
        int stages = 0;
        var lines = text.Replace("\r\n", "\n").Split('\n');
        for (int n = 1; n <= lines.Length; n++)
        {
            string line = lines[n - 1];
            int hash = line.IndexOf('#');
            if (hash >= 0 && !line.TrimStart().StartsWith("console ", StringComparison.Ordinal)) line = line[..hash];
            line = line.Trim();
            if (line.Length == 0 || line.StartsWith('#')) continue;
            var words = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            string rest = line[words[0].Length..].Trim();
            try
            {
                switch (words[0])
                {
                    case "stage":
                        stage = rest.Length > 0 ? rest : throw new FormatException("a stage needs a name");
                        stages++;
                        break;
                    case "wait":
                        steps.Add(Wait(n, stage, words));
                        break;
                    case "skip":
                        steps.Add(new Step(n, stage, Kind.Skip, Array.Empty<string>(), TimeoutOf(words, 1)));
                        break;
                    case "input":
                        steps.Add(new Step(n, stage, Kind.Input, new[] { rest }, 0, InputScript.Parse(rest)));
                        break;
                    case "console":
                        steps.Add(new Step(n, stage, Kind.Console, new[] { rest.Length > 0 ? rest : throw new FormatException("an empty console line") }, 0));
                        break;
                    case "goto" when words.Length == 3 && words[1] is "flag" or "console" && Int(words[2]) >= 0:
                    case "goto" when words.Length == 3 && words[1] is "volume" or "character":
                    case "goto" when words.Length is 5 or 6 && words[1] == "point" && words[2..].All(w => float.TryParse(w, NumberStyles.Float, CultureInfo.InvariantCulture, out _)):
                        steps.Add(new Step(n, stage, Kind.Goto, words[1..], GotoTimeout));
                        break;
                    case "turn" when words.Length == 2 && float.TryParse(words[1], NumberStyles.Float, CultureInfo.InvariantCulture, out _):
                        steps.Add(new Step(n, stage, Kind.Turn, new[] { words[1] }, 0));
                        break;
                    case "place" when words.Length == 5 && words[2..].All(w => float.TryParse(w, NumberStyles.Float, CultureInfo.InvariantCulture, out _)):
                        steps.Add(new Step(n, stage, Kind.Place, words[1..], 0));
                        break;
                    case "brawl" when words.Length == 5 && words[1] == "character" && words[3] == "for" && Int(words[4]) > 0:
                        steps.Add(new Step(n, stage, Kind.Brawl, new[] { words[2] }, Int(words[4])));
                        break;
                    case "shoot" when words.Length == 5 && words[1] == "character" && words[3] == "for" && Int(words[4]) > 0:
                        steps.Add(new Step(n, stage, Kind.ShootAt, new[] { words[2] }, Int(words[4])));
                        break;
                    case "shoot" when words.Length >= 4 && words[1] == "glass" && Int(words[2]) >= 0 && Int(words[3]) >= 0:
                        steps.Add(new Step(n, stage, Kind.Shoot, words[2..4], TimeoutOf(words, 4)));
                        break;
                    case "use" when words.Length == 1:
                        steps.Add(new Step(n, stage, Kind.Use, Array.Empty<string>(), 0));
                        break;
                    case "hold" when words.Length == 5 && words[3] == "for" && Int(words[4]) > 0:
                        steps.Add(new Step(n, stage, Kind.Hold, new[] { words[1], Keyword(words[2]) }, Int(words[4])));
                        break;
                    case "hold" when words.Length == 6 && words[2..5] is ["friendlyfire", "none", "for"] && Int(words[5]) > 0:
                        steps.Add(new Step(n, stage, Kind.Hold, new[] { words[1], "friendlyfire" }, Int(words[5])));
                        break;
                    case "hold" when words.Length == 8 && words[2..5] is ["attackers", "at", "most"] && Int(words[5]) >= 0 && words[6] == "for"
                                     && Int(words[7]) > 0:
                        steps.Add(new Step(n, stage, Kind.Hold, new[] { words[1], words[2], words[5] }, Int(words[7])));
                        break;
                    case "fights":
                        // fights TICKS [STOP]: the fight sweep (scripts/fights-check.sh) for that many ticks, standing from stop STOP on.
                        steps.Add(new Step(n, stage, Kind.Drive, words.Length > 2 ? new[] { "sweep", words[2] } : new[] { "sweep" }, Int(words[1])));
                        break;
                    case "drive" when words.Length > 1 && words[1] == "walk":
                        steps.Add(new Step(n, stage, Kind.Drive, new[] { "walk" }, words.Length == 2 ? DriveTimeout : TimeoutOf(words, 2)));
                        break;
                    case "drive":
                        steps.Add(new Step(n, stage, Kind.Drive, Array.Empty<string>(), words.Length == 1 ? DriveTimeout : TimeoutOf(words, 1)));
                        break;
                    case "dismiss" when words.Length == 1:
                        steps.Add(new Step(n, stage, Kind.Dismiss, Array.Empty<string>(), 0));
                        break;
                    default:
                        throw new FormatException($"unknown step '{line}'");
                }
            }
            catch (FormatException ex)
            {
                throw new FormatException($"playthrough line {n}: {ex.Message}");
            }
        }
        if (stages == 0) stages = 1;
        return new Playthrough(steps, stages);
    }

    private static Step Wait(int n, string stage, string[] words)
    {
        if (words.Length < 2 || !Conditions.Contains(words[1])) throw new FormatException($"unknown wait condition '{string.Join(' ', words.Skip(1))}'");
        int argc = words[1] switch { "modal" or "nomodal" or "input" or "skippable" or "drawn" or "holstered" => 0, "aware" or "route" or "gun" => 2, _ => 1 };
        if (words[1] is "aware" or "route" or "gun" && words.Length < 4) throw new FormatException($"wait {words[1]} needs a character and a keyword");
        if (words.Length < 2 + argc) throw new FormatException($"wait {words[1]} needs a value");
        if (words[1] == "aware") Keyword(words[3]);
        if (words[1] == "gun" && !GunKeywords.Contains(words[3]))
            throw new FormatException($"unknown gun keyword '{words[3]}' (known: {string.Join(", ", GunKeywords)})");
        if (words[1] == "route" && !RouteKeywords.Contains(words[3]))
            throw new FormatException($"unknown route keyword '{words[3]}' (known: {string.Join(", ", RouteKeywords)})");
        if (words[1] is "objective" or "level" or "ticks" or "active" && Int(words[2]) < 0) throw new FormatException($"bad number '{words[2]}'");
        int timeout = TimeoutOf(words, 2 + argc);
        if (words[1] == "ticks") timeout = Math.Max(timeout, Int(words[2]) + 1);
        return new Step(n, stage, Kind.Wait, words[1..(2 + argc)], timeout);
    }

    private static int TimeoutOf(string[] words, int at)
    {
        if (words.Length == at) return DefaultTimeout;
        if (words.Length == at + 2 && words[at] == "within" && Int(words[at + 1]) > 0) return Int(words[at + 1]);
        throw new FormatException($"unexpected '{string.Join(' ', words.Skip(at))}' (only 'within TICKS' may follow)");
    }

    private static string Keyword(string word) => AwareKeywords.Contains(word)
        ? word
        : throw new FormatException($"unknown awareness keyword '{word}' (known: {string.Join(", ", AwareKeywords)})");

    private static int Int(string text) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int v) ? v : -1;

    /// <summary>
    /// The player's input for the next tick of <paramref name="world"/> (null: none), after doing the steps that take no
    /// tick (console lines, gotos, met waits, skips). <paramref name="cameraYaw"/> is the host camera's yaw, used only
    /// until the first input step sets its own (behind her).
    /// </summary>
    public PlayerInput? Next(LevelWorld world, float cameraYaw)
    {
        if (!ReferenceEquals(world, _world)) Enter(world, cameraYaw);
        else _ticks++;
        if (Finished || Failed) return null;
        foreach (var (step, until) in _holds.ToList())
        {
            if (_ticks >= until) _holds.Remove((step, until));
            else if (Broken(world, step) is { } why) return Fail(step, $"broke at level {world.Data.Number} tick {world.Tick} ({why})");
        }
        for (int guard = 0; guard < 1000 && _index < _steps.Count; guard++)
        {
            var step = _steps[_index];
            Status = $"{step}: {Describe(step)}";
            switch (step.Kind)
            {
                case Kind.Wait:
                    if (Met(world, step)) Advance();
                    else if (step.Args[0] == "thrown" && Tick(step, world) is { } still) return Defending(world, still);
                    else return Tick(step, world);
                    break;
                case Kind.Skip:
                    if (!world.Cutscene.CanSkip) return Tick(step, world);
                    int before = world.Tick;
                    HarnessActions.On(world).Skip();
                    world.RunSkip(() => true);
                    _ticks += world.Tick - before;
                    _skips.Add($"line {step.Line}: {world.Tick - before} ticks, stopped by {world.Cutscene.SkipStoppedBy}");
                    Advance();
                    break;
                case Kind.Input:
                    if (_stepTicks == 0 && world.Player is { } p) _yaw = p.Facing + MathF.PI;
                    if (_stepTicks < step.Input!.TotalTicks) return step.Input.Controls(_stepTicks++, _yaw);
                    Advance();
                    break;
                case Kind.Use:
                    if (_stepTicks < 2)
                    {
                        _stepTicks++;
                        return new PlayerInput(0, 0, _yaw, Use: true);
                    }
                    Advance();
                    break;
                case Kind.Console:
                    var (ok, error) = HarnessActions.On(world).Console(step.Args[0]);
                    if (!ok) return Fail(step, $"console line failed: {error}");
                    Advance();
                    break;
                case Kind.Goto:
                    // Moved on the step's first tick; done once she stands on a floor there (she may drop onto it).
                    if (_stepTicks == 0)
                    {
                        if (Goto(world, step.Args[0], string.Join(' ', step.Args.Skip(1))) is { } failure) return Fail(step, failure);
                        _yaw = world.Player!.Facing + MathF.PI;   // the camera behind her, as after a respawn
                    }
                    if (_stepTicks > 0 && world.Player is { Controller.OnFloor: true }) Advance();
                    else return Tick(step, world);
                    break;
                case Kind.Dismiss:
                    HarnessActions.On(world).Dismiss();
                    Advance();
                    break;
                case Kind.Drive:
                    Driver ??= new ObjectiveDriver(step.Timeout)
                    {
                        DataSet = DataSet,
                        AcceptTalks = AcceptTalks,
                        Walk = step.Args is ["walk"],
                        Sweep = step.Args is ["sweep", ..] ? new FightSweep { StandAt = step.Args is [_, var stand] ? Int(stand) : null } : null,
                    };
                    int start = world.Tick;
                    var driven = Driver.Next(world, _yaw);
                    _ticks += Math.Max(0, world.Tick - start);   // a skip ran ticks
                    Status = $"{step}: drive: {Driver.Activity}";
                    if (!Driver.Done) return driven;
                    Advance();
                    break;
                case Kind.Shoot:
                    if (Shoot(world, Int(step.Args[0]), Int(step.Args[1])) is { } shot)
                    {
                        if (++_stepTicks > step.Timeout) return Fail(step, $"timed out after {step.Timeout} ticks at level {world.Data.Number} tick {world.Tick}");
                        return shot;
                    }
                    Advance();
                    break;
                case Kind.Turn:
                    _yaw += float.Parse(step.Args[0], CultureInfo.InvariantCulture) * MathF.PI / 180;
                    Advance();
                    break;
                case Kind.Place:
                    if (world.Characters.Find(BslValue.Of(step.Args[0])) is not { } placed) return Fail(step, $"no character {step.Args[0]}");
                    HarnessActions.On(world).Teleport(placed.Fighter, new Vector3(float.Parse(step.Args[1], CultureInfo.InvariantCulture),
                        float.Parse(step.Args[2], CultureInfo.InvariantCulture), float.Parse(step.Args[3], CultureInfo.InvariantCulture)));
                    Advance();
                    break;
                case Kind.Brawl:
                    // Blows only, as a player with no gun would: she runs at it, punches and kicks in turn, getting up as she can.
                    // Done when it is dead or down to the 1 health an unkillable one keeps, or its cutscene has begun.
                    if (world.Characters.Find(BslValue.Of(step.Args[0])) is not { Fighter: { Alive: true } foe } || foe.DefeatedFired || world.Cutscene.InCutscene || world.Player is not { } brawler)
                    {
                        Advance();
                        break;
                    }
                    // A fall she does not survive (from a roof: lethal for anyone, R-FallDamage) or his blows: the run fails, as the level is lost.
                    if (!brawler.Alive) return Fail(step, $"she died at level {world.Data.Number} tick {world.Tick} ({brawler.Controller.Animation.Name} at {brawler.Position}), {step.Args[0]} with {foe.Health} health");
                    if (_stepTicks >= step.Timeout) return Fail(step, $"{step.Args[0]} still has {foe.Health} health after {step.Timeout} ticks of blows, at {foe.Position}, she at {brawler.Position}, {_brawlFalls} falls; {(foe.BossShield ? "shield" : "no shield")}, she {brawler.Controller.Animation.Name}, it {foe.Controller.Animation.Name}");
                    // Knocked off the roof: she is put back where she last stood at its height, while she falls, before a landing
                    // that would kill her (a player would have died and retried; level 8's roof is 750 units up, level 12's has
                    // death volumes under it). On a ledge below it, she is put back beside it.
                    // Where she stood at the last tick, still on a floor now: a move (a teleport) counts as on a floor until the
                    // next step finds none, so where she is now may be in the air.
                    if (brawler.Controller.OnFloor && _brawlStood is { } stood && foe.Position.Y - stood.Y <= BrawlFall) _brawlSafe = stood;
                    _brawlStood = brawler.Controller.OnFloor ? brawler.Position : null;
                    if (!brawler.Controller.OnFloor && _brawlSafe is { } safe && safe.Y - brawler.Position.Y > BrawlFall)
                    {
                        _brawlFalls++;
                        HarnessActions.On(world).Teleport(brawler, safe);
                    }
                    else if (foe.Position.Y - brawler.Position.Y > BrawlFall && brawler.Controller.OnFloor)
                    {
                        _brawlFalls++;
                        HarnessActions.On(world).Teleport(brawler, foe.Position + new Vector3(foe.Forward.X, 0, foe.Forward.Y) * BrawlReach);
                    }
                    var toFoe = foe.Ground - brawler.Ground;
                    _yaw = MathF.Atan2(-toFoe.X, -toFoe.Y);
                    bool near = toFoe.Length() <= BrawlReach;
                    int beat = _stepTicks++ % 96;
                    // Lying, a held key does nothing: the get-up takes a press.
                    bool lying = Reactions.StanceOf(brawler.Controller) == Stance.Fallen;
                    return new PlayerInput((lying ? beat % 20 < 4 : !near || beat % 40 == 0) ? 1 : 0, 0, _yaw, Punch: near && beat % 16 < 2 && beat < 48,
                        Kick: near && beat % 16 < 2 && beat >= 48, FaceCamera: true);
                case Kind.ShootAt:
                    if (_stepTicks >= step.Timeout || world.Characters.Find(BslValue.Of(step.Args[0])) is not { Fighter.Alive: true } aimed || world.Player is not { } she
                        || she.Weapon is not { Magazine: > 0 })
                    {
                        Advance();
                        break;
                    }
                    var shooting = Aim(she, LineOfSight.Pelvis(aimed.Fighter));
                    _stepTicks++;
                    return shooting;
                case Kind.Hold:
                    if (Broken(world, step) is { } why) return Fail(step, $"broke at level {world.Data.Number} tick {world.Tick} ({why})");
                    if (step.Args[1] == "friendlyfire") _friendlyBefore.UnionWith(world.Brains.FriendlyFire);
                    _holds.Add((step, _ticks + step.Timeout));
                    Advance();
                    break;
            }
        }
        if (_index >= _steps.Count && _holds.Count > 0)
        {
            Status = $"{_holds[0].Step}: {Describe(_holds[0].Step)}";
            return new PlayerInput(0, 0, _yaw);
        }
        if (_index >= _steps.Count)
        {
            Finished = true;
            Status = "finished";
        }
        return null;
    }

    /// <summary>A drive's player accepts a neutral's conversation (<see cref="ObjectiveDriver.AcceptTalks"/>: saves-check only).</summary>
    public bool AcceptTalks { get; set; }

    /// <summary>
    /// A restored world takes the place of the one being played (Task 12: saves-check, <c>--save-every</c>): the steps go on in
    /// it where they were, as with no restore. The script errors, stubs and missing objects of the world it leaves are kept
    /// (a restored world's log starts again, with its load's diagnostics).
    /// </summary>
    public void Rebind(LevelWorld world)
    {
        if (_world is { } old && !ReferenceEquals(old, world))
        {
            _errors += old.Log.Errors - world.Log.Errors;
            _stubs.UnionWith(old.Log.StubsUsed.Keys);
            _missing.UnionWith(old.Log.MissingObjects.Keys);
        }
        _world = world;
        world.Scripts.FunctionEntered += name => _entered[name] = _index;
        Driver?.Rebind(world);
    }

    /// <summary>A new world (the first, or the level <c>win</c> loaded): its log's counts are kept, its function starts watched.</summary>
    private void Enter(LevelWorld world, float cameraYaw)
    {
        if (_world is { } old)
        {
            _errors += old.Log.Errors;
            _stubs.UnionWith(old.Log.StubsUsed.Keys);
            _missing.UnionWith(old.Log.MissingObjects.Keys);
        }
        else
        {
            FirstLevel = world.Data.Number;
            _yaw = cameraYaw;
        }
        _world = world;
        // The functions running already (main ran before the first step: level 2's intro) count as started.
        foreach (var task in world.Scripts.Tasks)
            foreach (string name in task.CallStack) _entered[name] = _index;
        world.Scripts.FunctionEntered += name => _entered[name] = _index;
        if (world.Player is { } p) _yaw = p.Facing + MathF.PI;
    }

    /// <summary>
    /// While <c>wait thrown</c> waits she behaves as a player would against the AI fighting her hand to hand (the
    /// nearest, if any): she faces it, and when she lies on the floor she presses forward for 3 ticks once in
    /// <see cref="GetUpTicks"/>, so she gets up (since the final review a striker's low kicks may otherwise keep her down,
    /// and a throw needs her facing it).
    /// </summary>
    private static PlayerInput Defending(LevelWorld world, PlayerInput input)
    {
        if (world.Player is not { } her) return input;
        var foe = world.Characters.All
            .Where(c => c.Fighter.Alive && c.Brain is ScriptedBrain b && b.Melee.Target == her)
            .OrderBy(c => Vector2.Distance(c.Fighter.Ground, her.Ground)).FirstOrDefault();
        if (foe is not null)
        {
            var to = foe.Fighter.Ground - her.Ground;
            input = input with { CameraYaw = MathF.Atan2(-to.X, -to.Y), FaceCamera = true };   // the camera's forward is (−sin, −cos)
        }
        bool lying = Reactions.StanceOf(her.Controller) == Stance.Fallen;
        return lying && world.Tick % GetUpTicks < 3 ? input with { Forward = 1, FaceCamera = false } : input;
    }

    private PlayerInput? Tick(Step step, LevelWorld world)
    {
        if (++_stepTicks > step.Timeout) return Fail(step, $"timed out after {step.Timeout} ticks at level {world.Data.Number} tick {world.Tick}{GunState(world, step)}");
        return new PlayerInput(0, 0, _yaw);
    }

    private PlayerInput? Fail(Step step, string reason)
    {
        Failed = true;
        Status = $"{step}: {Describe(step)}: {reason}";
        return null;
    }

    private void Advance()
    {
        if (_steps[_index] is { Kind: Kind.Skip } or { Kind: Kind.Wait, Args: [not "function", ..] }) _since = _index;
        _index++;
        _stepTicks = 0;
        _brawlSafe = null;
        _brawlStood = null;
    }

    private static string Describe(Step step) => step.Kind switch
    {
        Kind.Wait => "wait " + string.Join(' ', step.Args),
        Kind.Input => "input " + step.Args[0],
        Kind.Console => "console " + step.Args[0],
        Kind.Goto => "goto " + string.Join(' ', step.Args),
        Kind.Turn => "turn " + step.Args[0],
        Kind.ShootAt => $"shoot character {step.Args[0]} for {step.Timeout}",
        Kind.Place => $"place {string.Join(' ', step.Args)}",
        Kind.Brawl => $"brawl character {step.Args[0]} for {step.Timeout}",
        Kind.Shoot => $"shoot glass {step.Args[0]} {step.Args[1]}",
        Kind.Hold when step.Args[1] == "friendlyfire" => $"hold {step.Args[0]} friendlyfire none for {step.Timeout}",
        Kind.Hold when step.Args[1] == "attackers" => $"hold {step.Args[0]} attackers at most {step.Args[2]} for {step.Timeout}",
        Kind.Hold => $"hold {step.Args[0]} {step.Args[1]} for {step.Timeout}",
        _ => step.Kind.ToString().ToLowerInvariant(),
    };

    private bool Met(LevelWorld world, Step step)
    {
        string value = step.Args.Length > 1 ? step.Args[1] : "";
        switch (step.Args[0])
        {
            case "volume":
                return world.Player is { } p && world.System<TriggerVolumes>().Find(value) is { } v && v.Contains(p);
            case "objective":
                return world.Text.Objective == Int(value);
            case "function":
                return _entered.Remove(value, out int at) && at >= _since;
            case "dead":
                return world.Characters.Find(BslValue.Of(value), includeDead: true) is not { Fighter.Alive: true };
            case "alive":
                return world.Characters.Find(BslValue.Of(value)) is not null;
            case "thrown":
                return world.Characters.Find(BslValue.Of(value)) is { } thrown && thrown.Fighter.Controller.Animation.Has(AnimationFlags.ThrowTarget);
            case "level":
                return world.Data.Number == Int(value);
            case "ticks":
                return _stepTicks >= Int(value);
            case "modal":
                return world.Modal is not null;
            case "nomodal":
                return world.Modal is null;
            case "input":
                return world.InputLock.InputEnabled && !world.Cutscene.InCutscene && !world.Cutscene.Skipping;
            case "skippable":
                return world.Cutscene.CanSkip;
            case "enabled":
                return world.System<TriggerVolumes>().Find(value) is { Enabled: true };
            case "hud":
                return world.Text.UiShown.GetValueOrDefault(value, false);
            case "drawn":
                return world.Player is { Armed: true };
            case "holstered":
                return world.Player is { Weapon: not null, Holstered: true };
            case "active":
                return world.Consoles.WithId(Int(value)).Any(c => c.Ready);
            case "aware":
                return Aware(world, value, step.Args[2]);
            case "gun":
                return Gun(world, value, step.Args[2]);
            case "route":
                if (_stepTicks == 0) _pathErrorsBefore = world.Brains.PathErrors.Count;
                return Route(world, value, step.Args[2]);
            case "stalled":
                // A new stall: not the one the last such wait saw (that lesson may still be waiting for its move).
                var stall = world.Scripts.Tasks.Where(t => t.State == ScriptTaskState.Stalled && t.StalledOn is { } on
                        && (on == value || on.StartsWith(value + " ", StringComparison.Ordinal)))
                    .Select(t => $"{t.Id} {t.Pos}").FirstOrDefault(key => key != _lastStall);
                if (stall is null) return false;
                _lastStall = stall;
                return true;
            default:
                return false;
        }
    }

    /// <summary>The character's scripted AI, if it is alive and has one.</summary>
    private static ScriptedBrain? Brain(LevelWorld world, string name) =>
        world.Characters.Find(BslValue.Of(name)) is { Fighter.Alive: true, Brain: ScriptedBrain brain } ? brain : null;

    /// <summary>Whether the character's AI meets the keyword (<see cref="AwareKeywords"/>).</summary>
    private static bool Aware(LevelWorld world, string name, string keyword)
    {
        if (Brain(world, name) is not { } brain) return false;
        return keyword switch
        {
            "unaware" => brain.Awareness == AiAwareness.Unaware,
            "suspicious" => brain.Awareness >= AiAwareness.Suspicious,
            "alerted" => brain.Awareness == AiAwareness.Alerted,
            "lull" or "low" or "medium" or "high" => brain.Ai.Alert.Level >= Enum.Parse<CharacterAlert>(keyword, ignoreCase: true),
            _ => brain.State == Enum.Parse<AiState>(keyword, ignoreCase: true),
        };
    }

    /// <summary>
    /// <c>wait route</c>: <c>nopath</c> once a <c>nopath</c> line names the character since the wait began; <c>done</c>
    /// while its scripted AI walks no order (only its job or nothing, no errand, no alarm run) and no such line came.
    /// </summary>
    private bool Route(LevelWorld world, string name, string keyword)
    {
        bool failed = world.Brains.PathErrors.Skip(_pathErrorsBefore).Any(l => l.StartsWith($"nopath {name} ", StringComparison.Ordinal));
        if (keyword == "nopath") return failed;
        return !failed && Brain(world, name) is { Errand: null, Alarm: null } brain && (brain.Current is null || brain.OnJob);
    }

    /// <summary>
    /// Why a hold does not hold now (null: it holds): the awareness, state and alert it found (<see cref="Awareness"/>),
    /// or for <c>attackers</c> their count.
    /// </summary>
    private string? Broken(LevelWorld world, Step step)
    {
        if (step.Args[1] == "friendlyfire")
        {
            string prefix = $"friendlyfire {step.Args[0]} ";
            return world.Brains.FriendlyFire.FirstOrDefault(l => l.StartsWith(prefix, StringComparison.Ordinal) && !_friendlyBefore.Contains(l));
        }
        if (step.Args[1] == "attackers")
        {
            int attackers = Attackers(world, step.Args[0]);
            return attackers > Int(step.Args[2]) ? $"{attackers} attackers" : null;
        }
        return Aware(world, step.Args[0], step.Args[1]) ? null : Awareness(world, step.Args[0]);
    }

    /// <summary><c>wait gun</c> (5b-4): the scripted AI's gun body, combat mode and gun search (<see cref="GunKeywords"/>).</summary>
    private bool Gun(LevelWorld world, string name, string keyword)
    {
        if (world.Characters.Find(BslValue.Of(name)) is not { Brain: ScriptedBrain brain } c || !c.Fighter.Alive) return false;
        var self = c.Fighter;
        if (_stepTicks == 0)
        {
            _gunPulls = brain.Gun.Pulls;
            _gunMagazine = int.MaxValue;
        }
        bool refilled = self.Weapon is { } w && w.Magazine > _gunMagazine;
        if (self.Weapon is { } held) _gunMagazine = Math.Min(_gunMagazine, held.Magazine);   // "reloaded": up after going down
        return keyword switch
        {
            "fired" => brain.Gun.Pulls > _gunPulls,
            "dodged" => brain.Dodge.Dodges > 0,
            "reloaded" => refilled,
            "armed" => self.Armed,
            "unarmed" => self.Weapon is null,
            "shoot" => brain.FightMode == CombatMode.Shoot
                       || brain.FightMode == CombatMode.Charge && brain.Ai.CombatTarget is { } t && Vector2.Distance(self.Ground, t.Ground) <= brain.Gun.ChargeStop,
            "charge" => brain.FightMode == CombatMode.Charge,
            "stare" => brain.FightMode == CombatMode.Stare,
            "melee" => brain.HandToHand,
            "nogun" => brain.FightMode == CombatMode.NoGun,
            "getgun" => brain.Search.Item is not null,
            "shell" => brain.Gun.SecondaryPulls > 0,
            "advance" => brain.FightMode == CombatMode.BossAdvance,
            "stomp" => self.Controller.Animation.Name.Contains("kick_heavy", StringComparison.Ordinal),
            "thunderbolt" => brain.Boss.Thunderbolts > 0,
            "fireball" => brain.Boss.Fireballs > 0,
            "teleport" => brain.Boss.Teleports > 0,
            "hurther" => world.Combat.Shots.Any(s => s.Victim == world.Player) || world.Combat.Hits.Any(h => h.Attacker == self && h.Victim == world.Player),
            _ => false,
        };
    }

    /// <summary>A timed-out <c>wait gun</c>'s reason: what the AI was doing, where its target was.</summary>
    private static string GunState(LevelWorld world, Step step)
    {
        if (step is not { Kind: Kind.Wait, Args: ["gun", var name, ..] } || world.Characters.Find(BslValue.Of(name)) is not { Brain: ScriptedBrain brain } c) return "";
        string target = brain.Ai.CombatTarget is { } t ? $"{world.NameOf(t)} at {Vector2.Distance(c.Fighter.Ground, t.Ground):F0}" : "no target";
        return $" ({brain.Activity}; {brain.State}; {target}; stop {brain.Gun.ChargeStop:F0}; {world.Brains.GunStat(c)})";
    }

    /// <summary>The scripted AIs attacking the character hand to hand now (0 when it is gone).</summary>
    private static int Attackers(LevelWorld world, string name) =>
        world.Characters.Find(BslValue.Of(name)) is { } c ? world.Brains.Attackers(c.Fighter) : 0;

    /// <summary>What a broken hold reports: awareness, state and alert, or that the character is gone.</summary>
    private static string Awareness(LevelWorld world, string name) => Brain(world, name) is { } brain
        ? $"{brain.Awareness.ToString().ToLowerInvariant()}, {brain.State.ToString().ToLowerInvariant()}, alert {brain.Ai.Alert.Level.ToString().ToLowerInvariant()}"
        : "gone, dead or not a scripted AI";

    /// <summary>
    /// <c>shoot glass</c>: aims from her head at the first intact pane of the groups (the camera turned that way, so she
    /// faces it), moves the aim by part of the barrel's error each tick (the shots leave along the barrel, R-AimPoint)
    /// and pulls the trigger once the barrel has stayed within <see cref="OnTarget"/> of the pane for
    /// <see cref="SteadyTicks"/> ticks, at most every
    /// <see cref="ShotInterval"/> ticks; null once none is intact or the magazine is empty.
    /// </summary>
    private PlayerInput? Shoot(LevelWorld world, int from, int to)
    {
        if (world.Player is not { } player || player.Weapon is { Magazine: 0 }) return null;
        var scenery = world.System<Scenery>();
        var target = scenery.IntactPanes(from, to).Select(scenery.PaneCenter).OfType<Vector3>().FirstOrDefault(new Vector3(float.NaN));
        if (float.IsNaN(target.X)) return null;
        return Aim(player, target);
    }

    /// <summary>One tick of a player aiming at <paramref name="target"/> and firing once steady on it.</summary>
    private PlayerInput Aim(Fighter player, Vector3 target)
    {
        var eye = player.Position + new Vector3(0, EyeHeight, 0);
        var line = target - eye;
        _yaw = MathF.Atan2(-line.X, -line.Z);
        // The shots leave along the barrel (R-AimPoint): like a player watching the crosshair, the aim is moved by part
        // of the barrel's error to the pane each tick.
        if (_stepTicks == 0)
        {
            _aimYaw = _aimPitch = 0;
            _nextShot = _steady = 0;
        }
        bool onTarget = false;
        if (player.Barrel() is { } barrel && (target - barrel.Origin).LengthSquared() > 1e-4f)
        {
            var pane = Vector3.Normalize(target - barrel.Origin);
            var d = barrel.Direction;
            float yawError = MathF.Atan2(-pane.X, -pane.Z) - MathF.Atan2(-d.X, -d.Z);
            yawError = MathF.IEEERemainder(yawError, 2 * MathF.PI);
            float pitchError = MathF.Asin(Math.Clamp(pane.Y, -1, 1)) - MathF.Asin(Math.Clamp(d.Y, -1, 1));
            _aimYaw = Math.Clamp(_aimYaw + AimGain * yawError, -0.5f, 0.5f);
            _aimPitch = Math.Clamp(_aimPitch + AimGain * pitchError, -0.5f, 0.5f);
            onTarget = MathF.Abs(yawError) < OnTarget && MathF.Abs(pitchError) < OnTarget;
        }
        var n = Vector3.Normalize(line);
        float yaw = MathF.Atan2(-n.X, -n.Z) + _aimYaw, pitch = MathF.Asin(Math.Clamp(n.Y, -1, 1)) + _aimPitch;
        var aim = new Vector3(-MathF.Sin(yaw) * MathF.Cos(pitch), MathF.Sin(pitch), -MathF.Cos(yaw) * MathF.Cos(pitch));
        _steady = onTarget ? _steady + 1 : 0;
        bool fire = _steady >= SteadyTicks && _stepTicks >= _nextShot;
        if (fire) _nextShot = _stepTicks + ShotInterval;
        return new PlayerInput(0, 0, _yaw, Fire: fire, Aim: new AimRay(eye, aim));
    }

    /// <summary>Moves the player (a cheat); the reason when the target does not exist.</summary>
    private static string? Goto(LevelWorld world, string kind, string target)
    {
        if (world.Player is not { } player) return "no player";
        Vector3 at;
        float facing;
        switch (kind)
        {
            case "flag":
                if (!world.Data.Objects.Flags.TryGetValue(Int(target), out var flag)) return $"no flag {target}";
                (at, facing) = (flag.Position, flag.Facing);
                break;
            case "volume":
                if (world.System<TriggerVolumes>().Find(target) is not { } volume) return $"no trigger volume '{target}'";
                // BoxToWorld maps the unit cube onto the box: its floor's middle, a unit up (she lands on the floor).
                at = Vector3.Transform(new Vector3(0.5f, 0, 0.5f), volume.BoxToWorld) + Vector3.UnitY;
                facing = player.Facing;
                break;
            case "point":
                var xyz = target.Split(' ').Select(w => float.Parse(w, CultureInfo.InvariantCulture)).ToArray();
                (at, facing) = (new Vector3(xyz[0], xyz[1], xyz[2]), xyz.Length == 4 ? xyz[3] * MathF.PI / 180 : player.Facing);
                break;
            case "character":
                if (world.Characters.Find(BslValue.Of(target)) is not { } character) return $"no living character '{target}'";
                // In front of it, facing it.
                var them = character.Fighter;
                var ahead = new Vector3(MathF.Sin(them.Facing), 0, MathF.Cos(them.Facing));
                at = them.Position + ahead * CharacterDistance + Vector3.UnitY;
                facing = them.Facing + MathF.PI;
                break;
            default:
                if (world.Consoles.WithId(Int(target)).FirstOrDefault() is not { } console) return $"no console {target}";
                facing = console.Console.MarkerFacing;
                at = console.Console.Marker - new Vector3(MathF.Sin(facing), 0, MathF.Cos(facing)) * ConsoleDistance;
                break;
        }
        var hands = HarnessActions.On(world);
        hands.Teleport(player, at);
        hands.Face(player, facing);
        return null;
    }
}
