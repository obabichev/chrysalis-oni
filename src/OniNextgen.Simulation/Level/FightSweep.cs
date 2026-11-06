using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using OniNextgen.Scripting;

namespace OniNextgen.Simulation;

/// <summary>
/// The fight sweep (scripts/fights-check.sh; level-completion.md §4): what makes <see cref="ObjectiveDriver"/> stop and let
/// the AIs fight before it kills them, and what watches them while they do. Before the driver kills a hostile character
/// nobody has fought yet, she is moved to a <see cref="Spot"/> in its sight and stays <see cref="StopTicks"/> ticks
/// (a <see cref="Stop"/>): the first half she stands, the second she taps a pistol at it, as a player would draw their
/// fire and their dodges. She is invincible and unstoppable, so the level's script chain goes on; with
/// <see cref="StandAt"/> she is neither from that stop on and stands still until she dies (the second pass, seconds
/// survived). Everything is read off the world after each tick, nothing feeds back into the simulation except her being
/// there and her shots, so the same run gives the same <see cref="Lines"/> apart from the tick cost.
/// </summary>
public sealed class FightSweep
{
    /// <summary>How long one stop lasts (ticks), and how long of it she only stands there.</summary>
    public const int StopTicks = 600, HoldTicks = 300;

    /// <summary>A stop may end this early when nobody hostile is left near her.</summary>
    public const int ShortestStop = 60;

    /// <summary>Hostile characters within this of her count as fought when a stop ends (units).</summary>
    public const float StopRadius = 250;

    /// <summary>The second pass ends after this long if she still stands (ticks).</summary>
    public const int StandLimit = 7200;

    /// <summary>Seeing her and doing nothing for this long is reported (ticks), and seeing her without a shot or a blow.</summary>
    public const int IdleLimit = 300, SilentLimit = 480;

    /// <summary>More route plans than this in one <see cref="PlanWindow"/> ticks is reported as re-planning.</summary>
    public const int PlanLimit = 60, PlanWindow = 600;

    /// <summary>How far an AI watching her may be for the idle checks (units).</summary>
    public const float WatchDistance = 300;

    /// <summary>How far she may be pushed from a stop's spot before she is put back (units).</summary>
    public const float PinDistance = 12;

    /// <summary>What she taps at them (light: the fight lasts; with no end of ammunition, so she never reloads).</summary>
    private const string Pistol = "w1_tap";

    private const int WatchPeriod = 10;
    private static readonly float[] SpotDistances = { 80, 50, 120, 30, 160 };

    private sealed class Stat
    {
        public int Team, Shots, Her, HerDamage, Friend, Neutral, Enemy, Dodges, AlarmRuns, AlarmArrived, AlarmGaveUp, AlarmNoRoute,
            GunRuns, GunTimedOut, GunNoRoute, Falls, Story, IdleMax, IdleRun, SilentMax, SilentRun, PlansMax, PlansLast, SilentShots;
        public int LineWall, LineFriend, LineClear;
        public float MaxFall;
        public string IdleWhat = "", SilentWhat = "", FallWhat = "", AirWhat = "", Died = "";
        public Vector3 WatchedAt, FloorAt;
        public bool Armed, AliveAtTakeoff;
    }

    private readonly Dictionary<string, Stat> _stats = new(StringComparer.Ordinal);
    // Fighters by Id (Task 12): a restored world is a new one, and the sweep goes on in it.
    private readonly HashSet<int> _fought = new();
    private readonly SortedDictionary<string, int> _teamShots = new(StringComparer.Ordinal);
    private readonly List<string> _kills = new(), _stops = new(), _falls = new(), _displaced = new(), _storyLog = new();
    private readonly SortedDictionary<string, int> _herBy = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, int> _standBy = new(StringComparer.Ordinal);
    private readonly HashSet<string> _seen = new(StringComparer.Ordinal);
    private readonly List<long> _costs = new();
    private int _worstTick;
    private long _worstCost;
    private LevelWorld? _world;
    private IReadOnlySet<string> _loses = new HashSet<string>(), _wins = new HashSet<string>();
    private int _stopIndex = -1, _stopTick, _stopHitsBefore, _stopDamageBefore, _hitsHer, _damageHer, _standStart = -1, _standHits, _shotAt, _storyHitsHer, _storyShots;
    private string _focusName = "";
    private int _focus = -1;
    private Vector3 _spot;
    private int _fallDeaths;
    private int _lastHealth;

    /// <summary>Stand from this stop on (the second pass); null: invincible throughout.</summary>
    public int? StandAt { get; init; }

    /// <summary>A stop is running: the driver gives her input through <see cref="Tick"/> and kills nobody.</summary>
    public bool Stopping { get; private set; }

    /// <summary>She stands where she can be hurt.</summary>
    public bool Standing => _standStart >= 0;

    /// <summary>The stand has ended (she died, or stood for <see cref="StandLimit"/> ticks): the run ends.</summary>
    public bool StandOver { get; private set; }

    /// <summary>Attaches to the level world being played.</summary>
    public void Attach(LevelWorld world, ScriptGraph graph)
    {
        _world = world;
        _loses = graph.Reaching("lose", named: false);
        _wins = graph.Reaching("win", named: true);
        world.Stepped = Stepped;
    }

    /// <summary>A restored world takes the place of the one being played (<see cref="ObjectiveDriver.Rebind"/>): the sweep watches it from now on.</summary>
    public void Rebind(LevelWorld world)
    {
        _world = world;
        world.Stepped = Stepped;
    }

    /// <summary>The driver is about to kill <paramref name="victim"/>: true when she should fight it first (the stop has begun).</summary>
    public bool Begin(LevelWorld world, Fighter her, Fighter victim, Func<Vector3, bool> safe)
    {
        if (_fought.Contains(victim.Id)) return false;
        _stopIndex++;
        _focus = victim.Id;
        _focusName = world.NameOf(victim);
        _stopTick = 0;
        (_stopHitsBefore, _stopDamageBefore) = (_hitsHer, _damageHer);
        _spot = Spot(world, her, victim, safe) ?? her.Position;
        var hands = HarnessActions.On(world);
        if (_spot != her.Position)
        {
            hands.Teleport(her, _spot + Vector3.UnitY);
            hands.Moved(her);
        }
        Stopping = true;
        if (_stopIndex == StandAt)
        {
            hands.Unstoppable(her, false);
            hands.SetHealth(her, her.MaxHealth);
            _standStart = world.Tick;
            _lastHealth = her.Health;
        }
        return true;
    }

    /// <summary>Where she stands to fight it: a floor in its sight, at a distance a gunman fights at, from which she drops into nothing deadly.</summary>
    private static Vector3? Spot(LevelWorld world, Fighter her, Fighter victim, Func<Vector3, bool> safe)
    {
        var level = world.Combat.Level;
        var head = LineOfSight.Pelvis(victim);
        // Already in its sight, not too far: she stays.
        if (Vector3.Distance(her.Position, victim.Position) < StopRadius / 2 && level.Cast(LineOfSight.Pelvis(her), head) is null) return her.Position;
        Vector3? fallback = null;
        foreach (float distance in SpotDistances)
            for (int i = 0; i < 8; i++)
            {
                float angle = i * MathF.PI / 4;
                var over = victim.Position + new Vector3(MathF.Sin(angle) * distance, 12, MathF.Cos(angle) * distance);
                if (level.FindFloor(over, 0, 40) is not { } floor) continue;
                var at = new Vector3(over.X, floor + 1, over.Z);
                var chest = at + new Vector3(0, 12, 0);
                if (MathF.Abs(floor - victim.Position.Y) > 30 || level.Cast(chest, head) is not null || !safe(at)) continue;
                if (world.Nav.PathDistance(at, victim.Position, ObjectiveDriver.RouteLimit, her) is not null) return at;
                fallback ??= at;
            }
        return fallback;
    }

    /// <summary>One tick of a stop: her input (she stands, then taps a pistol at whoever is nearest); it ends after <see cref="StopTicks"/> ticks.</summary>
    public PlayerInput Tick(LevelWorld world, Fighter her, PlayerInput idle)
    {
        _stopTick++;
        if (Standing)
        {
            if (!her.Alive || world.Tick - _standStart >= StandLimit) EndStand(world, her);
            return idle;
        }
        // Pushed off her spot (a body, a blast, the floor gone): she is put back, the sweep is about them, not her.
        if (Vector3.Distance(her.Position, _spot) > PinDistance)
        {
            _displaced.Add(string.Create(CultureInfo.InvariantCulture,
                $"displaced tick={world.Tick} stop={_stopIndex} at={her.Position.X:0},{her.Position.Y:0},{her.Position.Z:0} anim={her.Controller.Animation.ShortName} floor={her.Controller.OnFloor}"));
            var hands = HarnessActions.On(world);
            hands.Teleport(her, _spot + Vector3.UnitY);
            hands.Moved(her);
        }
        var enemies = world.Characters.All.Where(c => c.Index != 0 && c.Fighter.Alive && c.Fighter != her
                                                      && (Teams.Hostile(c.Fighter.Team, her.Team) || Teams.Hostile(her.Team, c.Fighter.Team))
                                                      && Vector3.Distance(c.Fighter.Position, her.Position) < StopRadius).ToList();
        if (_stopTick >= StopTicks || _stopTick >= ShortestStop && enemies.Count == 0)
        {
            EndStop(world, her);
            return idle;
        }
        if (_stopTick <= HoldTicks) return idle;
        var target = enemies.OrderBy(c => Vector3.DistanceSquared(c.Fighter.Position, her.Position)).ThenBy(c => c.Index).Select(c => c.Fighter).FirstOrDefault();
        if (target is null) return idle;
        if (world.Data.Armory.Find(Pistol) is null) return idle;
        if (her.Weapon?.InfiniteAmmo != true || !her.Armed) HarnessActions.On(world).Arm(her, Pistol);
        var eye = her.Position + new Vector3(0, Playthrough.EyeHeight, 0);
        var line = LineOfSight.Pelvis(target) - eye;
        if (line.LengthSquared() < 1) return idle;
        bool fire = world.Tick - _shotAt >= Playthrough.ShotInterval;
        if (fire) _shotAt = world.Tick;
        return new PlayerInput(0, 0, MathF.Atan2(-line.X, -line.Z), Fire: fire, Aim: new AimRay(eye, Vector3.Normalize(line)));
    }

    private void EndStop(LevelWorld world, Fighter her)
    {
        Stopping = false;
        // Whoever was near has had its fight, and the one she came for even if it ran.
        if (_focus >= 0) _fought.Add(_focus);
        foreach (var c in world.Characters.All)
            if (c.Index != 0 && Vector3.Distance(c.Fighter.Position, her.Position) < StopRadius) _fought.Add(c.Fighter.Id);
        int hits = _hitsHer - _stopHitsBefore, damage = _damageHer - _stopDamageBefore;
        _stops.Add(string.Create(CultureInfo.InvariantCulture,
            $"stop {_stopIndex} tick={world.Tick} at={_spot.X:0},{_spot.Y:0},{_spot.Z:0} focus={_focusName} ticks={_stopTick} hits={hits} damage={damage}"));
    }

    private void EndStand(LevelWorld world, Fighter her)
    {
        Stopping = false;
        StandOver = true;
        double seconds = (world.Tick - _standStart) / 60.0;
        _stops.Add(string.Create(CultureInfo.InvariantCulture,
            $"stand stop={_stopIndex} at={_spot.X:0},{_spot.Y:0},{_spot.Z:0} focus={_focusName} seconds={seconds:0.0} died={(her.Alive ? "no" : "yes")} hits={_standHits} by={string.Join(",", _standBy.OrderByDescending(kv => kv.Value).ThenBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => $"{kv.Key}={kv.Value}"))}"));
    }

    private Stat StatOf(string name, int team)
    {
        if (!_stats.TryGetValue(name, out var s)) _stats[name] = s = new Stat { Team = team };
        return s;
    }

    /// <summary>After every world tick (skips too): the tick's cost, then what the AIs did in it.</summary>
    /// <summary>A body on a floor, not lying down, this long after its death is an "undead" anomaly (scripted-characters.md R-DeadStaysDown); one still falling down a pit is not.</summary>
    private const int UndeadTicks = 300;

    // By Id (Task 12): keyed by the object, a restored world would start each body's clock again, and runs with a restore more often than UndeadTicks never reported one.
    private readonly Dictionary<int, int> _deadSince = new();
    private readonly SortedSet<string> _undead = new(StringComparer.Ordinal);

    private void Stepped(long cost)
    {
        var world = _world!;
        _costs.Add(cost);
        if (cost > _worstCost) (_worstCost, _worstTick) = (cost, world.Tick);
        if (world.Player is not { } her) return;
        bool story = world.Cutscene.InCutscene || !world.InputLock.InputEnabled || world.TakeControl;
        foreach (var shot in world.Combat.Shots) Shot(world, her, shot, story);
        foreach (var e in world.Combat.CharacterEvents)
            if (e.Kind == CharacterEventKind.Died) Died(world, her, e);
        foreach (var f in world.Combat.Fighters)
        {
            if (f.Alive || f == her) continue;
            if (!_deadSince.TryGetValue(f.Id, out int since)) _deadSince[f.Id] = world.Tick;
            else if (world.Tick - since > UndeadTicks && f.Controller.OnFloor && !f.Controller.LandingPending && CharacterController.Group(f.Controller.State) != CharacterController.StateGroup.Fallen)
                _undead.Add($"undead {world.NameOf(f)} {f.Controller.State}/{f.Controller.Animation.Type}");
        }
        foreach (var c in world.Characters.All)
        {
            if (c.Index == 0 || c.Brain is not ScriptedBrain brain) continue;
            var s = StatOf(c.Name, c.Fighter.Team);
            _seen.Add(c.Name);
            s.Team = c.Fighter.Team;
            s.Armed |= c.Fighter.Weapon is not null;
            if (brain.ShotsFired > s.Shots)
            {
                if (story)
                {
                    s.Story += brain.ShotsFired - s.Shots;
                    _storyShots += brain.ShotsFired - s.Shots;
                }
                s.Shots = brain.ShotsFired;
            }
            s.Dodges = brain.Dodge.Dodges;
            (s.AlarmRuns, s.AlarmArrived, s.AlarmGaveUp, s.AlarmNoRoute) = (brain.AlarmRuns, brain.AlarmArrived, brain.AlarmGaveUp, brain.AlarmNoRoute);
            (s.GunRuns, s.GunTimedOut, s.GunNoRoute) = (brain.GunRuns, brain.GunTimedOut, brain.GunNoRoute);
            Falling(world, c, brain, s);
            if (world.Tick % WatchPeriod == 0) Watch(world, her, c, brain, s, story);
            if (world.Tick % PlanWindow == 0)
            {
                int plans = world.Nav.PlansOf(c.Fighter);
                s.PlansMax = Math.Max(s.PlansMax, plans - s.PlansLast);
                s.PlansLast = plans;
            }
        }
        if (Standing && !StandOver && !her.Alive) EndStand(world, her);
    }

    private void Shot(LevelWorld world, Fighter her, ShotEvent shot, bool story)
    {
        if (shot.Victim == her)
        {
            _hitsHer++;
            _damageHer += shot.Damage;
            string by = shot.Owner is { } o ? world.NameOf(o) : "nobody";
            if (story) by += "@story";
            by += $":{shot.ParticleClass}";
            _herBy[by] = _herBy.GetValueOrDefault(by) + 1;
            if (Standing)
            {
                _standHits++;
                string who = (shot.Owner is { } o2 ? world.NameOf(o2) : "nobody") + ":" + shot.ParticleClass;
                _standBy[who] = _standBy.GetValueOrDefault(who) + 1;
            }
            if (story)
            {
                _storyHitsHer++;
                if (_storyLog.Count < 12)
                    _storyLog.Add($"storyhit tick={world.Tick} by={(shot.Owner is { } who ? world.NameOf(who) : "nobody")} class={shot.ParticleClass} cutscene={(world.Cutscene.InCutscene ? "yes" : "no")} input={(world.InputLock.InputEnabled ? "on" : "off")} takecontrol={(world.TakeControl ? "yes" : "no")} allpassive={(world.AllPassive ? "yes" : "no")} at={her.Position.X:0},{her.Position.Y:0},{her.Position.Z:0}");
            }
        }
        if (shot.Owner is not { } owner || owner == her || owner == shot.Victim || world.Characters.Of(owner) is not { Brain: ScriptedBrain } c) return;
        var s = StatOf(c.Name, owner.Team);
        string pair = $"{Teams.Name(owner.Team)}>{Teams.Name(shot.Victim.Team)}";
        _teamShots[pair] = _teamShots.GetValueOrDefault(pair) + 1;
        if (shot.Victim == her)
        {
            s.Her++;
            s.HerDamage += shot.Damage;
        }
        else if (Teams.Friendly(owner.Team, shot.Victim.Team)) s.Friend++;
        else if (Teams.Hostile(owner.Team, shot.Victim.Team)) s.Enemy++;
        else s.Neutral++;
    }

    private void Died(LevelWorld world, Fighter her, in CharacterEvent e)
    {
        if (e.Fighter == her) return;
        string name = world.NameOf(e.Fighter);
        var fell = e.Cause is null && e.Fighter.Controller.JustLanded;
        if (fell) _fallDeaths++;
        if (e.Cause == her && !fell) return;
        string die = world.ScriptsOf(e.Fighter).Die;
        string flags = (Teams.Friendly(e.Fighter.Team, her.Team) ? " ally" : "") + (_loses.Contains(die) ? " loses" : "")
                       + (_wins.Contains(die) ? " wins" : "") + (die.Length > 0 ? $" die={die}" : "");
        string by = fell ? "fall" : e.Cause is { } cause ? world.NameOf(cause) : "script";
        var line = $"death {name} team={Teams.Name(e.Fighter.Team)} by={by}{flags} tick={world.Tick}";
        _kills.Add(line);
    }

    private void Falling(LevelWorld world, ScriptCharacter c, ScriptedBrain brain, Stat s)
    {
        var controller = c.Fighter.Controller;
        if (controller.OnFloor && !controller.JustLanded)
        {
            s.AirWhat = $"{brain.Activity}/{controller.Animation.ShortName}";
            s.FloorAt = c.Fighter.Position;
            s.AliveAtTakeoff = c.Fighter.Alive;
        }
        // A body she shot off a ledge is the harness's doing, not a fall of the AI.
        if (!controller.JustLanded || controller.LastFallHeight <= controller.Settings.Air.SafeFallHeight || !s.AliveAtTakeoff) return;
        s.Falls++;
        s.MaxFall = Math.Max(s.MaxFall, controller.LastFallHeight);
        var at = c.Fighter.Position;
        s.FallWhat = s.AirWhat;
        var from = s.FloorAt;
        _falls.Add(string.Create(CultureInfo.InvariantCulture,
            $"fall {c.Name} height={controller.LastFallHeight:0} from={s.AirWhat.Replace(' ', '_')} start={from.X:0},{from.Y:0},{from.Z:0} at={at.X:0},{at.Y:0},{at.Z:0} tick={world.Tick} alive={(c.Fighter.Alive ? "yes" : "no")}"));
    }

    /// <summary>
    /// Sees her and does nothing, or nothing with its gun or hands: hostile, alerted, she is its target or focus, a clear line, near.
    /// </summary>
    private void Watch(LevelWorld world, Fighter her, ScriptCharacter c, ScriptedBrain brain, Stat s, bool story)
    {
        var f = c.Fighter;
        // A film (playback) drives its body, and a passive AI is held by the scripts: neither is the AI ignoring her.
        bool sees = f.Alive && !story && f.Driver is null && !brain.Passive && !world.AiPassive && (Teams.Hostile(f.Team, her.Team) || brain.ForcedTarget == her) && brain.Ai.Awareness == AiAwareness.Alerted
                    && (brain.Ai.CombatTarget == her || brain.Ai.Focus?.Character == her)
                    && Vector3.Distance(f.Position, her.Position) < WatchDistance
                    && world.Combat.Level.Cast(LineOfSight.Pelvis(f), LineOfSight.Pelvis(her)) is null;
        bool busy = MeleeAi.Attacking(f) || Reactions.StanceOf(f.Controller) == Stance.Fallen;
        bool fired = s.Shots != s.SilentShots;
        s.SilentShots = s.Shots;
        bool moved = Vector3.DistanceSquared(f.Position, s.WatchedAt) > 4;
        s.WatchedAt = f.Position;
        string gun = f.Weapon is { } w
            ? $"/{w.Class.Name}:{brain.Gun.Activity}:{Vector3.Distance(f.Position, her.Position):0}:mag{w.Magazine}:{w.Phase}:bear{f.BearingTo(her):0.00}:blocked{brain.Gun.Blocked}/{Line(world, f, her)}:mode{brain.FightMode}:band{brain.Band}"
            : "";
        string what = $"{brain.Ai.State}/{brain.Activity}{gun}{(brain.Passive ? "/passive" : "")}{(brain.IgnorePlayer ? "/ignoreplayer" : "")}{(brain.LockedIn ? "/locked" : "")}{(f.Weapon is null ? "/unarmed" : "")}";
        if (sees && f.Weapon is not null)
        {
            string line = Line(world, f, her);
            if (line.StartsWith("wall", StringComparison.Ordinal)) s.LineWall++;
            else if (line == "clear") s.LineClear++;
            else s.LineFriend++;
        }
        if (sees && !busy && !fired && !moved)
        {
            s.IdleRun += WatchPeriod;
            if (s.IdleRun > s.IdleMax)
            {
                s.IdleMax = s.IdleRun;
                s.IdleWhat = what;
            }
        }
        else s.IdleRun = 0;
        if (sees && !busy && !fired)
        {
            s.SilentRun += WatchPeriod;
            if (s.SilentRun > s.SilentMax)
            {
                s.SilentMax = s.SilentRun;
                s.SilentWhat = what;
            }
        }
        else s.SilentRun = 0;
    }

    /// <summary>What stands in the gun's line to her now: <c>wall</c>, a friend's name, or nothing.</summary>
    private static string Line(LevelWorld world, Fighter f, Fighter her)
    {
        var from = f.Grip().Translation;
        if (f.Weapon is not { } weapon) return "-";
        var to = GunAi.Predicted(f, her, weapon, look: true);   // a look: the sweep watches, it must not pose her spheres (Task 12)
        if (GunSafety.WallInLine(world.Combat, from, to))
            return $"wall@{from.X:0},{from.Y:0},{from.Z:0}>{to.X:0},{to.Y:0},{to.Z:0}";
        return GunSafety.FriendInLine(world.Combat, f, her, from, to, GunSafety.ShotCone(world.Combat, f)) is { } friend ? world.NameOf(friend) : "clear";
    }

    /// <summary>The run's lines, the check script's input (each with the prefix <c>fights</c>; the last is the summary).</summary>
    public IReadOnlyList<string> Lines(LevelWorld world, ObjectiveDriver driver)
    {
        string where = $"{driver.DataSet} {driver.Level} save={driver.StartPoint}";
        var lines = new List<string>();
        var graph = ScriptGraph.Of(world.Scripts);
        lines.Add($"fights saves {where} points={string.Join(",", graph.SaveCalls.Select(s => s.Point).Where(p => p > 0).Distinct().Order())}");
        foreach (var s in _stops) lines.Add($"fights {s.Split(' ')[0]} {where} {s[(s.IndexOf(' ') + 1)..]}");
        foreach (var d in _displaced.Take(40)) lines.Add($"fights displaced {where} {d[10..]}");
        foreach (var d in _storyLog) lines.Add($"fights storyhit {where} {d[9..]}");
        foreach (var f in _falls) lines.Add($"fights fall {where} {f[5..]}");
        foreach (var k in _kills) lines.Add($"fights {k.Split(' ')[0]} {where} {k[(k.IndexOf(' ') + 1)..]}");
        foreach (var (name, s) in _stats.OrderBy(kv => kv.Key, StringComparer.Ordinal))
        {
            if (s is { Shots: 0, Her: 0, Friend: 0, Neutral: 0, Enemy: 0, AlarmRuns: 0, GunRuns: 0, Falls: 0, IdleMax: 0, SilentMax: 0, PlansMax: < PlanLimit }) continue;
            lines.Add($"fights char {where} {name} team={Teams.Name(s.Team)} shots={s.Shots} her={s.Her} damage={s.HerDamage} friend={s.Friend} neutral={s.Neutral} enemy={s.Enemy} " +
                      $"dodges={s.Dodges} alarms={s.AlarmRuns}/{s.AlarmArrived}/{s.AlarmGaveUp}/{s.AlarmNoRoute} guns={s.GunRuns}/{s.GunTimedOut}/{s.GunNoRoute} falls={s.Falls} story={s.Story} " +
                      $"idle={s.IdleMax}:{s.IdleWhat.Replace(' ', '_')} silent={s.SilentMax}:{s.SilentWhat.Replace(' ', '_')} lines={s.LineWall}/{s.LineFriend}/{s.LineClear} plans={s.PlansMax} armed={(s.Armed ? "yes" : "no")}");
        }
        foreach (var (line, why) in world.Brains.PathErrorWhy.OrderBy(kv => kv.Key, StringComparer.Ordinal)) lines.Add($"fights nopathwhy {where} {line[7..].Replace(' ', '_')} {why}");
        foreach (var line in Anomalies(world, driver)) lines.Add($"fights anomaly {where} {line}");
        lines.Add($"fights teams {where} {TeamLine(world)}");
        lines.Add($"fights herby {where} {string.Join(" ", _herBy.Select(kv => $"{kv.Key}={kv.Value}"))}");
        var sorted = _costs.Order().ToList();
        double perMs = Stopwatch.Frequency / 1000.0;
        double median = sorted.Count == 0 ? 0 : sorted[sorted.Count / 2] / perMs, worst = sorted.Count == 0 ? 0 : sorted[^1] / perMs;
        int shots = _stats.Values.Sum(s => s.Shots);
        lines.Add(string.Create(CultureInfo.InvariantCulture,
            $"fights run {where}: end={(driver.EndReached ? "yes" : "no")} ticks={driver.Ticks} stops={_stopIndex + 1} seen={_seen.Count}/{world.Data.Placements.Count} shooters={_stats.Values.Count(s => s.Shots > 0)} shots={shots} hitsher={_hitsHer} damage={_damageHer} " +
            $"friend={_stats.Values.Sum(s => s.Friend)} neutral={_stats.Values.Sum(s => s.Neutral)} enemy={_stats.Values.Sum(s => s.Enemy)} dodges={_stats.Values.Sum(s => s.Dodges)} " +
            $"aideaths={_kills.Count} falls={_falls.Count} falldeaths={_fallDeaths} nopath={world.Brains.PathErrors.Count} unstick={world.Brains.Unsticks.Count} wallrun={world.Brains.WallRuns.Count} " +
            $"alarms={_stats.Values.Sum(s => s.AlarmRuns)} gunruns={_stats.Values.Sum(s => s.GunRuns)} storyshots={_storyShots} storyhits={_storyHitsHer} errors={driver.Errors} known={driver.KnownErrors} " +
            $"tickmed={median:0.00} tickp99={(sorted.Count == 0 ? 0 : sorted[sorted.Count * 99 / 100] / perMs):0.0} tickworst={worst:0.0}@{_worstTick} hash={driver.Hash:x16}"));
        return lines;
    }

    /// <summary>The findings the check compares with its expectations, stable from run to run, one per fact.</summary>
    private IEnumerable<string> Anomalies(LevelWorld world, ObjectiveDriver driver)
    {
        foreach (var (name, s) in _stats.OrderBy(kv => kv.Key, StringComparer.Ordinal))
        {
            if (s.Friend > 0) yield return $"friendfire {name}";
            if (s.Neutral > 0) yield return $"neutralfire {name}";
            if (s.Falls > 0) yield return $"fall {name}";
            if (s.IdleMax >= IdleLimit) yield return $"idle {name} {s.IdleWhat.Split('/')[0]}";
            if (s.SilentMax >= SilentLimit && s.Armed) yield return $"silent {name} {s.SilentWhat.Split('/')[0]}";
            if (s.PlansMax >= PlanLimit) yield return $"replan {name}";
            if (s.AlarmGaveUp + s.AlarmNoRoute > 0) yield return $"alarmnever {name}";
            if (s.GunTimedOut + s.GunNoRoute > 0) yield return $"gunnever {name}";
            if (s.Story > 0) yield return $"storyshot {name}";
        }
        foreach (var k in _kills.Select(k => k.Split(' ')))
            if (k.Contains("loses") && !k.Contains("by=script")) yield return $"losing-death {k[1]} {k[3]}";
            else if (k.Contains("ally") || k.Contains("wins") || k.Any(w => w.StartsWith("die=", StringComparison.Ordinal))) yield return $"needed-death {k[1]} {k[3]}";
        foreach (var e in _undead) yield return e;
        foreach (var e in world.Brains.PathErrors.Distinct()) yield return e;
        foreach (var e in world.Brains.WallRuns.Select(w => string.Join(' ', w.Split(' ').Take(2))).Distinct()) yield return e;
        if (driver.Errors > 0) yield return $"scripterrors {driver.Errors}";
    }

    /// <summary>Her team and how every placed team regards her, with the shots that landed between teams.</summary>
    private string TeamLine(LevelWorld world)
    {
        var her = world.Player;
        int team = her?.Team ?? 0;
        var placed = world.Data.Placements.Where(p => !p.IsPlayer).GroupBy(p => (int)p.Team).OrderBy(g => g.Key)
            .Select(g => $"{Teams.Name(g.Key)}*{g.Count()}:{Teams.Of(g.Key, team).ToString().ToLowerInvariant()}");
        return $"her={Teams.Name(team)} placed={string.Join(",", placed)} hits={string.Join(",", _teamShots.Select(kv => $"{kv.Key}={kv.Value}"))}";
    }
}
