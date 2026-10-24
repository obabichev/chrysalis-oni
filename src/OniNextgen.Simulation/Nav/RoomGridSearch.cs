using System.Numerics;
using OniNextgen.Formats.Domain;

namespace OniNextgen.Simulation;

/// <summary>A cell of a room's grid (x along Oni X, z along Oni Z).</summary>
public readonly record struct GridCell(int X, int Z);

/// <summary>How a grid search ended.</summary>
public enum NavSearchStatus
{
    Found,
    NoPath,

    /// <summary>Found after moving the start or the goal out of blocked cells.</summary>
    Snapped,
}

/// <summary>The overlay's veto on a cell of the searched grid (characters, closed doors; null: none).</summary>
public delegate bool CellBlocked(int x, int z);

/// <summary>
/// A* over one room's grid (ruling "In-room search"; ai.md §5 costs). Steps go to the 8 neighbours; entering a cell costs
/// its <see cref="NavCells.Cost"/> × the step's length in cells (1, or √2 on a diagonal), so clear 1, near wall 2,
/// borders 2.5/3/5/10, semi-passable 3.5, stairs 20 and danger 400 are all passable; a diagonal step never passes a
/// blocked orthogonal neighbour. A cell is blocked when it is Impassable (unless the search allows impassable cells, at
/// their data cost 1000) or the overlay vetoes it. A start in blocked cells may leave them through at most
/// <see cref="ImpassableEscapeCells"/> further blocked cells; a goal in blocked cells moves to the nearest free cell
/// within <see cref="SnapCells"/> cells (by distance from the goal, then cell index), or there is no path. The
/// heuristic is the octile distance (cost 1 per cell), and ties in the open list go to the lower cell index, so equal
/// searches give equal paths. The raw path (the start, the centres of the cells between, the goal) is smoothed:
/// from each waypoint the walker goes straight to the last of the following raw points it can reach by an unbroken run
/// of clear grid rays (<see cref="RayClear"/>, allowing only cells no dearer than the dearest raw cell on the way, never
/// past a blocked cell, never across impassable cells). Buffers are reused between searches; one search object serves
/// grids of up to the size it was made for.
/// </summary>
public sealed class RoomGridSearch
{
    public const int SnapCells = 3, ImpassableEscapeCells = 3;

    private static readonly float ImpassableCost = NavCells.Cost(NavCellType.Impassable);
    private static readonly float Diagonal = MathF.Sqrt(2);

    private readonly float[] _cost;
    private readonly int[] _parent;
    private readonly int[] _seen;
    private readonly int[] _closed;
    private readonly sbyte[] _escape;
    private readonly PriorityQueue<int, (float, int)> _open = new();
    private readonly List<int> _cells = new();
    private readonly List<Vector2> _raw = new();
    private readonly List<float> _rawCost = new();
    private int _stamp;

    public RoomGridSearch(int maxCells)
    {
        _cost = new float[maxCells];
        _parent = new int[maxCells];
        _seen = new int[maxCells];
        _closed = new int[maxCells];
        _escape = new sbyte[maxCells];
    }

    /// <summary>Cells expanded by the last search (the budget's unit).</summary>
    public int Expanded { get; private set; }

    /// <summary>
    /// The path from <paramref name="from"/> to <paramref name="to"/> (Oni x, z) over <paramref name="grid"/>: smoothed
    /// waypoints into <paramref name="waypoints"/>, without <paramref name="from"/>, ending at the goal (or the free cell
    /// it moved to). Points outside the grid count from the nearest cell on its edge.
    /// </summary>
    public NavSearchStatus Find(NavGrid grid, Vector2 from, Vector2 to, CellBlocked? blocked, bool allowImpassable,
        List<Vector2> waypoints)
    {
        if (grid.Cells.Length > _cost.Length)
            throw new ArgumentException($"a grid of {grid.Cells.Length} cells for a search of {_cost.Length}", nameof(grid));
        waypoints.Clear();
        Expanded = 0;
        if (++_stamp == int.MaxValue)
        {
            Array.Clear(_seen);
            Array.Clear(_closed);
            _stamp = 1;
        }
        int width = grid.Width;
        var start = Clamp(grid, from);
        var goal = Clamp(grid, to);
        bool Blocked(int x, int z) => !allowImpassable && grid[x, z] == NavCellType.Impassable || blocked?.Invoke(x, z) == true;
        float CostOf(int x, int z) => grid[x, z] == NavCellType.Impassable ? ImpassableCost : NavCells.Cost(grid[x, z]);

        bool snapped = Blocked(start.X, start.Z);
        var goalPoint = to;
        if (Blocked(goal.X, goal.Z))
        {
            if (Snap(grid, to, goal, Blocked) is not { } free) return NavSearchStatus.NoPath;
            goal = free;
            goalPoint = grid.CellCentre(free.X, free.Z);
            snapped = true;
        }

        int startIndex = start.Z * width + start.X, goalIndex = goal.Z * width + goal.X;
        _open.Clear();
        _cost[startIndex] = 0;
        _parent[startIndex] = -1;
        _escape[startIndex] = (sbyte)(Blocked(start.X, start.Z) ? 0 : -1);
        _seen[startIndex] = _stamp;
        _open.Enqueue(startIndex, (Heuristic(start, goal), startIndex));
        bool found = false;
        while (_open.TryDequeue(out int at, out _))
        {
            if (_closed[at] == _stamp) continue;
            _closed[at] = _stamp;
            Expanded++;
            if (at == goalIndex)
            {
                found = true;
                break;
            }
            int x = at % width, z = at / width;
            for (int dz = -1; dz <= 1; dz++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (dx == 0 && dz == 0) continue;
                    int nx = x + dx, nz = z + dz;
                    if (nx < 0 || nz < 0 || nx >= width || nz >= grid.Depth) continue;
                    int next = nz * width + nx;
                    if (_closed[next] == _stamp) continue;
                    bool diagonal = dx != 0 && dz != 0;
                    if (diagonal && (Blocked(nx, z) || Blocked(x, nz))) continue;
                    int escape = -1;
                    if (Blocked(nx, nz))
                    {
                        if (_escape[at] < 0 || _escape[at] >= ImpassableEscapeCells) continue;
                        escape = _escape[at] + 1;
                    }
                    float cost = _cost[at] + (diagonal ? Diagonal : 1) * CostOf(nx, nz);
                    if (_seen[next] == _stamp && cost >= _cost[next]) continue;
                    _seen[next] = _stamp;
                    _cost[next] = cost;
                    _parent[next] = at;
                    _escape[next] = (sbyte)escape;
                    _open.Enqueue(next, (cost + Heuristic(new GridCell(nx, nz), goal), next));
                }
        }
        if (!found) return NavSearchStatus.NoPath;

        // The raw path: the start, the centres of the cells between, the goal; with each point's cell cost.
        _cells.Clear();
        for (int c = goalIndex; c >= 0; c = _parent[c]) _cells.Add(c);
        _cells.Reverse();
        _raw.Clear();
        _rawCost.Clear();
        for (int i = 0; i < _cells.Count; i++)
        {
            int c = _cells[i];
            _raw.Add(i == 0 ? from : i == _cells.Count - 1 ? goalPoint : grid.CellCentre(c % width, c / width));
            _rawCost.Add(CostOf(c % width, c / width));
        }
        if (_raw.Count == 1) _raw.Add(goalPoint);
        if (_rawCost.Count == 1) _rawCost.Add(_rawCost[0]);
        Smooth(grid, blocked, waypoints);
        return snapped ? NavSearchStatus.Snapped : NavSearchStatus.Found;
    }

    /// <summary>From each waypoint, the last raw point reachable by an unbroken run of clear rays (see the class).</summary>
    private void Smooth(NavGrid grid, CellBlocked? blocked, List<Vector2> waypoints)
    {
        int last = _raw.Count - 1;
        int i = 0;
        while (i < last)
        {
            int j = i + 1;
            float dearest = MathF.Max(_rawCost[i], _rawCost[j]);
            while (j < last)
            {
                float next = MathF.Max(dearest, _rawCost[j + 1]);
                if (next >= ImpassableCost || !RayClear(grid, _raw[i], _raw[j + 1], next, blocked)) break;
                dearest = next;
                j++;
            }
            waypoints.Add(_raw[j]);
            i = j;
        }
    }

    /// <summary>The cell of a point (nearest centre), clamped onto the grid.</summary>
    private static GridCell Clamp(NavGrid grid, Vector2 point)
    {
        grid.TryCellAt(point, out int x, out int z);
        return new GridCell(Math.Clamp(x, 0, grid.Width - 1), Math.Clamp(z, 0, grid.Depth - 1));
    }

    /// <summary>The free cell within <see cref="SnapCells"/> of <paramref name="cell"/> nearest the point (then the lower index).</summary>
    private static GridCell? Snap(NavGrid grid, Vector2 point, GridCell cell, Func<int, int, bool> blocked)
    {
        GridCell? best = null;
        float bestDistance = float.MaxValue;
        for (int z = Math.Max(0, cell.Z - SnapCells); z <= Math.Min(grid.Depth - 1, cell.Z + SnapCells); z++)
            for (int x = Math.Max(0, cell.X - SnapCells); x <= Math.Min(grid.Width - 1, cell.X + SnapCells); x++)
            {
                if (blocked(x, z)) continue;
                float distance = Vector2.DistanceSquared(grid.CellCentre(x, z), point);
                if (distance < bestDistance) (best, bestDistance) = (new GridCell(x, z), distance);
            }
        return best;
    }

    /// <summary>The octile distance in cells (the cheapest possible cost).</summary>
    private static float Heuristic(GridCell a, GridCell b)
    {
        int dx = Math.Abs(a.X - b.X), dz = Math.Abs(a.Z - b.Z);
        return Math.Max(dx, dz) + (Diagonal - 1) * Math.Min(dx, dz);
    }

    /// <summary>
    /// Whether the straight segment a–b (Oni x, z) crosses only grid cells that are inside the grid, not vetoed and no
    /// dearer than <paramref name="maxCost"/>. The walk visits every cell the segment touches, stepping one axis at a time
    /// (at an exact corner it also visits a side cell), so it never slips between two diagonal neighbours: a cell only
    /// touched at a corner must not be vetoed or (unless <paramref name="maxCost"/> allows it) impassable, but its cost
    /// does not count.
    /// </summary>
    public static bool RayClear(NavGrid grid, Vector2 a, Vector2 b, float maxCost, CellBlocked? blocked)
    {
        var line = new GridLine(grid, a, b);
        while (line.Next(out int x, out int z, out float length))
        {
            if (x < 0 || z < 0 || x >= grid.Width || z >= grid.Depth || blocked?.Invoke(x, z) == true) return false;
            var type = grid[x, z];
            // A cell only touched at a corner costs nothing, but an impassable one still closes the gap.
            if (NavCells.Cost(type) > maxCost && (length > 1e-4f || type == NavCellType.Impassable)) return false;
        }
        return true;
    }

    /// <summary>
    /// The cost of walking the polyline over the grid: for every cell a segment crosses, the cell's cost × the length
    /// of the segment inside it, in cells (outside the grid: the impassable cost). A straight run over clear cells costs
    /// its length in cells.
    /// </summary>
    public static float PathCost(NavGrid grid, IReadOnlyList<Vector2> points)
    {
        float total = 0;
        for (int i = 0; i + 1 < points.Count; i++)
        {
            var line = new GridLine(grid, points[i], points[i + 1]);
            while (line.Next(out int x, out int z, out float length))
            {
                bool inside = x >= 0 && z >= 0 && x < grid.Width && z < grid.Depth;
                total += length * (inside ? NavCells.Cost(grid[x, z]) : ImpassableCost);
            }
        }
        return total;
    }

    /// <summary>
    /// The cells a segment crosses, in order, with the length of the segment inside each (in cells); at an exact corner
    /// the walk visits the cell along X first (with no length), then goes on along Z.
    /// </summary>
    private struct GridLine
    {
        private readonly Vector2 _direction;
        private readonly int _stepX, _stepZ;
        private readonly float _deltaX, _deltaZ, _length;
        private float _nextX, _nextZ, _at;
        private int _x, _z;
        private bool _done;

        public GridLine(NavGrid grid, Vector2 a, Vector2 b)
        {
            // Grid space: cell (x, z) spans [x − ½, x + ½) around its centre; shift by ½ so cells are [x, x + 1).
            var u = (a - grid.Origin) / grid.CellSize + new Vector2(0.5f);
            var v = (b - grid.Origin) / grid.CellSize + new Vector2(0.5f);
            _direction = v - u;
            _length = _direction.Length();
            _x = (int)MathF.Floor(u.X);
            _z = (int)MathF.Floor(u.Y);
            _stepX = Math.Sign(_direction.X);
            _stepZ = Math.Sign(_direction.Y);
            // Parameters along the segment (0–1) of the next X and Z cell boundaries, and the parameter step per cell.
            _deltaX = _stepX == 0 ? float.MaxValue : 1 / MathF.Abs(_direction.X);
            _deltaZ = _stepZ == 0 ? float.MaxValue : 1 / MathF.Abs(_direction.Y);
            _nextX = _stepX == 0 ? float.MaxValue : ((_stepX > 0 ? MathF.Floor(u.X) + 1 - u.X : u.X - MathF.Floor(u.X)) * _deltaX);
            _nextZ = _stepZ == 0 ? float.MaxValue : ((_stepZ > 0 ? MathF.Floor(u.Y) + 1 - u.Y : u.Y - MathF.Floor(u.Y)) * _deltaZ);
            _at = 0;
            _done = false;
        }

        public bool Next(out int x, out int z, out float length)
        {
            x = _x;
            z = _z;
            length = 0;
            if (_done) return false;
            float leave = MathF.Min(1, MathF.Min(_nextX, _nextZ));
            length = (leave - _at) * _length;
            if (leave >= 1)
            {
                _done = true;
                return true;
            }
            _at = leave;
            if (_nextX <= _nextZ)
            {
                _x += _stepX;
                _nextX += _deltaX;
            }
            else
            {
                _z += _stepZ;
                _nextZ += _deltaZ;
            }
            return true;
        }
    }
}
