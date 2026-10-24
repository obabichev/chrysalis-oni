using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Formats.Domain;

/// <summary>Pathfinding grid cell types, in the data's numbering (low 4 bits of a run byte; docs/formats/ai.md §5).</summary>
public enum NavCellType : byte
{
    Clear = 0,
    NearWall = 1,
    Border1 = 2,
    Border2 = 3,
    SemiPassable = 4,
    Border3 = 5,
    Border4 = 6,
    Stairs = 7,
    Danger = 8,
    Impassable = 9,
}

public static class NavCells
{
    public const int TypeCount = 10;

    private static readonly float[] Costs = { 1f, 2f, 2.5f, 3f, 3.5f, 5f, 10f, 20f, 400f, 1000f };

    /// <summary>The path cost of entering a cell of this type (ai.md §5); unknown types cost as impassable.</summary>
    public static float Cost(NavCellType type) => (int)type < Costs.Length ? Costs[(int)type] : 1000f;
}

/// <summary>The run-length code of the pathfinding grids (ai.md §5).</summary>
public static class NavGridCodec
{
    /// <summary>
    /// Expands <paramref name="data"/>: each byte's low 4 bits are a cell type and its high 4 bits a run of 1–15; a
    /// zero run means the next byte holds the run (0–255). Throws unless exactly <paramref name="cells"/> cells result.
    /// </summary>
    public static NavCellType[] Decode(ReadOnlySpan<byte> data, int cells, string fileName = "grid")
    {
        var result = new NavCellType[cells];
        int at = 0;
        for (int p = 0; p < data.Length; p++)
        {
            byte b = data[p];
            int run = b >> 4;
            if (run == 0)
            {
                if (++p >= data.Length)
                    throw new OniFormatException(fileName, $"grid run at byte {p - 1} is missing its length byte");
                run = data[p];
            }
            if (at + run > cells)
                throw new OniFormatException(fileName, $"grid expands past its {cells} cells (run of {run} at cell {at})");
            result.AsSpan(at, run).Fill((NavCellType)(b & 0x0F));
            at += run;
        }
        if (at != cells) throw new OniFormatException(fileName, $"grid expands to {at} cells, expected {cells}");
        return result;
    }

    /// <summary>The inverse of <see cref="Decode"/> (runs up to 255; runs over 15 take two bytes), for tests and tools.</summary>
    public static byte[] Encode(ReadOnlySpan<NavCellType> cells)
    {
        var output = new List<byte>(cells.Length / 4 + 2);
        for (int i = 0; i < cells.Length;)
        {
            var type = cells[i];
            int run = 1;
            while (i + run < cells.Length && cells[i + run] == type && run < 255) run++;
            if (run > 15) { output.Add((byte)type); output.Add((byte)run); }
            else output.Add((byte)((run << 4) | (byte)type));
            i += run;
        }
        return output.ToArray();
    }
}

/// <summary>
/// One room's pathfinding grid, in Oni coordinates (x, z; like the level data, not engine space). Cell (x, z) is
/// <c>Cells[z * Width + x]</c>. <see cref="Origin"/> = the BNV's minimum corner + the grid origin offset (−2, −2) cells
/// is the <b>centre</b> of cell (0, 0): cell (x, z) covers <see cref="Origin"/> + (x, z) × <see cref="CellSize"/> ± half
/// a cell. That is how the grids were built (corners rounded to the nearest cell) and what the geometry agrees with
/// (ai.md §5 "Alignment"); the original's own world-to-grid conversion sits half a cell further along +X/+Z [L].
/// </summary>
public sealed class NavGrid
{
    public NavGrid(int width, int depth, float cellSize, Vector2 origin, NavCellType[] cells)
    {
        if (cells.Length != width * depth)
            throw new ArgumentException($"{cells.Length} cells for a {width} x {depth} grid", nameof(cells));
        Width = width;
        Depth = depth;
        CellSize = cellSize;
        Origin = origin;
        Cells = cells;
    }

    public int Width { get; }
    public int Depth { get; }
    public float CellSize { get; }
    public Vector2 Origin { get; }
    public NavCellType[] Cells { get; }

    public NavCellType this[int x, int z] => Cells[z * Width + x];

    /// <summary>The centre of cell (x, z) as Oni (x, z).</summary>
    public Vector2 CellCentre(int x, int z) => Origin + new Vector2(x * CellSize, z * CellSize);

    /// <summary>The cell whose centre is nearest an Oni (x, z) point; false when that is outside the grid.</summary>
    public bool TryCellAt(Vector2 point, out int x, out int z)
    {
        x = (int)MathF.Floor((point.X - Origin.X) / CellSize + 0.5f);
        z = (int)MathF.Floor((point.Y - Origin.Y) / CellSize + 0.5f);
        return x >= 0 && z >= 0 && x < Width && z < Depth;
    }
}

/// <summary>How two rooms connect, from the shared ghost quad's flags.</summary>
public enum NavConnectionKind
{
    /// <summary>An open ghost quad.</summary>
    Ghost,
    /// <summary>A ghost quad in a door frame (quad flag DoorFrame): a door may block it.</summary>
    Door,
    /// <summary>A stair outlet at the bottom or top of a staircase (quad flag StairsUp / StairsDown).</summary>
    Stairs,
}

/// <summary>
/// A directed room-to-room connection through ghost quad <see cref="Quad"/> (AKAA). <see cref="EdgeA"/>/<see cref="EdgeB"/>
/// are the quad's two lowest corners (the floor edge a character crosses), Oni coordinates.
/// </summary>
public sealed record NavConnection(int From, int To, int Quad, NavConnectionKind Kind, Vector3 EdgeA, Vector3 EdgeB)
{
    public Vector3 Midpoint => (EdgeA + EdgeB) / 2;
    public float Width => Vector3.Distance(EdgeA, EdgeB);
}

/// <summary>
/// One BNV as a room of the pathfinding graph: bounds (Oni coordinates), flags, its grid (null when it has none) and
/// the indices of its outgoing <see cref="LevelNavigation.Connections"/>.
/// </summary>
public sealed record NavRoom(int Index, BnvFlags Flags, Vector3 Min, Vector3 Max, NavGrid? Grid,
    Vector4 StairPlane, float StairHeight, int[] Connections)
{
    public bool IsStairs => (Flags & (BnvFlags.Stairs | BnvFlags.SpiralStairs)) != 0;

    /// <summary>The root of the BNV's BSP in <see cref="LevelNavigation.Volumes"/> (−1: none; the box is the volume).</summary>
    public int BspRoot { get; init; } = -1;
}

/// <summary>
/// The BSP trees of the BNVs (AKBP over PLEA) [L]: a point lies in a BNV when the walk from its root ends on an inner
/// side. Walking from a node, a point whose value a x + b y + c z + d for the node's plane (negated when the plane index
/// has bit 31) is at most 0 goes to the inner child, else to the outer child; a missing inner child means inside, a
/// missing outer child outside, and that plane is the one that rejects the point.
/// </summary>
public sealed class NavVolumes
{
    public static readonly NavVolumes Empty = new(Array.Empty<Vector4>(), Array.Empty<BnvBspNode>());

    private readonly Vector4[] _planes;
    private readonly BnvBspNode[] _nodes;

    public NavVolumes(Vector4[] planes, BnvBspNode[] nodes)
    {
        _planes = planes;
        _nodes = nodes;
    }

    public int NodeCount => _nodes.Length;

    /// <summary>
    /// Whether <paramref name="point"/> lies in the volume whose BSP starts at <paramref name="root"/>; when it does not,
    /// <paramref name="outside"/> is its value for the rejecting plane (its distance outside it, for a unit normal) and
    /// <paramref name="normal"/> that plane's normal. False with an infinite distance for a root or plane out of range.
    /// </summary>
    public bool Contains(int root, Vector3 point, out float outside, out Vector3 normal)
    {
        outside = float.PositiveInfinity;
        normal = Vector3.Zero;
        int at = root;
        for (int steps = 0; (uint)at < (uint)_nodes.Length && steps <= _nodes.Length; steps++)
        {
            var node = _nodes[at];
            uint index = node.Plane & 0x7FFFFFFF;
            if (index >= (uint)_planes.Length) return false;
            var plane = (node.Plane & 0x80000000) != 0 ? -_planes[index] : _planes[index];
            float value = plane.X * point.X + plane.Y * point.Y + plane.Z * point.Z + plane.W;
            if (value <= 0)
            {
                if (node.Inner < 0) return true;
                at = node.Inner;
            }
            else
            {
                if (node.Outer < 0)
                {
                    outside = value;
                    normal = new Vector3(plane.X, plane.Y, plane.Z);
                    return false;
                }
                at = node.Outer;
            }
        }
        return false;
    }
}

/// <summary>A level's navigation data: its rooms (BNVs) with grids and the ghost-quad connections between them.</summary>
public sealed class LevelNavigation
{
    public static readonly LevelNavigation Empty = new(Array.Empty<NavRoom>(), Array.Empty<NavConnection>());

    public LevelNavigation(IReadOnlyList<NavRoom> rooms, IReadOnlyList<NavConnection> connections)
    {
        Rooms = rooms;
        Connections = connections;
    }

    public IReadOnlyList<NavRoom> Rooms { get; }
    public IReadOnlyList<NavConnection> Connections { get; }

    /// <summary>The rooms' BSP volumes (<see cref="NavRoom.BspRoot"/>); empty when the level has none.</summary>
    public NavVolumes Volumes { get; init; } = NavVolumes.Empty;

    public int CellCount => Rooms.Sum(r => r.Grid?.Cells.Length ?? 0);
}

/// <summary>Reads AKVA/AKBA/AKAA, the BNVs' BSP (AKBP over PLEA) and the grids in the level .raw (docs/formats/ai.md §5).</summary>
public static class NavigationLoader
{
    public static LevelNavigation Read(LevelFiles files, EnvironmentSource env, ICollection<string>? unresolved = null)
    {
        var akev = env.Akev;
        if (akev.Bnvs == 0) return LevelNavigation.Empty;
        var from = env.Environment;
        var bnvs = Akva.Read(Require(files.Resolve(from, akev.Bnvs, unresolved), from, "BNVs (AKVA)"));
        var sides = akev.BnvSides == 0 ? Array.Empty<BnvSide>()
            : Akba.Read(Require(files.Resolve(from, akev.BnvSides, unresolved), from, "BNV sides (AKBA)"));
        var adjacencies = akev.Adjacencies == 0 ? Array.Empty<BnvAdjacency>()
            : Akaa.Read(Require(files.Resolve(from, akev.Adjacencies, unresolved), from, "adjacencies (AKAA)"));
        var raw = from.File.Raw;
        string fileName = from.File.FileName;
        var nav = Build(bnvs, sides, adjacencies, env.Data, (offset, size) =>
            raw?.Read(offset, size) ?? throw new OniFormatException(fileName, "BNV grid needs the level .raw file"), fileName);
        if (akev.BspNodes == 0 || akev.Planes == 0) return nav;
        var nodes = Akbp.Read(Require(files.Resolve(from, akev.BspNodes, unresolved), from, "BNV BSP (AKBP)"));
        var planes = Plea.Read(Require(files.Resolve(from, akev.Planes, unresolved), from, "planes (PLEA)"));
        return new LevelNavigation(nav.Rooms, nav.Connections) { Volumes = new NavVolumes(planes, nodes) };
    }

    /// <summary>
    /// Builds the rooms and connections from the decoded arrays. <paramref name="readRaw"/> returns <c>size</c> bytes at
    /// a .raw offset. Adjacencies whose quad is not a ghost/stair quad are skipped (none in levels 1–4).
    /// </summary>
    public static LevelNavigation Build(BnvRecord[] bnvs, BnvSide[] sides, BnvAdjacency[] adjacencies,
        EnvironmentData env, Func<long, int, byte[]> readRaw, string fileName = "level")
    {
        var connections = new List<NavConnection>();
        var rooms = new NavRoom[bnvs.Length];
        for (int i = 0; i < bnvs.Length; i++)
        {
            var bnv = bnvs[i];
            NavGrid? grid = null;
            if (bnv.GridSize > 0 && bnv.GridX > 0 && bnv.GridZ > 0)
            {
                var cells = NavGridCodec.Decode(readRaw(bnv.GridOffset, bnv.GridSize), bnv.GridX * bnv.GridZ,
                    $"{fileName} BNV {i}");
                var origin = new Vector2(bnv.Min.X + bnv.GridOriginX * bnv.CellSize, bnv.Min.Z + bnv.GridOriginZ * bnv.CellSize);
                grid = new NavGrid(bnv.GridX, bnv.GridZ, bnv.CellSize, origin, cells);
            }

            var outgoing = new List<int>();
            for (int s = Math.Max(0, bnv.FirstSide); s < Math.Min(bnv.EndSide, sides.Length); s++)
            {
                for (int a = Math.Max(0, sides[s].FirstAdjacency); a < Math.Min(sides[s].EndAdjacency, adjacencies.Length); a++)
                {
                    var adjacency = adjacencies[a];
                    if ((uint)adjacency.Quad >= (uint)env.Quads.Length || (uint)adjacency.Bnv >= (uint)bnvs.Length) continue;
                    var quad = env.Quads[adjacency.Quad];
                    if ((quad.Flags & (GunkFlags.Ghost | GunkFlags.StairsUp | GunkFlags.StairsDown)) == 0) continue;
                    var kind = (quad.Flags & (GunkFlags.StairsUp | GunkFlags.StairsDown)) != 0 ? NavConnectionKind.Stairs
                        : (quad.Flags & GunkFlags.DoorFrame) != 0 ? NavConnectionKind.Door
                        : NavConnectionKind.Ghost;
                    var (lowA, lowB) = LowestCorners(env, quad);
                    outgoing.Add(connections.Count);
                    connections.Add(new NavConnection(i, adjacency.Bnv, adjacency.Quad, kind, lowA, lowB));
                }
            }
            rooms[i] = new NavRoom(i, bnv.Flags, bnv.Min, bnv.Max, grid, bnv.StairPlane, bnv.StairHeight, outgoing.ToArray())
            {
                BspRoot = bnv.BspRoot,
            };
        }
        return new LevelNavigation(rooms, connections);
    }

    /// <summary>The quad's two corners with the smallest Y (first found wins ties), Oni coordinates.</summary>
    private static (Vector3, Vector3) LowestCorners(EnvironmentData env, GunkQuad quad)
    {
        int corners = (quad.Flags & GunkFlags.Triangle) != 0 ? 3 : 4;
        Vector3 Point(int c) => (uint)quad.Point(c) < (uint)env.Points.Length ? env.Points[quad.Point(c)] : Vector3.Zero;
        int first = 0;
        for (int c = 1; c < corners; c++) if (Point(c).Y < Point(first).Y) first = c;
        int second = -1;
        for (int c = 0; c < corners; c++)
            if (c != first && (second < 0 || Point(c).Y < Point(second).Y)) second = c;
        return (Point(first), Point(second));
    }

    private static InstanceRef Require(InstanceRef? target, InstanceRef from, string what) =>
        target ?? throw new OniFormatException(from.File.FileName, $"{what} link is missing or unresolved", from.Index, from.Tag);
}
