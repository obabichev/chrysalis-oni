using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Challenges;

/// <summary>A challenge room's navigation (challenge spec §1): one room with a grid the story's search and planner run on unchanged.</summary>
public class ChallengeNavTests
{
    // A 20 × 20 m floor; a 1 m high wall of low cover from x -10 to 2 m across the middle (a gap from x 2 to 10 m); a crate.
    private const string Room = """
        name nav
        number 90
        floor at=0,-1,0 size=20,1,20 tex=F
        low_cover at=-4,0,0 size=12,1,1 tex=C
        box at=5,0,-6 size=1,1,1 tex=C
        spawn north at=0,0,-8
        player_start at=0,0,8
        wave 1
          spawn a class=konoko_generic at=north
        """;

    private static (ChallengeLevel Level, NavGrid Grid) Build()
    {
        var level = ChallengeParser.Parse(Room, "nav.level");
        var nav = ChallengeNavBuilder.Build(level);
        var room = Assert.Single(nav.Rooms);
        Assert.Equal(Formats.Templates.BnvFlags.Room, room.Flags);
        Assert.Empty(nav.Connections);
        return (level, room.Grid!);
    }

    private static NavCellType At(NavGrid grid, float x, float z)
    {
        Assert.True(grid.TryCellAt(new Vector2(x, z), out int cx, out int cz));
        return grid[cx, cz];
    }

    [Fact]
    public void The_grid_covers_the_floor_with_the_datas_origin_and_cell_size()
    {
        var (_, grid) = Build();
        Assert.Equal((55, 55, 4f), (grid.Width, grid.Depth, grid.CellSize));   // 200 / 4 + 1 + 2 × 2
        Assert.Equal(new Vector2(-108, -108), grid.Origin);                    // the floor's corner, two cells out
        Assert.Equal(NavCellType.Danger, grid[0, 0]);                          // off the floor
        Assert.Equal(NavCellType.Border4, At(grid, -100, 60));                 // the floor's edge: the first ring
        Assert.Equal(NavCellType.Border1, At(grid, -88, 60));                  // the fourth ring
        Assert.Equal(NavCellType.Clear, At(grid, 0, 60));
    }

    [Fact]
    public void Boxes_are_impassable_with_a_near_wall_ring()
    {
        var (_, grid) = Build();
        Assert.Equal(NavCellType.Impassable, At(grid, 50, -60));   // the crate
        Assert.Equal(NavCellType.Impassable, At(grid, -40, 0));    // the low cover blocks walking
        Assert.Equal(NavCellType.NearWall, At(grid, 50, -68));     // the cell next to the crate's
        Assert.Equal(NavCellType.Clear, At(grid, 60, 0));          // the gap
    }

    [Fact]
    public void A_route_goes_round_low_cover_through_its_gap()
    {
        var (_, grid) = Build();
        var search = new RoomGridSearch(grid.Cells.Length);
        var waypoints = new List<Vector2>();
        var status = search.Find(grid, new Vector2(0, 80), new Vector2(0, -80), null, false, waypoints);
        Assert.Equal(NavSearchStatus.Found, status);
        Assert.Contains(waypoints, w => w.X > 20);   // through the gap, x 20..100
        Assert.All(waypoints, w => Assert.NotEqual(NavCellType.Impassable, At(grid, w.X, w.Y)));
    }

    [Fact]
    public void The_planner_locates_her_and_routes_to_a_spawn_point()
    {
        var (level, _) = Build();
        var graph = NavGraph.Build(ChallengeNavBuilder.Build(level), Array.Empty<DoorState>());
        Assert.False(graph.IsEmpty);
        var locator = new NavLocator(graph);
        Assert.Equal(0, locator.RoomAt(level.PlayerStart.At));
        var planner = new NavPlanner(graph, locator, new StaticNavOverlay(graph));
        var plan = planner.Plan(level.PlayerStart.At, level.SpawnPoint("north").At, null);
        Assert.Equal(NavFailure.None, plan.Failure);
        Assert.NotNull(plan.Route);
    }

    [Fact]
    public void The_built_level_carries_the_navigation()
    {
        var level = ChallengeParser.Parse(Room, "nav.level");
        Assert.Equal(55 * 55, ChallengeRoomBuilder.Build(level, new Dictionary<string, Texture>(), _ => { }).Navigation.CellCount);
    }
}
