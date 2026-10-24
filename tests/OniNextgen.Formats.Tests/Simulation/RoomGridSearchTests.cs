using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>Ruling "In-room search": A* over one room's grid with the data's cell costs, snapping, the impassable retry, smoothing.</summary>
public class RoomGridSearchTests
{
    /// <summary>The grid of a one-room map (4-unit cells; <see cref="NavWorlds.FromMap"/> adds a ring of danger cells).</summary>
    private static NavGrid Grid(params string[] rows) => NavWorlds.FromMap(4, rows).Rooms[0].Grid!;

    /// <summary>The centre of map cell (column, row).</summary>
    private static Vector2 P(float column, float row) => new(column * 4, row * 4);

    private static (NavSearchStatus Status, List<Vector2> Waypoints) Find(NavGrid grid, Vector2 from, Vector2 to,
        CellBlocked? blocked = null, bool allowImpassable = false, RoomGridSearch? search = null)
    {
        var waypoints = new List<Vector2>();
        var status = (search ?? new RoomGridSearch(grid.Cells.Length)).Find(grid, from, to, blocked, allowImpassable, waypoints);
        return (status, waypoints);
    }

    /// <summary>Every segment of the walk from <paramref name="from"/> crosses only cells no dearer than <paramref name="maxCost"/>.</summary>
    private static void AssertClear(NavGrid grid, Vector2 from, List<Vector2> waypoints, float maxCost, CellBlocked? blocked = null)
    {
        var at = from;
        foreach (var w in waypoints)
        {
            Assert.True(RoomGridSearch.RayClear(grid, at, w, maxCost, blocked), $"{at} -> {w}");
            at = w;
        }
    }

    [Fact]
    public void A_straight_open_floor_gives_one_waypoint()
    {
        var grid = Grid("..........", "..........", "..........");
        var (status, waypoints) = Find(grid, P(0, 1), P(9, 1));
        Assert.Equal(NavSearchStatus.Found, status);
        Assert.Equal(new[] { P(9, 1) }, waypoints);
        Assert.Equal(9, RoomGridSearch.PathCost(grid, new[] { P(0, 1), P(9, 1) }), 3);
    }

    [Fact]
    public void It_goes_around_an_impassable_crate()
    {
        var grid = Grid(
            "..........",
            "..........",
            "....##....",
            "....##....",
            "..........",
            "..........");
        var from = P(1, 2);
        var (status, waypoints) = Find(grid, from, P(8, 3));
        Assert.Equal(NavSearchStatus.Found, status);
        Assert.False(RoomGridSearch.RayClear(grid, from, P(8, 3), 1, null));    // the straight line hits the crate
        Assert.True(waypoints.Count >= 2);
        Assert.Equal(P(8, 3), waypoints[^1]);
        AssertClear(grid, from, waypoints, 1);
    }

    [Fact]
    public void Diagonals_cost_root_two_and_never_cut_a_blocked_corner()
    {
        var open = Grid("......", "......", "......", "......", "......");
        var (status, waypoints) = Find(open, P(0, 0), P(4, 4));
        Assert.Equal(NavSearchStatus.Found, status);
        Assert.Equal(new[] { P(4, 4) }, waypoints);
        Assert.Equal(4 * MathF.Sqrt(2), RoomGridSearch.PathCost(open, new[] { P(0, 0), P(4, 4) }), 3);

        // The two free cells touch only at a corner between two impassable cells: no way.
        var corner = Grid(
            "####",
            "#.##",
            "##.#",
            "####");
        var search = new RoomGridSearch(corner.Cells.Length);
        Assert.Equal(NavSearchStatus.NoPath, Find(corner, P(1, 1), P(2, 2), search: search).Status);
        Assert.Equal(1, search.Expanded);
        Assert.False(RoomGridSearch.RayClear(corner, P(1, 1), P(2, 2), 1, null));   // the ray visits a side cell
    }

    [Fact]
    public void Near_wall_and_border_cells_are_avoided_when_a_clear_way_is_not_much_longer()
    {
        // The cost order of the data's cell types (ai.md §5).
        var types = new[]
        {
            NavCellType.Clear, NavCellType.NearWall, NavCellType.Border1, NavCellType.Border2, NavCellType.SemiPassable,
            NavCellType.Border3, NavCellType.Border4, NavCellType.Stairs, NavCellType.Danger, NavCellType.Impassable,
        };
        Assert.Equal(new[] { 1f, 2f, 2.5f, 3f, 3.5f, 5f, 10f, 20f, 400f, 1000f }, types.Select(NavCells.Cost));

        var grid = Grid(
            "..........",
            "..........",
            ".,,,,,,,,.",
            "..........");
        var (status, waypoints) = Find(grid, P(0, 2), P(9, 2));
        Assert.Equal(NavSearchStatus.Found, status);
        AssertClear(grid, P(0, 2), waypoints, 1);

        // With no clear way round, it walks the near-wall cells.
        var corridor = Grid(
            "##########",
            ".,,,,,,,,.",
            "##########");
        (status, waypoints) = Find(corridor, P(0, 1), P(9, 1));
        Assert.Equal(NavSearchStatus.Found, status);
        Assert.Equal(new[] { P(9, 1) }, waypoints);
        Assert.Equal(1 * 0.5f + 8 * 2 + 1 * 0.5f, RoomGridSearch.PathCost(corridor, new[] { P(0, 1), P(9, 1) }), 3);
    }

    [Fact]
    public void Danger_cells_are_crossed_only_when_there_is_no_other_way()
    {
        var gap = Grid(
            "...........",
            "...........",
            "~~~~~~~~~..",
            "...........");
        var (status, waypoints) = Find(gap, P(4, 0), P(4, 3));
        Assert.Equal(NavSearchStatus.Found, status);
        AssertClear(gap, P(4, 0), waypoints, 1);

        var band = Grid(
            "...........",
            "...........",
            "~~~~~~~~~~~",
            "...........");
        (status, waypoints) = Find(band, P(4, 0), P(4, 3));
        Assert.Equal(NavSearchStatus.Found, status);
        Assert.Equal(new[] { P(4, 3) }, waypoints);
        Assert.True(RoomGridSearch.PathCost(band, new[] { P(4, 0), P(4, 3) }) >= 400);
    }

    /// <summary>A 5 × 3 block of impassable cells (columns 2–6, rows 2–4) in an open room.</summary>
    private static readonly string[] Block =
    {
        "...........",
        "...........",
        "..#####....",
        "..#####....",
        "..#####....",
        "...........",
    };

    /// <summary>A 9 × 9 block of impassable cells (columns 0–8) beside two free columns.</summary>
    private static readonly string[] DeepBlock = Enumerable.Repeat("#########..", 9).ToArray();

    [Fact]
    public void A_start_inside_impassable_cells_escapes_over_up_to_3_cells()
    {
        var grid = Grid(Block);
        var (status, waypoints) = Find(grid, P(4, 3), P(9, 0));
        Assert.Equal(NavSearchStatus.Snapped, status);
        Assert.Equal(P(9, 0), waypoints[^1]);

        // Four cells deep: no way out.
        Assert.Equal(NavSearchStatus.NoPath, Find(Grid(DeepBlock), P(4, 4), P(10, 4)).Status);
    }

    [Fact]
    public void A_goal_in_impassable_cells_snaps_to_the_nearest_passable_cell_within_3()
    {
        var grid = Grid(Block);
        var (status, waypoints) = Find(grid, P(9, 5), P(4, 3));
        Assert.Equal(NavSearchStatus.Snapped, status);
        Assert.Equal(P(4, 1), waypoints[^1]);    // rows 1 and 5 are as near: the lower cell index
        Assert.Equal(NavSearchStatus.NoPath, Find(Grid(DeepBlock), P(10, 4), P(4, 4)).Status);
    }

    [Fact]
    public void Without_a_way_it_is_no_path_and_with_impassable_allowed_it_crosses_the_mark()
    {
        var grid = Grid(
            "#######",
            "#.....#",
            "#######",
            "#.....#",
            "#######");
        Assert.Equal(NavSearchStatus.NoPath, Find(grid, P(3, 1), P(3, 3)).Status);
        var (status, waypoints) = Find(grid, P(3, 1), P(3, 3), allowImpassable: true);
        Assert.Equal(NavSearchStatus.Found, status);
        Assert.Equal(P(3, 3), waypoints[^1]);
        Assert.Equal(1000 + 0.5f + 0.5f, RoomGridSearch.PathCost(grid, new[] { P(3, 1) }.Concat(waypoints).ToList()), 3);
    }

    [Fact]
    public void A_blocked_cell_veto_is_respected()
    {
        var grid = Grid(".......", ".......", ".......", ".......", ".......");
        Assert.True(grid.TryCellAt(P(3, 4), out int gapX, out int gapZ));
        CellBlocked wall = (x, z) => x == gapX && z != gapZ;    // column 3 blocked except at row 4
        var (status, waypoints) = Find(grid, P(0, 0), P(6, 0), wall);
        Assert.Equal(NavSearchStatus.Found, status);
        AssertClear(grid, P(0, 0), waypoints, 1, wall);
        Assert.Contains(waypoints, w => w.Y >= P(0, 3).Y);
    }

    [Fact]
    public void Smoothing_never_crosses_a_more_expensive_cell_than_the_raw_path()
    {
        var grid = Grid(
            ".........",
            ".........",
            "....,....",
            ".........",
            ".........");
        var (status, waypoints) = Find(grid, P(0, 2), P(8, 2));
        Assert.Equal(NavSearchStatus.Found, status);
        Assert.True(waypoints.Count >= 2);
        AssertClear(grid, P(0, 2), waypoints, 1);
    }

    [Fact]
    public void Ties_break_by_cell_index_so_results_are_reproducible()
    {
        var grid = Grid(
            ".......",
            "...#...",
            "...#...",
            "...#...",
            ".......");
        var search = new RoomGridSearch(grid.Cells.Length);
        var first = Find(grid, P(1, 2), P(5, 2), search: search);
        var again = Find(grid, P(1, 2), P(5, 2), search: search);
        var fresh = Find(grid, P(1, 2), P(5, 2));
        Assert.Equal(first.Waypoints, again.Waypoints);
        Assert.Equal(first.Waypoints, fresh.Waypoints);
        // Over the top and under the bottom cost the same: the lower cell index (the top) wins.
        Assert.All(first.Waypoints, w => Assert.True(w.Y <= P(0, 2).Y));
    }

    [Fact]
    public void A_border_only_stair_band_is_passable()
    {
        var grid = Grid(
            "~~~~~~~~~~",
            "4444444444",
            "3333333333",
            "4444444444",
            "~~~~~~~~~~");
        var (status, waypoints) = Find(grid, P(0, 2), P(9, 2));
        Assert.Equal(NavSearchStatus.Found, status);
        Assert.Equal(new[] { P(9, 2) }, waypoints);
    }
}
