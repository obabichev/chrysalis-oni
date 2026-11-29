using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Simulation;

/// <summary>
/// What the planner asks of the world's dynamic state (ruling "Dynamic overlay"): whether a character may cross a
/// connection, whether and how muffled a noise passes one, which cells of a room are blocked for a character, the
/// room's grid as switched pieces leave it (amended in Task 4; null: the data's grid), and a version that changes with
/// any of it.
/// </summary>
public interface INavOverlay
{
    bool MayCross(int connection, Fighter? who);
    bool SoundPasses(int connection, AiSoundType type, out float factor);
    CellBlocked? BlockedFor(int room, Fighter? who);
    NavGrid? GridFor(int room) => null;
    int Version { get; }
}

/// <summary>
/// An overlay without characters or pieces. Without a graph every connection is open; with one, the doors on it are
/// read live by <see cref="NavPlanner.DoorLets"/> and <see cref="NavPlanner.SoundThrough"/> (tests, and a world before
/// its navigation system).
/// </summary>
public sealed class StaticNavOverlay(NavGraph? graph = null) : INavOverlay
{
    public bool MayCross(int connection, Fighter? who) => graph is null || NavPlanner.DoorLets(graph, connection);

    public bool SoundPasses(int connection, AiSoundType type, out float factor)
    {
        factor = 1;
        return graph is null || NavPlanner.SoundThrough(graph, connection, type, out factor);
    }

    public CellBlocked? BlockedFor(int room, Fighter? who) => null;
    public int Version => 0;
}

/// <summary>
/// Why a plan failed (<see cref="NoProgress"/>: a walker made no progress on its route, added in Task 5;
/// <see cref="DoorShut"/>: the door on its way would not open for it, added in Task 6).
/// </summary>
public enum NavFailure { None, NoNavigation, StartOutside, GoalOutside, NoRoute, NoGridPath, NoProgress, DoorShut }

/// <summary>
/// One room of a route: walk through <see cref="Room"/> to <see cref="Crossing"/> on connection <see cref="Exit"/>'s floor
/// edge (−1: the goal's room, <see cref="Crossing"/> is the goal).
/// </summary>
public readonly record struct NavLeg(int Room, int Exit, Vector3 Crossing);

/// <summary>A route over the room graph: its legs in order, the goal (on its room's floor), the straight length along the crossings, the overlay version it was planned at.</summary>
public sealed record NavRoute(IReadOnlyList<NavLeg> Legs, Vector3 Goal, float Length, int Version);

/// <summary>A route, or why there is none.</summary>
public readonly record struct NavPlan(NavRoute? Route, NavFailure Failure);

/// <summary>
/// The room-graph distances from one noise (R-Hearing's path part, ruling "Hearing by path"), searched once and asked by
/// every hearer: <see cref="DistanceTo"/> is null beyond the search's limit or without a way.
/// </summary>
public sealed class NavSoundField
{
    internal static readonly NavSoundField None = new(null, Vector3.Zero, -1, float.PositiveInfinity, Array.Empty<float>(), Array.Empty<float>(), 0);

    private readonly NavGraph? _graph;
    private readonly Vector3 _from;
    private readonly int _room;
    private readonly float _limit;
    private readonly float[] _cost, _factor;

    internal NavSoundField(NavGraph? graph, Vector3 from, int room, float limit, float[] cost, float[] factor, int expanded)
    {
        _graph = graph;
        _from = from;
        _room = room;
        _limit = limit;
        _cost = cost;
        _factor = factor;
        Expanded = expanded;
    }

    /// <summary>Connections settled by the search.</summary>
    public int Expanded { get; }

    /// <summary>The path distance from the noise to <paramref name="point"/> in <paramref name="room"/> (its located room).</summary>
    public float? DistanceTo(Vector3 point, int room)
    {
        if (_graph is null || _room < 0 || room < 0) return null;
        float best = room == _room ? Vector3.Distance(_from, point) : float.PositiveInfinity;
        var connections = _graph.Connections;
        for (int c = 0; c < _cost.Length; c++)
        {
            if (connections[c].To != room || float.IsPositiveInfinity(_cost[c])) continue;
            best = MathF.Min(best, _cost[c] + _factor[c] * Vector3.Distance(connections[c].Midpoint, point));
        }
        return best <= _limit ? best : null;
    }
}

/// <summary>
/// The two-level planner (R-Nav; ai.md §5 "Algorithm"; rulings "Graph", "Doors on the graph", "In-room search"). A
/// route is a graph search over (room, entry connection) states: from the start point to a connection's floor-edge
/// midpoint costs the straight distance, crossing a room from one connection to the next costs
/// <see cref="NavGraph.CrossingCost"/>, and from the last connection to the goal the straight distance; the heuristic is
/// the straight distance to the goal; equal priorities go to the lower connection index; a connection the overlay
/// refuses is no edge, and going back into the room just left is never tried [L]. The legs' walking
/// crossings are <see cref="NavGraph.Crossing"/> between the previous point and the next connection's midpoint (or the
/// goal), kept the character's radius + 1 inside the edge. Rooms are refined lazily (<see cref="Refine"/>: one grid
/// search per room actually walked, retried once with impassable cells allowed). Path distances use the same costs,
/// bounded by a limit; sound paths through a closed door are allowed only for the types its class lets through and
/// multiply everything beyond the door's connection (not the way up to it) by the class's distance factor [L].
/// </summary>
public sealed class NavPlanner
{
    /// <summary>The crossing inset without a character (Oni units).</summary>
    public const float DefaultInset = 3f;

    private readonly NavGraph _graph;
    private readonly NavLocator _locator;
    private readonly INavOverlay _overlay;
    private readonly float[] _cost;
    private readonly int[] _parent;
    private readonly int[] _seen;
    private readonly int[] _closed;
    private readonly float[] _factor;
    private readonly PriorityQueue<int, (float, int)> _open = new();
    private int _stamp;

    public NavPlanner(NavGraph graph, NavLocator locator, INavOverlay overlay)
    {
        _graph = graph;
        _locator = locator;
        _overlay = overlay;
        int n = graph.Connections.Count + 1;
        _cost = new float[n];
        _parent = new int[n];
        _seen = new int[n];
        _closed = new int[n];
        _factor = new float[n];
    }

    /// <summary>Graph states (connections) expanded by the last plan, path distance or sound field.</summary>
    public int Expanded { get; private set; }

    /// <summary>Grid cells expanded by the last <see cref="Refine"/>, both tries together (the budget's unit).</summary>
    public int RefineExpanded { get; private set; }

    /// <summary>
    /// [L] Whether a route may cross the connection: no door on it, or a door that is not jammed and either unlocked or
    /// locked OneWay with the connection coming from its open side (the side of the connection's source room centre).
    /// Manual doors count like any other: an AI opens them by walking up (ai.md §5 "Manual doors and AIs").
    /// R-OpenDoorLets (ours, play-through 5): a door that is opening or open lets a route through whatever its lock, as
    /// its doorway does (a lock only stops it opening; R-DoorClear keeps it from shutting on whoever is in the doorway).
    /// Level 14's <c>closethedoor</c> locks door 36 behind the first ambusher out, while it is open; the second, still
    /// behind it, found no route, stayed, and the door that only their deaths unlock stayed locked.
    /// </summary>
    public static bool DoorLets(NavGraph graph, int connection)
    {
        if (graph.DoorOn(connection) is not { } door) return true;
        if (door.Jammed) return false;
        if (!door.Locked || door.Phase is DoorPhase.Opening or DoorPhase.Open) return true;
        var flags = door.Door.Object.Flags;
        if ((flags & DoorFlags.OneWay) == 0) return false;
        var room = graph.Rooms[graph.Connections[connection].From];
        bool front = Vector3.Dot(door.Normal, (room.Min + room.Max) / 2 - door.Door.Object.Position) > 0;
        return (flags & DoorFlags.Reverse) != 0 ? !front : front;
    }

    /// <summary>
    /// [L] Whether a noise of <paramref name="type"/> passes the connection, and the factor on its length from there on:
    /// no door or a door that is not closed (<see cref="DoorState.Closed"/>) passes at 1; a closed door only the types its
    /// class lets through, at <see cref="DoorClass.AiSoundDistanceFactor"/>; a closed door without a class passes nothing.
    /// </summary>
    public static bool SoundThrough(NavGraph graph, int connection, AiSoundType type, out float factor)
    {
        factor = 1;
        if (graph.DoorOn(connection) is not { Closed: true } door) return true;
        if (door.Door.Class is not { } doorClass || !doorClass.Passes(type) || doorClass.AiSoundDistanceFactor is not { } f) return false;
        factor = f;
        return true;
    }

    /// <summary>The route from <paramref name="from"/> to <paramref name="to"/> for <paramref name="who"/>: rooms and crossings only.</summary>
    public NavPlan Plan(Vector3 from, Vector3 to, Fighter? who, int fromHint = -1)
    {
        Expanded = 0;
        if (_graph.IsEmpty) return new NavPlan(null, NavFailure.NoNavigation);
        int start = _locator.RoomAt(from, fromHint);
        if (start < 0) return new NavPlan(null, NavFailure.StartOutside);
        int goalRoom = _locator.RoomAt(to);
        if (goalRoom < 0) return new NavPlan(null, NavFailure.GoalOutside);
        var goal = to with { Y = NavGraph.FloorAt(_graph.Rooms[goalRoom], new Vector2(to.X, to.Z)) };
        if (start == goalRoom)
            return new NavPlan(new NavRoute(new[] { new NavLeg(start, -1, goal) }, goal, Vector3.Distance(from, goal), _overlay.Version),
                NavFailure.None);

        int last = Search(from, start, goal, goalRoom, float.PositiveInfinity, c => _overlay.MayCross(c, who), null);
        if (last < 0) return new NavPlan(null, NavFailure.NoRoute);
        var chain = new List<int>();
        for (int c = last; c >= 0; c = _parent[c]) chain.Add(c);
        chain.Reverse();

        float inset = who is null ? DefaultInset : who.Controller.Shape.Radius + 1;
        var legs = new List<NavLeg>(chain.Count + 1);
        var at = from;
        float length = 0;
        for (int i = 0; i < chain.Count; i++)
        {
            var connection = _graph.Connections[chain[i]];
            var next = i + 1 < chain.Count ? _graph.Connections[chain[i + 1]].Midpoint : goal;
            var crossing = NavGraph.Crossing(connection, at, next, inset);
            legs.Add(new NavLeg(connection.From, chain[i], crossing));
            length += Vector3.Distance(at, crossing);
            at = crossing;
        }
        legs.Add(new NavLeg(goalRoom, -1, goal));
        length += Vector3.Distance(at, goal);
        return new NavPlan(new NavRoute(legs, goal, length, _overlay.Version), NavFailure.None);
    }

    /// <summary>
    /// The grid path through leg <paramref name="leg"/>'s room from <paramref name="from"/> to the leg's crossing into
    /// <paramref name="waypoints"/> (Oni x, z) over the overlay's grid of the room (<see cref="INavOverlay.GridFor"/>, else
    /// the data's): the overlay's blocked cells vetoed, retried once with impassable cells allowed; a room without a grid
    /// is crossed straight.
    /// </summary>
    public NavSearchStatus Refine(NavRoute route, int leg, Vector3 from, Fighter? who, RoomGridSearch search, List<Vector2> waypoints)
    {
        var target = route.Legs[leg].Crossing;
        var to = new Vector2(target.X, target.Z);
        RefineExpanded = 0;
        if ((_overlay.GridFor(route.Legs[leg].Room) ?? _graph.Rooms[route.Legs[leg].Room].Grid) is not { } grid)
        {
            waypoints.Clear();
            waypoints.Add(to);
            return NavSearchStatus.Found;
        }
        var blocked = _overlay.BlockedFor(route.Legs[leg].Room, who);
        var start = new Vector2(from.X, from.Z);
        var status = search.Find(grid, start, to, blocked, false, waypoints);
        RefineExpanded = search.Expanded;
        if (status != NavSearchStatus.NoPath) return status;
        status = search.Find(grid, start, to, blocked, true, waypoints);
        RefineExpanded += search.Expanded;
        return status;
    }

    /// <summary>The route length from <paramref name="from"/> to <paramref name="to"/> for <paramref name="who"/>; null without a route within <paramref name="limit"/>.</summary>
    public float? PathDistance(Vector3 from, Vector3 to, float limit, Fighter? who)
    {
        Expanded = 0;
        if (_graph.IsEmpty) return null;
        int start = _locator.RoomAt(from), goalRoom = _locator.RoomAt(to);
        if (start < 0 || goalRoom < 0) return null;
        if (start == goalRoom)
        {
            float straight = Vector3.Distance(from, to);
            return straight <= limit ? straight : null;
        }
        int last = Search(from, start, to, goalRoom, limit, c => _overlay.MayCross(c, who), null);
        if (last < 0) return null;
        float distance = _cost[_graph.Connections.Count];
        return distance <= limit ? distance : null;
    }

    /// <summary>The bounded sound distances from a noise at <paramref name="from"/> (one search for every hearer).</summary>
    public NavSoundField SoundField(Vector3 from, float limit, AiSoundType type)
    {
        Expanded = 0;
        if (_graph.IsEmpty) return NavSoundField.None;
        int start = _locator.RoomAt(from);
        if (start < 0) return new NavSoundField(_graph, from, -1, limit, Array.Empty<float>(), Array.Empty<float>(), 0);
        float Through(int c) => _overlay.SoundPasses(c, type, out float f) ? f : 0;
        Search(from, start, from, -1, limit, null, Through);
        int n = _graph.Connections.Count;
        var cost = new float[n];
        var factor = new float[n];
        for (int c = 0; c < n; c++)
        {
            bool reached = _seen[c] == _stamp && _cost[c] <= limit;
            cost[c] = reached ? _cost[c] : float.PositiveInfinity;
            factor[c] = reached ? _factor[c] : 1;
        }
        return new NavSoundField(_graph, from, start, limit, cost, factor, Expanded);
    }

    /// <summary>
    /// The graph search over connections. Movement passes <paramref name="mayCross"/>; sound passes
    /// <paramref name="soundFactor"/> (0: no way; otherwise the factor on this crossing and beyond). With a goal room it
    /// returns the last connection of the cheapest way (−1: none within <paramref name="limit"/>); without one
    /// (<paramref name="goalRoom"/> −1) it settles everything within the limit and returns −1.
    /// </summary>
    private int Search(Vector3 from, int start, Vector3 goal, int goalRoom, float limit, Func<int, bool>? mayCross,
        Func<int, float>? soundFactor)
    {
        if (++_stamp == int.MaxValue)
        {
            Array.Clear(_seen);
            Array.Clear(_closed);
            _stamp = 1;
        }
        _open.Clear();
        var connections = _graph.Connections;
        int goalState = connections.Count;
        float Heuristic(Vector3 p) => goalRoom < 0 ? 0 : Vector3.Distance(p, goal);

        void Offer(int state, int parent, float cost, float factor, Vector3 at)
        {
            if (state != goalState && cost > limit) return;
            if (_seen[state] == _stamp && cost >= _cost[state]) return;
            _seen[state] = _stamp;
            _cost[state] = cost;
            _parent[state] = parent;
            _factor[state] = factor;
            float f = cost + (state == goalState ? 0 : factor * Heuristic(at));
            if (f > limit) return;
            _open.Enqueue(state, (f, state));
        }

        bool Allowed(int c, out float factor)
        {
            factor = 1;
            if (!_graph.IsNode(connections[c].To)) return false;
            if (soundFactor is not null)
            {
                factor = soundFactor(c);
                return factor > 0;
            }
            return mayCross is null || mayCross(c);
        }

        foreach (int c in _graph.Rooms[start].Connections)
        {
            if (!Allowed(c, out float f)) continue;
            Offer(c, -1, Vector3.Distance(from, connections[c].Midpoint), f, connections[c].Midpoint);
        }
        while (_open.TryDequeue(out int state, out _))
        {
            if (_closed[state] == _stamp) continue;
            _closed[state] = _stamp;
            if (state == goalState) return _parent[state];
            Expanded++;
            var connection = connections[state];
            float factor = _factor[state];
            if (connection.To == goalRoom)
                Offer(goalState, state, _cost[state] + factor * Vector3.Distance(connection.Midpoint, goal), factor, goal);
            foreach (int next in _graph.Rooms[connection.To].Connections)
            {
                if (connections[next].To == connection.From || _closed[next] == _stamp || !Allowed(next, out float f)) continue;
                Offer(next, state, _cost[state] + factor * _graph.CrossingCost(state, next), factor * f, connections[next].Midpoint);
            }
        }
        return -1;
    }
}
