using System.Globalization;
using System.Numerics;
using OniNextgen.Formats.Templates;
using OniNextgen.Scripting;

namespace OniNextgen.Simulation;

/// <summary>
/// The body of a script-created AI (scripted-characters.md §6.1; R-Path; spec §7.3, §7.15; 5b-1 ruling "Where the AI
/// state lives"): a job (its CHAR patrol path, or idle) and a current state (the job, or a path an <c>ai2_dopath</c>
/// started), driven by its <see cref="AiBrain"/> (<see cref="Ai"/>). A finished path that is not the job returns to the
/// job; a finished job leaves the character idle where it stands. Each tick it asks the AI for its decision and carries
/// it out: on the job it walks its path (ReturnToNearest: from the nearest movement point when it comes back); a
/// pursuit's <see cref="AiDecision.MoveTo"/> is an errand (path <c>pursuit</c>, run or walk, arriving within
/// <see cref="AiBrain.ArriveDistance"/>; skipped points are logged as unsticks), a <see cref="AiDecision.Face"/> turns the
/// body. Combat (5b-4; ai.md §4.1): every <see cref="AiBrain.CombatCheckPeriod"/> ticks (and at once for a new target)
/// the CMBT band with its retreat variants (<see cref="CombatBands"/>) and <see cref="CombatChoice"/> pick the mode:
/// Shoot holds and fires with its <see cref="Gun"/> (R-AIWeapon, the line of fire, the wild first shot), Charge runs in
/// firing to a stop 20–80 units out, Stare aims without firing, Melee (the band's behaviour, or the melee switch asked
/// when it stands too close to shoot or has no usable gun) fights hand to hand; where the gun body would fight hand to
/// hand the melee body takes the tick. Hand to hand, beyond <see cref="MeleeSwitch.RouteBeyond"/> or without a clear line it
/// closes in by a route (an errand to the target, running), else its <see cref="Melee"/> body fights with the AI's MELE
/// profile; the token is returned whenever it is not fighting hand to hand. The melee body's block roll is the
/// fighter's block filter (never while panicking or a non-combatant, never while passive). A
/// <see cref="AiDecision.Play"/> (a startle, a taunt at a body) is started and played out before anything else; while
/// the AI panics the body has the panic varient (crouching instead when its class has no panic animations) and turns
/// away; the AI's callouts are said through <see cref="SoundState.Callout"/> (a melee taunt says the taunt line).
/// <c>ai2_attack</c> is the AI's forced target (<see cref="AiBrain.Force"/>): it fights it even on an IgnorePlayer
/// point. Knocked down without a target, it gets up the sparring brain's way. A revived character starts its job
/// again. R-Alarm (5a stand-in):
/// <c>ai2_doalarm</c>, or the AI's FindAlarm, sends it running to a console's marker (an errand like
/// <c>ai2_dopath</c>); on arrival it uses the console (<see cref="Consoles.Use"/>) and goes back to its job; after
/// <see cref="AlarmGiveUpTicks"/> ticks it gives up. R-Nav (5b-2): every path leg is routed (<see cref="PathFollower"/>
/// on <see cref="NavMover"/>); a pursuit's moving point keeps its errand and moves its goal; a pursuit errand with a
/// path error ends where the AI stands as if arrived (logged as <c>nopath</c>); skipped points and wall runs are logged;
/// the AI's pursuit checks measure route lengths (<see cref="AiBrain.PathDistance"/>); <c>ai2_movetoflag</c> is a
/// one-point errand like <c>ai2_dopath</c>; an alarm run goes to the console chosen by route length
/// (<see cref="ScriptedBrains.NearestAlarm"/>) and re-planned after a path error, three times a while apart; the fourth gives it up. It survives a fight-back (<see cref="AiBrain.TookDamage"/>).
/// </summary>
public sealed partial class ScriptedBrain : IBrain
{
    /// <summary>R-Alarm: an alarm run that has not reached its console after this many ticks is given up.</summary>
    public const int AlarmGiveUpTicks = 1200;

    /// <summary>The name of a pursuit's errand path (the unstick log names it).</summary>
    public const string PursuitPath = "pursuit";

    /// <summary>Closing in by a route that ended (arrived, or no route: a path error) is tried again after this many ticks; meanwhile it fights from where it is.</summary>
    public const int RouteRetryTicks = 60;

    /// <summary>
    /// <c>ai2_followme</c> (assumed; the original's distances are not known): a follower farther than
    /// <see cref="FollowStart"/> units from its leader goes to her by a route, running beyond <see cref="FollowRun"/>, and
    /// stops within <see cref="FollowStop"/> (the neutral talk's closest distance).
    /// </summary>
    public const float FollowStart = 50, FollowStop = 25, FollowRun = 80;

    /// <summary>A follower's route is moved to its leader's new position once she has moved this far from its goal.</summary>
    public const float FollowRetarget = 10;

    /// <summary>The name of a follower's route (the path error log names it).</summary>
    public const string FollowPath = "follow";

    /// <summary>Ruling "Seeds": the gun body's generator is seeded with the AI's seed XOR this (no draw from the AI's own).</summary>
    public const int GunSeedSalt = 0x5B4C;
    public const int BossSeedSalt = 0xB055;

    /// <summary>Ours (the user's decision, modern; ai.md §4.1): a friend in its line this long, it steps aside, for at most this long (ticks).</summary>
    public const int FriendSidestepAfter = 120, FriendSidestepTicks = 60;

    /// <summary>A sidestep carries on after its release, up to 17.8 units in the real classes (a ninja's, measured [D]): the ground is asked this far ahead.</summary>
    public const float FriendSidestepProbe = 20;

    /// <summary>The names of the no-gun chain's errands (the path error log names them).</summary>
    public const string GunPath = "getgun", RetreatPath = "retreat";

    /// <summary>Ruling "Retreat": the length of one leg, and how far from where it began it retreats at most (units).</summary>
    public const float RetreatStep = 100, RetreatMax = 1000;

    /// <summary>A run for a gun ends this close to it, inside <see cref="Pickups.Radius"/> (a pursuit's arrival distance would stop out of reach).</summary>
    public const float GunArrive = 6;

    /// <summary>R-Alarm [L]: an alarm run re-plans from where it stands after this many path errors; the next gives it up.</summary>
    public const int AlarmRepaths = 3;

    private readonly LevelWorld _world;
    private readonly SparringBrain _fight;
    private readonly bool _panicAnimations;
    private readonly Random _gunRandom;

    /// <summary>R-FireFlag: the trigger or reload key is down, and the current pull's angle from the flag (radians).</summary>
    private bool _flagPull;
    private float _flagAngle;
    private CombatRange? _band;
    private CombatMode? _fightMode;
    private Vector3? _retreatFrom, _retreatTo;
    private bool _currentIsJob, _restart, _arrived, _melee, _lockKept;
    private int _alarmUntil, _alarmRetryAt, _switchAt, _routeAt;
    private bool _chargeDetour;
    private int _friendBlockSince = -1, _friendBlockSeen = -1, _sidestepSide = 1;
    private Fighter? _switchTarget;
    private PathMovementMode _mode;
    private PathFollower? _errand, _lead;
    private Vector3? _errandTo;
    private Vector3 _leadTo;
    private int _leadRetry;
    private Fighter? _jobLeader;
    private AiState _last;

    public ScriptedBrain(LevelWorld world, ScriptCharacter character, SparringSettings fight)
    {
        _world = world;
        Character = character;
        // Ruling "Seeds": the sparring brain is kept only for R-Getup's get-up while it lies out of a fight.
        _fight = new SparringBrain(fight) { Candidate = _ => false };
        Ai = new AiBrain(AiProfile.For(character, world))
        {
            Body = character.Fighter, StartAlarm = StartAlarm, Speak = Say, CanPlay = CanPlay,
            // Ruling "Pursuit distance by path": route lengths with its own door rules; straight lines without navigation.
            PathDistance = world.Nav.Available ? (from, to, limit) => world.Nav.PathDistance(from, to, limit, character.Fighter) : null,
        };
        // Ruling "Composition": the melee body, with its own generator seeded from the AI's, at the world's difficulty.
        var fighter = character.Fighter;
        void Warn(string m) => world.Log.Report(new BslDiagnostic(BslSeverity.Warning, new SourcePos(character.Name, 0), m));
        var kit = Ai.Profile.Melee is { } melee ? MeleeKits.For(melee, fighter.Moves, Warn) : null;
        Melee = new MeleeAi(kit, new MeleeSettings(world.Difficulty), new SimRandom(Ai.Random.Next()))
        {
            Tokens = world.Combat.MeleeTokens,
            Ground = new MeleeGround(world.Combat.Level, world.Nav.Available ? world.Nav : null),
            Taunted = () => Ai.Say(AiVocalisation.Taunt),
        };
        fighter.BlockFilter = attacker => Melee.BlockRoll(fighter, attacker);
        // Ruling "Seeds": the gun body's generator, seeded without a draw from the AI's own.
        _gunRandom = new SimRandom(Ai.Profile.Seed ^ GunSeedSalt);
        Gun = new GunAi(new GunSettings(world.Difficulty), _gunRandom) { LineOfFire = GunSafety.ClearShot, World = world.Combat };
        Search = new GunSearch(_gunRandom);
        Dodge = new FireDodge(Ai.Profile.Class, _gunRandom);
        Boss = new BossMoves(new SimRandom(Ai.Profile.Seed ^ BossSeedSalt));
        var moves = character.Fighter.Moves;
        _panicAnimations = moves.Candidates(AnimationState.Standing, AnimationType.Stand, AnimationVarient.Panic)
            .Any(c => (c.Animation.Varient & AnimationVarient.Panic) != 0);
        if (character.Placement is { Job: CharacterJob.Patrol } placement)
        {
            if (world.Data.Characters.PathsById.TryGetValue(placement.PatrolId, out var path)) Job = path;
            else world.Log.Missing("path", placement.PatrolId.ToString(CultureInfo.InvariantCulture), new SourcePos(character.Name, 0));
        }
        StartJob();
    }

    public ScriptCharacter Character { get; }

    /// <summary>The AI: knowledge, alert and state machine (5b-1).</summary>
    public AiBrain Ai { get; }

    /// <summary>Its hand-to-hand body (5b-3): the AI's MELE profile compiled against its class.</summary>
    public MeleeAi Melee { get; }

    /// <summary>The melee switch's last answer: it fights its target hand to hand.</summary>
    public bool HandToHand => _melee;

    /// <summary>Its gun body (5b-4): R-AIWeapon with the line of fire, the wild shot and the difficulty's aim.</summary>
    public GunAi Gun { get; }

    /// <summary>The special attacks of the boss behaviours (ai.md §4.6).</summary>
    public BossMoves Boss { get; }

    /// <summary>Its no-gun chain's search (5b-4): GoForGunChance, the weapon it runs for, RunPickupChance.</summary>
    public GunSearch Search { get; }

    /// <summary>Its dodging of fire (5b-4, R-Dodge).</summary>
    public FireDodge Dodge { get; }

    /// <summary>The combat band of the last check (null outside combat).</summary>
    public CombatRange? Band => _band;

    /// <summary>What the combat body does since the last check (null outside combat).</summary>
    public CombatMode? FightMode => _fightMode;

    /// <summary>What the AI is doing.</summary>
    public AiState State => Ai.State;

    /// <summary>What the awareness indicator shows for it.</summary>
    public AiAwareness Awareness => Ai.Awareness;

    /// <summary>The job's path (null: the job is idle).</summary>
    public PatrolPath? Job { get; private set; }

    /// <summary>The path being followed (null: idle).</summary>
    public PathFollower? Current { get; private set; }

    /// <summary>
    /// The IgnorePlayer lock-in holds: the path being followed has it set, or the path that left the AI idle ended with
    /// it set; another path, a following, a revive or <c>ai2_idle</c> ends that (scripted-characters.md §6.1).
    /// </summary>
    public bool LockedIn => Current?.LockedIn ?? _lockKept;

    /// <summary>Whether <see cref="Current"/> is the job.</summary>
    public bool OnJob => Current is not null && _currentIsJob;

    /// <summary><c>ai2_passive</c>: it does not think (stands; refuses <c>ai2_dopath</c>). Scripts still move it.</summary>
    public bool Passive { get; set; }

    /// <summary><c>ai2_makeignoreplayer</c>: the player is never its opponent.</summary>
    public bool IgnorePlayer { get; set; }

    /// <summary><c>ai2_makeblind</c>: it sees nothing (hearing and being hurt still inform it).</summary>
    public bool Blind { get; set; }

    /// <summary><c>ai2_makedeaf</c>: it hears nothing (sight and being hurt still inform it).</summary>
    public bool Deaf { get; set; }

    /// <summary><c>ai2_followme</c>: the character it follows instead of a path (null: none).</summary>
    public Fighter? Leader { get; private set; }

    /// <summary><c>ai2_attack</c>: the AI's living forced target (<see cref="AiBrain.Forced"/>), or null.</summary>
    public Fighter? ForcedTarget => Ai.Forced is { Alive: true } forced ? forced : null;

    /// <summary>Whether it fights (the AI is in combat).</summary>
    public bool Fighting => Ai.State == AiState.Combat;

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

    /// <summary>Alarm runs it has started in this world (for the scenario lines).</summary>
    public int AlarmRuns { get; private set; }

    /// <summary>Shots it has fired in this world, whichever gun (for the scenario lines).</summary>
    public int ShotsFired { get; private set; }

    /// <summary>How its alarm runs ended, for the fight sweep: at the console, out of time, without a route.</summary>
    public int AlarmArrived { get; private set; }
    public int AlarmGaveUp { get; private set; }
    public int AlarmNoRoute { get; private set; }

    /// <summary>Its runs for a gun, and those that ended out of time or without a route (the fight sweep).</summary>
    public int GunRuns { get; private set; }
    public int GunTimedOut { get; private set; }
    public int GunNoRoute { get; private set; }

    /// <summary>The path errors of the alarm run in progress.</summary>
    public int AlarmErrors { get; private set; }

    /// <summary>The console of the alarm run in progress (<c>ai2_doalarm</c>), or null.</summary>
    public ConsoleState? Alarm { get; private set; }

    /// <summary>The errand of a pursuit in progress (path <see cref="PursuitPath"/>), or null.</summary>
    public PathFollower? Errand => _errand;

    /// <summary>
    /// For the labels: <c>path patrol_56 #3</c>, <c>glance 42</c>, <c>pursuit GoTo</c>, <c>look around 312</c>,
    /// <c>fight konoko</c> (shooting), <c>fight konoko · Punch_Cmbo #2</c> (hand to hand, with the melee activity),
    /// <c>close in konoko</c> (by a route), <c>make sure konoko</c>, <c>taunt</c>, <c>passive</c>, <c>idle</c>.
    /// </summary>
    public string Activity { get; private set; } = "idle";

    /// <summary>
    /// R-Path: <c>ai2_dopath</c> replaces the current state with <paramref name="path"/> from its first point (not the
    /// job). As in the original [L] this ends a fight or pursuit (<see cref="AiBrain.LeaveForPath"/>, knowledge kept):
    /// the melee body leaves its fight and returns its token, and a pursuit errand is dropped.
    /// </summary>
    public void DoPath(PatrolPath path)
    {
        EndAlarm();
        EndGunRun();
        Dodge.Reset();
        Ai.LookAt = null;
        Ai.LeaveForPath();
        Melee.Leave();
        Ai.InMelee = false;
        _melee = false;
        DropErrand();
        Follow(path);
        _currentIsJob = false;
    }

    /// <summary>
    /// <c>ai2_followme</c> (assumed from level 8, where the lobby's TCTF officers follow Konoko after a fight): replaces the
    /// current state with following <paramref name="leader"/>, ending a fight or pursuit as <see cref="DoPath"/> does.
    /// Following is not the job (<c>ai2_setjobstate</c> makes it so): a fight or pursuit returns to it; <c>ai2_dopath</c>,
    /// <c>ai2_movetoflag</c>, <c>ai2_doalarm</c> and <c>ai2_idle</c> end it, and so does the leader's death or removal.
    /// </summary>
    public void FollowMe(Fighter leader)
    {
        EndAlarm();
        EndGunRun();
        Dodge.Reset();
        Ai.LookAt = null;
        Ai.LeaveForPath();
        Melee.Leave();
        Ai.InMelee = false;
        _melee = false;
        DropErrand();
        Current = null;
        _lockKept = false;
        _currentIsJob = false;
        Leader = leader;
    }

    /// <summary>
    /// <c>ai2_idle</c> (AE's neuro only; assumed): the current state becomes standing idle where it is (no path, no
    /// following, no alarm run); the job is kept for <c>ai2_setjobstate</c>-free returns such as a revive.
    /// </summary>
    public void Idle()
    {
        EndAlarm();
        DropLead();
        Leader = null;
        Current = null;
        _lockKept = false;
        _currentIsJob = false;
    }

    /// <summary>
    /// <c>ai2_movetoflag</c> [L]: replaces the current state with a route to <paramref name="flag"/> (path
    /// <c>movetoflag &lt;id&gt;</c>: one MoveToFlag point, or MoveAndFaceFlag with <paramref name="face"/>, turning to the
    /// flag's facing on arrival), as <see cref="DoPath"/> does: once there it returns to its job.
    /// </summary>
    public void MoveToFlag(FlagObject flag, bool face) => DoPath(FlagPath(flag, face));

    /// <summary>The one-point path of <c>ai2_movetoflag</c> (an AI's or the player's).</summary>
    internal static PatrolPath FlagPath(FlagObject flag, bool face) =>
        new(0, $"movetoflag {flag.FlagId}", -1, false,
            new[] { new PathPoint(face ? PathPointType.MoveAndFaceFlag : PathPointType.MoveToFlag, Flag: flag.FlagId) });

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
        Ai.AlarmRunning = true;
        AlarmRuns++;
        AlarmErrors = 0;
        _alarmUntil = _world.Tick + AlarmGiveUpTicks;
    }

    /// <summary>R-Path: <c>ai2_setjobstate</c> makes the current state the job, keeping its progress.</summary>
    public void SetJobState()
    {
        if (Leader is not null && Current is null)
        {
            // Following becomes the job.
            Job = null;
            _jobLeader = Leader;
            _currentIsJob = true;
            return;
        }
        if (Current is null) return;
        Job = Current.Path;
        _jobLeader = null;
        _currentIsJob = true;
    }

    /// <summary>R-Death's revive: the next think starts the job again (the AI system resets the AI).</summary>
    internal void Restart() => _restart = true;

    /// <summary>
    /// R-FILM-PLAY [L]: the path being walked ends as if finished (its film is missing or refused): an errand returns
    /// to the job from its first point, the job leaves the character idle.
    /// </summary>
    public void EndPath()
    {
        EndAlarm();
        if (Current is null) return;
        if (!_currentIsJob && (Job is not null || _jobLeader is not null)) StartJob();
        else EndInIdle();
    }

    /// <summary>R-Path: no job to return to: it stands idle, an IgnorePlayer lock-in still set staying on (§6.1).</summary>
    private void EndInIdle()
    {
        _lockKept = Current?.LockedIn == true;
        Current = null;
    }

    /// <summary>R-FILM-PLAY [L]: knocked down during a path's film: back to the job from its first point (idle without one).</summary>
    public void ReturnToJob()
    {
        EndAlarm();
        StartJob();
    }

    public CombatIntent Think(CombatWorld world, Fighter self)
    {
        ShotsFired += self.LastFire.Shots;
        if (_restart)
        {
            _restart = false;
            EndAlarm();
            EndGunRun();
            Search.Reset();
            Dodge.Reset();
            DropErrand();
            Melee.Leave();
            StartJob();
        }
        if (Alarm is not null && (Ai.State == AiState.Combat || Passive || _world.AiPassive)) _alarmUntil++;   // the give-up clock counts running only
        if (Alarm is not null && _world.Tick >= _alarmUntil)
        {
            AlarmGaveUp++;
            EndAlarm();   // R-Alarm: too long, back to the job
            StartJob();
        }
        if (Passive || _world.AiPassive)
        {
            // Review Focus 1: a passive AI stops fighting (its technique, guard and token go) and never blocks by roll.
            Melee.Leave();
            Melee.Passive = true;
            Ai.InMelee = false;
            Gun.EndGroup();
            Gun.WildShotDue = false;
            EndGunRun();   // no claim held while it stands frozen, for however long
            Activity = "passive";
            return Still(CombatIntent.None);
        }
        Melee.Passive = false;
        DropFriendlyTarget(self);
        Current?.RunInstant(_world, self);
        bool lockedIn = LockedIn && ForcedTarget is null;
        var decision = Ai.Think(self, lockedIn, _arrived);
        _arrived = false;
        self.Controller.PanicVarient = decision.State == AiState.Panic && _panicAnimations;
        Melee.NeverBlock = decision.State == AiState.Panic || Ai.Profile.NonCombatant;   // [L]
        if (decision.Play is { } play) self.Controller.TryStart(play);
        if (IsStartle(self.Controller.Animation.Type) || self.Controller.Animation.Type == AnimationType.Taunt && decision.Fight is null)
        {
            // R-Startle [L]: the animation plays out before anything else; so does a taunt at a body (5b-3).
            Melee.Leave();
            Ai.InMelee = false;
            Activity = self.Controller.Animation.Type == AnimationType.Taunt ? "taunt" : "startle";
            return CombatIntent.None;
        }
        if (decision.State is AiState.Job or AiState.Alarm && _last != decision.State) Current?.Resume(self.Ground);   // back from a pursuit or fight
        _last = decision.State;
        if (decision.State != AiState.Job) DropLead();   // a follower's route is planned afresh after a fight
        if (decision.MoveTo is null && decision.Fight is null && !(decision.State == AiState.Combat && Search.Item is not null)) DropErrand();   // a gun run keeps its route through lost contact

        // Ruling "Dodging fire": never while lying, attacking, reloading or panicking.
        bool free = !lockedIn && decision.State != AiState.Panic && Reactions.StanceOf(self.Controller) != Stance.Fallen
                    && !MeleeAi.Attacking(self) && !self.Reloading;
        if (free && Dodge.Think(world, self, f => _world.Ai.Perceives(this, self, f), _melee && decision.Fight is not null,
                MeleeSwitch.UsableGun(self), Melee.Ground!, _world.Tick) is { } dodge)
        {
            LeaveMelee();
            Activity = Dodge.Activity;
            return dodge;
        }
        // Shooting back is part of its fight: not in another state, against a script's order, or at one it no longer perceives.
        if (free && decision.State == AiState.Combat && ForcedTarget is null && Dodge.ShootBackAt(_world.Tick) is { Alive: true } shooter
            && world.Fighters.Contains(shooter) && _world.Ai.Perceives(this, self, shooter) && MeleeSwitch.UsableGun(self)
            && Gun.Hold(self, shooter, _world.Tick) is { } back)
        {
            LeaveMelee();
            Activity = $"shoot back {_world.NameOf(shooter)}";
            return GunAi.OnGround(self, back, Melee.Ground!);
        }

        var target = decision.Fight;
        if (target is not null) return Fight(world, self, target);
        // Losing sight of its target does not end the run it is on: still the same combat.
        if (decision.State == AiState.Combat && Search.Item is not null && Ai.Focus?.Character is { Alive: true } lost)
            return NoGun(world, self, lost, _world.NameOf(lost));
        Melee.Leave();
        Ai.InMelee = false;
        _band = null;
        _fightMode = null;
        _switchTarget = null;   // back in combat the body chooses at once
        EndGunRun();
        if (decision.State != AiState.Combat)
        {
            // Once per combat: lost contact and making sure are still that combat.
            Search.Reset();
            _retreatFrom = _retreatTo = null;
        }
        Gun.WildShotDue = false;
        if (decision.Activity != "make sure") Gun.EndGroup();   // at the body the shot group goes on: its delays hold
        if (Reactions.StanceOf(self.Controller) == Stance.Fallen)
        {
            _fight.Forced = null;
            var intent = _fight.Think(world, self);
            Activity = _fight.Activity;
            return intent;
        }
        if (decision.Activity == "make sure" && Ai.DeadTarget is { } dead)
        {
            // [L] the original kept shooting the body for the class's DeadMakeSureDelay.
            Activity = $"make sure {_world.NameOf(dead)}";
            return (CanShoot(self) && Gun.Hold(self, dead, _world.Tick) is { } atBody ? (CombatIntent?)GunAi.OnGround(self, atBody, Melee.Ground!) : null) ?? new CombatIntent(new MovementIntent(Vector2.Zero, Face: decision.Face));
        }
        if (decision.MoveTo is { } to)
        {
            Activity = decision.Activity;
            return RunPickup(world, self, new CombatIntent(GoTo(self, to, decision.Run)));
        }
        if (decision.State == AiState.Job && Ai.LookAt is not null && decision.Face is { } look)
        {
            // [L] ai2_lookatchar / ai2_lookatme set only where it aims: its job path goes on (level 10's p1 needs its
            // pair out of the room before it locks the doors). The body turns to the character only where the path
            // neither moves nor turns it (no separate head aim, ai.md §9).
            var path = Still(Follow(self));
            if (path.Move.Moving || path.Move.Face is not null) return path;
            Activity = decision.Activity;
            return path with { Move = path.Move with { Face = look } };
        }
        if (decision.Face is not null || decision.State == AiState.Panic)
        {
            // R-Panic: a class without panic animations crouches where it stands.
            Activity = decision.Activity;
            bool crouch = decision.State == AiState.Panic && !_panicAnimations;
            return new CombatIntent(new MovementIntent(Vector2.Zero, Crouch: crouch, Face: decision.Face));
        }
        if (decision.State is not (AiState.Job or AiState.Alarm))
        {
            Activity = decision.Activity;   // a pursuit mode that stands still
            return CombatIntent.None;
        }
        return Still(Follow(self));
    }

    /// <summary>
    /// R-CreepStill [L]: in creep mode the AI holds crouch whenever it stands still, passive or on its job (the original
    /// adds the crouch key to a stopped AI's input too). Level 10's Shinatama (<c>ai2_setmovementmode ShinShin creep</c>
    /// after her set film) waits crouched until her cutscene; she used to stand (play-through 3).
    /// </summary>
    private CombatIntent Still(CombatIntent intent) =>
        Mode == PathMovementMode.Creep && !intent.Move.Moving && !intent.Move.Crouch
            ? intent with { Move = intent.Move with { Crouch = true } }
            : intent;

    /// <summary>
    /// Combat with <paramref name="target"/> (ai.md §4.1; rulings "Bands", "Behaviours of the bands", "The melee switch as
    /// the original asks it"): every <see cref="AiBrain.CombatCheckPeriod"/> ticks (a new target at once, restarting the
    /// bands and the shot group) the band and <see cref="CombatChoice"/> pick the mode; Shoot is R-AIWeapon
    /// (<see cref="GunAi.Hold"/>; where it would fight hand to hand, the melee body takes the tick), Charge runs in firing
    /// to the charge's stop, Stare aims, Melee fights hand to hand as in 5b-3, NoGun is the no-gun chain (<see cref="NoGun"/>).
    /// </summary>
    private CombatIntent Fight(CombatWorld world, Fighter self, Fighter target)
    {
        string name = _world.NameOf(target);
        float distance = Vector2.Distance(self.Ground, target.Ground);
        if (Ai.WildShotDue)
        {
            Gun.WildShotDue = true;
            Ai.WildShotDue = false;
        }
        if (target == Ai.Forced) Gun.WildShotDue = false;   // never at a forced target
        if (_world.Tick >= _switchAt || target != _switchTarget)
        {
            if (target != _switchTarget)
            {
                _band = null;
                Gun.EndGroup();
            }
            _switchAt = _world.Tick + AiBrain.CombatCheckPeriod;
            _switchTarget = target;
            var combat = Ai.Profile.Combat;
            var band = CombatBands.Next(combat, distance, _band);
            bool usable = MeleeSwitch.UsableGun(self);
            bool tooClose = usable && GunAi.TooClose(self, target, distance);
            var mode = CombatChoice.Choose(combat, band, usable, tooClose, Ai.SincePunched);
            if (mode != CombatMode.NoGun) EndGunRun();
            if (mode == CombatMode.Charge && (_fightMode != CombatMode.Charge || _band is null)) Gun.BeginCharge(self);
            (_band, _fightMode) = (band, mode);
            _melee = mode is CombatMode.Melee or CombatMode.NoGun;
            // Barabas's cannon by range (ai.md §4.6): his shoot band takes turns, his advance only lobs shells.
            var behaviour = combat.Behavior(band);
            Gun.Secondary = behaviour == CombatBehavior.BarabasShoot ? GunSecondary.Alternate
                : behaviour == CombatBehavior.BarabasAdvance ? GunSecondary.Always : GunSecondary.Never;
        }
        // A special attack under way plays out whatever the band has become.
        if (Boss.Going(self, target, _world.Tick) is { } going)
        {
            LeaveMelee();
            DropErrand();
            Activity = $"{Boss.Activity} {name}";
            return going;
        }
        if (Boss.Powerup(self, target, _world.Tick) is { } healing)   // R-BarabasHeal
        {
            LeaveMelee();
            DropErrand();
            Activity = $"{Boss.Activity} {name}";
            return healing;
        }
        switch (_fightMode)
        {
            case CombatMode.Thunderbolt when Boss.Thunderbolt(world, self, target, _world.Tick) is { } bolt:
                LeaveMelee();
                DropErrand();
                Activity = $"{Boss.Activity} {name}";
                return bolt;
            case CombatMode.Fireball when Boss.Fireball(world, self, target, _world.Tick) is { } ball:
                LeaveMelee();
                DropErrand();
                Activity = $"{Boss.Activity} {name}";
                return ball;
            case CombatMode.Teleport when Boss.Teleport(world, self, target, _world.Tick) is { } away:
                LeaveMelee();
                DropErrand();
                Activity = $"{Boss.Activity} {name}";
                return away;
            case CombatMode.BossAdvance:
                if (Advance(self, target, name) is { } advance) return advance;
                break;
            case CombatMode.Shoot:
                if (Shoot(self, target, name) is { } shot) return shot;
                break;
            case CombatMode.RunForAlarm:
                if (Ai.AlarmFightUntil < 0 && Ai.RunForAlarm()) return CombatIntent.None;   // not while it fights back
                if (Shoot(self, target, name) is { } holding) return holding;   // no console ready: it holds and fires
                break;
            case CombatMode.NoGun:
                return NoGun(world, self, target, name);
            case CombatMode.Charge:
                if (Charge(world, self, target, name, distance) is { } charge) return charge;
                break;
            case CombatMode.Stare when Reactions.StanceOf(self.Controller) != Stance.Fallen:   // lying: the melee body gets it up
                LeaveMelee();
                DropErrand();
                Activity = $"stare {name}";
                return Gun.Stare(self, target);
        }
        return FightHandToHand(world, self, target, name);
    }

    /// <summary>HoldAndFire: R-AIWeapon; null where it fights hand to hand this tick.</summary>
    private CombatIntent? Shoot(Fighter self, Fighter target, string name)
    {
        if (!CanShoot(self)) return null;
        if (Gun.Hold(self, target, _world.Tick) is not { } shot) return null;
        LeaveMelee();
        Activity = $"fight {name}";
        if (Gun.Activity == "close in")
        {
            // Beyond the weapon's range it comes by a route, never straight off a ledge; no route: it stands and aims.
            // R-CloseInFacing (ours, play-through 5): out of range it does not fire, so it faces the way its route goes. Facing
            // her, a move within 67.5° of ahead is the forward run along the facing: the route's side part was dropped, and
            // level 14's second ambusher ran into the wall beside door 36 until the door shut locked in front of him.
            var move = MovementIntent.None;
            if (_world.Tick >= _routeAt)
            {
                move = GoTo(self, target.Position, run: true);
                if (_errand is null) _routeAt = _world.Tick + RouteRetryTicks;
            }
            if (move.Moving && move.Face is null) move = move with { Face = Vector2.Normalize(move.Direction) };
            return shot with { Move = move };
        }
        // Barabas's band shots against a wall or a friend: he walks round for a line instead of staring at it (ours).
        if (Gun.Secondary != GunSecondary.Never && Gun.BlockedAt >= _world.Tick - 1 && _world.Tick >= _routeAt)
        {
            var round = GoTo(self, target.Position, run: false);
            if (_errand is null) _routeAt = _world.Tick + RouteRetryTicks;
            return shot with { Move = round };
        }
        DropErrand();
        if (SidestepFriend(self, target, shot) is { } aside) return shot with { Move = aside };
        return Melee.Ground is { } ground ? GunAi.OnGround(self, shot, ground) : shot;
    }

    /// <summary>
    /// A friend has stood in its line of fire for <see cref="FriendSidestepAfter"/> ticks: it steps across the line, aiming still,
    /// away from the friend, until the line clears or <see cref="FriendSidestepTicks"/> pass, then waits again. It never steps off
    /// a ledge: with no ground on either side it stays. Null: it stays where it is.
    /// </summary>
    private MovementIntent? SidestepFriend(Fighter self, Fighter target, CombatIntent shot)
    {
        var combat = _world.Combat;
        if (shot.AimPoint is not { } aim || Melee.Ground is not { } ground
            || GunSafety.FriendInLine(combat, self, target, self.Grip().Translation, aim, GunSafety.ShotCone(combat, self)) is not { } friend) return null;
        int tick = _world.Tick;
        if (_friendBlockSeen != tick - 1) _friendBlockSince = tick;
        _friendBlockSeen = tick;
        int held = tick - _friendBlockSince;
        if (held < FriendSidestepAfter) return null;
        if (held >= FriendSidestepAfter + FriendSidestepTicks)
        {
            _friendBlockSince = tick;
            return null;
        }
        var to = target.Ground - self.Ground;
        if (to.LengthSquared() < 1e-6f) return null;
        to = Vector2.Normalize(to);
        var across = new Vector2(-to.Y, to.X);
        if (held == FriendSidestepAfter) _sidestepSide = Vector2.Dot(friend.Ground - self.Ground, across) > 0 ? -1 : 1;
        for (int i = 0; i < 2; i++, _sidestepSide = -_sidestepSide)
        {
            var step = across * _sidestepSide * FriendSidestepProbe;
            if (ground.Walkable(self, self.Position, self.Position + new Vector3(step.X, 0, step.Y)))
                return new MovementIntent(across * _sidestepSide, Face: to, AnySideStart: true);
        }
        return null;
    }

    /// <summary>BarabasAdvance: he walks in by a route (his cannon is Heavy: no run [W]), lobbing shells when the line is clear; null where he fights hand to hand this tick.</summary>
    private CombatIntent? Advance(Fighter self, Fighter target, string name)
    {
        if (!CanShoot(self) || Gun.Fire(self, target, _world.Tick) is not { } fire) return null;
        LeaveMelee();
        var move = MovementIntent.None;
        if (_world.Tick >= _routeAt)
        {
            move = GoTo(self, target.Position, run: false);
            if (_errand is null) _routeAt = _world.Tick + RouteRetryTicks;
        }
        Activity = $"advance {name}";
        return fire with { Move = move };
    }

    /// <summary>
    /// FiringCharge: beyond the charge's stop it runs at the target firing (by a route beyond
    /// <see cref="MeleeSwitch.RouteBeyond"/> or without a clear line, retried after <see cref="RouteRetryTicks"/> when the
    /// route ends without bringing it near), within it it holds and fires; null where it fights hand to hand this tick.
    /// </summary>
    private CombatIntent? Charge(CombatWorld world, Fighter self, Fighter target, string name, float distance)
    {
        if (distance <= Gun.ChargeStop || !CanShoot(self)) return Shoot(self, target, name);
        if (Gun.Fire(self, target, _world.Tick) is not { } fire) return null;
        LeaveMelee();
        MovementIntent move;
        var to = target.Ground - self.Ground;
        var straight = new MovementIntent(to.LengthSquared() > 1e-6f ? Vector2.Normalize(to) : Vector2.Zero);
        // The straight run needs ground ahead (the fight sweep: a gunman charged over the edge of a vat at her across it):
        // where it has none it goes on by a route, as beyond the route distance, and stays on it until the charge stops.
        _chargeDetour = _chargeDetour && _errand is not null || !GunAi.OnGround(self, new CombatIntent(straight), Melee.Ground!).Move.Moving && straight.Moving;
        if (_chargeDetour || distance > MeleeSwitch.RouteBeyond || !LineOfSight.Clear(world.Level, self, target))
        {
            move = MovementIntent.None;
            if (_world.Tick >= _routeAt)
            {
                move = GoTo(self, target.Position, run: true);
                if (_errand is null) _routeAt = _world.Tick + RouteRetryTicks;   // arrived, or no route
            }
        }
        else
        {
            DropErrand();
            move = straight;
        }
        Activity = $"charge {name}";
        return fire with { Move = move };
    }

    /// <summary>
    /// Ruling "The no-gun chain": a run for a claimed gun (picked up once in reach; given up when the gun is gone, no longer
    /// usable, unreachable — a path error — or after <see cref="GunSearch.GiveUpTicks"/>); else, once per combat,
    /// GoForGunChance and the search; else the CMBT no-gun behaviour: Melee (the melee body), Retreat
    /// (<see cref="Retreat"/>), RunForAlarm (an alarm run; none ready: the melee body). Lying, the melee body gets it up;
    /// the run and the retreat go on from there.
    /// </summary>
    private CombatIntent NoGun(CombatWorld world, Fighter self, Fighter target, string name)
    {
        if (Reactions.StanceOf(self.Controller) == Stance.Fallen) return FightHandToHand(world, self, target, name);
        if (Search.Item is { } item)
        {
            bool late = _world.Tick - Search.Since > GunSearch.GiveUpTicks;
            if (late && !item.Gone) GunTimedOut++;
            if (item.Gone || !GunSearch.Usable(self, item.Weapon!) || late) EndGunRun();
            else if (self.PickingUp || Pickups.InReach(self, item))
            {
                LeaveMelee();
                DropErrand();
                Activity = $"get gun {item}";
                return Gun.PressPickUp(self, item);
            }
            else
            {
                var move = GoTo(self, Pickups.HandlePoint(item), run: true, GunPath, GunArrive);
                if (_arrived && !Pickups.InReach(self, item))
                {
                    GunNoRoute++;
                    EndGunRun();   // a path error ended the errand
                }
                else
                {
                    LeaveMelee();
                    Activity = $"get gun {item}";
                    return RunPickup(world, self, new CombatIntent(move));
                }
            }
        }
        else if (Search.Rolled is null && Search.Roll(Ai.Profile.Class.GoForGunChance)
                 && GunSearch.Find(world, self, Ai.PathDistance, i => _world.Brains.ClaimedByOther(i, self)) is { } found)
        {
            _world.Brains.Claim(found, self);
            Search.Take(found, _world.Tick);
            GunRuns++;
            return NoGun(world, self, target, name);
        }
        switch (Ai.Profile.Combat.NoGun)
        {
            case NoGunBehavior.Retreat:
                return Retreat(world, self, target, name);
            case NoGunBehavior.RunForAlarm when Ai.AlarmFightUntil < 0 && Ai.RunForAlarm():
                return CombatIntent.None;
        }
        return FightHandToHand(world, self, target, name);
    }

    internal void HashErrands(StateHasher h)
    {
        h.Add(AlarmErrors);
        h.Add(_alarmUntil);
        h.Add(_alarmRetryAt);
        h.Add(_switchAt);
        h.Add(_routeAt);
        h.Add(_chargeDetour ? 1 : 0);
        h.Add(_friendBlockSince);
        h.Add(_friendBlockSeen);
        h.Add(_sidestepSide);
        h.Add(_switchTarget?.Id ?? -1);
        h.Add(_retreatFrom ?? new Vector3(float.NaN));
        h.Add(_retreatTo ?? new Vector3(float.NaN));
    }

    /// <summary>The run for a gun ends: its errand goes and its claim is released.</summary>
    private void EndGunRun()
    {
        if (Search.Item is null) return;
        DropErrand();
        Search.Drop();
        _world.Brains.Release(Character.Fighter);
    }

    /// <summary>RunPickupChance [L]: running without a usable gun past a usable weapon in reach, once per item, it presses pickup.</summary>
    private CombatIntent RunPickup(CombatWorld world, Fighter self, CombatIntent intent)
    {
        if (!intent.Move.Moving || intent.Move.Walk || MeleeSwitch.UsableGun(self) || self.Controller.Animation.Has(AnimationFlags.NoAIPickup)) return intent;
        if (Pickups.Nearest(world, self) is not { Weapon: { } w } item || !GunSearch.Usable(self, w)
            || _world.Brains.ClaimedByOther(item, self)) return intent;
        return Search.RunPickup(item, Ai.Profile.Class.RunPickupChance) ? intent with { PickUp = true } : intent;
    }

    /// <summary>
    /// Ruling "Retreat": legs of <see cref="RetreatStep"/> straight away from the target (else ±45°, else ±90°) while the
    /// target is within the profile's medium range, at most <see cref="RetreatMax"/> in all; beyond the medium range it
    /// faces the target; at the end, or cornered (no walkable leg), it fights hand to hand.
    /// </summary>
    private CombatIntent Retreat(CombatWorld world, Fighter self, Fighter target, string name)
    {
        _retreatFrom ??= self.Position;
        float distance = Vector2.Distance(self.Ground, target.Ground);
        if (_world.Tick < _routeAt && _errand is not { Path.Name: RetreatPath }) return FightHandToHand(world, self, target, name);   // no route a moment ago
        if (_errand is { Path.Name: RetreatPath } && _retreatTo is { } to)
        {
            LeaveMelee();
            Activity = $"retreat {name}";
            return RunPickup(world, self, new CombatIntent(GoTo(self, to, run: true, RetreatPath)));
        }
        if (Vector3.Distance(self.Position, _retreatFrom.Value) >= RetreatMax) return FightHandToHand(world, self, target, name);
        if (distance >= Ai.Profile.Combat.MediumRange)
        {
            LeaveMelee();
            DropErrand();
            Activity = $"stare {name}";
            var face = target.Ground - self.Ground;
            return new CombatIntent(new MovementIntent(Vector2.Zero, Face: face.LengthSquared() > 1e-6f ? Vector2.Normalize(face) : null));
        }
        if (RetreatGoal(Melee.Ground!, self, target) is not { } goal) return FightHandToHand(world, self, target, name);
        _retreatTo = goal;
        LeaveMelee();
        Activity = $"retreat {name}";
        var leg = GoTo(self, goal, run: true, RetreatPath);
        if (_errand is null && Vector3.Distance(self.Position, goal) > AiBrain.ArriveDistance) _routeAt = _world.Tick + RouteRetryTicks;   // no route: cornered for now
        return RunPickup(world, self, new CombatIntent(leg));
    }

    /// <summary>Ruling "Retreat": the first walkable leg away from <paramref name="target"/>; null: cornered.</summary>
    public static Vector3? RetreatGoal(IMeleeGround ground, Fighter self, Fighter target, float step = RetreatStep)
    {
        var away = self.Ground - target.Ground;
        float baseAngle = away.LengthSquared() > 1e-6f ? MathF.Atan2(away.X, away.Y) : self.Facing + MathF.PI;
        foreach (float turn in new[] { 0f, 45, -45, 90, -90 })
        {
            float a = baseAngle + turn * MathF.PI / 180;
            var to = self.Position + new Vector3(MathF.Sin(a), 0, MathF.Cos(a)) * step;
            if (ground.Walkable(self, self.Position, to)) return to;
        }
        return null;
    }

    /// <summary>
    /// A target that a script's team change made no longer hostile either way (Review Focus 1): forgotten at once, so
    /// the trigger is released this tick. Not a forced target (the script's order stands), nor one that hurt it and is not
    /// friendly (a neutral it fights back: <see cref="AiSystem"/>'s rule for who can hurt it).
    /// </summary>
    private void DropFriendlyTarget(Fighter self)
    {
        if (Ai.CombatTarget is not { } target || target == Ai.Forced) return;
        if (Teams.Hostile(self.Team, target.Team) || Teams.Hostile(target.Team, self.Team)) return;
        if (Ai.Focus is { HurtUs: true } && !Teams.Friendly(self.Team, target.Team)) return;
        Ai.Forget(target);
    }

    /// <summary>A drawn gun and on its feet (disarmed or knocked down since the last check: the melee body has the tick).</summary>
    private static bool CanShoot(Fighter self) => self.Armed && Reactions.StanceOf(self.Controller) != Stance.Fallen;

    /// <summary>Not fighting hand to hand: the melee body leaves its fight (token returned).</summary>
    private void LeaveMelee()
    {
        Melee.Leave();
        Ai.InMelee = false;
    }

    /// <summary>
    /// Hand to hand (5b-3): by a route beyond <see cref="MeleeSwitch.RouteBeyond"/> or without a clear line (standing up
    /// first if it lies), else its melee body. A route that ends without bringing it near (no route: a path error, logged)
    /// is tried again after <see cref="RouteRetryTicks"/>; meanwhile the melee body fights from where it is (walking in
    /// where the ground allows).
    /// </summary>
    private CombatIntent FightHandToHand(CombatWorld world, Fighter self, Fighter target, string name)
    {
        Gun.EndGroup();
        Ai.InMelee = true;
        bool fallen = Reactions.StanceOf(self.Controller) == Stance.Fallen;
        if (!fallen && _world.Tick >= _routeAt
            && (Vector2.Distance(self.Ground, target.Ground) > MeleeSwitch.RouteBeyond || !LineOfSight.Clear(world.Level, self, target)))
        {
            Melee.Leave();
            Activity = $"close in {name}";
            var move = GoTo(self, target.Position, run: true);
            if (_errand is null) _routeAt = _world.Tick + RouteRetryTicks;   // arrived, or no route
            return RunPickup(world, self, new CombatIntent(move));
        }
        DropErrand();
        var intent = Melee.Think(world, self, target);
        Activity = $"fight {name} · {Melee.Activity}";
        return intent;
    }

    /// <summary>The job or the alarm run: one tick of <see cref="Current"/>; or following the leader.</summary>
    private CombatIntent Follow(Fighter self)
    {
        if (Leader is not null) return Lead(self, Leader);
        if (Current is null)
        {
            Activity = "idle";
            return CombatIntent.None;
        }
        if (Alarm is not null && _world.Tick < _alarmRetryAt) return CombatIntent.None;   // waits before planning again
        if (Alarm is { Ready: false })
        {
            EndAlarm();   // R-Alarm: used or switched off by someone else
            StartJob();
            Activity = Current?.Activity ?? "idle";
            return CombatIntent.None;
        }
        var move = Current.Step(_world, self);
        if (Current is null)
        {
            // A script of the path's ended the path (a missing film, say).
            Activity = "idle";
            return new CombatIntent(move);
        }
        if (Alarm is not null && Current.Nav is { State: NavMoveState.Failed } nav)
        {
            if (++AlarmErrors <= AlarmRepaths)
            {
                nav.Reset();   // R-Alarm [L]: re-plan from where it stands, a while later (a door shut for a moment)
                _alarmRetryAt = _world.Tick + RouteRetryTicks;
                return CombatIntent.None;
            }
            _world.Brains.ReportPathError(Character, Current.Path, Current.Index, Current.Nav);
            AlarmNoRoute++;
            EndAlarm();
            StartJob();
            Activity = Current?.Activity ?? "idle";
            return CombatIntent.None;
        }
        if (Current.Finished && Alarm is { } alarm)
        {
            // R-Alarm: arrived (or the point was skipped as stuck): use the console, then the job.
            AlarmArrived++;
            EndAlarm();
            StartJob();
            _world.Consoles.Use(self, alarm);
            Activity = $"alarm {alarm.Id}";
            return CombatIntent.None;
        }
        if (Current.Finished)
        {
            // R-Path: a finished path returns to the job (following, when that is the job); a finished job leaves it idle.
            if (!_currentIsJob && (Job is not null || _jobLeader is not null))
            {
                StartJob();
                if (Leader is not null) return Lead(self, Leader);
                move = Current!.Step(_world, self);
            }
            else EndInIdle();
        }
        Activity = Current?.Activity ?? "idle";
        return Current?.Firing is { } firing ? FireAtFlag(self, move, firing.At, firing.Spread) : new CombatIntent(move);
    }

    /// <summary>
    /// R-FireFlag: the path's fire point. Each pull aims anew within the point's spread (to either side of the flag, an
    /// inferred reading of the number); automatic weapons hold the trigger, others press it whenever ready; it reloads as
    /// a gunman does. Nothing is checked for friends in the way. Without a drawn weapon she only faces the flag.
    /// </summary>
    private CombatIntent FireAtFlag(Fighter self, MovementIntent move, Vector3 at, float spread)
    {
        var intent = new CombatIntent(move);
        if (self.Weapon is not { } weapon || !self.Armed) return intent;
        bool ready = weapon.Phase == WeaponPhase.Ready;
        if (ready && !_flagPull) _flagAngle = (float)(_gunRandom.NextDouble() * 2 - 1) * spread * MathF.PI / 180;
        var offset = at - self.Position;
        var (sin, cos) = MathF.SinCos(_flagAngle);
        var aim = self.Position + new Vector3(offset.X * cos + offset.Z * sin, offset.Y, offset.Z * cos - offset.X * sin);
        intent = intent with { AimPoint = aim };
        if (self.Reloading) return intent;
        if (weapon.Empty)
        {
            if (!weapon.CanReload(self.Inventory.Spares(weapon.Class.UsesCells))) return intent;
            _flagPull = !_flagPull;   // a press, then a release, until the reload begins
            return intent with { Reload = _flagPull };
        }
        _flagPull = (weapon.Class.Data.Flags & WeaponFlags.Automatic) != 0 || ready && !_flagPull;
        return intent with { Fire = _flagPull };
    }

    /// <summary>
    /// A pursuit's errand to <paramref name="to"/>; when the point moves, the errand keeps its route and moves its goal
    /// (ruling "Following" (c)). Its end is the AI's arrival, and so is a path error (ruling "Path errors": a locked door
    /// ends the chase where the AI stands, logged as <c>nopath</c>).
    /// </summary>
    private MovementIntent GoTo(Fighter self, Vector3 to, bool run, string name = PursuitPath, float arrive = AiBrain.ArriveDistance)
    {
        var mode = run ? PathMovementMode.Run : PathMovementMode.Walk;
        if (_errand is not null && _errand.Path.Name != name) DropErrand();
        if (_errand is null)
        {
            var path = new PatrolPath(0, name, -1, false, new[]
            {
                new PathPoint(PathPointType.MovementMode, Value: (int)mode),
                new PathPoint(PathPointType.MoveThroughPoint, Distance: arrive, Point: to),
            });
            _errand = new PathFollower(path, _world.Data.Objects.Flags);
            Watch(_errand);
            _errandTo = to;
        }
        else if (_errandTo != to)
        {
            _errand.Mode = mode;
            _errand.Retarget(to);
            _errandTo = to;
        }
        // Ruling "Avoidance": the one it chases is never stepped round nor stamped for its searches.
        if (_errand.Nav is { } mover) mover.Ignore = Ai.CombatTarget ?? Ai.Focus?.Character;
        var move = _errand.Step(_world, self);
        if (_errand.Nav is { State: NavMoveState.Failed } && !_errand.Finished)
        {
            _world.Brains.ReportPathError(Character, _errand.Path, _errand.Index, _errand.Nav);
            _arrived = true;
            DropErrand();
            return MovementIntent.None;
        }
        if (_errand.Finished)
        {
            _arrived = true;
            DropErrand();
        }
        return move;
    }

    /// <summary>
    /// <c>ai2_followme</c>: beyond <see cref="FollowStart"/> a route to the leader (path <see cref="FollowPath"/>, its goal
    /// moved with her), ending within <see cref="FollowStop"/>; a path error ends the route where it stands (logged) and
    /// is tried again after <see cref="RouteRetryTicks"/>. A leader that died or left the world ends the following: the
    /// character stands idle.
    /// </summary>
    private CombatIntent Lead(Fighter self, Fighter leader)
    {
        if (!leader.Alive || !_world.Combat.Fighters.Contains(leader))
        {
            DropLead();
            Leader = null;
            if (_jobLeader == leader) _jobLeader = null;
            Activity = "idle";
            return CombatIntent.None;
        }
        string name = _world.NameOf(leader);
        float distance = Vector2.Distance(self.Ground, leader.Ground);
        var mode = distance > FollowRun ? PathMovementMode.Run : PathMovementMode.Walk;
        if (_lead is null)
        {
            if (distance <= FollowStart || _world.Tick < _leadRetry)
            {
                Activity = $"follow {name}";
                return CombatIntent.None;
            }
            var path = new PatrolPath(0, FollowPath, -1, false, new[]
            {
                new PathPoint(PathPointType.MovementMode, Value: (int)mode),
                new PathPoint(PathPointType.MoveThroughPoint, Distance: FollowStop, Point: leader.Position),
            });
            _lead = new PathFollower(path, _world.Data.Objects.Flags);
            Watch(_lead);
            _leadTo = leader.Position;
        }
        else if (Vector3.Distance(_leadTo, leader.Position) > FollowRetarget)
        {
            _lead.Mode = mode;
            _lead.Retarget(leader.Position);
            _leadTo = leader.Position;
        }
        if (_lead.Nav is { } mover) mover.Ignore = leader;
        var move = _lead.Step(_world, self);
        Activity = $"follow {name}";
        if (_lead.Nav is { State: NavMoveState.Failed } && !_lead.Finished)
        {
            _world.Brains.ReportPathError(Character, _lead.Path, _lead.Index, _lead.Nav);
            DropLead();
            _leadRetry = _world.Tick + RouteRetryTicks;
            return CombatIntent.None;
        }
        if (_lead.Finished || distance <= FollowStop) DropLead();
        return new CombatIntent(move);
    }

    private void DropLead()
    {
        if (_lead?.Nav is { } mover)
        {
            mover.Ignore = null;
            mover.Reset();
        }
        _lead = null;
    }

    private static bool IsStartle(AnimationType type) =>
        type is AnimationType.StartleFw or AnimationType.StartleLt or AnimationType.StartleBk or AnimationType.StartleRt;

    /// <summary>R-Callouts: the AI's line at its feet.</summary>
    private void Say(string line) => _world.Sound.Callout(line, Character.Fighter.Position, Character.Fighter);

    /// <summary>R-Startle [L]: the class has an animation of <paramref name="type"/> from where it stands.</summary>
    private bool CanPlay(AnimationType type)
    {
        var c = Character.Fighter.Controller;
        return Character.Fighter.Moves.Candidates(c.State, type, c.Varient).Count > 0;
    }

    /// <summary>
    /// Ends the pursuit errand. Its mover forgets the chase target and the doors it gave up (both are kept per character
    /// in <see cref="NavSystem"/>), so a door jammed during the chase counts again for later routes and pursuit checks.
    /// </summary>
    private void DropErrand()
    {
        if (_errand?.Nav is { } mover)
        {
            mover.Ignore = null;
            mover.Reset();
        }
        _errand = null;
        _errandTo = null;
    }

    /// <summary>FindAlarm: a run to the nearest ready alarm console, as <c>ai2_doalarm</c> without one (false: none).</summary>
    private bool StartAlarm()
    {
        if (_world.Brains.NearestAlarm(Character.Fighter) is not { } console) return false;
        DoAlarm(console);
        return true;
    }

    private void EndAlarm()
    {
        Alarm = null;
        Ai.AlarmRunning = false;
    }

    private void StartJob()
    {
        Current = null;
        _lockKept = false;
        if (Job is not null) Follow(Job);
        DropLead();
        Leader = _jobLeader;
        _currentIsJob = true;
    }

    private void Follow(PatrolPath path)
    {
        DropLead();
        Leader = null;
        _lockKept = false;
        Current = new PathFollower(path, _world.Data.Objects.Flags) { Mode = _mode };
        Watch(Current);
    }

    /// <summary>The logs of a path being followed: unsticks (straight only), 4-error skips and wall runs.</summary>
    private void Watch(PathFollower follower)
    {
        follower.Unstuck += (p, index) => _world.Brains.ReportUnstuck(Character, p, index);
        follower.PathSkipped += (p, index) => _world.Brains.ReportPathError(Character, p, index, follower.Nav);
        follower.WallRun += () => _world.Brains.ReportWallRun(Character, follower.Activity);
    }
}

/// <summary>
/// The scripted brains' commands and bookkeeping (R-Path, R-Alarm): <c>ai2_dopath</c>, <c>ai2_doalarm</c>,
/// <c>ai2_movetoflag</c>, <c>ai2_setjobstate</c>, <c>ai2_setmovementmode</c>, <c>ai2_makeignoreplayer</c>,
/// <c>ai2_passive</c> (and its names <c>chr_neutral</c>, <c>chr_freeze</c>), <c>ai2_allpassive</c> and <c>ai2_attack</c>
/// (<see cref="AiBrain.Force"/>); demo D3 (ai.md §3.2): <c>ai2_kill</c>, <c>ai2_followme</c>, <c>ai2_idle</c>,
/// <c>ai2_lookatme</c>, <c>ai2_makeblind</c>, <c>ai2_makedeaf</c>, <c>ai2_makeaware</c> and <c>ai2_forget</c>. Commands on a character without a scripted brain (the player) do nothing, as most
/// <c>ai2_*</c> commands ignore her [L]; <c>ai2_movetoflag</c> moves her under <c>ai2_takecontrol 1</c>
/// (<see cref="LevelWorld.MovePlayerTo"/>). A revived character's brain restarts its job; every path point skipped walking straight is logged as
/// <c>unstick &lt;character&gt; &lt;path&gt; #&lt;point&gt;</c> (the ruling "Routes": 5b's first path-finding test set),
/// every path error that skips a point or ends a pursuit as <c>nopath &lt;character&gt; &lt;path&gt; #&lt;point&gt;</c>
/// and every wall run (R-Nav, ruling "Wall runs") as <c>wallrun &lt;character&gt; &lt;activity&gt;</c>.
/// </summary>
public sealed partial class ScriptedBrains : ILevelSystem
{
    /// <summary>The <c>ai2_setmovementmode</c> names, in <see cref="PathMovementMode"/> order [L].</summary>
    public static readonly IReadOnlyList<string> ModeNames =
        new[] { "by_alert_level", "stop", "crouch", "creep", "walk_noaim", "walk", "run_noaim", "run" };

    private readonly LevelWorld _world;
    private readonly List<string> _unsticks = new(), _pathErrors = new(), _wallRuns = new(), _friendlyFire = new();
    private readonly Dictionary<WorldItem, Fighter> _claims = new();
    private readonly Dictionary<string, string> _pathErrorWhy = new(StringComparer.Ordinal);
    private readonly Dictionary<Fighter, (int Hits, int Damage)> _onPlayer = new();
    private readonly List<string> _gunStats = new();

    public ScriptedBrains(LevelWorld world)
    {
        _world = world;
        world.Characters.Revived += c => (c.Brain as ScriptedBrain)?.Restart();
        world.Characters.Removed += c =>
        {
            Release(c.Fighter);
            if (c.Brain is ScriptedBrain { Gun.Pulls: > 0 } or ScriptedBrain { AlarmRuns: > 0 }) Report(_gunStats, GunStat(c));
        };
    }

    /// <summary>Every <c>unstick …</c> line so far.</summary>
    public IReadOnlyList<string> Unsticks => _unsticks;

    /// <summary>Every <c>nopath …</c> line so far.</summary>
    public IReadOnlyList<string> PathErrors => _pathErrors;

    /// <summary>Every <c>wallrun …</c> line so far.</summary>
    public IReadOnlyList<string> WallRuns => _wallRuns;

    /// <summary>Every <c>friendlyfire &lt;shooter&gt; &lt;victim&gt;</c> line so far: an AI's shot hurt a friend of it, once per pair.</summary>
    public IReadOnlyList<string> FriendlyFire => _friendlyFire;

    /// <summary>
    /// What a scripted AI has done with its gun, for the scenario checks: <c>gunstat g0 pulls 4 shots 9 hits 2 damage 12 dodges 1
    /// alarms 0 mode Shoot</c> (trigger pulls, its weapon's shots, shots that hit the player and their damage, dodges and shoot-backs,
    /// alarm runs, its mode now). Reported when such an AI leaves the world.
    /// </summary>
    public string GunStat(ScriptCharacter c)
    {
        var brain = (ScriptedBrain)c.Brain;
        var on = _onPlayer.GetValueOrDefault(c.Fighter);
        return $"gunstat {c.Name} pulls {brain.Gun.Pulls} shots {brain.ShotsFired} hits {on.Hits} damage {on.Damage} " +
               $"dodges {brain.Dodge.Dodges} alarms {brain.AlarmRuns} mode {brain.FightMode?.ToString() ?? "-"}" +
               (brain.Boss.TeleportWhy != "-" || brain.Boss.Thunderbolts + brain.Boss.Fireballs > 0 ? $" boss {brain.Boss.Thunderbolts}/{brain.Boss.Fireballs}/{brain.Boss.Teleports} ({brain.Boss.TeleportWhy})" : "");
    }

    /// <summary>The guns AIs run for (ruling "The no-gun chain"): no other AI chases one.</summary>
    public IReadOnlyDictionary<WorldItem, Fighter> GunClaims => _claims;

    public void Claim(WorldItem item, Fighter by) => _claims[item] = by;

    /// <summary>Claimed by another AI that can still go for it: a dead one's claim counts for nothing.</summary>
    public bool ClaimedByOther(WorldItem item, Fighter self) => _claims.TryGetValue(item, out var by) && by != self && by.Alive;

    public void Release(Fighter by)
    {
        foreach (var item in _claims.Where(c => c.Value == by).Select(c => c.Key).ToList()) _claims.Remove(item);
    }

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
                // The nearest ready alarm console by route [L]; none: nothing happens.
                console = NearestAlarm(ch.Fighter);
            }
            else if (_world.Consoles.WithId(id).FirstOrDefault() is not { } first)
            {
                c.Missing("console", id.ToString(CultureInfo.InvariantCulture));
                return;
            }
            else console = first.Ready ? first : null;   // an inactive or used console is no alarm to run to [L]
            if (console is not null) brain.DoAlarm(console);
        }));
        // [L] dump_docs: an AI is sent along a route to the flag (an errand, as ai2_dopath); the player only under
        // ai2_takecontrol 1 (else a console line and nothing); "setfacing" turns it to the flag's facing on arrival.
        commands.Register("ai2_movetoflag", $"{Who} flag_id:int [setfacing:string{{\"setfacing\"}} | ]", c =>
        {
            if (_world.Characters.Find(c.Arg(0)) is not { } ch)
            {
                c.Missing("character", c.Str(0));
                return CommandResult.Done();
            }
            if (!_world.Data.Objects.Flags.TryGetValue(c.Int(1), out var flag))
            {
                c.Missing("flag", c.Int(1).ToString(CultureInfo.InvariantCulture));
                return CommandResult.Done();
            }
            bool face = c.Has(2) && c.Str(2) == "setfacing";
            if (ch.Brain is ScriptedBrain brain) brain.MoveToFlag(flag, face);
            else if (ch.Fighter == _world.Player)
            {
                if (_world.TakeControl) _world.MovePlayerTo(flag, face);
                else c.Warn("cannot move player character without first using ai2_takecontrol 1");
            }
            return CommandResult.Done();
        });
        // ai2_kill (assumed from levels 8, 14 and 18: one AI by name or script id, or with no argument every AI; corpses
        // set dressing and cutscene deaths): it dies as by chr_set_health 0 (its die function runs, its weapon drops, the
        // death animation plays), whatever its flags. The player is never killed by it.
        commands.Register("ai2_kill", "[ai_name:string | script_id:int | ]", c =>
        {
            if (!c.Has(0))
            {
                foreach (var ch in _world.Characters.All.Where(ch => ch.Brain is ScriptedBrain && ch.Fighter.Alive).ToList())
                    ch.Fighter.SetHealth(0);
                return CommandResult.Done();
            }
            return With(c, (ch, _) => ch.Fighter.SetHealth(0));
        });
        // Assumed from the name and its callers (level 8's BarabasNorth and the like, then his rifle-varient flight): his own
        // cannon, wherever it lies, comes back to his hands. Held already, or carried off by someone: nothing.
        commands.Register("ai2_barabbas_retrievegun", Who, c => With(c, (ch, _) =>
        {
            var self = ch.Fighter;
            if (self.Weapon is { } held && (held.Class.Data.Flags & WeaponFlags.BarabbasWeapon) != 0) return;
            var gun = _world.Combat.Items.Where(i => !i.Gone && i.Weapon is { } w && (w.Class.Data.Flags & WeaponFlags.BarabbasWeapon) != 0)
                .OrderBy(i => Vector3.DistanceSquared(i.Position, self.Position)).FirstOrDefault();
            if (gun is not null) self.RetrieveWeapon(gun);
        }));
        commands.Register("ai2_followme", Who, c => With(c, (ch, brain) =>
        {
            if (brain.Passive) c.Warn($"{ch.Name} is passive, cannot use ai2_followme");
            else if (_world.Player is { } player) brain.FollowMe(player);
        }));
        commands.Register("ai2_idle", Who, c => With(c, (_, brain) => brain.Idle()));
        commands.Register("ai2_makeblind", $"{Who} on_off:int{{0 | 1}}", c => With(c, (_, brain) => brain.Blind = c.Int(1) != 0));
        commands.Register("ai2_makedeaf", $"{Who} on_off:int{{0 | 1}}", c => With(c, (_, brain) => brain.Deaf = c.Int(1) != 0));
        commands.Register("ai2_makeaware", $"{Who} {Who}", c => With(c, (ch, brain) =>
        {
            if (_world.Characters.Find(c.Arg(1)) is not { } target) c.Missing("character", c.Str(1));
            else if (target.Fighter != ch.Fighter)
                brain.Ai.MakeAware(target.Fighter, Teams.Hostile(ch.Fighter.Team, target.Fighter.Team) || Teams.Hostile(target.Fighter.Team, ch.Fighter.Team));
        }));
        // ai2_forget (assumed: the data only uses the one-argument form): the AI forgets everything it knows.
        commands.Register("ai2_forget", $"{Who} [forget_name:string | forget_id:int | ]", c => With(c, (_, brain) =>
        {
            if (!c.Has(1)) brain.Ai.ForgetAll();
            else if (_world.Characters.Find(c.Arg(1)) is { } other) brain.Ai.Forget(other.Fighter);
        }));
        commands.Register("ai2_lookatme", Who, c => With(c, (_, brain) => brain.Ai.LookAt = _world.Player));
        commands.Register("ai2_attack", $"{Who} [target_name:string | target_script_id:int]", c => With(c, (_, brain) =>
        {
            if (_world.Characters.Find(c.Arg(1)) is { } target) brain.Ai.Force(target.Fighter);
            else c.Missing("character", c.Str(1));
        }));
    }

    public void Step(LevelPhase phase)
    {
        if (phase != LevelPhase.Perception) return;
        foreach (var shot in _world.Combat.Shots)
            if (shot.Damage > 0 && shot.Owner is { } owner && owner != shot.Victim && _world.Characters.Of(owner) is { Brain: ScriptedBrain } c
                && Teams.Friendly(owner.Team, shot.Victim.Team))
                ReportFriendlyFire(c, shot.Victim);
        foreach (var shot in _world.Combat.Shots)
            if (shot.Victim == _world.Player && shot.Owner is { } shooter)   // an invincible player's hits count too
            {
                var on = _onPlayer.GetValueOrDefault(shooter);
                _onPlayer[shooter] = (on.Hits + 1, on.Damage + shot.Damage);
            }
        if (_claims.Count == 0) return;
        foreach (var item in _claims.Where(c => !c.Value.Alive).Select(c => c.Key).ToList()) _claims.Remove(item);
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
                       | (brain.OnJob ? 1 << 11 : 0) | (brain.HandToHand ? 1 << 12 : 0) | (brain.Blind ? 1 << 13 : 0)
                       | (brain.Deaf ? 1 << 14 : 0) | (brain.Current is null && brain.LockedIn ? 1 << 15 : 0));
            hasher.Add(brain.Leader?.Id ?? -1);
            hasher.Add(brain.ForcedTarget?.Id ?? -1);
            hasher.Add(brain.Alarm?.Id ?? -1);
            hasher.Add(brain.Errand?.Index ?? -1);
            Hash(hasher, brain.Current?.Nav);
            Hash(hasher, brain.Errand?.Nav);
            brain.Melee.Hash(hasher);
            hasher.Add((int?)brain.Band ?? -1);
            hasher.Add((int?)brain.FightMode ?? -1);
            brain.Gun.Hash(hasher);
            brain.Boss.Hash(hasher);
            brain.Search.Hash(hasher);
            brain.Dodge.Hash(hasher);
            brain.HashErrands(hasher);
        }
        foreach (var (item, by) in _claims.OrderBy(c => c.Key.Id))
        {
            hasher.Add(item.Id);
            hasher.Add(by.Id);
        }
    }

    private static void Hash(StateHasher hasher, NavMover? mover)
    {
        if (mover is null) hasher.Add(-1);
        else mover.Hash(hasher);
    }

    /// <summary>
    /// R-Alarm (ruling "Alarm runs" [L]): the nearest ready alarm console for <paramref name="who"/> by route length
    /// within its combat profile's alarm search distance (the built-in profile's for a character without one); consoles
    /// without a route, or beyond it, are skipped; equal lengths go to the nearer by line, then to the first in object
    /// order. Without navigation: by straight distance within the search distance. Null: none.
    /// </summary>
    public ConsoleState? NearestAlarm(Fighter who)
    {
        float limit = (_world.Characters.Of(who)?.Brain as ScriptedBrain)?.Ai.Profile.Combat.Alarm.SearchDistance
                      ?? CombatProfile.BuiltIn.Alarm.SearchDistance;
        ConsoleState? best = null;
        float bestPath = float.PositiveInfinity, bestLine = float.PositiveInfinity;
        foreach (var console in _world.Consoles.All)
        {
            if (!console.IsAlarm || !console.Ready) continue;
            float line = Vector3.Distance(who.Position, console.Console.Marker);
            float? path = _world.Nav.Available ? _world.Nav.PathDistance(who.Position, console.Console.Marker, limit, who)
                : line <= limit ? line : null;
            if (path is not { } d || d > bestPath || d == bestPath && line >= bestLine) continue;
            (best, bestPath, bestLine) = (console, d, line);
        }
        return best;
    }

    /// <summary>
    /// How many living scripted AIs attack <paramref name="target"/> hand to hand now: their melee body fights it and an
    /// attack or throw of theirs plays (<see cref="MeleeAi.Attacking"/>; ruling D8: at most the target's tokens, 2).
    /// </summary>
    public int Attackers(Fighter target) => _world.Characters.All.Count(c =>
        c.Fighter.Alive && c.Brain is ScriptedBrain brain && brain.Melee.Target == target && MeleeAi.Attacking(c.Fighter));

    /// <summary>The ruling "Routes": a skipped point is logged and kept.</summary>
    internal void ReportUnstuck(ScriptCharacter character, PatrolPath path, int index) =>
        Report(_unsticks, $"unstick {character.Name} {path.Name} #{index}");

    /// <summary>The ruling "Path errors": a point skipped after four path errors, or a pursuit ended by one.</summary>
    internal void ReportPathError(ScriptCharacter character, PatrolPath path, int index, NavMover? nav = null)
    {
        string line = $"nopath {character.Name} {path.Name} #{index}";
        var at = character.Fighter.Position;
        if (nav is not null && !_pathErrorWhy.ContainsKey(line))
            _pathErrorWhy[line] = string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"{nav.LastFailure} from {at.X:0},{at.Y:0},{at.Z:0} to {nav.Goal.X:0},{nav.Goal.Y:0},{nav.Goal.Z:0} tick {_world.Tick}");
        Report(_pathErrors, line);
    }

    /// <summary>Why each <c>nopath</c> line first happened (the fight sweep's triage): the planner's failure, from where, to where.</summary>
    public IReadOnlyDictionary<string, string> PathErrorWhy => _pathErrorWhy;

    /// <summary>The ruling "Wall runs": 60 ticks of moving into a wall without progress, once per point.</summary>
    internal void ReportWallRun(ScriptCharacter character, string activity) =>
        Report(_wallRuns, $"wallrun {character.Name} {activity}");

    /// <summary>An AI's shot hurt a friend of it (splash included), once per pair.</summary>
    internal void ReportFriendlyFire(ScriptCharacter shooter, Fighter victim)
    {
        string line = $"friendlyfire {shooter.Name} {_world.NameOf(victim)}";
        if (!_friendlyFire.Contains(line)) Report(_friendlyFire, line);
    }

    private void Report(List<string> lines, string line)
    {
        lines.Add(line);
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
