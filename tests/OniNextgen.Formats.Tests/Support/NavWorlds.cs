using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Support;

/// <summary>
/// Synthetic navigation for the navigation tests: rooms with grids and connections drawn as ASCII maps, the matching
/// walls as a <see cref="BoxCollisionWorld"/>, and doors.
/// </summary>
public static class NavWorlds
{
    /// <summary>How high a map's rooms are (their box from y 0 up).</summary>
    public const float RoomHeight = 30;

    /// <summary>
    /// A level's navigation from a map: row r is z = r × <paramref name="cell"/>, column c is x = c × cell, every room's
    /// floor is y 0. Cells: <c>.</c> clear, <c>,</c> near wall, <c>#</c> impassable, <c>~</c> danger, <c>s</c> stairs,
    /// <c>1</c>–<c>4</c> border 1–4, a space no room. Seams between rooms: <c>|</c> a ghost connection, <c>D</c> a
    /// door-frame connection, <c>=</c> a wall without connection. A room is a 4-connected block of non-seam cells
    /// (numbered in reading order of their first cell); a seam cell joins the rooms on its two opposite sides (left and
    /// right, else above and below) and a run of equal seam cells between the same rooms is one connection each way,
    /// its edge through the seam cells' centres. A room's box reaches the centre line of its seams (else its cells'
    /// outer edges); its grid covers the box plus one cell all round: its own cells, its seams (<c>|</c>/<c>D</c> clear,
    /// <c>=</c> impassable), and danger elsewhere (no floor), like the original's grids.
    /// </summary>
    public static LevelNavigation FromMap(float cell, params string[] rows) => FromMap(cell, Vector2.Zero, rows);

    /// <summary>
    /// <see cref="FromMap(float, string[])"/> with row 0, column 0 at (x, z) = <paramref name="origin"/> (added in Task 7).
    /// </summary>
    public static LevelNavigation FromMap(float cell, Vector2 origin, params string[] rows)
    {
        float ox = origin.X, oz = origin.Y;
        int depth = rows.Length, width = rows.Max(r => r.Length);
        char At(int c, int r) => c >= 0 && r >= 0 && r < depth && c < rows[r].Length ? rows[r][c] : ' ';
        bool IsSeam(char ch) => ch is '|' or 'D' or '=';
        bool IsCell(char ch) => ch != ' ' && !IsSeam(ch);

        // Rooms: 4-connected blocks of cells.
        var room = new int[width, depth];
        for (int c = 0; c < width; c++) for (int r = 0; r < depth; r++) room[c, r] = -1;
        int rooms = 0;
        for (int r = 0; r < depth; r++)
            for (int c = 0; c < width; c++)
            {
                if (!IsCell(At(c, r)) || room[c, r] >= 0) continue;
                var stack = new Stack<(int, int)>();
                stack.Push((c, r));
                room[c, r] = rooms;
                while (stack.Count > 0)
                {
                    var (x, z) = stack.Pop();
                    foreach (var (nx, nz) in new[] { (x + 1, z), (x - 1, z), (x, z + 1), (x, z - 1) })
                        if (IsCell(At(nx, nz)) && room[nx, nz] < 0)
                        {
                            room[nx, nz] = rooms;
                            stack.Push((nx, nz));
                        }
                }
                rooms++;
            }
        int RoomOf(int c, int r) => c >= 0 && r >= 0 && c < width && r < depth ? room[c, r] : -1;

        // Seams: which rooms each seam cell joins, and whether its run goes along z (a vertical seam) or along x.
        var seams = new List<(int C, int R, int A, int B, bool AlongZ, char Kind)>();
        for (int r = 0; r < depth; r++)
            for (int c = 0; c < width; c++)
            {
                char ch = At(c, r);
                if (!IsSeam(ch)) continue;
                int left = RoomOf(c - 1, r), right = RoomOf(c + 1, r), up = RoomOf(c, r - 1), down = RoomOf(c, r + 1);
                if (left >= 0 && right >= 0 && left != right) seams.Add((c, r, left, right, true, ch));
                else if (up >= 0 && down >= 0 && up != down) seams.Add((c, r, up, down, false, ch));
            }

        // Runs of equal seams between the same rooms: one connection each way per run of | or D.
        var runs = new List<(int A, int B, NavConnectionKind Kind, Vector3 EdgeA, Vector3 EdgeB)>();
        var done = new HashSet<(int, int)>();
        float half = cell / 2;
        foreach (var s in seams)
        {
            if (s.Kind == '=' || done.Contains((s.C, s.R))) continue;
            var run = seams.Where(o => o.A == s.A && o.B == s.B && o.Kind == s.Kind && o.AlongZ == s.AlongZ &&
                                       (s.AlongZ ? o.C == s.C : o.R == s.R)).ToList();
            // Only the consecutive cells from this one on.
            int step = 0;
            var cells = new List<(int C, int R)>();
            while (run.Any(o => s.AlongZ ? o.R == s.R + step : o.C == s.C + step))
            {
                cells.Add(s.AlongZ ? (s.C, s.R + step) : (s.C + step, s.R));
                step++;
            }
            foreach (var x in cells) done.Add(x);
            var first = cells[0];
            var last = cells[^1];
            Vector3 edgeA = s.AlongZ ? new(ox + first.C * cell, 0, oz + first.R * cell - half) : new(ox + first.C * cell - half, 0, oz + first.R * cell);
            Vector3 edgeB = s.AlongZ ? new(ox + last.C * cell, 0, oz + last.R * cell + half) : new(ox + last.C * cell + half, 0, oz + last.R * cell);
            runs.Add((s.A, s.B, s.Kind == 'D' ? NavConnectionKind.Door : NavConnectionKind.Ghost, edgeA, edgeB));
        }

        var connections = new List<NavConnection>();
        var navRooms = new NavRoom[rooms];
        for (int i = 0; i < rooms; i++)
        {
            var own = new List<(int C, int R)>();
            for (int r = 0; r < depth; r++) for (int c = 0; c < width; c++) if (room[c, r] == i) own.Add((c, r));
            var mine = seams.Where(s => s.A == i || s.B == i).Select(s => (s.C, s.R)).Distinct().ToList();
            int minC = own.Min(o => o.C), maxC = own.Max(o => o.C), minR = own.Min(o => o.R), maxR = own.Max(o => o.R);
            float boxMinX = ox + (mine.Any(s => s.C < minC) ? (minC - 1) * cell : minC * cell - half);
            float boxMaxX = ox + (mine.Any(s => s.C > maxC) ? (maxC + 1) * cell : maxC * cell + half);
            float boxMinZ = oz + (mine.Any(s => s.R < minR) ? (minR - 1) * cell : minR * cell - half);
            float boxMaxZ = oz + (mine.Any(s => s.R > maxR) ? (maxR + 1) * cell : maxR * cell + half);

            int gMinC = Math.Min(minC, mine.Count > 0 ? mine.Min(s => s.C) : minC) - 1;
            int gMaxC = Math.Max(maxC, mine.Count > 0 ? mine.Max(s => s.C) : maxC) + 1;
            int gMinR = Math.Min(minR, mine.Count > 0 ? mine.Min(s => s.R) : minR) - 1;
            int gMaxR = Math.Max(maxR, mine.Count > 0 ? mine.Max(s => s.R) : maxR) + 1;
            int gw = gMaxC - gMinC + 1, gd = gMaxR - gMinR + 1;
            var types = new NavCellType[gw * gd];
            var seamSet = mine.ToHashSet();
            for (int z = 0; z < gd; z++)
                for (int x = 0; x < gw; x++)
                {
                    int c = gMinC + x, r = gMinR + z;
                    char ch = At(c, r);
                    types[z * gw + x] = RoomOf(c, r) == i ? Type(ch)
                        : seamSet.Contains((c, r)) ? (ch == '=' ? NavCellType.Impassable : NavCellType.Clear)
                        : NavCellType.Danger;
                }
            var grid = new NavGrid(gw, gd, cell, new Vector2(ox + gMinC * cell, oz + gMinR * cell), types);

            var outgoing = new List<int>();
            for (int k = 0; k < runs.Count; k++)
            {
                var run = runs[k];
                if (run.A != i && run.B != i) continue;
                outgoing.Add(connections.Count);
                connections.Add(new NavConnection(i, run.A == i ? run.B : run.A, k, run.Kind, run.EdgeA, run.EdgeB));
            }
            navRooms[i] = new NavRoom(i, BnvFlags.Room, new Vector3(boxMinX, 0, boxMinZ), new Vector3(boxMaxX, RoomHeight, boxMaxZ),
                grid, default, 0, outgoing.ToArray());
        }
        return new LevelNavigation(navRooms, connections);
    }

    private static NavCellType Type(char ch) => ch switch
    {
        '.' => NavCellType.Clear,
        ',' => NavCellType.NearWall,
        '#' => NavCellType.Impassable,
        '~' => NavCellType.Danger,
        's' => NavCellType.Stairs,
        '1' => NavCellType.Border1,
        '2' => NavCellType.Border2,
        '3' => NavCellType.Border3,
        '4' => NavCellType.Border4,
        _ => throw new ArgumentException($"unknown map cell '{ch}'"),
    };

    /// <summary>
    /// A flat floor (y 0) with a box from the floor to <paramref name="height"/> over every run (along x) of impassable
    /// cells of the grids (a cell shared by two grids counts once).
    /// </summary>
    public static BoxCollisionWorld Walls(LevelNavigation nav, float height = 20)
    {
        var world = BoxCollisionWorld.Flat();
        var cells = new SortedSet<(int Z, int X)>();
        float size = 0;
        foreach (var r in nav.Rooms)
        {
            if (r.Grid is not { } grid) continue;
            size = grid.CellSize;
            for (int z = 0; z < grid.Depth; z++)
                for (int x = 0; x < grid.Width; x++)
                    if (grid[x, z] == NavCellType.Impassable)
                    {
                        var centre = grid.CellCentre(x, z);
                        cells.Add(((int)MathF.Round(centre.Y / size), (int)MathF.Round(centre.X / size)));
                    }
        }
        (int Z, int X)? start = null, last = null;
        void Flush()
        {
            if (start is not { } s || last is not { } l) return;
            world.Add(new Vector3((s.X - 0.5f) * size, 0, (s.Z - 0.5f) * size), new Vector3((l.X + 0.5f) * size, height, (l.Z + 0.5f) * size));
        }
        foreach (var c in cells)
        {
            if (last is { } l && l.Z == c.Z && l.X + 1 == c.X)
            {
                last = c;
                continue;
            }
            Flush();
            start = last = c;
        }
        Flush();
        return world;
    }

    /// <summary>The class animation of <see cref="Door"/>: 101 frames, open at 50, the panel slides 30 units along x and back.</summary>
    public static readonly ObjectAnimation Slide = new(new ObanRecord("slide", ObanFlags.None, Matrix4x4.Identity,
        Matrix4x4.Identity, 1, 101, 50, new[]
        {
            new ObanKey(Quaternion.Identity, Vector3.Zero, 0),
            new ObanKey(Quaternion.Identity, new Vector3(30, 0, 0), 50),
            new ObanKey(Quaternion.Identity, Vector3.Zero, 100),
        }));

    /// <summary>
    /// Door <paramref name="id"/> (object 7000 + id) at <paramref name="at"/> facing +Z turned by <paramref name="yaw"/>
    /// degrees about Y, activation radius <paramref name="radius"/> (added in Task 6), its panel 15 above; without
    /// <paramref name="animated"/> its class has no animation, so it never opens (added in Task 6).
    /// </summary>
    public static LevelDoor Door(int id, Vector3 at, DoorFlags flags = 0, float yaw = 0, float radius = 30, bool animated = true)
    {
        var obj = new DoorObject((uint)(7000 + id), at, new Vector3(0, yaw, 0), "test_door", id, 0, flags,
            at + new Vector3(0, 16.5f, 0), radius * radius, "", "", Array.Empty<ObjectEvent>());
        var panel = new SceneryObject(id, $"object_door_{id}", SceneryFlags.InUse, 0, id, 0, 65535,
            Matrix4x4.CreateTranslation(at + new Vector3(0, 15, 0)), Array.Empty<SceneryMesh>(), null, Array.Empty<EnvParticle>());
        return new LevelDoor(obj, new DoorClass("test_door", animated ? Slide : null, "door2_shrt", "door2_shrt", 0.5f), panel, null);
    }

    /// <summary>The doors in play (a started level world holding only them; see <see cref="OniNextgen.Formats.Tests.Simulation.DoorTests.World"/>).</summary>
    public static IReadOnlyList<DoorState> DoorStates(params LevelDoor[] doors) =>
        OniNextgen.Formats.Tests.Simulation.DoorTests.World(null, doors).Doors.All;

    /// <summary>
    /// A started level world over <paramref name="nav"/>: the walls of <see cref="Walls"/>, the player
    /// (<see cref="LevelWorlds.Player"/>) at <paramref name="player"/>, the <paramref name="others"/> spawned by
    /// <c>main</c> before <paramref name="main"/> runs, <paramref name="doors"/> (each a panel 30 high and
    /// 2 × <paramref name="doorHalfWidth"/> wide across its doorway, as a box piece and as collision triangles) and
    /// <paramref name="pieces"/> (script groups or glass panes, each a box: a piece of the collision world and its four
    /// sides as collision triangles), with <paramref name="flags"/> and <paramref name="characters"/>' paths, and
    /// <paramref name="boxes"/> as further static geometry (steps, walls the grids do not know; added in Task 5), and
    /// <paramref name="consoles"/> (added in Task 8).
    /// </summary>
    public static LevelWorld World(LevelNavigation nav, Vector3 player, IReadOnlyList<CharacterPlacement>? others = null,
        IReadOnlyList<LevelDoor>? doors = null, IReadOnlyList<(LevelPiece Piece, Box Box)>? pieces = null,
        IReadOnlyList<FlagObject>? flags = null, LevelCharacterData? characters = null, string main = "",
        LevelWorldOptions? options = null, float doorHalfWidth = 10, IReadOnlyList<Box>? boxes = null,
        IReadOnlyList<LevelConsole>? consoles = null)
    {
        var faces = new Dictionary<PieceKey, PieceFaces>();
        var levelPieces = new List<LevelPiece>();
        var panels = new List<(PieceKey Key, Box Box)>();
        int quad = 0;
        foreach (var d in doors ?? Array.Empty<LevelDoor>())
        {
            var key = new PieceKey(PieceKind.Door, (int)d.Object.ObjectId);
            var at = d.Object.Position;
            bool alongX = MathF.Abs(MathF.Sin(d.Object.Rotation.Y * MathF.PI / 180)) < 0.5f;   // facing ±Z: the panel runs along x
            var half = alongX ? new Vector3(doorHalfWidth, 0, 0.5f) : new Vector3(0.5f, 0, doorHalfWidth);
            var panel = new Box(at - half, at + half + new Vector3(0, 30, 0));
            panels.Add((key, panel));
            faces[key] = new PieceFaces(Sides(panel), new string?[8]);
            levelPieces.Add(new LevelPiece(key, new[] { quad++ }, null, true));
        }
        foreach (var (piece, shape) in pieces ?? Array.Empty<(LevelPiece, Box)>())
        {
            panels.Add((piece.Key, shape));
            faces[piece.Key] = new PieceFaces(Sides(shape), new string?[8]);
            levelPieces.Add(piece);
        }
        BoxCollisionWorld Collision()
        {
            var made = Walls(nav, RoomHeight);
            foreach (var b in boxes ?? Array.Empty<Box>()) made.Add(b.Min, b.Max, b.Texture, b.SeeThrough);
            foreach (var (key, box) in panels) made.AddPiece(key, box);
            return made;
        }
        string spawns = string.Concat((others ?? Array.Empty<CharacterPlacement>()).Select(o => $"ai2_spawn {o.Name}\n"));
        var data = LevelWorlds.Data(new[] { $"func void main(void)\n{{\n{spawns}{main}\n}}\n" },
            placements: new[] { LevelWorlds.Player() with { Position = player } }.Concat(others ?? Array.Empty<CharacterPlacement>()).ToList(),
            objects: LevelWorlds.Objects(doors: doors, flags: flags, consoles: consoles), pieces: new LevelPieces(levelPieces),
            collision: new LevelCollision(Array.Empty<Vector3>(), 0) { Pieces = faces }, characters: characters, navigation: nav);
        var world = LevelWorlds.World(data, options, Collision());
        Collisions.Add(world, Collision);
        world.Start();
        return world;
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<LevelWorld, Func<BoxCollisionWorld>> Collisions = new();

    /// <summary>The same collision <see cref="World"/> gave <paramref name="world"/>, new (a twin run's second world: pieces move, so it cannot share it).</summary>
    public static BoxCollisionWorld FreshCollision(LevelWorld world) => Collisions.TryGetValue(world, out var make) ? make() : throw new InvalidOperationException("not a NavWorlds world");

    /// <summary>A box's four upright sides as triangles in engine metres (what the loader gives a piece's collision).</summary>
    public static Vector3[] Sides(Box b)
    {
        var (lo, hi) = (b.Min, b.Max);
        Vector3 C(float x, float y, float z) => new Vector3(x, y, z) * OniSpace.Scale;
        var corners = new[] { (lo.X, lo.Z), (hi.X, lo.Z), (hi.X, hi.Z), (lo.X, hi.Z) };
        var faces = new List<Vector3>();
        for (int i = 0; i < 4; i++)
        {
            var (x0, z0) = corners[i];
            var (x1, z1) = corners[(i + 1) % 4];
            faces.AddRange(new[] { C(x0, lo.Y, z0), C(x1, lo.Y, z1), C(x1, hi.Y, z1), C(x0, lo.Y, z0), C(x1, hi.Y, z1), C(x0, hi.Y, z0) });
        }
        return faces.ToArray();
    }
}
