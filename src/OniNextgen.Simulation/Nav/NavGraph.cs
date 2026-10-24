using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Simulation;

/// <summary>
/// The level's room graph for routing (R-Nav, ai.md §5 "Algorithm"): the rooms of <see cref="LevelNavigation"/> with flag
/// Room (a NoAi room is no node) and its paired ghost-quad connections. Crossing a room from one connection to the next
/// costs the straight distance between their floor-edge midpoints [L]. Doors are linked to connections the original's
/// way (ruling "Doors on the graph", amended in Task 1) [L]: a connection takes the first door, in object order, whose
/// position lies within half the connection's floor-edge width (measured flat) of the edge's midpoint (measured in 3-D)
/// and that has room for it; a door keeps at most two connections, one per direction, and a further one only replaces
/// a clearly (10 %) farther one, or a roughly (within 10 %) as far but wider one, or a roughly as far and as wide one
/// whose reverse is the door's other connection. A replaced connection keeps the door. Routing reads only
/// <see cref="DoorOn"/>: a frame without a door is an open connection, a door on no connection is ignored.
/// </summary>
public sealed class NavGraph
{
    public static readonly NavGraph Empty = Build(LevelNavigation.Empty, Array.Empty<DoorState>());

    private readonly int[] _reverse;
    private readonly DoorState?[] _doorOn;
    private readonly Dictionary<DoorState, List<int>> _byDoor;

    private NavGraph(LevelNavigation navigation, int[] reverse, DoorState?[] doorOn, Dictionary<DoorState, List<int>> byDoor)
    {
        Navigation = navigation;
        _reverse = reverse;
        _doorOn = doorOn;
        _byDoor = byDoor;
        IsEmpty = !Enumerable.Range(0, navigation.Rooms.Count).Any(IsNode);
    }

    public LevelNavigation Navigation { get; }

    /// <summary>True when the level has no room to route in (no navigation, or it failed to decode).</summary>
    public bool IsEmpty { get; }

    public IReadOnlyList<NavRoom> Rooms => Navigation.Rooms;
    public IReadOnlyList<NavConnection> Connections => Navigation.Connections;

    public static NavGraph Build(LevelNavigation navigation, IReadOnlyList<DoorState> doors)
    {
        var connections = navigation.Connections;
        var pairs = new Dictionary<(int, int, int), int>();
        for (int c = 0; c < connections.Count; c++) pairs.TryAdd((connections[c].From, connections[c].To, connections[c].Quad), c);
        var reverse = new int[connections.Count];
        for (int c = 0; c < connections.Count; c++)
            reverse[c] = pairs.TryGetValue((connections[c].To, connections[c].From, connections[c].Quad), out int r) ? r : -1;

        var doorOn = new DoorState?[connections.Count];
        var byDoor = new Dictionary<DoorState, List<int>>();
        var slots = new DoorSlot[doors.Count, 2];
        for (int c = 0; c < connections.Count; c++)
        {
            var connection = connections[c];
            float width = FlatWidth(connection);
            for (int d = 0; d < doors.Count; d++)
            {
                float distanceSq = Vector3.DistanceSquared(doors[d].Door.Object.Position, connection.Midpoint);
                if (distanceSq > width * width / 4) continue;
                int slot = SlotFor(connections, slots, d, c, distanceSq, width);
                if (slot < 0) continue;
                slots[d, slot] = new DoorSlot(c + 1, distanceSq, width);
                doorOn[c] = doors[d];
                if (!byDoor.TryGetValue(doors[d], out var list)) byDoor[doors[d]] = list = new List<int>();
                list.Add(c);
                break;
            }
        }
        return new NavGraph(navigation, reverse, doorOn, byDoor);
    }

    /// <summary>A door's link to a connection: <see cref="Taken"/> is the connection index + 1 (0: free).</summary>
    private readonly record struct DoorSlot(int Taken, float DistanceSq, float Width)
    {
        public int Connection => Taken - 1;
    }

    /// <summary>Which of the door's two links connection <paramref name="c"/> takes (−1: neither) [L].</summary>
    private static int SlotFor(IReadOnlyList<NavConnection> connections, DoorSlot[,] slots, int door, int c,
        float distanceSq, float width)
    {
        var s0 = slots[door, 0];
        var s1 = slots[door, 1];
        var connection = connections[c];
        bool SameWay(DoorSlot s) => s.Taken > 0 && connections[s.Connection].From == connection.From && connections[s.Connection].To == connection.To;
        bool Opposite(DoorSlot s) => s.Taken > 0 && connections[s.Connection].From == connection.To && connections[s.Connection].To == connection.From;
        // A door never links two connections that go the same way: only the slot of a same-way link may be replaced.
        bool may0 = !SameWay(s1), may1 = !SameWay(s0);
        if (may0 && s0.Taken == 0) return 0;
        if (may1 && s1.Taken == 0) return 1;
        if (may0 && s0.DistanceSq > 1.1f * distanceSq) return 0;
        if (may1 && s1.DistanceSq > 1.1f * distanceSq) return 1;
        if (may0 && s0.DistanceSq > 0.9f * distanceSq && s0.Width > width) return 0;
        if (may1 && s1.DistanceSq > 0.9f * distanceSq && s1.Width > width) return 1;
        if (may0 && s0.DistanceSq > 0.9f * distanceSq && s0.Width > 0.9f * width && Opposite(s1)) return 0;
        if (may1 && s1.DistanceSq > 0.9f * distanceSq && s1.Width > 0.9f * width && Opposite(s0)) return 1;
        return -1;
    }

    private static float FlatWidth(NavConnection c) => new Vector2(c.EdgeB.X - c.EdgeA.X, c.EdgeB.Z - c.EdgeA.Z).Length();

    /// <summary>Whether the room is a node of the graph: flag Room and not NoAi.</summary>
    public bool IsNode(int room) =>
        (uint)room < (uint)Rooms.Count && (Rooms[room].Flags & (BnvFlags.Room | BnvFlags.NonAI)) == BnvFlags.Room;

    /// <summary>The connection back through the same quad (−1: unpaired, one in level 3).</summary>
    public int Reverse(int connection) => _reverse[connection];

    /// <summary>The door linked to the connection, or null.</summary>
    public DoorState? DoorOn(int connection) => _doorOn[connection];

    /// <summary>The connections the door is linked to, in connection order (empty: a door on no connection).</summary>
    public IReadOnlyList<int> ConnectionsOf(DoorState door) =>
        _byDoor.TryGetValue(door, out var list) ? list : Array.Empty<int>();

    /// <summary>
    /// The cost of crossing the room between entering through <paramref name="fromConnection"/> and leaving through
    /// <paramref name="toConnection"/>: the straight distance between their midpoints [L].
    /// </summary>
    public float CrossingCost(int fromConnection, int toConnection)
    {
        var from = Connections[fromConnection];
        var to = Connections[toConnection];
        if (from.To != to.From)
            throw new ArgumentException($"connection {fromConnection} enters room {from.To}, {toConnection} leaves room {to.From}");
        return Vector3.Distance(from.Midpoint, to.Midpoint);
    }

    /// <summary>
    /// The floor height of the room at an Oni (x, z): a stair room's plane (a x + b y + c z + d = 0), else the box's
    /// minimum Y.
    /// </summary>
    public static float FloorAt(NavRoom room, Vector2 xz)
    {
        var p = room.StairPlane;
        if (!room.IsStairs || MathF.Abs(p.Y) < 1e-6f) return room.Min.Y;
        return -(p.X * xz.X + p.Z * xz.Y + p.W) / p.Y;
    }

    /// <summary>
    /// Where to walk over the connection's floor edge between <paramref name="before"/> and <paramref name="after"/>: the
    /// edge point nearest the straight segment between them (on the plane x–z), kept <paramref name="inset"/> units
    /// inside the edge's ends (the midpoint when the edge is narrower than twice the inset). The height follows the edge.
    /// </summary>
    public static Vector3 Crossing(NavConnection c, Vector3 before, Vector3 after, float inset)
    {
        var a = new Vector2(c.EdgeA.X, c.EdgeA.Z);
        var edge = new Vector2(c.EdgeB.X, c.EdgeB.Z) - a;
        float length = edge.Length();
        if (length < 1e-4f || length <= 2 * inset) return c.Midpoint;
        var p = new Vector2(before.X, before.Z);
        var q = new Vector2(after.X, after.Z);
        float t = EdgeParameter(a, edge, p, q);
        float margin = inset / length;
        t = Math.Clamp(t, margin, 1 - margin);
        return Vector3.Lerp(c.EdgeA, c.EdgeB, t);
    }

    /// <summary>The parameter (0–1) of the edge point nearest the segment p–q: their intersection, else the best end.</summary>
    private static float EdgeParameter(Vector2 a, Vector2 edge, Vector2 p, Vector2 q)
    {
        var d = q - p;
        float denominator = Cross(edge, d);
        if (MathF.Abs(denominator) > 1e-6f)
        {
            float t = Cross(p - a, d) / denominator;
            float u = Cross(p - a, edge) / denominator;
            if (t is >= 0 and <= 1 && u is >= 0 and <= 1) return t;
        }
        // No crossing: the nearest pair has an end of one segment; try the edge's ends and the segment's ends projected.
        float best = 0, bestDistance = float.MaxValue;
        foreach (float candidate in new[] { 0f, 1f, Project(a, edge, p), Project(a, edge, q) })
        {
            float distance = DistanceToSegment(a + edge * candidate, p, q);
            if (distance < bestDistance - 1e-6f) (best, bestDistance) = (candidate, distance);
        }
        return best;
    }

    private static float Cross(Vector2 u, Vector2 v) => u.X * v.Y - u.Y * v.X;

    private static float Project(Vector2 a, Vector2 edge, Vector2 point) =>
        Math.Clamp(Vector2.Dot(point - a, edge) / edge.LengthSquared(), 0, 1);

    private static float DistanceToSegment(Vector2 point, Vector2 p, Vector2 q)
    {
        var d = q - p;
        float t = d.LengthSquared() < 1e-12f ? 0 : Math.Clamp(Vector2.Dot(point - p, d) / d.LengthSquared(), 0, 1);
        return Vector2.Distance(point, p + d * t);
    }
}
