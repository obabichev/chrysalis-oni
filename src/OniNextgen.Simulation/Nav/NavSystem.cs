using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Scripting;

namespace OniNextgen.Simulation;

/// <summary>
/// Navigation in the world (R-Nav; rulings "Dynamic overlay", "Budget", "Characters on the graph"): the level's graph,
/// locator and planner, the dynamic overlay the planner reads, the per-tick search budget with its request queue, and
/// path distances. The overlay has three parts [L]:
/// <list type="bullet">
/// <item>doors: whether a route may cross a connection (<see cref="NavPlanner.DoorLets"/>) and whether a noise passes it
/// (<see cref="NavPlanner.SoundThrough"/>) are read live from the doors; a change of what a route may cross (a lock, an
/// unlock, a jam) bumps <see cref="Version"/> and marks the rooms of the door's connections changed: at once on a lock
/// or phase event, a jam (which raises none) at the next refresh;</item>
/// <item>characters: every <see cref="RefreshTicks"/> ticks each living, colliding character stamps the cells of its
/// located room within its radius + <see cref="StampMargin"/> of its feet; the stamps block grid searches of every other
/// character, except the asker's combat or pursuit target and friends that were walking. Stamps are for planning only:
/// they do not bump the version (moving characters would re-plan every route every refresh; a character on the way is
/// met by avoidance, Task 6);</item>
/// <item>pieces: each script group and glass pane with character-colliding triangles that stand on a room's floor (their
/// lowest point within <see cref="FloorReach"/> of the floor, their highest more than that above it: a barrier, a crate,
/// a pane down to the floor, not a window over a sill nor a floor panel) has a footprint: the room's grid cells closer
/// than half a cell (flat) to those triangles, found once at build. While the piece is solid the baked cells stand; while it is hidden
/// or broken (polled every tick) its footprint cells take the cheapest type of their other neighbours (clear without
/// one) in the grid <see cref="GridFor"/> gives the planner, and the version bumps. R-SealedConnection: a connection
/// whose whole floor edge (but <see cref="NavPlanner.DefaultInset"/> at each end) such a piece, with a footprint in one
/// of the connection's two rooms, stands on (within <see cref="SealReach"/>) is closed to routes while every point of the
/// edge has a solid one (level 18's force field around Griffin's booth, group 1010, spans its doorway: the baked grid
/// blocks the cells on both sides, but the room graph crossed it and he ran into the field).</item>
/// </list>
/// The budget counts grid-cell expansions (<see cref="ExpansionsPerTick"/> per tick for every character): a character
/// asks <see cref="TryReserve"/> before a grid search and calls <see cref="Release"/> with the search's cells after it;
/// a search that would start with the budget spent, or while earlier requests still wait, is queued and served from
/// the next tick on in (request tick, <see cref="Fighter.Id"/>) order: only the first waiting request is granted, so a
/// granted search always completes and the budget is overrun by at most one search. A queued request that is not asked
/// again in a tick is dropped. Deleted and revived characters drop their request, hint and stamps.
/// Graph searches and path distances are not budgeted.
/// </summary>
public sealed partial class NavSystem : ILevelSystem, INavOverlay
{
    public const int RefreshTicks = 20, ExpansionsPerTick = 6000;

    /// <summary>How far beyond its radius a character stamps cells (Oni units).</summary>
    public const float StampMargin = 2f;

    /// <summary>A piece's triangle stands on a room's floor when its lowest point is within this of the floor and its highest more than this above it (Oni units).</summary>
    public const float FloorReach = 4f;

    /// <summary>R-SealedConnection: how near (flat, Oni units) a piece's standing triangle must come to a point of a connection's edge to cover it.</summary>
    public const float SealReach = 1.5f;

    /// <summary>R-SealedConnection: the spacing of the points tested along a connection's edge (Oni units).</summary>
    public const float SealStep = 1f;

    private readonly LevelWorld _world;
    private readonly bool[] _lets;
    private readonly int[] _roomVersion;
    private readonly List<int> _changed = new();
    private readonly List<Request> _queue = new();
    private readonly Dictionary<Fighter, int> _hints = new();
    private readonly List<CellStamp> _stamps = new();
    private readonly List<PieceFootprint> _footprints = new();
    private readonly Dictionary<int, PieceKey[][]> _seals = new();   // connection → for each edge point, the pieces covering it
    private readonly Dictionary<int, NavGrid> _patched = new();
    private readonly Dictionary<Fighter, List<DoorState>> _shunned = new();
    private readonly Dictionary<Fighter, Fighter> _targets = new();
    private Fighter? _granted;
    private bool _warned;

    public NavSystem(LevelWorld world)
    {
        _world = world;
        var level = world.Data.Level;
        Graph = NavGraph.Build(level.Navigation, world.Doors.All);
        Locator = new NavLocator(Graph);
        Planner = new NavPlanner(Graph, Locator, this);
        int cells = Graph.Rooms.Select(r => r.Grid?.Cells.Length ?? 0).DefaultIfEmpty(0).Max();
        Search = new RoomGridSearch(Math.Max(1, cells));
        Available = !Graph.IsEmpty;
        _lets = new bool[Graph.Connections.Count];
        for (int c = 0; c < _lets.Length; c++) _lets[c] = NavPlanner.DoorLets(Graph, c);
        _roomVersion = new int[Graph.Rooms.Count];
        if (Available) BuildFootprints(level);
        world.Doors.LockChanged += (door, _) => DoorChanged(door);
        world.Doors.PhaseChanged += (door, _) => DoorChanged(door);
        BudgetLeft = ExpansionsPerTick;
    }

    public NavGraph Graph { get; }
    public NavLocator Locator { get; }
    public NavPlanner Planner { get; }

    /// <summary>The grid search every character's refinement uses (sized to the level's largest grid).</summary>
    public RoomGridSearch Search { get; }

    /// <summary>The level has navigation (a room graph); without it characters walk straight (5a).</summary>
    public bool Available { get; }

    /// <summary>Bumped by every overlay change a route may care about (doors it may cross, pieces on grids).</summary>
    public int Version { get; private set; }

    /// <summary>Grid cells the searches may still expand in this tick (negative: overrun by the last search).</summary>
    public int BudgetLeft { get; private set; }

    private readonly Dictionary<Fighter, int> _plans = new();

    /// <summary>Every route plan the character's movers have made (the fight sweep's re-planning check; not the world's state).</summary>
    public int PlansOf(Fighter f) => _plans.GetValueOrDefault(f);

    internal void CountPlan(Fighter f) => _plans[f] = _plans.GetValueOrDefault(f) + 1;

    /// <summary>The rooms changed since the last refresh (in order of change, once each).</summary>
    public IReadOnlyList<int> ChangedRooms => _changed;

    /// <summary>The characters' stamped cells (for the view).</summary>
    public IReadOnlyList<(int Room, GridCell Cell)> Stamped =>
        _stamps.Select(s => (s.Room, new GridCell(s.Cell % Graph.Rooms[s.Room].Grid!.Width, s.Cell / Graph.Rooms[s.Room].Grid!.Width))).ToList();

    /// <summary>The script groups and glass panes whose footprint touches a grid: the piece, its room, its cell indices.</summary>
    public IEnumerable<(PieceKey Piece, int Room, IReadOnlyList<int> Cells)> Footprints =>
        _footprints.Select(f => (f.Piece, f.Room, (IReadOnlyList<int>)f.Cells));

    /// <summary>The version of the last change that touched <paramref name="room"/> (0: never changed).</summary>
    public int RoomVersion(int room) => (uint)room < (uint)_roomVersion.Length ? _roomVersion[room] : 0;

    /// <summary>The waiting requests in the order they are served (request tick, id).</summary>
    public IEnumerable<Fighter> Queue => _queue.Select(r => r.Who);

    public void Register(CommandRegistry commands)
    {
    }

    /// <summary>
    /// Deleted and revived characters forget their navigation (called by <see cref="LevelWorld"/> once the characters
    /// system exists).
    /// </summary>
    internal void Watch(ScriptCharacters characters)
    {
        characters.Removed += c => Forget(c.Fighter);
        characters.Revived += c => Forget(c.Fighter);
    }

    public void Step(LevelPhase phase)
    {
        if (phase != LevelPhase.Timer || !Available) return;
        BudgetLeft = ExpansionsPerTick;
        _granted = null;
        // A request nobody asked again last tick is dropped (the character no longer needs it, or left the world).
        _queue.RemoveAll(r => r.Asked < _world.Tick - 1 || !_world.Combat.Fighters.Contains(r.Who));
        PollPieces();
        if (_world.Tick % RefreshTicks == 0) Refresh();
    }

    public void Hash(StateHasher hasher)
    {
        hasher.Add(Version);
        hasher.Add(BudgetLeft);
        hasher.Add(_queue.Count);
        foreach (var r in _queue)
        {
            hasher.Add(r.Tick);
            hasher.Add(r.Who.Id);
        }
        foreach (var (who, room) in _hints.OrderBy(e => e.Key.Id))
        {
            hasher.Add(who.Id);
            hasher.Add(room);
        }
        hasher.Add(_stamps.Count);
        foreach (var (who, doors) in _shunned.OrderBy(e => e.Key.Id))
        {
            hasher.Add(who.Id);
            foreach (var door in doors) hasher.Add(door.Id);
        }
        foreach (var (who, target) in _targets.OrderBy(e => e.Key.Id))
        {
            hasher.Add(who.Id);
            hasher.Add(target.Id);
        }
    }

    /// <summary>
    /// <paramref name="who"/> gave the door up (it would not open, or it waited too long; ruling "Doors on the move"): its
    /// routes leave the door's connections out until <see cref="Unshun"/> (added in Task 6).
    /// </summary>
    public void Shun(Fighter who, DoorState door)
    {
        if (!_shunned.TryGetValue(who, out var doors)) _shunned[who] = doors = new List<DoorState>();
        if (!doors.Contains(door)) doors.Add(door);
    }

    /// <summary>The doors <paramref name="who"/> gave up count again (a new path point).</summary>
    public void Unshun(Fighter who) => _shunned.Remove(who);

    /// <summary>
    /// Stamps <paramref name="who"/>'s cells now (until the next refresh), as a yielding walker re-plans with the
    /// character that blocked it (ruling "Avoidance"; added in Task 6).
    /// </summary>
    public void Stamp(Fighter who)
    {
        _stamps.RemoveAll(s => s.Who == who);
        StampCells(who);
    }

    /// <summary>The target a route follower closes in on (<see cref="NavMover.Ignore"/>): not stamped for it; null forgets it.</summary>
    public void SetTarget(Fighter who, Fighter? target)
    {
        if (target is null) _targets.Remove(who);
        else _targets[who] = target;
    }

    /// <summary>
    /// Whether <paramref name="who"/> may run a grid search now (then it calls <see cref="Release"/> after it). False:
    /// the request is queued (or stays queued) and is served on a later tick in order; ask again every tick.
    /// </summary>
    public bool TryReserve(Fighter who, int tick)
    {
        int at = _queue.FindIndex(r => r.Who == who);
        if (at >= 0) _queue[at] = _queue[at] with { Asked = tick };
        if (BudgetLeft > 0 && _granted is null && (at == 0 || at < 0 && _queue.Count == 0))
        {
            if (at == 0) _queue.RemoveAt(0);
            _granted = who;
            return true;
        }
        if (at < 0)
        {
            var request = new Request(tick, who, tick);
            int index = _queue.FindIndex(r => r.Tick > tick || r.Tick == tick && r.Who.Id > who.Id);
            _queue.Insert(index < 0 ? _queue.Count : index, request);
        }
        return false;
    }

    /// <summary>
    /// The granted search of <paramref name="who"/> is done: its <paramref name="cells"/> (e.g.
    /// <see cref="NavPlanner.RefineExpanded"/>) are charged to the tick's budget.
    /// </summary>
    public void Release(Fighter who, int cells)
    {
        if (_granted != who) return;
        _granted = null;
        BudgetLeft -= cells;
    }

    /// <summary>
    /// The character's room (−1: in none), located with its last room as the hint, which it then updates. The hint is
    /// hashed state (and a tie-breaker), so only the simulation step calls this; views use <see cref="PeekRoomOf"/>.
    /// </summary>
    internal int RoomOf(Fighter who)
    {
        int room = Locator.RoomAt(who.Position, _hints.TryGetValue(who, out int hint) ? hint : -1);
        if (room >= 0) _hints[who] = room;
        return room;
    }

    /// <summary>
    /// The character's room as <see cref="RoomOf"/> would locate it now, without updating the hint: the only room lookup
    /// views (debug overlays, labels) may use, as it leaves the simulation state and its hash untouched.
    /// </summary>
    public int PeekRoomOf(Fighter who) => Locator.RoomAt(who.Position, _hints.TryGetValue(who, out int hint) ? hint : -1);

    /// <summary>The route length for <paramref name="who"/> (movement door rules; null: no route within the limit or no navigation).</summary>
    public float? PathDistance(Vector3 from, Vector3 to, float limit, Fighter? who) =>
        Available ? Planner.PathDistance(from, to, limit, who) : null;

    /// <summary>The bounded sound distances from a noise (one search for every hearer).</summary>
    public NavSoundField SoundField(AiNoise noise, float limit) =>
        Available ? Planner.SoundField(noise.Position, limit, noise.Type) : NavSoundField.None;

    /// <summary>
    /// The error policy's one warning per level without navigation, printed (<see cref="ScriptLog.Output"/>, like the
    /// unstick lines) for the first character that has to walk straight; later calls do nothing. A printed line, not a
    /// diagnostic: synthetic levels without rooms stay free of warnings.
    /// </summary>
    public void WarnUnavailable(string who)
    {
        if (_warned || Available) return;
        _warned = true;
        _world.Log.Output?.Invoke($"warning: the level has no navigation, characters walk straight ({who} first)");
    }

    public bool MayCross(int connection, Fighter? who) =>
        NavPlanner.DoorLets(Graph, connection) && !Sealed(connection)
        && !(who is not null && _shunned.TryGetValue(who, out var doors) && Graph.DoorOn(connection) is { } door && doors.Contains(door));

    public bool SoundPasses(int connection, AiSoundType type, out float factor) =>
        NavPlanner.SoundThrough(Graph, connection, type, out factor);

    /// <summary>R-SealedConnection: every point of the connection's edge has a solid piece standing on it (read live, as doors are).</summary>
    public bool Sealed(int connection) =>
        _seals.TryGetValue(connection, out var points) && points.All(covering => covering.Any(_world.Pieces.Solid));

    /// <summary>The connections a piece may seal (R-SealedConnection), with the pieces that cover their edges.</summary>
    public IEnumerable<(int Connection, IReadOnlyList<PieceKey> Pieces)> Seals =>
        _seals.Select(s => (s.Key, (IReadOnlyList<PieceKey>)s.Value.SelectMany(p => p).Distinct().ToList()));

    /// <summary>The grid with the hidden pieces' footprints freed, or null for the data's own.</summary>
    public NavGrid? GridFor(int room) => _patched.GetValueOrDefault(room);

    public CellBlocked? BlockedFor(int room, Fighter? who)
    {
        if (Graph.Rooms[room].Grid is not { } grid) return null;
        var target = who is null ? null : TargetOf(who);
        HashSet<int>? blocked = null;
        foreach (var s in _stamps)
        {
            if (s.Room != room || s.Who == who || s.Who == target) continue;
            if (who is not null && s.Moving && !Teams.Hostile(who.Team, s.Who.Team)) continue;   // a walking friend
            (blocked ??= new HashSet<int>()).Add(s.Cell);
        }
        if (blocked is null) return null;
        int width = grid.Width;
        return (x, z) => blocked.Contains(z * width + x);
    }

    /// <summary>The asker's combat or pursuit target: never stamped for it (the fight closes in).</summary>
    private Fighter? TargetOf(Fighter who) =>
        _targets.TryGetValue(who, out var target) ? target
        : _world.Characters.Of(who)?.Brain is ScriptedBrain brain ? brain.Ai.CombatTarget ?? brain.Ai.Focus?.Character : null;

    private void Forget(Fighter who)
    {
        _queue.RemoveAll(r => r.Who == who);
        _hints.Remove(who);
        _stamps.RemoveAll(s => s.Who == who);
        if (_granted == who) _granted = null;
        _shunned.Remove(who);
        _targets.Remove(who);
    }

    private void DoorChanged(DoorState door) => Recheck(Graph.ConnectionsOf(door));

    /// <summary>
    /// The connections whose crossing rule changed (a lock, an unlock, a jam) bump the version once and mark their
    /// rooms (both sides).
    /// </summary>
    private void Recheck(IEnumerable<int> connections)
    {
        List<int>? rooms = null;
        foreach (int c in connections)
        {
            bool lets = NavPlanner.DoorLets(Graph, c);
            if (lets == _lets[c]) continue;
            _lets[c] = lets;
            rooms ??= new List<int>();
            rooms.Add(Graph.Connections[c].From);
            rooms.Add(Graph.Connections[c].To);
        }
        if (rooms is not null) Bump(rooms);
    }

    private void Bump(IEnumerable<int> rooms)
    {
        Version++;
        foreach (int room in rooms)
        {
            _roomVersion[room] = Version;
            if (!_changed.Contains(room)) _changed.Add(room);
        }
    }

    /// <summary>The 20-tick refresh: the changed list restarts, jams are seen, the characters stamp their cells.</summary>
    private void Refresh()
    {
        _changed.Clear();
        Recheck(Enumerable.Range(0, _lets.Length).Where(c => Graph.DoorOn(c) is not null));
        _stamps.Clear();
        foreach (var f in _world.Combat.Fighters)
            if (f.Collides) StampCells(f);
    }

    /// <summary>The cells of the character's located room within its radius + <see cref="StampMargin"/> of its feet.</summary>
    private void StampCells(Fighter f)
    {
        int room = RoomOf(f);
        if (room < 0 || Graph.Rooms[room].Grid is not { } grid) return;
        float reach = f.Controller.Shape.Radius + StampMargin;
        var feet = f.Ground;
        if (!grid.TryCellAt(feet, out int cx, out int cz)) return;
        int span = (int)MathF.Ceiling(reach / grid.CellSize);
        for (int z = Math.Max(0, cz - span); z <= Math.Min(grid.Depth - 1, cz + span); z++)
            for (int x = Math.Max(0, cx - span); x <= Math.Min(grid.Width - 1, cx + span); x++)
                if (Vector2.Distance(grid.CellCentre(x, z), feet) <= reach)
                    _stamps.Add(new CellStamp(room, z * grid.Width + x, f, f.Intent.Move.Moving));
    }

    /// <summary>A footprint piece that became solid or not since the last poll rebuilds its room's grid.</summary>
    private void PollPieces()
    {
        HashSet<int>? rooms = null;
        foreach (var f in _footprints)
        {
            bool solid = _world.Pieces.Solid(f.Piece);
            if (solid == f.Solid) continue;
            f.Solid = solid;
            (rooms ??= new HashSet<int>()).Add(f.Room);
        }
        if (rooms is null) return;
        foreach (int room in rooms.Order()) Patch(room);
        Bump(rooms.Order());
    }

    /// <summary>The room's grid with every footprint of a piece that is not solid freed (none: the data's grid).</summary>
    private void Patch(int room)
    {
        var grid = Graph.Rooms[room].Grid!;
        var free = new HashSet<int>();
        foreach (var f in _footprints)
            if (f.Room == room && !f.Solid) free.UnionWith(f.Cells);
        if (free.Count == 0)
        {
            _patched.Remove(room);
            return;
        }
        var cells = (NavCellType[])grid.Cells.Clone();
        foreach (int i in free.Order())
        {
            int x = i % grid.Width, z = i / grid.Width;
            var best = NavCellType.Clear;
            float cost = float.PositiveInfinity;
            for (int dz = -1; dz <= 1; dz++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    int nx = x + dx, nz = z + dz;
                    if (dx == 0 && dz == 0 || nx < 0 || nz < 0 || nx >= grid.Width || nz >= grid.Depth) continue;
                    if (free.Contains(nz * grid.Width + nx) || grid[nx, nz] == NavCellType.Impassable) continue;
                    float c = NavCells.Cost(grid[nx, nz]);
                    if (c < cost) (best, cost) = (grid[nx, nz], c);
                }
            cells[i] = best;
        }
        _patched[room] = new NavGrid(grid.Width, grid.Depth, grid.CellSize, grid.Origin, cells);
    }

    /// <summary>The footprints of the level's script groups and glass panes on the rooms' grids (once, at build).</summary>
    private void BuildFootprints(Level level)
    {
        foreach (var piece in level.Pieces.All)
        {
            if (piece.Key.Kind == PieceKind.Door || !level.Collision.Pieces.TryGetValue(piece.Key, out var faces)) continue;
            var triangles = faces.Faces.Select(f => f / OniSpace.Scale).ToArray();
            for (int room = 0; room < Graph.Rooms.Count; room++)
            {
                if (!Graph.IsNode(room) || Graph.Rooms[room].Grid is not { } grid) continue;
                var cells = Footprint(Graph.Rooms[room], grid, triangles);
                if (cells.Length > 0) _footprints.Add(new PieceFootprint(piece.Key, room, cells) { Solid = true });
            }
        }
        BuildSeals(level);
    }

    /// <summary>
    /// R-SealedConnection: for each connection, the points of its floor edge every <see cref="SealStep"/> units, but
    /// <see cref="NavPlanner.DefaultInset"/> at each end (the midpoint of a narrower edge), and the pieces with a footprint
    /// in either of its rooms whose standing triangles come within <see cref="SealReach"/> of each; kept only when every
    /// point has one. Such a piece changing bumps those rooms (<see cref="PollPieces"/>), so routes see the change.
    /// </summary>
    private void BuildSeals(Level level)
    {
        var byRoom = _footprints.GroupBy(f => f.Room).ToDictionary(g => g.Key, g => g.Select(f => f.Piece).Distinct().ToList());
        var triangles = new Dictionary<PieceKey, Vector3[]>();
        for (int c = 0; c < Graph.Connections.Count; c++)
        {
            var connection = Graph.Connections[c];
            var candidates = byRoom.GetValueOrDefault(connection.From, new List<PieceKey>())
                .Concat(byRoom.GetValueOrDefault(connection.To, new List<PieceKey>())).Distinct().ToList();
            if (candidates.Count == 0) continue;
            var room = Graph.Rooms[connection.From];
            float width = connection.Width, inset = NavPlanner.DefaultInset;
            var points = new List<Vector3>();
            if (width <= 2 * inset) points.Add(connection.Midpoint);
            else
            {
                int steps = Math.Max(1, (int)MathF.Ceiling((width - 2 * inset) / SealStep));
                for (int i = 0; i <= steps; i++)
                    points.Add(Vector3.Lerp(connection.EdgeA, connection.EdgeB, (inset + (width - 2 * inset) * i / steps) / width));
            }
            var covering = new PieceKey[points.Count][];
            bool all = true;
            for (int i = 0; i < points.Count && all; i++)
            {
                var at = Flat(points[i]);
                float floor = NavGraph.FloorAt(room, at);
                covering[i] = candidates.Where(piece =>
                {
                    if (!triangles.TryGetValue(piece, out var t))
                        triangles[piece] = t = level.Collision.Pieces[piece].Faces.Select(f => f / OniSpace.Scale).ToArray();
                    for (int k = 0; k + 2 < t.Length; k += 3)
                    {
                        Vector3 a = t[k], b = t[k + 1], d = t[k + 2];
                        float minY = MathF.Min(a.Y, MathF.Min(b.Y, d.Y)), maxY = MathF.Max(a.Y, MathF.Max(b.Y, d.Y));
                        if (MathF.Abs(minY - floor) > FloorReach || maxY <= floor + FloorReach) continue;
                        if (FlatDistance(at, Flat(a), Flat(b), Flat(d)) <= SealReach) return true;
                    }
                    return false;
                }).ToArray();
                all = covering[i].Length > 0;
            }
            if (all) _seals[c] = covering;
        }
    }

    /// <summary>The cells of <paramref name="grid"/> closer than half a cell (flat) to a triangle that stands on the room's floor.</summary>
    private static int[] Footprint(NavRoom room, NavGrid grid, Vector3[] triangles)
    {
        var cells = new SortedSet<int>();
        float half = grid.CellSize / 2;
        var gridMin = grid.Origin - new Vector2(half);
        var gridMax = grid.Origin + new Vector2(grid.Width * grid.CellSize - half, grid.Depth * grid.CellSize - half);
        for (int t = 0; t + 2 < triangles.Length; t += 3)
        {
            Vector3 a = triangles[t], b = triangles[t + 1], c = triangles[t + 2];
            var lo = Vector2.Min(Vector2.Min(Flat(a), Flat(b)), Flat(c)) - new Vector2(half);
            var hi = Vector2.Max(Vector2.Max(Flat(a), Flat(b)), Flat(c)) + new Vector2(half);
            if (hi.X < gridMin.X || hi.Y < gridMin.Y || lo.X > gridMax.X || lo.Y > gridMax.Y) continue;
            float floor = NavGraph.FloorAt(room, (Flat(a) + Flat(b) + Flat(c)) / 3);
            float minY = MathF.Min(a.Y, MathF.Min(b.Y, c.Y)), maxY = MathF.Max(a.Y, MathF.Max(b.Y, c.Y));
            if (MathF.Abs(minY - floor) > FloorReach || maxY <= floor + FloorReach) continue;
            int x0 = Math.Max(0, (int)MathF.Floor((lo.X - gridMin.X) / grid.CellSize));
            int z0 = Math.Max(0, (int)MathF.Floor((lo.Y - gridMin.Y) / grid.CellSize));
            int x1 = Math.Min(grid.Width - 1, (int)MathF.Floor((hi.X - gridMin.X) / grid.CellSize));
            int z1 = Math.Min(grid.Depth - 1, (int)MathF.Floor((hi.Y - gridMin.Y) / grid.CellSize));
            for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                    if (FlatDistance(grid.CellCentre(x, z), Flat(a), Flat(b), Flat(c)) < half) cells.Add(z * grid.Width + x);
        }
        return cells.ToArray();
    }

    private static Vector2 Flat(Vector3 v) => new(v.X, v.Z);

    /// <summary>The distance on the plane x–z from a point to a (projected) triangle: 0 inside it.</summary>
    private static float FlatDistance(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
    {
        float Cross(Vector2 u, Vector2 v) => u.X * v.Y - u.Y * v.X;
        float d1 = Cross(b - a, p - a), d2 = Cross(c - b, p - b), d3 = Cross(a - c, p - c);
        bool negative = d1 < 0 || d2 < 0 || d3 < 0, positive = d1 > 0 || d2 > 0 || d3 > 0;
        if (!(negative && positive) && MathF.Abs(Cross(b - a, c - a)) > 1e-6f) return 0;
        return MathF.Min(Segment(p, a, b), MathF.Min(Segment(p, b, c), Segment(p, c, a)));
    }

    private static float Segment(Vector2 p, Vector2 a, Vector2 b)
    {
        var d = b - a;
        float t = d.LengthSquared() < 1e-12f ? 0 : Math.Clamp(Vector2.Dot(p - a, d) / d.LengthSquared(), 0, 1);
        return Vector2.Distance(p, a + d * t);
    }

    private readonly record struct Request(int Tick, Fighter Who, int Asked);

    private readonly record struct CellStamp(int Room, int Cell, Fighter Who, bool Moving);

    private sealed class PieceFootprint(PieceKey piece, int room, int[] cells)
    {
        public PieceKey Piece { get; } = piece;
        public int Room { get; } = room;
        public int[] Cells { get; } = cells;
        public bool Solid { get; set; }
    }
}
