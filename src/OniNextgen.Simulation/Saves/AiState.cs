using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Scripting;

namespace OniNextgen.Simulation;

// Task 7: brains, AI memory, melee, guns, bosses, dodges, routes, followers, tokens. Each brain is saved in its fighter's place (COMB); the
// systems' own state in their sections. Every generator is visited once, by the owner that made it.

public static partial class StateVisit
{
    /// <summary>A fighter a saved record cannot do without (a key, a member of a list): a file that names none is corrupt.</summary>
    internal static Fighter NeedFighter(this IStateVisitor v, Fighter? fighter) =>
        v.Fighter(fighter) ?? (v.Loading ? throw new SnapshotException("a record without its fighter") : fighter!);

    /// <summary>An angle the code wraps into (−π, π] by a loop that a huge or infinite value would never leave: the reader refuses one. Every angle kept is wrapped already, or small.</summary>
    internal static float Angle(this IStateVisitor v, float value, string what)
    {
        value = v.Float(value);
        return v.Loading && !(MathF.Abs(value) <= MaxAngle) ? throw new SnapshotException($"{what} is {value}") : value;
    }

    /// <summary>
    /// A position loops and casts walk towards: the reader refuses what is no place. Fighters have no kill plane, so one that left the level falls for ever at
    /// about -4 a tick; a float stops moving by that near -6.7e7, where its step passes 8. The limit is beyond that, so no fall reaches it.
    /// </summary>
    internal static Vector3 Spot(this IStateVisitor v, Vector3 value, string what)
    {
        value = v.Vec3(value);
        return v.Loading && !(MathF.Abs(value.X) <= MaxSpot && MathF.Abs(value.Y) <= MaxSpot && MathF.Abs(value.Z) <= MaxSpot) ? throw new SnapshotException($"{what} is {value}") : value;
    }

    private const float MaxAngle = 1000, MaxSpot = 1e9f;

    /// <summary>A place in a list of <paramref name="count"/>: the reader refuses one outside it.</summary>
    internal static int Index(this IStateVisitor v, int value, int count, string what) => v.Within(value, 0, count - 1, what);
}

public static partial class StateCodecs
{
    /// <summary>A path by value: a follower's may have been made on the fly (<see cref="ScriptedBrain.FlagPath"/>, an errand's) or moved by <see cref="PathFollower.Retarget"/>.</summary>
    public static PatrolPath Path(IStateVisitor v, PatrolPath? p)
    {
        uint id = v.UInt(p?.ObjectId ?? 0);
        string name = v.Str(p?.Name) ?? "";
        int patrol = v.Int(p?.PatrolId ?? 0);
        bool nearest = v.Bool(p?.ReturnToNearest ?? false);
        var points = new List<PathPoint>(p?.Points ?? Array.Empty<PathPoint>());
        v.List(points, Point);
        return p ?? new PatrolPath(id, name, patrol, nearest, points);
    }

    public static PathPoint Point(IStateVisitor v, PathPoint p)
    {
        var type = v.Enum(p.Type);
        int flag = v.Int(p.Flag), frames = v.Int(p.Frames);
        float distance = v.Float(p.Distance), angle = v.Float(p.Angle);
        var point = v.Vec3(p.Point);
        return new PathPoint(type, flag, frames, distance, angle, point, v.Int(p.Value));
    }

    public static NavRoute Route(IStateVisitor v, NavRoute? r)
    {
        var legs = new List<NavLeg>(r?.Legs ?? Array.Empty<NavLeg>());
        v.List(legs, Leg);
        if (v.Loading && legs.Count == 0) throw new SnapshotException("a route without a leg");
        var goal = v.Vec3(r?.Goal ?? default);
        float length = v.Float(r?.Length ?? 0);
        int version = v.Int(r?.Version ?? 0);
        return r ?? new NavRoute(legs, goal, length, version);
    }

    public static NavLeg Leg(IStateVisitor v, NavLeg l)
    {
        var graph = v.Tables.World.Nav.Graph;
        int room = v.Index(l.Room, graph.Rooms.Count, "a leg's room");
        int exit = v.Within(l.Exit, -1, graph.Connections.Count - 1, "a leg's exit");
        return new NavLeg(room, exit, v.Vec3(l.Crossing));
    }
}

public sealed partial class Fighter
{
    partial void VisitBrain(IStateVisitor v)
    {
        if (Brain is ScriptedBrain scripted) scripted.VisitState(v);
    }
}

public sealed partial class CombatWorld
{
    partial void VisitTokens(IStateVisitor v) => MeleeTokens.VisitState(v);
}

public sealed partial class ScriptedBrain
{
    internal void VisitState(IStateVisitor v)
    {
        v.Rng(_gunRandom);
        _fight.VisitState(v);
        Ai.VisitState(v);
        Melee.VisitState(v);
        Gun.VisitState(v);
        Boss.VisitState(v);
        Search.VisitState(v);
        Dodge.VisitState(v);
        _flagPull = v.Bool(_flagPull);
        _flagAngle = v.Float(_flagAngle);
        _band = v.OptEnum(_band);
        _fightMode = v.OptEnum(_fightMode);
        _retreatFrom = v.OptVec3(_retreatFrom);
        _retreatTo = v.OptVec3(_retreatTo);
        _currentIsJob = v.Bool(_currentIsJob);
        _restart = v.Bool(_restart);
        _arrived = v.Bool(_arrived);
        _melee = v.Bool(_melee);
        _lockKept = v.Bool(_lockKept);
        _alarmUntil = v.Int(_alarmUntil);
        _alarmRetryAt = v.Int(_alarmRetryAt);
        _switchAt = v.Int(_switchAt);
        _routeAt = v.Int(_routeAt);
        _chargeDetour = v.Bool(_chargeDetour);
        _friendBlockSince = v.Int(_friendBlockSince);
        _friendBlockSeen = v.Int(_friendBlockSeen);
        _sidestepSide = v.Int(_sidestepSide);
        _switchTarget = v.Fighter(_switchTarget);
        _mode = v.Enum(_mode);
        _errandTo = v.OptVec3(_errandTo);
        _leadTo = v.Vec3(_leadTo);
        _leadRetry = v.Int(_leadRetry);
        _jobLeader = v.Fighter(_jobLeader);
        _last = v.Enum(_last);
        Job = v.Ref(Job, StateCodecs.Path);
        Passive = v.Bool(Passive);
        IgnorePlayer = v.Bool(IgnorePlayer);
        Blind = v.Bool(Blind);
        Deaf = v.Bool(Deaf);
        Leader = v.Fighter(Leader);
        AlarmRuns = v.Int(AlarmRuns);
        ShotsFired = v.Int(ShotsFired);
        AlarmArrived = v.Int(AlarmArrived);
        AlarmGaveUp = v.Int(AlarmGaveUp);
        AlarmNoRoute = v.Int(AlarmNoRoute);
        GunRuns = v.Int(GunRuns);
        GunTimedOut = v.Int(GunTimedOut);
        GunNoRoute = v.Int(GunNoRoute);
        AlarmErrors = v.Int(AlarmErrors);
        Alarm = v.Console(Alarm);
        Activity = v.Str(Activity) ?? "";
        // A follower's constructor argument first, the closures as Watch wires them, then the state.
        Current = v.Ref(Current, FollowerState);
        _errand = v.Ref(_errand, FollowerState);
        _lead = v.Ref(_lead, FollowerState);
    }

    private PathFollower FollowerState(IStateVisitor v, PathFollower? f) => PathFollower.Item(v, f, _world, Character.Fighter, Watch);
}

public sealed partial class ScriptedBrains
{
    public void VisitState(IStateVisitor v)
    {
        static string Line(IStateVisitor s, string line) => s.Str(line) ?? "";
        v.List(_unsticks, Line);
        v.List(_pathErrors, Line);
        v.List(_wallRuns, Line);
        v.List(_friendlyFire, Line);
        v.List(_gunStats, Line);
        v.Map(_claims, static (s, item) => s.Item(item) ?? throw new SnapshotException("a claim on no item"), static (s, by) => s.NeedFighter(by), StateOrder.Items);
        v.Map(_onPlayer, static (s, f) => s.NeedFighter(f), static (s, on) =>
        {
            int hits = s.Int(on.Hits);
            return (hits, s.Int(on.Damage));
        }, StateOrder.Fighters);
    }
}

public sealed partial class SparringBrain
{
    internal void VisitState(IStateVisitor v)
    {
        v.Rng(_random);
        v.Queue(_presses, static (s, p) =>
        {
            int tick = s.Int(p.Tick);
            bool kick = s.Bool(p.Kick);
            var direction = s.Enum(p.Direction);
            return (tick, kick, direction, s.Bool(p.Crouch));
        });
        _nextAttack = v.Int(_nextAttack);
        _guardUntil = v.Int(_guardUntil);
        _getUpAt = v.Int(_getUpAt);
        _stepUntil = v.Int(_stepUntil);
        _judged = v.Int(_judged);
        _step = v.Enum(_step);
        _gun.VisitState(v);
        Activity = v.Str(Activity) ?? "";
        Forced = v.Fighter(Forced);
    }
}

public sealed partial class AiBrain
{
    internal void VisitState(IStateVisitor v)
    {
        v.Rng(Random);
        // In place: the constructor's, or the ones a Reset made. The same arguments either way.
        var knowledge = Knowledge;
        knowledge.VisitState(v);
        Knowledge = knowledge;
        var alert = Alert;
        alert.VisitState(v);
        Alert = alert;
        var unimportant = Unimportant;
        unimportant.VisitState(v);
        Unimportant = unimportant;
        _pursueDanger = v.Bool(_pursueDanger);
        _certain = v.Bool(_certain);
        _body = v.Bool(_body);
        _lookAround = v.Bool(_lookAround);
        _turned = v.Bool(_turned);
        _saidAlert = v.Bool(_saidAlert);
        _fought = v.Bool(_fought);
        _checkedBody = v.Bool(_checkedBody);
        _alarmed = v.Bool(_alarmed);
        _scanUntil = v.Int(_scanUntil);
        _alertLineAt = v.Int(_alertLineAt);
        _startledAt = v.Int(_startledAt);
        _pursueSay = v.Int(_pursueSay);
        _cowerSay = v.Int(_cowerSay);
        _tauntBody = v.Bool(_tauntBody);
        _hitTargetAt = v.Int(_hitTargetAt);
        _targetSince = v.Int(_targetSince);
        _meleeAt = v.Int(_meleeAt);
        _meleeBy = v.Fighter(_meleeBy);
        _scanBase = v.Angle(_scanBase, "a scan's base");
        _scanOffset = v.Angle(_scanOffset, "a scan's offset");
        _facing = v.Angle(_facing, "a facing");
        _play = v.OptEnum(_play);
        _known = v.Enum(_known);
        _position = v.Vec3(_position);
        _jobLocation = v.OptVec3(_jobLocation);
        State = v.Known(State);
        VisitFocus(v);
        CombatTarget = v.Fighter(CombatTarget);
        Clock = v.Int(Clock);
        Mode = v.Enum(Mode);
        Delay = v.Int(Delay);
        VisionDelay = v.Int(VisionDelay);
        LockedIn = v.Bool(LockedIn);
        AlarmRunning = v.Bool(AlarmRunning);
        Body = v.Fighter(Body);
        PanicUntil = v.Int(PanicUntil);
        CombatScriptDue = v.Bool(CombatScriptDue);
        AlarmScriptDue = v.Bool(AlarmScriptDue);
        Forced = v.Fighter(Forced);
        LookAt = v.Fighter(LookAt);
        InMelee = v.Bool(InMelee);
        PunchedAt = v.Int(PunchedAt);
        DeadTargetUntil = v.Int(DeadTargetUntil);
        WildShotDue = v.Bool(WildShotDue);
        LostSince = v.Int(LostSince);
        OutOfAmmoRan = v.Bool(OutOfAmmoRan);
        Activity = v.Str(Activity) ?? "";
        AlarmFightUntil = v.Int(AlarmFightUntil);
        AlarmDamage = v.Int(AlarmDamage);
    }

    private void VisitFocus(IStateVisitor v)
    {
        // The focus is one of the contacts, unless it was just forgotten: then it is kept by value.
        int place = v.Int(Focus is null ? -1 : Knowledge.PlaceOf(Focus) is >= 0 and var at ? at : -2);
        if (v.Loading && (place < -2 || place >= Knowledge.Contacts.Count)) throw new SnapshotException($"no contact {place}");
        Focus = place switch
        {
            -1 => null,
            -2 => AiContact.Item(v, v.Loading ? null : Focus),
            _ => Knowledge.Contacts[place],
        };
    }
}

public sealed partial class AiKnowledge
{
    internal void VisitState(IStateVisitor v) => v.List(_contacts, static (s, c) => AiContact.Item(s, c));

    internal int PlaceOf(AiContact contact) => _contacts.IndexOf(contact);
}

public sealed partial class AiContact
{
    /// <summary>A contact with its constructor's arguments, then its state.</summary>
    internal static AiContact Item(IStateVisitor v, AiContact? c)
    {
        var character = v.Fighter(c?.Character);
        int first = v.Int(c?.FirstPostedAt ?? 0);
        c ??= new AiContact(character, first);
        c.VisitState(v);
        return c;
    }

    internal void VisitState(IStateVisitor v)
    {
        LastKnown = v.Vec3(LastKnown);
        Strength = v.Enum(Strength);
        Highest = v.Enum(Highest);
        Kind = v.Enum(Kind);
        Priority = v.Enum(Priority);
        ChangedAt = v.Int(ChangedAt);
        EverDefinite = v.Bool(EverDefinite);
        HurtUs = v.Bool(HurtUs);
        HurtAt = v.Int(HurtAt);
    }
}

public sealed partial class AiAlert
{
    internal void VisitState(IStateVisitor v)
    {
        Level = v.Enum(Level);
        ChangedAt = v.Int(ChangedAt);
        FirstAlertedAt = v.Int(FirstAlertedAt);
        DecayTicks = v.Int(DecayTicks);
    }
}

public sealed partial class UnimportantCounter
{
    internal void VisitState(IStateVisitor v) => v.Map(_runs, static (s, key) => s.Int(key), static (s, r) =>
    {
        int last = s.Int(r.Last);
        return (last, s.Int(r.Run));
    }, StateOrder.Ints);
}

public sealed partial class MeleeAi
{
    internal void VisitState(IStateVisitor v)
    {
        v.Rng(_random);
        _self = v.Fighter(_self);
        _target = v.Fighter(_target);
        _tick = v.Int(_tick);
        _moveStart = v.Int(_moveStart);
        _pressTick = v.Int(_pressTick);
        _pressTransitions = v.Int(_pressTransitions);
        _maneuverEnd = v.Int(_maneuverEnd);
        _crouch = v.Bool(_crouch);
        _considered = v.Int(_considered);
        _blocking = v.Int(_blocking);
        _noticed = v.Bool(_noticed);
        _dodge = v.Bool(_dodge);
        _reacted = v.Bool(_reacted);
        _blockLow = v.Bool(_blockLow);
        Memory.VisitState(v);
        VisitCurrent(v);
        MoveIndex = v.Within(MoveIndex, 0, Current is { } current ? Math.Max(current.Moves.Count - 1, 0) : int.MaxValue, "a technique's move");   // the last move's end ends the technique
        Activity = v.Str(Activity) ?? "";
        LastReaction = v.Enum(LastReaction);
        Rolled = v.Int(Rolled);
        DodgeRolls = v.Int(DodgeRolls);
        Noticed = v.Int(Noticed);
        Dodges = v.Int(Dodges);
        Blocks = v.Int(Blocks);
        Passive = v.Bool(Passive);
        NeverBlock = v.Bool(NeverBlock);
        DazedUntil = v.Int(DazedUntil);
    }

    /// <summary>A technique is level data: by its list and its index in <see cref="Kit"/>.</summary>
    private void VisitCurrent(IStateVisitor v)
    {
        int list = v.Int(Current is null ? -1 : (int)Current.List);
        int index = v.Int(Current?.Index ?? 0);
        if (!v.Loading) return;
        if (list == -1)
        {
            Current = null;
            return;
        }
        var all = (MeleeList)list switch
        {
            MeleeList.Action => Kit?.Actions,
            MeleeList.Reaction => Kit?.Reactions,
            MeleeList.Spacing => Kit?.Spacing,
            _ => null,
        };
        Current = all?.FirstOrDefault(t => t.Index == index) ?? throw new SnapshotException($"no technique {index} in list {list}");
    }
}

public sealed partial class MeleeMemory
{
    internal void VisitState(IStateVisitor v)
    {
        v.Map(_usableAt, static (s, k) => s.Int(k), static (s, at) => s.Int(at), StateOrder.Ints);
        v.Map(_penalty, static (s, k) => s.Int(k), static (s, p) => s.Float(p), StateOrder.Ints);
    }
}

public sealed partial class MeleeTokens
{
    internal void VisitState(IStateVisitor v)
    {
        Count = v.Int(Count);
        Enabled = v.Bool(Enabled);
        Weights = v.Bool(Weights);
        v.Map(_fights, static (s, id) => s.Int(id), static (s, f) =>
        {
            var target = s.NeedFighter(f?.Target);
            var fight = f ?? new Fight(target);
            s.List(fight.Attackers, static (a, x) => a.NeedFighter(x));
            fight.InUse = s.Int(fight.InUse);
            return fight;
        }, StateOrder.Ints);
        // Each attacker's place points at its fight, which has just been read: by the fight's key.
        v.Map(_entries, static (s, f) => s.NeedFighter(f), (s, e) =>
        {
            int id = s.Int(e?.Fight.Target.Id ?? 0);
            var entry = e ?? new Entry(_fights.GetValueOrDefault(id) ?? throw new SnapshotException($"a token entry in no fight, {id}"));
            entry.Holds = s.Bool(entry.Holds);
            entry.ExpiresAt = s.Int(entry.ExpiresAt);
            return entry;
        }, StateOrder.Fighters);
        if (!v.Loading) return;
        // Every list member has its entry and the reverse: Hash, Leave and Step go from one to the other.
        foreach (var (id, fight) in _fights)
        {
            if (fight.Target.Id != id) throw new SnapshotException($"the fight of target {fight.Target.Id} is kept as {id}");
            foreach (var attacker in fight.Attackers)
                if (!_entries.TryGetValue(attacker, out var entry) || entry.Fight != fight) throw new SnapshotException($"fighter {attacker.Id} is in a fight without its entry");
        }
        foreach (var (attacker, entry) in _entries)
            if (entry.Fight.Attackers.Count(a => a == attacker) != 1) throw new SnapshotException($"fighter {attacker.Id} has an entry in a fight it is not in once");
    }
}

public sealed partial class GunAi
{
    internal void VisitState(IStateVisitor v)
    {
        _nextPull = v.Int(_nextPull);
        _burstShots = v.Int(_burstShots);
        _burstFired = v.Int(_burstFired);
        _switchUntil = v.Int(_switchUntil);
        _firing = v.Bool(_firing);
        _reloadPressed = v.Bool(_reloadPressed);
        _pickUpPressed = v.Bool(_pickUpPressed);
        _secondaryNext = v.Bool(_secondaryNext);
        _pullMode = v.Within(_pullMode, 0, 1, "a firing mode");
        _error = v.Float(_error);
        _groupTarget = v.Fighter(_groupTarget);
        Activity = v.Str(Activity) ?? "";
        WildShotDue = v.Bool(WildShotDue);
        Secondary = v.Enum(Secondary);
        SecondaryPulls = v.Int(SecondaryPulls);
        Pulls = v.Int(Pulls);
        Blocked = v.Int(Blocked);
        BlockedAt = v.Int(BlockedAt);
        ChargeStop = v.Float(ChargeStop);
    }
}

public sealed partial class GunSearch
{
    internal void VisitState(IStateVisitor v)
    {
        v.Set(_runRolled, static (s, id) => s.Int(id), StateOrder.Ints);
        // Null, or the roll: two bools by hand.
        Rolled = v.Bool(Rolled.HasValue) ? v.Bool(Rolled.GetValueOrDefault()) : null;
        Item = v.Item(Item);
        Since = v.Int(Since);
    }
}

public sealed partial class FireDodge
{
    internal void VisitState(IStateVisitor v)
    {
        v.Set(_alerted, static (s, id) => s.Int(id), StateOrder.Ints);
        _threatKey = v.Int(_threatKey);
        _threatSince = v.Int(_threatSince);
        _threatLast = v.Int(_threatLast);
        _dodgedKey = v.Int(_dodgedKey);
        _until = v.Int(_until);
        _side = v.Int(_side);
        _roll = v.Bool(_roll);
        _shootBack = v.Bool(_shootBack);
        _shooter = v.Fighter(_shooter);
        _direction = v.Vec2(_direction);
        Dodges = v.Int(Dodges);
        Activity = v.Str(Activity) ?? "";
    }
}

public sealed partial class BossMoves
{
    /// <summary>A special move is under way (the check's <c>boss-move</c> row, Task 12). <see cref="Activity"/> says the last one begun, and stays after it.</summary>
    internal bool Moving => _move != Move.None;

    internal void VisitState(IStateVisitor v)
    {
        v.Rng(random);   // its own: nobody else draws from it
        _move = v.Known(_move);
        _readyAt = v.Int(_readyAt);
        _teleportAt = v.Int(_teleportAt);
        _healAt = v.Int(_healAt);
        _moveAt = v.Int(_moveAt);
        _waitingSince = v.Int(_waitingSince);
        _transitions = v.Int(_transitions);
        Activity = v.Str(Activity) ?? "";
        Thunderbolts = v.Int(Thunderbolts);
        Fireballs = v.Int(Fireballs);
        Teleports = v.Int(Teleports);
        Powerups = v.Int(Powerups);
        TeleportWhy = v.Str(TeleportWhy) ?? "";
    }
}

public sealed partial class PathFollower
{
    /// <summary>
    /// A follower by value, the one codec of them (the brains', Task 9's errand of the player): its path, then, when loading, a new one wired by
    /// <paramref name="wire"/> (its events are what a brain or the world made them at run time), then its state.
    /// </summary>
    internal static PathFollower Item(IStateVisitor v, PathFollower? f, LevelWorld world, Fighter self, Action<PathFollower> wire)
    {
        var path = StateCodecs.Path(v, f?.Path);
        if (f is null)
        {
            f = new PathFollower(path, world.Data.Objects.Flags);
            wire(f);
        }
        f.VisitState(v, world, self);
        return f;
    }

    internal void VisitState(IStateVisitor v, LevelWorld world, Fighter self)
    {
        _wait = v.Int(_wait);
        _started = v.Bool(_started);
        _arrived = v.Bool(_arrived);
        _turned = v.Bool(_turned);
        _best = v.Float(_best);
        _stuck = v.Int(_stuck);
        Index = v.Within(Index, 0, Path.Points.Count, "a path's point");
        Finished = v.Bool(Finished);
        LockedIn = v.Bool(LockedIn);
        Mode = v.Enum(Mode);
        // Not empty between ticks: Step sets it for the tick it was asked, and only the next Step clears it.
        if (v.Bool(Firing.HasValue))
        {
            var at = v.Vec3(Firing.GetValueOrDefault().At);
            Firing = (at, v.Float(Firing.GetValueOrDefault().Spread));
        }
        else Firing = null;
        _task = v.Task(_task);
        Nav = v.Ref(Nav, (s, n) =>
        {
            if (n is null)
            {
                n = new NavMover(world, self);
                n.WallRun += () => WallRun?.Invoke();   // as Move's first use wires it
            }
            n.VisitState(s);
            return n;
        });
    }
}

public sealed partial class NavMover
{
    internal void VisitState(IStateVisitor v)
    {
        var graph = _world.Nav.Graph;
        v.List(_waypoints, static (s, w) => s.Vec2(w));
        _from = v.Vec2(_from);
        _goal = v.Vec3(_goal);
        _goalRoom = v.Within(_goalRoom, -1, graph.Rooms.Count - 1, "a goal's room");
        _refined = v.Bool(_refined);
        _plannedAt = v.Int(_plannedAt);
        _retryAt = v.Int(_retryAt);
        _best = v.Float(_best);
        _stall = v.Int(_stall);
        _wallTicks = v.Int(_wallTicks);
        _lastStep = v.Int(_lastStep);
        _wallFrom = v.Float(_wallFrom);
        _wallLogged = v.Bool(_wallLogged);
        _moved = v.Bool(_moved);
        _replan = v.Bool(_replan);
        _waitFrom = v.Int(_waitFrom);
        _yieldFrom = v.Int(_yieldFrom);
        _ignore = v.Fighter(_ignore);   // not through Ignore: NavSystem._targets is saved on its own
        State = v.Enum(State);
        Route = v.Ref(Route, StateCodecs.Route);
        Leg = v.Index(Leg, Route?.Legs.Count ?? int.MaxValue, "a route's leg");
        if (v.Loading && Route is not null && _goalRoom < 0) throw new SnapshotException("a route without its goal's room");
        // Only a refined route indexes by it without a guard (MoveEnd). A failed one has no waypoints and keeps the old number until the next Refine or Reset.
        Waypoint = v.Within(Waypoint, 0, _refined ? _waypoints.Count : int.MaxValue, "a route's waypoint");
        PathErrors = v.Int(PathErrors);
        Plans = v.Int(Plans);
        LastFailure = v.Enum(LastFailure);
        WaitingFor = v.Door(WaitingFor);
        YieldingTo = v.Fighter(YieldingTo);
    }
}

public sealed partial class NavSystem
{
    public void VisitState(IStateVisitor v)
    {
        v.Bools(_lets);
        v.Ints(_roomVersion);
        v.List(_changed, (s, room) => s.Index(room, Graph.Rooms.Count, "a changed room"));
        v.List(_queue, RequestState);
        v.Map(_hints, static (s, f) => s.NeedFighter(f), (s, room) => s.Index(room, Graph.Rooms.Count, "a room hint"), StateOrder.Fighters);
        v.List(_stamps, StampState);
        int footprints = v.Count(_footprints.Count);
        if (footprints != _footprints.Count) throw new SnapshotException($"{footprints} footprints for {_footprints.Count}");
        foreach (var f in _footprints) f.Solid = v.Bool(f.Solid);
        // Derived from the footprints alone: Patch reads the data's grid and each footprint's Solid, never the old patched grid.
        if (v.Loading)
        {
            _patched.Clear();
            foreach (int room in _footprints.Select(f => f.Room).Distinct()) Patch(room);
        }
        v.Map(_shunned, static (s, f) => s.NeedFighter(f), static (s, doors) =>
        {
            doors ??= new List<DoorState>();
            s.List(doors, static (d, door) => d.Door(door) ?? throw new SnapshotException("a shunned door that is none"));
            return doors;
        }, StateOrder.Fighters);
        v.Map(_targets, static (s, f) => s.NeedFighter(f), static (s, t) => s.NeedFighter(t), StateOrder.Fighters);
        _granted = v.Fighter(_granted);
        Version = v.Int(Version);
        BudgetLeft = v.Int(BudgetLeft);
        v.Map(_plans, static (s, f) => s.NeedFighter(f), static (s, n) => s.Int(n), StateOrder.Fighters);
    }

    private static Request RequestState(IStateVisitor v, Request r)
    {
        int tick = v.Int(r.Tick);
        var who = v.NeedFighter(r.Who);
        return new Request(tick, who, v.Int(r.Asked));
    }

    private CellStamp StampState(IStateVisitor v, CellStamp c)
    {
        int room = v.Index(c.Room, Graph.Rooms.Count, "a stamp's room");
        int cell = v.Index(c.Cell, Graph.Rooms[room].Grid?.Cells.Length ?? 0, "a stamp's cell");
        var who = v.NeedFighter(c.Who);
        return new CellStamp(room, cell, who, v.Bool(c.Moving));
    }
}

public sealed partial class AiSystem
{
    public void VisitState(IStateVisitor v) => v.List(_scripts, static (s, q) =>
    {
        var character = s.Character(q.Character) ?? (s.Loading ? throw new SnapshotException("a queued script of no character") : q.Character);
        string function = s.Str(q.Function) ?? "";
        return (character, function, s.Str(q.Origin) ?? "");
    });
}
