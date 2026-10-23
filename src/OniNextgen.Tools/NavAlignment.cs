using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Tools;

/// <summary>
/// `onitool nav-align &lt;level&gt;`: measures how the BNV pathfinding grids line up with the level geometry
/// (docs/formats/ai.md §5, "Alignment"). Everything is in Oni units.
///
/// Wall probe: for every cell of a non-stair room, a box of the cell's footprint from 4 to 20 units above the room
/// floor (the BNV's bottom) is tested against the character-collision triangles that are not walkable (|normal.y| ≤ 0.5);
/// grid Impassable cells should be blocked and Clear cells free. Floor probe: a vertical line at the cell centre should
/// meet a walkable triangle (normal.y ≥ 0.5) at a valid floor height under Clear cells and none under Danger cells.
/// Both are repeated with the cell centres shifted by −4..4 units on X and Z to find the best offset; offset 0 is
/// <see cref="NavGrid.CellCentre"/> (origin = centre of cell 0), (2, 2) the original runtime's conversion [L].
/// </summary>
public static class NavAlignment
{
    private const float BucketSize = 16f;

    public static void Run(GameData data, int level, TextWriter output, bool scan)
    {
        using var files = data.OpenLevel(level);
        var env = LevelLoader.ReadEnvironment(files);
        var nav = NavigationLoader.Read(files, env);
        var walls = new TriangleIndex();
        var floors = new TriangleIndex();
        var aiImpassable = new TriangleIndex();
        foreach (var quad in env.Data.Quads)
        {
            int corners = (quad.Flags & GunkFlags.Triangle) != 0 ? 3 : 4;
            if (Enumerable.Range(0, corners).Any(c => (uint)quad.Point(c) >= (uint)env.Data.Points.Length)) continue;
            var p = Enumerable.Range(0, 4).Select(c => env.Data.Points[quad.Point(Math.Min(c, corners - 1))]).ToArray();
            var normal = Vector3.Normalize(Vector3.Cross(p[1] - p[0], p[2] - p[0]));
            if (float.IsNaN(normal.Y)) continue;
            bool pathQuad = (quad.Flags & (GunkFlags.Ghost | GunkFlags.StairsUp | GunkFlags.StairsDown | GunkFlags.DoorFrame)) != 0;
            if ((quad.Flags & GunkFlags.Impassable) != 0)
            {
                aiImpassable.Add(p[0], p[1], p[2]);
                if (corners == 4) aiImpassable.Add(p[0], p[2], p[3]);
            }
            if (MathF.Abs(normal.Y) <= 0.5f && LevelCollisionBuilder.Collides(quad.Flags))
            {
                walls.Add(p[0], p[1], p[2]);
                if (corners == 4) walls.Add(p[0], p[2], p[3]);
            }
            else if (normal.Y >= 0.5f && !pathQuad)
            {
                floors.Add(p[0], p[1], p[2]);
                if (corners == 4) floors.Add(p[0], p[2], p[3]);
            }
        }

        output.WriteLine($"level {level}: {nav.Rooms.Count} rooms, {nav.CellCount} cells, {walls.Count} wall and {floors.Count} floor triangles");
        var offsets = scan
            ? (from dz in Enumerable.Range(-4, 9) from dx in Enumerable.Range(-4, 9) select new Vector2(dx, dz)).ToList()
            : new List<Vector2> { Vector2.Zero, new(2, 2) };
        var results = offsets.Select(o => (Offset: o, Score: Measure(nav, walls, floors, o))).ToList();
        foreach (var (offset, s) in results.OrderByDescending(r => r.Score.Balanced).Take(scan ? 6 : 2)
                     .Concat(results.Where(r => r.Offset == Vector2.Zero)).Distinct())
            output.WriteLine($"  offset ({offset.X,2}, {offset.Y,2}): {s}");
        Unexplained(nav, walls, aiImpassable, output);
        Stairs(nav, floors, output);
        Doors(files, nav, output);
    }

    private sealed record Score(int Impassable, int ImpassableBlocked, int Clear, int ClearFree, int ClearFloor, int Danger,
        int DangerNoFloor, int NearWallBlocked, int NearWall, int ImpassableNear)
    {
        public double WallRecall => Ratio(ImpassableBlocked, Impassable);
        public double ClearFreeRate => Ratio(ClearFree, Clear);
        public double FloorRecall => Ratio(ClearFloor, Clear);
        public double DangerRate => Ratio(DangerNoFloor, Danger);
        public double Balanced => (WallRecall + ClearFreeRate + FloorRecall + DangerRate) / 4;

        public override string ToString() =>
            $"impassable blocked {Pct(WallRecall)} of {Impassable} (wall within one cell {Pct(Ratio(ImpassableNear, Impassable))}), clear free {Pct(ClearFreeRate)} and on floor {Pct(FloorRecall)} " +
            $"of {Clear}, danger without floor {Pct(DangerRate)} of {Danger}, near-wall blocked {Pct(Ratio(NearWallBlocked, NearWall))} " +
            $"of {NearWall}; mean {Pct(Balanced)}";
    }

    private static double Ratio(int a, int b) => b == 0 ? 1 : (double)a / b;
    private static string Pct(double v) => $"{v * 100:0.0}%";

    private static Score Measure(LevelNavigation nav, TriangleIndex walls, TriangleIndex floors, Vector2 offset)
    {
        int imp = 0, impB = 0, impNear = 0, clear = 0, clearF = 0, clearFloor = 0, danger = 0, dangerNo = 0, nwB = 0, nw = 0;
        foreach (var room in nav.Rooms)
        {
            if (room.Grid is not { } grid || room.IsStairs) continue;
            float floorY = room.Min.Y;
            float floorTop = MathF.Max(room.Max.Y - 6, room.Min.Y + 6);
            for (int z = 0; z < grid.Depth; z++)
                for (int x = 0; x < grid.Width; x++)
                {
                    var type = grid[x, z];
                    if (type is not (NavCellType.Impassable or NavCellType.Clear or NavCellType.Danger or NavCellType.NearWall)) continue;
                    var c = grid.CellCentre(x, z) + offset;
                    if (type == NavCellType.Danger)
                    {
                        danger++;
                        if (!floors.HasFloor(c, floorY - 6, floorTop)) dangerNo++;
                        continue;
                    }
                    var half = new Vector3(grid.CellSize / 2, 8, grid.CellSize / 2);
                    bool blocked = walls.Overlaps(new Vector3(c.X, floorY + 12, c.Y), half);
                    switch (type)
                    {
                        case NavCellType.Impassable:
                            imp++;
                            if (blocked) impB++;
                            if (blocked || walls.Overlaps(new Vector3(c.X, floorY + 12, c.Y), half with { X = half.X * 3, Z = half.Z * 3 })) impNear++;
                            break;
                        case NavCellType.NearWall: nw++; if (blocked) nwB++; break;
                        default:
                            clear++;
                            if (!blocked) clearF++;
                            if (floors.HasFloor(c, floorY - 6, floorTop)) clearFloor++;
                            break;
                    }
                }
        }
        return new Score(imp, impB, clear, clearF, clearFloor, danger, dangerNo, nwB, nw, impNear);
    }

    /// <summary>Impassable cells with no wall within one cell: how many lie on a quad flagged AI-impassable (0x10000000).</summary>
    private static void Unexplained(LevelNavigation nav, TriangleIndex walls, TriangleIndex aiImpassable, TextWriter output)
    {
        int rest = 0, flagged = 0;
        foreach (var room in nav.Rooms)
        {
            if (room.Grid is not { } grid || room.IsStairs) continue;
            float floorY = room.Min.Y;
            var near = new Vector3(grid.CellSize * 1.5f, 8, grid.CellSize * 1.5f);
            var tall = new Vector3(grid.CellSize * 1.5f, (room.Max.Y - room.Min.Y) / 2 + 6, grid.CellSize * 1.5f);
            for (int z = 0; z < grid.Depth; z++)
                for (int x = 0; x < grid.Width; x++)
                {
                    if (grid[x, z] != NavCellType.Impassable) continue;
                    var c = grid.CellCentre(x, z);
                    if (walls.Overlaps(new Vector3(c.X, floorY + 12, c.Y), near)) continue;
                    rest++;
                    if (aiImpassable.Overlaps(new Vector3(c.X, (room.Min.Y + room.Max.Y) / 2, c.Y), tall)) flagged++;
                }
        }
        output.WriteLine($"  impassable cells with no wall within one cell: {rest}, {Pct(Ratio(flagged, rest))} of them on an AI-impassable quad");
    }

    /// <summary>Stair rooms: their clear band against the stair plane and the floor under it.</summary>
    private static void Stairs(LevelNavigation nav, TriangleIndex floors, TextWriter output)
    {
        int rooms = 0, clear = 0, onFloor = 0, planeMatch = 0, other = 0;
        foreach (var room in nav.Rooms.Where(r => r.IsStairs && r.Grid is not null))
        {
            rooms++;
            var grid = room.Grid!;
            var plane = room.StairPlane;
            for (int z = 0; z < grid.Depth; z++)
                for (int x = 0; x < grid.Width; x++)
                {
                    if (grid[x, z] != NavCellType.Clear) { other++; continue; }
                    clear++;
                    var c = grid.CellCentre(x, z);
                    if (floors.HasFloor(c, room.Min.Y - 6, room.Max.Y + 6)) onFloor++;
                    // Height of the stair plane at the cell centre: a x + b y + c z + d = 0.
                    float planeY = MathF.Abs(plane.Y) > 1e-3f ? -(plane.X * c.X + plane.Z * c.Y + plane.W) / plane.Y : float.NaN;
                    if (planeY >= room.Min.Y - 8 && planeY <= room.Max.Y + 8) planeMatch++;
                }
        }
        output.WriteLine($"  stairs: {rooms} rooms, {clear} clear cells ({Pct(Ratio(clear, clear + other))} of their cells), " +
                         $"{Pct(Ratio(onFloor, clear))} over a walkable triangle, stair plane within the room's height at {Pct(Ratio(planeMatch, clear))}");
        var stairRooms = nav.Rooms.Where(r => r.IsStairs && r.Grid is not null).ToList();
        var types = stairRooms.SelectMany(r => r.Grid!.Cells).GroupBy(c => c).OrderBy(g => g.Key).Select(g => $"{g.Key} {g.Count()}");
        output.WriteLine($"    stair cell types: {string.Join(", ", types)}; rooms without a clear cell: " +
                         $"{stairRooms.Count(r => !r.Grid!.Cells.Contains(NavCellType.Clear))}; stair (outlet) cells in other rooms: " +
                         $"{nav.Rooms.Where(r => !r.IsStairs && r.Grid is not null).Sum(r => r.Grid!.Cells.Count(c => c == NavCellType.Stairs))}");
    }

    /// <summary>Door connections against the level's DOOR objects.</summary>
    private static void Doors(LevelFiles files, LevelNavigation nav, TextWriter output)
    {
        var doors = LevelObjectLists.Read(files.Level).Doors;
        var doorLinks = nav.Connections.Where(c => c.Kind == NavConnectionKind.Door).ToList();
        if (doors.Count == 0 || doorLinks.Count == 0) { output.WriteLine($"  doors: {doors.Count} objects, {doorLinks.Count} door connections"); return; }
        static float Flat(Vector3 a, Vector3 b) => Vector2.Distance(new(a.X, a.Z), new(b.X, b.Z)) + MathF.Abs(a.Y - b.Y) * 0.25f;
        int doorsWithLink = doors.Count(d => doorLinks.Min(l => Flat(l.Midpoint, d.Position)) < 20);
        int linksWithDoor = doorLinks.Count(l => doors.Min(d => Flat(l.Midpoint, d.Position)) < 20);
        int doorsWithAny = doors.Count(d => nav.Connections.Min(l => Flat(l.Midpoint, d.Position)) < 20);
        output.WriteLine($"  doors: {doors.Count} objects, {doorsWithLink} with a door connection within 20 units ({doorsWithAny} with any); " +
                         $"{doorLinks.Count} door connections, {linksWithDoor} at a door object");
    }

    /// <summary>Triangles bucketed on X/Z for box overlap and vertical floor queries.</summary>
    private sealed class TriangleIndex
    {
        private readonly List<(Vector3 A, Vector3 B, Vector3 C)> _triangles = new();
        private readonly Dictionary<(int, int), List<int>> _buckets = new();

        public int Count => _triangles.Count;

        public void Add(Vector3 a, Vector3 b, Vector3 c)
        {
            int index = _triangles.Count;
            _triangles.Add((a, b, c));
            var min = Vector3.Min(a, Vector3.Min(b, c));
            var max = Vector3.Max(a, Vector3.Max(b, c));
            for (int bx = Bucket(min.X); bx <= Bucket(max.X); bx++)
                for (int bz = Bucket(min.Z); bz <= Bucket(max.Z); bz++)
                {
                    if (!_buckets.TryGetValue((bx, bz), out var list)) _buckets[(bx, bz)] = list = new List<int>();
                    list.Add(index);
                }
        }

        private static int Bucket(float v) => (int)MathF.Floor(v / BucketSize);

        public bool Overlaps(Vector3 centre, Vector3 half)
        {
            for (int bx = Bucket(centre.X - half.X); bx <= Bucket(centre.X + half.X); bx++)
                for (int bz = Bucket(centre.Z - half.Z); bz <= Bucket(centre.Z + half.Z); bz++)
                    if (_buckets.TryGetValue((bx, bz), out var list))
                        foreach (int i in list)
                        {
                            var (a, b, c) = _triangles[i];
                            if (TriangleBox.Overlaps(a - centre, b - centre, c - centre, half)) return true;
                        }
            return false;
        }

        /// <summary>True when the vertical line at (x, z) meets a triangle between heights lo and hi.</summary>
        public bool HasFloor(Vector2 point, float lo, float hi)
        {
            if (!_buckets.TryGetValue((Bucket(point.X), Bucket(point.Y)), out var list)) return false;
            foreach (int i in list)
            {
                var (a, b, c) = _triangles[i];
                if (HeightAt(a, b, c, point) is float y && y >= lo && y <= hi) return true;
            }
            return false;
        }

        private static float? HeightAt(Vector3 a, Vector3 b, Vector3 c, Vector2 p)
        {
            float d = (b.Z - c.Z) * (a.X - c.X) + (c.X - b.X) * (a.Z - c.Z);
            if (MathF.Abs(d) < 1e-6f) return null;
            float u = ((b.Z - c.Z) * (p.X - c.X) + (c.X - b.X) * (p.Y - c.Z)) / d;
            float v = ((c.Z - a.Z) * (p.X - c.X) + (a.X - c.X) * (p.Y - c.Z)) / d;
            float w = 1 - u - v;
            const float eps = -1e-4f;
            if (u < eps || v < eps || w < eps) return null;
            return u * a.Y + v * b.Y + w * c.Y;
        }
    }
}

/// <summary>Triangle vs axis-aligned box (centred at the origin) by the separating axis test.</summary>
public static class TriangleBox
{
    public static bool Overlaps(Vector3 v0, Vector3 v1, Vector3 v2, Vector3 h)
    {
        // Box axes.
        if (MathF.Max(v0.X, MathF.Max(v1.X, v2.X)) < -h.X || MathF.Min(v0.X, MathF.Min(v1.X, v2.X)) > h.X) return false;
        if (MathF.Max(v0.Y, MathF.Max(v1.Y, v2.Y)) < -h.Y || MathF.Min(v0.Y, MathF.Min(v1.Y, v2.Y)) > h.Y) return false;
        if (MathF.Max(v0.Z, MathF.Max(v1.Z, v2.Z)) < -h.Z || MathF.Min(v0.Z, MathF.Min(v1.Z, v2.Z)) > h.Z) return false;

        // Triangle normal.
        var e0 = v1 - v0;
        var e1 = v2 - v1;
        var e2 = v0 - v2;
        var n = Vector3.Cross(e0, e1);
        float r = h.X * MathF.Abs(n.X) + h.Y * MathF.Abs(n.Y) + h.Z * MathF.Abs(n.Z);
        if (MathF.Abs(Vector3.Dot(n, v0)) > r) return false;

        // Edge × box axis cross products.
        foreach (var e in new[] { e0, e1, e2 })
        {
            foreach (var axis in new[] { Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ })
            {
                var a = Vector3.Cross(axis, e);
                if (a.LengthSquared() < 1e-12f) continue;
                float p0 = Vector3.Dot(a, v0), p1 = Vector3.Dot(a, v1), p2 = Vector3.Dot(a, v2);
                float rad = h.X * MathF.Abs(a.X) + h.Y * MathF.Abs(a.Y) + h.Z * MathF.Abs(a.Z);
                if (MathF.Min(p0, MathF.Min(p1, p2)) > rad || MathF.Max(p0, MathF.Max(p1, p2)) < -rad) return false;
            }
        }
        return true;
    }
}
