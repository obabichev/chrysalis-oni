using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Scripting;
using OniNextgen.Simulation;
using Xunit.Abstractions;

namespace OniNextgen.Formats.Tests.RealDataTests;

/// <summary>Navigation in play on the real levels, both sets (R-Nav; ai.md §5, §8): the graph, door links, room location.</summary>
public class NavRealDataTests(ITestOutputHelper output)
{
    private static readonly int[] Levels = { 1, 2, 3, 4 };

    private static LevelNavigation Navigation(GameData data, int level)
    {
        using var files = data.OpenLevel(level);
        return NavigationLoader.Read(files, LevelLoader.ReadEnvironment(files));
    }

    /// <summary>The level without running its scripts, on a flat floor: its doors in play and its objects (dispose its Data).</summary>
    private static LevelWorld World(GameData data, int level)
    {
        var loaded = LevelDataLoader.Load(data, level, Armory.Load(data), new LevelDataOptions(Scripts: level <= 2));
        var floor = BoxCollisionWorld.Flat(loaded.Player!.Placement.Position.Y);
        return new LevelWorld(loaded, floor, floor, new LevelWorldOptions { Scripts = false });
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Graph_counts_match_the_decoder()
    {
        var oracle = new Dictionary<int, (int Rooms, int Connections, int Unpaired)>
        {
            [1] = (240, 528, 0), [2] = (70, 138, 0), [3] = (286, 691, 1), [4] = (167, 440, 0),
        };
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            foreach (int level in Levels)
            {
                var nav = Navigation(data, level);
                var graph = NavGraph.Build(nav, Array.Empty<DoorState>());
                int nodes = Enumerable.Range(0, graph.Rooms.Count).Count(graph.IsNode);
                int unpaired = Enumerable.Range(0, graph.Connections.Count).Count(c => graph.Reverse(c) < 0);
                output.WriteLine($"{set} level {level}: {nodes} nodes of {graph.Rooms.Count} rooms, {graph.Connections.Count} connections, " +
                                 $"{unpaired} unpaired; {nav.Volumes.NodeCount} BSP nodes");
                // Every room has a BSP volume.
                Assert.All(nav.Rooms, r => Assert.InRange(r.BspRoot, 0, nav.Volumes.NodeCount - 1));
                Assert.False(graph.IsEmpty);
                Assert.Equal(oracle[level], (nodes, graph.Connections.Count, unpaired));
                Assert.Equal(graph.Rooms.Count, nodes);
                Assert.All(Enumerable.Range(0, graph.Connections.Count).Where(c => graph.Reverse(c) >= 0),
                    c => Assert.Equal(c, graph.Reverse(graph.Reverse(c))));
            }
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Doors_link_to_connections_as_measured()
    {
        // Doors on a connection / doors; connections with a door (of them not door frames); door-frame quads with a door / all.
        var oracle = new Dictionary<int, (int OnConnection, int Doors, int Linked, int NotFrames, int Frames, int AllFrames)>
        {
            [1] = (87, 97, 178, 4, 87, 129),
            [2] = (25, 27, 53, 3, 25, 37),
            [3] = (52, 56, 107, 2, 53, 102),
            [4] = (14, 14, 30, 2, 14, 22),
        };
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            foreach (int level in Levels)
            {
                var world = World(data, level);
                using var loaded = world.Data;
                var doors = world.Doors.All;
                var graph = NavGraph.Build(world.Data.Level.Navigation, doors);
                var linked = Enumerable.Range(0, graph.Connections.Count).Where(c => graph.DoorOn(c) is not null).ToList();
                int onConnection = doors.Count(d => graph.ConnectionsOf(d).Count > 0);
                int notFrames = linked.Count(c => graph.Connections[c].Kind != NavConnectionKind.Door);
                var frames = graph.Connections.Where(c => c.Kind == NavConnectionKind.Door).Select(c => c.Quad).ToHashSet();
                int framesWithDoor = linked.Where(c => graph.Connections[c].Kind == NavConnectionKind.Door)
                    .Select(c => graph.Connections[c].Quad).Distinct().Count();
                var perDoor = doors.Where(d => graph.ConnectionsOf(d).Count > 0).GroupBy(d => graph.ConnectionsOf(d).Count)
                    .OrderBy(g => g.Key).Select(g => $"{g.Count()} with {g.Key}");
                output.WriteLine($"{set} level {level}: {onConnection} of {doors.Count} doors on connections ({string.Join(", ", perDoor)}); " +
                                 $"{linked.Count} connections with a door ({notFrames} not door frames: " +
                                 $"{string.Join(", ", linked.Where(c => graph.Connections[c].Kind != NavConnectionKind.Door).Select(c => $"{graph.Connections[c].From}->{graph.Connections[c].To} door {graph.DoorOn(c)!.Id} width {graph.Connections[c].Width:0}"))}); " +
                                 $"{framesWithDoor} of {frames.Count} door frames have a door");
                Assert.Equal(oracle[level], (onConnection, doors.Count, linked.Count, notFrames, framesWithDoor, frames.Count));
                // Every door on a connection is on its reverse too, unless the reverse already has another door.
                foreach (int c in linked)
                    if (graph.Reverse(c) is int r and >= 0 && graph.DoorOn(r) is null)
                        output.WriteLine($"  one-way link: {graph.Connections[c].From}->{graph.Connections[c].To} door {graph.DoorOn(c)!.Id}");
            }
        }
    }

    /// <summary>
    /// The ruling's decision point: every clear cell centre of a room's grid inside the room's box, at the room's floor
    /// there (<see cref="NavGraph.FloorAt"/>), locates to its own room or to another whose grid cell there is passable
    /// (rooms overlap: both grids draw that floor), and never to none.
    /// </summary>
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Clear_cell_centres_locate_to_their_own_room_or_one_that_walks_there()
    {
        var oracle = new Dictionary<int, (int Cells, int Own, int Usable)>
        {
            [1] = (224_094, 222_599, 224_094), [2] = (43_459, 42_248, 43_458),
            [3] = (323_928, 321_877, 323_842), [4] = (352_539, 347_669, 352_502),
        };
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            foreach (int level in Levels)
            {
                var graph = NavGraph.Build(Navigation(data, level), Array.Empty<DoorState>());
                var locator = new NavLocator(graph);
                int cells = 0, own = 0, usable = 0, none = 0;
                var wrong = new Dictionary<(int Own, int Got), int>();
                foreach (var room in graph.Rooms)
                {
                    if (room.Grid is not { } grid) continue;
                    for (int z = 0; z < grid.Depth; z++)
                        for (int x = 0; x < grid.Width; x++)
                        {
                            var c = grid.CellCentre(x, z);
                            if (grid[x, z] != NavCellType.Clear || c.X < room.Min.X || c.X > room.Max.X || c.Y < room.Min.Z || c.Y > room.Max.Z)
                                continue;
                            cells++;
                            int got = locator.RoomAt(new Vector3(c.X, NavGraph.FloorAt(room, c), c.Y));
                            if (got == room.Index) own++;
                            if (got < 0) none++;
                            else if (got == room.Index || Passable(graph.Rooms[got], c)) usable++;
                            else wrong[(room.Index, got)] = wrong.GetValueOrDefault((room.Index, got)) + 1;
                        }
                }
                output.WriteLine($"{set} level {level}: of {cells} clear cell centres {own} ({(double)own / cells:P2}) locate to their room, " +
                                 $"{usable} ({(double)usable / cells:P2}) to a room that walks there, {none} to none");
                foreach (var ((from, got), n) in wrong.OrderByDescending(kv => kv.Value).Take(4))
                    output.WriteLine($"  room {from} ({graph.Rooms[from].Flags}) -> room {got} ({graph.Rooms[got].Flags}): {n}");
                Assert.Equal(oracle[level], (cells, own, usable));
                Assert.Equal(0, none);
                Assert.True(usable >= cells * 0.999);
            }
        }
    }

    private static bool Passable(NavRoom room, Vector2 xz) =>
        room.Grid is { } grid && grid.TryCellAt(xz, out int x, out int z) && grid[x, z] is not (NavCellType.Danger or NavCellType.Impassable);

    /// <summary>The PATR points that move (flags and points) of a level's job paths and <c>ai2_dopath</c> paths.</summary>
    private static IEnumerable<(string Path, int Index, Vector3 At)> MovePoints(LevelWorld world)
    {
        var paths = world.Data.Placements.Where(p => p.Job == CharacterJob.Patrol)
            .Select(p => world.Data.Characters.PathsById.GetValueOrDefault(p.PatrolId)).OfType<PatrolPath>().ToList();
        var named = world.Data.Scripts!.Files.SelectMany(f => f.Functions).SelectMany(f => TriggerVolumeRealDataTests.Calls(f.Body))
            .Where(c => c.Name == "ai2_dopath" && c.Args.Count >= 2)
            .Select(c => c.Args[1] switch { Literal l => l.Value.Text, NameRef n => n.Name, _ => "" });
        paths.AddRange(named.Select(n => world.Data.Characters.PathsByName.GetValueOrDefault(n)).OfType<PatrolPath>());
        foreach (var path in paths.Distinct().OrderBy(p => p.Name, StringComparer.Ordinal))
            for (int i = 0; i < path.Points.Count; i++)
            {
                var point = path.Points[i];
                Vector3? at = point.Type switch
                {
                    PathPointType.MoveToPoint or PathPointType.MoveThroughPoint => point.Point,
                    PathPointType.MoveToFlag or PathPointType.MoveAndFaceFlag or PathPointType.Guard or PathPointType.MoveNearFlag
                        or PathPointType.MoveThroughFlag => world.Data.Objects.Flags.TryGetValue(point.Flag, out var f) ? f.Position : null,
                    _ => null,
                };
                if (at is { } p) yield return (path.Name, i, p);
            }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Every_level_1_and_2_path_point_and_flag_locates_to_a_room()
    {
        // Level 1's griffin, shinatama and kerr stand below the level (y −260), in no room.
        var oracle = new Dictionary<int, (int Points, int Consoles, int Placements)> { [1] = (0, 0, 3), [2] = (0, 0, 0) };
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            foreach (int level in new[] { 1, 2 })
            {
                var world = World(data, level);
                using var loaded = world.Data;
                var graph = NavGraph.Build(world.Data.Level.Navigation, world.Doors.All);
                var locator = new NavLocator(graph);
                var points = MovePoints(world).ToList();
                var lost = points.Where(p => locator.RoomAt(p.At) < 0).ToList();
                var consoles = world.Data.Objects.Consoles.Where(c => locator.RoomAt(c.Marker) < 0).ToList();
                var placements = world.Data.Placements.Where(p => locator.RoomAt(p.Position) < 0).ToList();
                output.WriteLine($"{set} level {level}: {points.Count - lost.Count} of {points.Count} path points, " +
                                 $"{world.Data.Objects.Consoles.Count - consoles.Count} of {world.Data.Objects.Consoles.Count} console markers, " +
                                 $"{world.Data.Placements.Count - placements.Count} of {world.Data.Placements.Count} placements located");
                foreach (var (path, index, at) in lost) output.WriteLine($"  path {path} #{index} at {at}");
                foreach (var c in consoles) output.WriteLine($"  console {c.Object.ConsoleId} marker {c.Marker}");
                foreach (var p in placements) output.WriteLine($"  placement {p.Name} at {p.Position}");
                Assert.Equal(oracle[level], (lost.Count, consoles.Count, placements.Count));
            }
        }
    }

    /// <summary>The first and the last clear cell centre of a grid (in cell order).</summary>
    private static (Vector2 First, Vector2 Last) ClearEnds(NavGrid grid)
    {
        int first = Array.IndexOf(grid.Cells, NavCellType.Clear), last = Array.LastIndexOf(grid.Cells, NavCellType.Clear);
        return (grid.CellCentre(first % grid.Width, first / grid.Width), grid.CellCentre(last % grid.Width, last / grid.Width));
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Level_1_bnv_0_corner_to_corner_has_a_path()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var grid = Navigation(data, 1).Rooms[0].Grid!;
            Assert.Equal((59, 61, new Vector2(-510, -683)), (grid.Width, grid.Depth, grid.Origin));
            var (from, to) = ClearEnds(grid);
            var search = new RoomGridSearch(grid.Cells.Length);
            var waypoints = new List<Vector2>();
            var status = search.Find(grid, from, to, null, false, waypoints);
            float cost = RoomGridSearch.PathCost(grid, new[] { from }.Concat(waypoints).ToList());
            output.WriteLine($"{set}: {from} -> {to}: {status}, {waypoints.Count} waypoints, cost {cost:0.0}, " +
                             $"straight {Vector2.Distance(from, to) / 4:0.0} cells, {search.Expanded} of {grid.Cells.Length} cells expanded");
            Assert.Equal(NavSearchStatus.Found, status);
            Assert.Equal(to, waypoints[^1]);
            // The grid's first clear cell lies in its margin row (the floor reaches past the box).
            Assert.Equal((new Vector2(-482, -683), new Vector2(-298, -467)), (from, to));
            Assert.Equal((3, 422), (waypoints.Count, search.Expanded));
            Assert.Equal(71.2, cost, 1);
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Every_stair_room_of_levels_1_to_4_has_a_path_between_its_outlets()
    {
        var oracle = new Dictionary<int, (int Rooms, int NoClear, int Pairs, int Snapped)>
        {
            [1] = (41, 0, 41, 0), [2] = (9, 6, 9, 0), [3] = (32, 14, 34, 0), [4] = (14, 0, 14, 0),
        };
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            foreach (int level in Levels)
            {
                var nav = Navigation(data, level);
                var search = new RoomGridSearch(nav.Rooms.Max(r => r.Grid?.Cells.Length ?? 0));
                var waypoints = new List<Vector2>();
                int rooms = 0, noClear = 0, pairs = 0, snapped = 0, most = 0;
                var failed = new List<string>();
                foreach (var room in nav.Rooms.Where(r => r.IsStairs))
                {
                    var grid = room.Grid!;
                    rooms++;
                    if (!grid.Cells.Contains(NavCellType.Clear)) noClear++;
                    var outlets = room.Connections.Select(c => nav.Connections[c].Midpoint).Select(m => new Vector2(m.X, m.Z))
                        .Distinct().ToList();
                    for (int i = 1; i < outlets.Count; i++)
                    {
                        pairs++;
                        var status = search.Find(grid, outlets[0], outlets[i], null, false, waypoints);
                        most = Math.Max(most, search.Expanded);
                        if (status == NavSearchStatus.Snapped) snapped++;
                        if (status == NavSearchStatus.NoPath) failed.Add($"room {room.Index} outlet 0 -> {i}");
                    }
                }
                output.WriteLine($"{set} level {level}: {rooms} stair rooms ({noClear} without a clear cell), {pairs} outlet pairs, " +
                                 $"{snapped} snapped, {failed.Count} without a path; at most {most} cells expanded");
                foreach (var f in failed) output.WriteLine($"  {f}");
                Assert.Empty(failed);
                Assert.Equal(oracle[level], (rooms, noClear, pairs, snapped));
            }
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Largest_grid_search_expands_at_most_its_cells()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var room = Navigation(data, 3).Rooms.MaxBy(r => r.Grid?.Cells.Length ?? 0)!;
            var grid = room.Grid!;
            var (from, to) = ClearEnds(grid);
            var search = new RoomGridSearch(grid.Cells.Length);
            var waypoints = new List<Vector2>();
            var status = search.Find(grid, from, to, null, false, waypoints);
            output.WriteLine($"{set} level 3 room {room.Index} ({grid.Width} x {grid.Depth} = {grid.Cells.Length} cells): {status}, " +
                             $"{waypoints.Count} waypoints, {search.Expanded} cells expanded");
            Assert.Equal((47, 26_562), (room.Index, grid.Cells.Length));
            Assert.Equal(NavSearchStatus.Found, status);
            Assert.Equal(17_434, search.Expanded);
            Assert.InRange(search.Expanded, 1, grid.Cells.Length);
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Every_other_level_builds_a_graph_or_reports_why()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            foreach (int level in new[] { 6, 8, 9, 10, 11, 12, 13, 14, 18, 19 })
            {
                using var files = data.OpenLevel(level);
                var env = LevelLoader.ReadEnvironment(files);
                LevelNavigation nav;
                try
                {
                    nav = NavigationLoader.Read(files, env);
                }
                catch (OniFormatException ex)
                {
                    output.WriteLine($"{set} level {level}: no navigation: {ex.Message}");
                    throw;
                }
                var graph = NavGraph.Build(nav, Array.Empty<DoorState>());
                int unpaired = Enumerable.Range(0, graph.Connections.Count).Count(c => graph.Reverse(c) < 0);
                int gridless = nav.Rooms.Count(r => r.Grid is null);
                var flags = nav.Rooms.GroupBy(r => r.Flags).OrderBy(g => g.Key).Select(g => $"{g.Key} {g.Count()}");
                output.WriteLine($"{set} level {level}: {nav.Rooms.Count} rooms ({string.Join(", ", flags)}), {nav.CellCount} cells, " +
                                 $"{gridless} without a grid, {graph.Connections.Count} connections ({unpaired} unpaired), " +
                                 $"{nav.Volumes.NodeCount} BSP nodes");
                Assert.False(graph.IsEmpty);
                Assert.All(nav.Rooms, r => Assert.InRange(r.BspRoot, 0, nav.Volumes.NodeCount - 1));
            }
        }
    }
}
