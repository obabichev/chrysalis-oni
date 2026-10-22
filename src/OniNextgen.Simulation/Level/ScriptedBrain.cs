using System.Globalization;
using System.Numerics;
using OniNextgen.Formats.Templates;
using OniNextgen.Scripting;

namespace OniNextgen.Simulation;

/// <summary>
/// The brain of a script-created AI in 5a (scripted-characters.md §6.1; R-Path, R-StandIn; spec §7.3, §7.15): a job
/// (its CHAR patrol path, or idle) and a current state (the job, or a path an <c>ai2_dopath</c> started). A finished
/// path that is not the job returns to the job; a finished job leaves the character idle where it stands. Unless it is
/// locked into its path (IgnorePlayer points) or passive, it fights the nearest hostile character within range and in
/// sight (R-ClearLine: no wall or shut door between them) with the sparring brain (the player only while it does not
/// ignore her; <c>ai2_attack</c> forces a target until it dies), suspending the path; once no hostile has been in range for <see cref="ResumeTicks"/> ticks the path goes on
/// (ReturnToNearest: from the nearest movement point). Knocked down, it gets up the sparring brain's way. A revived
/// character starts its job again. R-Alarm (5a stand-in): <c>ai2_doalarm</c> sends it running straight to a console's
/// marker (an errand like <c>ai2_dopath</c>); on arrival it uses the console (<see cref="Consoles.Use"/>) and goes back
/// to its job; after <see cref="AlarmGiveUpTicks"/> ticks it gives up. Real perception and path finding are
/// milestone 5b.
/// </summary>
public sealed class ScriptedBrain : IBrain
{
    /// <summary>R-StandIn: ticks without a hostile in range before the path resumes.</summary>
    public const int ResumeTicks = 180;

    /// <summary>R-Alarm: an alarm run that has not reached its console after this many ticks is given up.</summary>
    public const int AlarmGiveUpTicks = 1200;

    private readonly LevelWorld _world;
    private readonly SparringBrain _fight;
    private bool _currentIsJob, _fighting, _restart;
    private int _lastHostile, _alarmUntil;
    private PathMovementMode _mode;
    private Fighter? _self;

    public ScriptedBrain(LevelWorld world, ScriptCharacter character, SparringSettings fight)
    {
        _world = world;
        Character = character;
        // R-ClearLine (5a stand-in for 5b's perception): it notices only characters it can see.
        _fight = new SparringBrain(fight)
        {
            Candidate = f => !(IgnorePlayer && f == world.Player) && (_self is null || LineOfSight.Clear(world.Combat.Level, _self, f)),
        };
        if (character.Placement is { Job: CharacterJob.Patrol } placement)
        {
            if (world.Data.Characters.PathsById.TryGetValue(placement.PatrolId, out var path)) Job = path;
            else world.Log.Missing("path", placement.PatrolId.ToString(CultureInfo.InvariantCulture), new SourcePos(character.Name, 0));
        }
        StartJob();
    }

    public ScriptCharacter Character { get; }

    /// <summary>The job's path (null: the job is idle).</summary>
    public PatrolPath? Job { get; private set; }

    /// <summary>The path being followed (null: idle).</summary>
    public PathFollower? Current { get; private set; }

    /// <summary>Whether <see cref="Current"/> is the job.</summary>
    public bool OnJob => Current is not null && _currentIsJob;

    /// <summary><c>ai2_passive</c>: it does not think (stands; refuses <c>ai2_dopath</c>). Scripts still move it.</summary>
    public bool Passive { get; set; }

    /// <summary><c>ai2_makeignoreplayer</c>: the player is never its opponent.</summary>
    public bool IgnorePlayer { get; set; }

    /// <summary><c>ai2_attack</c>: the character it fights until that one dies, whatever its team, distance or lock-in.</summary>
    public Fighter? ForcedTarget { get; set; }

    /// <summary>Whether it is fighting (or waiting for its opponent to come back) instead of following its path.</summary>
    public bool Fighting => _fighting;

    /// <summary>How it moves on its paths (path type 7, <c>ai2_setmovementmode</c>; a new path starts with it).</summary>
    public PathMovementMode Mode
    {
        get => Current?.Mode ?? _mode;
        set
        {
            _mode = value;
            if (Current is not null) Current.Mode = value;
        }
    }

    /// <summary>The console of the alarm run in progress (<c>ai2_doalarm</c>), or null.</summary>
    public ConsoleState? Alarm { get; private set; }

    /// <summary>For the labels: <c>path patrol_56 #3</c>, <c>fight konoko</c>, <c>passive</c>, <c>idle</c>.</summary>
    public string Activity { get; private set; } = "idle";

    /// <summary>R-Path: <c>ai2_dopath</c> replaces the current state with <paramref name="path"/> from its first point (not the job).</summary>
    public void DoPath(PatrolPath path)
    {
        Alarm = null;
        Follow(path);
        _currentIsJob = false;
    }

    /// <summary>
    /// R-Alarm: replaces the current state with a run (path <c>alarm &lt;id&gt;</c>: run mode, then the console's marker),
    /// which ends with the console's use; given up after <see cref="AlarmGiveUpTicks"/> ticks.
    /// </summary>
    public void DoAlarm(ConsoleState console)
    {
        var path = new PatrolPath(0, $"alarm {console.Id}", -1, false, new[]
        {
            new PathPoint(PathPointType.MovementMode, Value: (int)PathMovementMode.Run),
            new PathPoint(PathPointType.MoveToPoint, Point: console.Console.Marker),
        });
        Follow(path);
        _currentIsJob = false;
        Alarm = console;
        _alarmUntil = _world.Tick + AlarmGiveUpTicks;
    }

    /// <summary>R-Path: <c>ai2_setjobstate</c> makes the current state the job, keeping its progress.</summary>
    public void SetJobState()
    {
        if (Current is null) return;
        Job = Current.Path;
        _currentIsJob = true;
    }

    /// <summary>R-Death's revive: the next think starts the job again (and forgets any fight).</summary>
    internal void Restart() => _restart = true;

    /// <summary>
    /// R-FILM-PLAY [L]: the path being walked ends as if finished (its film is missing or refused): an errand returns
    /// to the job from its first point, the job leaves the character idle.
    /// </summary>
    public void EndPath()
    {
        Alarm = null;
        if (Current is null) return;
        if (!_currentIsJob && Job is not null) StartJob();
        else Current = null;
    }

    /// <summary>R-FILM-PLAY [L]: knocked down during a path's film: back to the job from its first point (idle without one).</summary>
    public void ReturnToJob()
    {
        _fighting = false;
        Alarm = null;
        StartJob();
    }

    public CombatIntent Think(CombatWorld world, Fighter self)
    {
        if (_restart)
        {
            _restart = false;
            _fighting = false;
            ForcedTarget = null;
            Alarm = null;
            StartJob();
        }
        if (Alarm is not null && _world.Tick >= _alarmUntil)
        {
            Alarm = null;   // R-Alarm: too long, back to the job
            StartJob();
        }
        if (ForcedTarget is { Alive: false }) ForcedTarget = null;
        if (Passive || _world.AiPassive)
        {
            Activity = "passive";
            return CombatIntent.None;
        }
        _fight.Forced = ForcedTarget;
        _self = self;
        Current?.RunInstant(_world, self);
        bool lockedIn = Current?.LockedIn == true && ForcedTarget is null;
        if (lockedIn) _fighting = false;
        var opponent = lockedIn ? null : _fight.Opponent(world, self);
        bool fallen = Reactions.StanceOf(self.Controller) == Stance.Fallen;
        if (opponent is not null)
        {
            _fighting = true;
            _lastHostile = world.Tick;
        }
        if (fallen || _fighting && opponent is not null)
        {
            var intent = _fight.Think(world, self);
            Activity = opponent is null ? _fight.Activity : $"fight {_world.NameOf(opponent)}";
            return intent;
        }
        if (_fighting)
        {
            if (world.Tick - _lastHostile < ResumeTicks)
            {
                Activity = "fight (no opponent)";
                return CombatIntent.None;
            }
            _fighting = false;
            Current?.Resume(self.Ground);
        }
        if (Current is null)
        {
            Activity = "idle";
            return CombatIntent.None;
        }
        var move = Current.Step(_world, self);
        if (Current.Finished && Alarm is { } alarm)
        {
            // R-Alarm: arrived (or the point was skipped as stuck): use the console, then the job.
            Alarm = null;
            StartJob();
            _world.Consoles.Use(self, alarm);
            Activity = $"alarm {alarm.Id}";
            return CombatIntent.None;
        }
        if (Current.Finished)
        {
            // R-Path: a finished path returns to the job; a finished job leaves it idle.
            if (!_currentIsJob && Job is not null)
            {
                StartJob();
                move = Current!.Step(_world, self);
            }
            else Current = null;
        }
        Activity = Current?.Activity ?? "idle";
        return new CombatIntent(move);
    }

    private void StartJob()
    {
        Current = null;
        if (Job is not null) Follow(Job);
        _currentIsJob = true;
    }

    private void Follow(PatrolPath path)
    {
        Current = new PathFollower(path, _world.Data.Objects.Flags) { Mode = _mode };
        Current.Unstuck += (p, index) => _world.Brains.ReportUnstuck(Character, p, index);
    }
}

/// <summary>
/// The scripted brains' commands and bookkeeping (R-Path, R-StandIn, R-Alarm): <c>ai2_dopath</c>, <c>ai2_doalarm</c>,
/// <c>ai2_setjobstate</c>, <c>ai2_setmovementmode</c>, <c>ai2_makeignoreplayer</c>, <c>ai2_passive</c> (and its names
/// <c>chr_neutral</c>, <c>chr_freeze</c>), <c>ai2_allpassive</c> and <c>ai2_attack</c>. Commands on a character without
/// a scripted brain (the player) do nothing, as most <c>ai2_*</c> commands ignore her [L]. A revived character's brain
/// restarts its job; every skipped path point is logged as <c>unstick &lt;character&gt; &lt;path&gt; #&lt;point&gt;</c>
/// (the ruling "Routes": 5b's first path-finding test set).
/// </summary>
public sealed class ScriptedBrains : ILevelSystem
{
    /// <summary>The <c>ai2_setmovementmode</c> names, in <see cref="PathMovementMode"/> order [L].</summary>
    public static readonly IReadOnlyList<string> ModeNames =
        new[] { "by_alert_level", "stop", "crouch", "creep", "walk_noaim", "walk", "run_noaim", "run" };

    private readonly LevelWorld _world;
    private readonly List<string> _unsticks = new();

    public ScriptedBrains(LevelWorld world)
    {
        _world = world;
        world.Characters.Revived += c => (c.Brain as ScriptedBrain)?.Restart();
        // Review Focus 4: a character that leaves the world is nobody's forced target any more.
        world.Characters.Removed += gone =>
        {
            foreach (var c in world.Characters.All)
                if (c.Brain is ScriptedBrain brain && brain.ForcedTarget == gone.Fighter) brain.ForcedTarget = null;
        };
    }

    /// <summary>Every <c>unstick …</c> line so far.</summary>
    public IReadOnlyList<string> Unsticks => _unsticks;

    public void Register(CommandRegistry commands)
    {
        const string Who = "[ai_name:string | script_id:int]";
        commands.Register("ai2_dopath", $"{Who} path_name:string", c => With(c, (ch, brain) =>
        {
            if (brain.Passive) c.Warn($"{ch.Name} is passive, cannot use ai2_dopath");
            else if (!_world.Data.Characters.PathsByName.TryGetValue(c.Str(1), out var path)) c.Missing("path", c.Str(1));
            else brain.DoPath(path);
        }));
        commands.Register("ai2_setjobstate", Who, c => With(c, (_, brain) => brain.SetJobState()));
        commands.Register("ai2_setmovementmode", $"{Who} mode:string", c => With(c, (_, brain) =>
        {
            int mode = ModeNames.ToList().IndexOf(c.Str(1));
            if (mode < 0) c.Error($"unknown movement mode '{c.Str(1)}'");
            else brain.Mode = (PathMovementMode)mode;
        }));
        commands.Register("ai2_makeignoreplayer", $"{Who} on_off:int{{0 | 1}}", c => With(c, (_, brain) => brain.IgnorePlayer = c.Int(1) != 0));
        foreach (var name in new[] { "ai2_passive", "chr_neutral", "chr_freeze" })
            commands.Register(name, $"{Who} passive:int{{0 | 1}}", c => With(c, (_, brain) => brain.Passive = c.Int(1) != 0));
        commands.Register("ai2_allpassive", "passive:int{0 | 1}", c =>
        {
            _world.AllPassive = c.Int(0) != 0;
            return CommandResult.Done();
        });
        commands.Register("ai2_doalarm", $"{Who} [console_id:int | ]", c => With(c, (ch, brain) =>
        {
            if (brain.Passive)
            {
                c.Warn($"{ch.Name} is passive, cannot use ai2_doalarm");
                return;
            }
            int id = c.Has(1) ? c.Int(1) : 0;
            ConsoleState? console;
            if (id == 0)
            {
                // The nearest ready alarm console [L]; none: nothing happens.
                console = _world.Consoles.All.Where(k => k.IsAlarm && k.Ready)
                    .MinBy(k => Vector3.DistanceSquared(k.Console.Marker, ch.Fighter.Position));
            }
            else if (_world.Consoles.WithId(id).FirstOrDefault() is not { } first)
            {
                c.Missing("console", id.ToString(CultureInfo.InvariantCulture));
                return;
            }
            else console = first.Ready ? first : null;   // an inactive or used console is no alarm to run to [L]
            if (console is not null) brain.DoAlarm(console);
        }));
        commands.Register("ai2_attack", $"{Who} [target_name:string | target_script_id:int]", c => With(c, (_, brain) =>
        {
            if (_world.Characters.Find(c.Arg(1)) is { } target) brain.ForcedTarget = target.Fighter;
            else c.Missing("character", c.Str(1));
        }));
    }

    public void Step(LevelPhase phase)
    {
    }

    public void Hash(StateHasher hasher)
    {
        hasher.Add(_world.AllPassive ? 1 : 0);
        foreach (var c in _world.Characters.All)
        {
            if (c.Brain is not ScriptedBrain brain) continue;
            hasher.Add(c.Index);
            hasher.Add(brain.Current?.Path.Name);
            hasher.Add(brain.Current?.Index ?? -1);
            hasher.Add((int)brain.Mode | (brain.Passive ? 1 << 8 : 0) | (brain.IgnorePlayer ? 1 << 9 : 0) | (brain.Fighting ? 1 << 10 : 0)
                       | (brain.OnJob ? 1 << 11 : 0));
            hasher.Add(brain.ForcedTarget?.Id ?? -1);
            hasher.Add(brain.Alarm?.Id ?? -1);
        }
    }

    /// <summary>The ruling "Routes": a skipped point is logged and kept.</summary>
    internal void ReportUnstuck(ScriptCharacter character, PatrolPath path, int index)
    {
        string line = $"unstick {character.Name} {path.Name} #{index}";
        _unsticks.Add(line);
        _world.Log.Output?.Invoke(line);
    }

    /// <summary>R-Name: the command's character (argument 0) with its scripted brain; the player and others without one are left alone.</summary>
    private CommandResult With(CommandContext call, Action<ScriptCharacter, ScriptedBrain> action)
    {
        if (_world.Characters.Find(call.Arg(0)) is not { } c) call.Missing("character", call.Str(0));
        else if (c.Brain is ScriptedBrain brain) action(c, brain);
        return CommandResult.Done();
    }
}
