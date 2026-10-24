using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Scripting;
using OniNextgen.Simulation;
using Xunit.Abstractions;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>R-Nav in the world (rulings "Dynamic overlay", "Budget"): <see cref="NavSystem"/>'s overlay, budget and queue.</summary>
public class NavOverlayTests(ITestOutputHelper output)
{
    /// <summary>
    /// Two rooms, 4-unit cells: room 0 (x −2..48), a door frame at x 48 (z −2..18, midpoint (48, 0, 8)), room 1 (x 48..98).
    /// </summary>
    private static LevelNavigation TwoRooms() => NavWorlds.FromMap(4,
        "............D............",
        "............D............",
        "............D............",
        "............D............",
        "............D............");

    private static readonly Vector3 DoorAt = new(48, 0, 8);

    /// <summary>Door 1 in the frame (its panel across z), the player at (4, 0, 8), out of its reach; the others spawned.</summary>
    private static LevelWorld World(params CharacterPlacement[] others) =>
        NavWorlds.World(TwoRooms(), new Vector3(4, 0, 8), others, new[] { NavWorlds.Door(1, DoorAt, yaw: 90) });

    /// <summary>A not-initially-present character of Konoko's class at (x, 0, z), team Syndicate unless told.</summary>
    private static CharacterPlacement Guard(uint id, string name, float x, float z, CharacterTeam team = CharacterTeam.Syndicate) =>
        SpawnTests.Placement(id, name, team: team) with { Position = new Vector3(x, 0, z) };

    private static Fighter Of(LevelWorld world, string name) => world.Characters.Find(BslValue.Of(name))!.Fighter;

    /// <summary>
    /// A hall of 4-unit cells (room 0: x 0..236, z 0..156) split by a wall along z 80 from x 0 to x 212, ringed by
    /// near-wall cells: a walk from below the wall to above it goes round its east end, and its search fills most of the
    /// hall first (well over a thousand cells). A door frame at x 240 (z −2..14, midpoint (240, 0, 6)) leads to room 1
    /// (x 244..288). Added in Task 10 (also <see cref="CheckpointTests"/>).
    /// </summary>
    internal static LevelNavigation Comb()
    {
        var rows = new string[40];
        for (int r = 0; r < rows.Length; r++)
        {
            var row = new char[73];
            for (int c = 0; c < 60; c++)
                row[c] = r == 20 ? (c < 54 ? '#' : c == 54 ? ',' : '.') : (r is 19 or 21) && c <= 54 ? ',' : '.';
            row[60] = r < 4 ? 'D' : '=';
            for (int c = 61; c < 73; c++) row[c] = '.';
            rows[r] = new string(row);
        }
        return NavWorlds.FromMap(4, rows);
    }

    private static void MoveTo(LevelWorld world, Fighter f, Vector3 at) =>
        f.Controller.Push(new Vector2(at.X - f.Position.X, at.Z - f.Position.Z), world.Combat.Level);

    private static void Run(LevelWorld world, int ticks)
    {
        for (int i = 0; i < ticks; i++) world.Step();
    }

    [Fact]
    public void Overlay_refreshes_every_20_ticks_and_at_once_on_a_door_change()
    {
        var world = World();
        var nav = world.Nav;
        int door = nav.Graph.ConnectionsOf(world.Doors.All[0])[0];
        world.Step();   // tick 0: the first refresh
        Assert.Equal(0, nav.Version);
        var stamped = nav.Stamped.ToList();
        Assert.NotEmpty(stamped);
        Assert.All(stamped, s => Assert.Equal(0, s.Room));

        // A lock is seen at once: the version bumps and both rooms of the door's connections change.
        world.Scripts.Execute("door_lock 1");
        Assert.Equal(1, nav.Version);
        Assert.Equal(new[] { 0, 1 }, nav.ChangedRooms.Order());
        Assert.Equal((1, 1), (nav.RoomVersion(0), nav.RoomVersion(1)));
        Assert.False(nav.MayCross(door, null));
        world.Scripts.Execute("door_lock 1");   // no change, no bump
        Assert.Equal(1, nav.Version);

        // A jam raises no event: it is seen at the next refresh (tick 20); so are the characters' new places.
        world.Scripts.Execute("door_unlock 1");
        Assert.Equal(2, nav.Version);
        world.Scripts.Execute("door_jam 1");
        MoveTo(world, world.Player!, new Vector3(20, 0, 8));
        Run(world, 19);   // ticks 1..19
        Assert.Equal((2, 20), (nav.Version, world.Tick));
        Assert.Equal(stamped, nav.Stamped);
        world.Step();   // tick 20
        Assert.Equal(3, nav.Version);
        Assert.Equal(new[] { 0, 1 }, nav.ChangedRooms.Order());
        Assert.False(nav.MayCross(door, null));
        Assert.NotEqual(stamped, nav.Stamped);
        Run(world, 20);   // tick 40: nothing changed
        Assert.Equal(3, nav.Version);
        Assert.Empty(nav.ChangedRooms);
    }

    [Fact]
    public void A_door_locked_on_the_route_replans_within_one_refresh()
    {
        var world = World();
        var nav = world.Nav;
        world.Step();
        var plan = nav.Planner.Plan(new Vector3(4, 0, 8), new Vector3(90, 0, 8), world.Player);
        Assert.Equal(NavFailure.None, plan.Failure);
        var route = plan.Route!;
        Assert.Equal(new[] { 0, 1 }, route.Legs.Select(l => l.Room));
        Assert.Same(world.Doors.All[0], nav.Graph.DoorOn(route.Legs[0].Exit));

        world.Scripts.Execute("door_lock 1");
        // The route's rooms changed after it was planned: its walker re-plans, and there is no way now.
        Assert.All(route.Legs, l => Assert.True(nav.RoomVersion(l.Room) > route.Version));
        Assert.Contains(route.Legs[0].Room, nav.ChangedRooms);
        Assert.Equal(NavFailure.NoRoute, nav.Planner.Plan(new Vector3(4, 0, 8), new Vector3(90, 0, 8), world.Player).Failure);
        Assert.Null(nav.PathDistance(new Vector3(4, 0, 8), new Vector3(90, 0, 8), 1000, world.Player));
        world.Scripts.Execute("door_unlock 1");
        Assert.Equal(NavFailure.None, nav.Planner.Plan(new Vector3(4, 0, 8), new Vector3(90, 0, 8), world.Player).Failure);
        Assert.Equal(2, nav.Version);
    }

    [Fact]
    public void Characters_stamp_cells_for_planning_but_not_their_own_or_their_target()
    {
        var world = World(Guard(2, "guard", 24, 0), Guard(3, "pal", 36, 16, CharacterTeam.TCTF));
        var nav = world.Nav;
        var player = world.Player!;
        var guard = Of(world, "guard");
        var pal = Of(world, "pal");
        world.Scripts.Execute("ai2_passive guard 1");
        world.Scripts.Execute("ai2_passive pal 1");
        world.Step();   // tick 0: everyone stands and stamps
        var grid = nav.Graph.Rooms[0].Grid!;
        bool Blocks(Fighter asker, Fighter at)
        {
            Assert.True(grid.TryCellAt(at.Ground, out int x, out int z));
            return nav.BlockedFor(0, asker)?.Invoke(x, z) == true;
        }
        Assert.True(Blocks(player, guard));
        Assert.True(Blocks(player, pal));
        Assert.False(Blocks(player, player));   // never its own
        Assert.True(Blocks(guard, player));
        Assert.False(Blocks(guard, guard));
        Assert.Null(nav.BlockedFor(1, player));   // nobody in room 1

        // The guard's target is not stamped for it.
        world.Scripts.Execute("ai2_passive guard 0");
        world.Scripts.Execute("ai2_attack guard 0");
        world.Step();
        Assert.Same(player, AiWorlds.Brain(world, "guard").Ai.CombatTarget);
        Assert.False(Blocks(guard, player));
        Assert.True(Blocks(guard, pal));

        // A friend that was walking at the refresh is not stamped for its friends (the player and pal are friends).
        world.Scripts.Execute("ai2_passive guard 1");
        world.PlayerBrain.Input = AiWorlds.Move(new Vector2(1, 0), walk: true);
        Run(world, (20 - world.Tick % 20) % 20 + 1);   // up to and through the next refresh, walking
        Assert.Equal(1, world.Tick % 20);
        Assert.True(player.Intent.Move.Moving);
        Assert.Equal(0, nav.RoomOf(player));
        Assert.False(Blocks(pal, player));
        Assert.True(Blocks(guard, pal));
    }

    /// <summary>Room 0 split by a wall of impassable cells at column 6 (x 22..26), drawn by a piece's box (x 23..25, z 0..16).</summary>
    private static (LevelWorld World, NavGrid Grid) Barrier(LevelPiece piece)
    {
        var nav = NavWorlds.FromMap(4,
            "......#......",
            "......#......",
            "......#......",
            "......#......",
            "......#......");
        var box = new Box(new Vector3(23, 0, 0), new Vector3(25, 30, 16));
        var world = NavWorlds.World(nav, new Vector3(4, 0, 8), pieces: new[] { (piece, box) });
        return (world, nav.Rooms[0].Grid!);
    }

    /// <summary>The cost of the grid path across the barrier (the planner's grid: the overlay's, else the data's).</summary>
    private static float Across(LevelWorld world, NavGrid data)
    {
        var grid = world.Nav.GridFor(0) ?? data;
        var waypoints = new List<Vector2>();
        Assert.NotEqual(NavSearchStatus.NoPath, world.Nav.Search.Find(grid, new Vector2(4, 8), new Vector2(44, 8), null, false, waypoints));
        return RoomGridSearch.PathCost(grid, waypoints.Prepend(new Vector2(4, 8)).ToList());
    }

    [Fact]
    public void A_hidden_group_frees_its_cells_and_a_shown_one_blocks_them()
    {
        var group = new PieceKey(PieceKind.Group, 7);
        var (world, grid) = Barrier(new LevelPiece(group, new[] { 100 }, 7, true));
        var nav = world.Nav;
        Assert.Equal((group, 0, 5), nav.Footprints.Select(f => (f.Piece, f.Room, f.Cells.Count)).Single());
        world.Step();
        Assert.Null(nav.GridFor(0));
        float around = Across(world, grid);
        Assert.True(around > 400, $"{around}");   // only round the wall's ends, through the danger cells beyond the room

        world.Scripts.Execute("env_show 7 0");
        world.Step();   // seen in the next Timer phase
        Assert.Equal((1, 1), (nav.Version, nav.RoomVersion(0)));
        var freed = nav.GridFor(0)!;
        Assert.All(Enumerable.Range(0, 5), z => Assert.Equal(NavCellType.Clear, freed[7, z + 1]));
        Assert.Equal(NavCellType.Impassable, grid[7, 1]);   // the data's grid is untouched
        Assert.Equal(10, Across(world, grid), 3);   // straight through: 10 clear cells

        world.Scripts.Execute("env_show 7 1");
        world.Step();
        Assert.Equal(2, nav.Version);
        Assert.Null(nav.GridFor(0));
        Assert.Equal(around, Across(world, grid));
    }

    [Fact]
    public void A_broken_glass_pane_frees_its_cells()
    {
        var pane = new PieceKey(PieceKind.Glass, 50);
        var (world, grid) = Barrier(new LevelPiece(pane, new[] { 50 }, null, true));
        var nav = world.Nav;
        world.Step();
        Assert.True(Across(world, grid) > 400);
        world.Scenery.Damage(pane, new Vector3(24, 10, 8), Vector3.UnitX);
        Assert.True(world.Scenery.IsBroken(pane));
        world.Step();
        Assert.Equal(1, nav.Version);
        Assert.Equal(10, Across(world, grid), 3);
    }

    [Fact]
    public void Budget_allows_one_search_past_the_limit_and_queues_the_rest_in_tick_then_id_order()
    {
        var world = World(Guard(2, "a", 8, 4), Guard(3, "b", 8, 12), Guard(4, "c", 16, 8));
        var nav = world.Nav;
        world.Step();
        var (first, second, third) = (Of(world, "a"), Of(world, "b"), Of(world, "c"));
        Assert.True(first.Id < second.Id && second.Id < third.Id);
        int tick = world.Tick;

        Assert.True(nav.TryReserve(first, tick));
        nav.Release(first, 4000);
        Assert.Equal(2000, nav.BudgetLeft);
        Assert.True(nav.TryReserve(third, tick));   // budget left: it starts and completes, overrunning by one search
        nav.Release(third, 5000);
        Assert.Equal(-3000, nav.BudgetLeft);
        Assert.False(nav.TryReserve(second, tick));
        Assert.False(nav.TryReserve(world.Player!, tick));
        Assert.Equal(new[] { world.Player!, second }, nav.Queue);   // the same tick: by id

        world.Step();
        tick = world.Tick;
        Assert.Equal(NavSystem.ExpansionsPerTick, nav.BudgetLeft);
        Assert.False(nav.TryReserve(first, tick));   // a new request waits behind the older ones
        Assert.Equal(new[] { world.Player!, second, first }, nav.Queue);
        Assert.False(nav.TryReserve(second, tick));   // not the first waiting
        Assert.True(nav.TryReserve(world.Player!, tick));
        nav.Release(world.Player!, 6500);
        Assert.False(nav.TryReserve(second, tick));   // spent
        Assert.Equal(new[] { second, first }, nav.Queue);

        world.Step();
        tick = world.Tick;
        Assert.False(nav.TryReserve(first, tick));
        Assert.True(nav.TryReserve(second, tick));
        nav.Release(second, 10);
        Assert.True(nav.TryReserve(first, tick));
        nav.Release(first, 10);
        Assert.Empty(nav.Queue);

        // A queued request nobody asks for again is dropped after a tick.
        Assert.True(nav.TryReserve(third, tick));
        nav.Release(third, 7000);
        Assert.False(nav.TryReserve(second, tick));
        Run(world, 2);   // its own tick, then one more
        Assert.Equal(new[] { second }, nav.Queue);
        world.Step();
        Assert.Empty(nav.Queue);
    }

    [Fact]
    public void A_deleted_or_revived_character_drops_its_route_and_its_queued_request()
    {
        var world = World(Guard(2, "a", 8, 4), Guard(3, "b", 8, 12));
        var nav = world.Nav;
        world.Step();
        var (a, b) = (Of(world, "a"), Of(world, "b"));
        Assert.True(nav.TryReserve(world.Player!, world.Tick));
        nav.Release(world.Player!, NavSystem.ExpansionsPerTick);
        Assert.False(nav.TryReserve(a, world.Tick));
        Assert.False(nav.TryReserve(b, world.Tick));
        Assert.Equal(new[] { a, b }, nav.Queue);

        world.Scripts.Execute("chr_delete a");
        Assert.Equal(new[] { b }, nav.Queue);
        world.Scripts.Execute("chr_set_health b 0");
        world.Scripts.Execute("chr_set_health b 50");   // revived
        Assert.Empty(nav.Queue);
    }

    [Fact]
    public void No_navigation_means_not_available_and_no_warnings_beyond_one()
    {
        var world = LevelWorlds.Box("func void main(void) { }");
        world.Start();
        var nav = world.Nav;
        Assert.False(nav.Available);
        Assert.True(nav.Graph.IsEmpty);
        world.Step();
        Assert.Empty(world.Log.Diagnostics);
        Assert.Null(nav.PathDistance(Vector3.Zero, new Vector3(10, 0, 0), 100, world.Player));
        Assert.Null(nav.SoundField(new AiNoise(AiSoundType.Gunshot, Vector3.Zero, 100, null, null, 0, AiNoiseSource.Script), 100)
            .DistanceTo(new Vector3(10, 0, 0), 0));
        Assert.Equal(-1, nav.RoomOf(world.Player!));
        Assert.Equal(NavFailure.NoNavigation, nav.Planner.Plan(Vector3.Zero, new Vector3(10, 0, 0), world.Player).Failure);
        var printed = new List<string>();
        world.Log.Output = printed.Add;
        nav.WarnUnavailable("konoko");
        nav.WarnUnavailable("konoko");
        Assert.Equal(new[] { "warning: the level has no navigation, characters walk straight (konoko first)" }, printed);
        Assert.Empty(world.Log.Diagnostics);
    }

    [Fact]
    public void Overlay_state_is_in_the_hash()
    {
        var one = World(Guard(2, "a", 8, 4));
        var two = World(Guard(2, "a", 8, 4));
        one.Step();
        two.Step();
        Assert.Equal(one.StateHash(), two.StateHash());
        Assert.True(one.Nav.TryReserve(one.Player!, one.Tick));
        one.Nav.Release(one.Player!, NavSystem.ExpansionsPerTick);
        Assert.NotEqual(one.StateHash(), two.StateHash());   // the budget
        Assert.True(two.Nav.TryReserve(two.Player!, two.Tick));
        two.Nav.Release(two.Player!, NavSystem.ExpansionsPerTick);
        Assert.Equal(one.StateHash(), two.StateHash());
        Assert.False(one.Nav.TryReserve(Of(one, "a"), one.Tick));
        Assert.NotEqual(one.StateHash(), two.StateHash());   // the queue
        Assert.False(two.Nav.TryReserve(Of(two, "a"), two.Tick));
        Assert.Equal(one.StateHash(), two.StateHash());
        one.Scripts.Execute("door_jam 1");
        two.Scripts.Execute("door_jam 1");
        for (int i = 0; i < 20; i++)
        {
            one.Step();
            two.Step();
        }
        Assert.Equal(1, one.Nav.Version);
        Assert.Equal(one.StateHash(), two.StateHash());
    }

    [Fact]
    public void Thirty_requests_in_one_tick_are_served_in_order_within_the_budget()
    {
        // Review Focus 3: thirty walkers below the wall of the comb all ask for their room's grid search in their first
        // tick; each search costs over a thousand cells, so the budget serves a few per tick, in id order (one request
        // tick), overrunning it by one search at most; every request is served within a few ticks; two runs agree.
        var (world, _) = Thirty();
        var w0 = Of(world, "w0");
        var plan = world.Nav.Planner.Plan(w0.Position, w0.Position with { Z = 40 }, w0);
        Assert.Equal(NavSearchStatus.Found, world.Nav.Planner.Refine(plan.Route!, 0, w0.Position, w0, world.Nav.Search, new List<Vector2>()));
        int one = world.Nav.Planner.RefineExpanded;
        Assert.True(one > 1000, $"one search {one} cells");

        var (served, spent, hash) = Serve();
        Assert.DoesNotContain(-1, served);
        for (int i = 1; i < served.Length; i++) Assert.True(served[i] >= served[i - 1], $"w{i} served before w{i - 1}");
        int largest = Comb().Rooms.Max(r => r.Grid!.Cells.Length);
        Assert.All(spent, s => Assert.InRange(s, 0, NavSystem.ExpansionsPerTick + largest - 1));   // one search past the budget at most
        Assert.All(spent.Take(served.Max()), s => Assert.True(s >= NavSystem.ExpansionsPerTick, $"a tick spent only {s} while some waited"));
        output.WriteLine($"one search {one} cells; served at ticks {string.Join(' ', served)}; spent per tick {string.Join(' ', spent)}");
        Assert.InRange(served.Max(), 3, 12);
        var again = Serve();
        Assert.Equal(served, again.Served);
        Assert.Equal(spent, again.Spent);
        Assert.Equal(hash, again.Hash);
    }

    /// <summary>The comb with thirty walkers (ids 2–31) below its wall, each following a run to the point above the wall (z 40) alone.</summary>
    private static (LevelWorld World, PathFollower[] Followers) Thirty()
    {
        var walkers = Enumerable.Range(0, 30)
            .Select(i => Guard((uint)(2 + i), $"w{i}", 8 + i % 10 * 16, 112 + i / 10 * 16, CharacterTeam.TCTF) with { Scripts = CharacterScripts.None })
            .ToArray();
        var world = NavWorlds.World(Comb(), new Vector3(-400, 0, -400), walkers);
        var followers = walkers.Select(w =>
        {
            var c = world.Characters.Find(BslValue.Of(w.Name))!;
            var follower = new PathFollower(PathFollowerTests.Path(w.Name, 1, new PathPoint(PathPointType.MoveToPoint, Point: w.Position with { Z = 40 })),
                world.Data.Objects.Flags);
            c.Brain = new DelegateBrain((_, self) => new CombatIntent(follower.Step(world, self)));
            return follower;
        }).ToArray();
        return (world, followers);
    }

    /// <summary>Steps <see cref="Thirty"/> until every search is served: per walker the tick (0: the first) its search was served, per tick the cells spent, and the final hash.</summary>
    private static (int[] Served, List<int> Spent, ulong Hash) Serve()
    {
        var (world, followers) = Thirty();
        var served = Enumerable.Repeat(-1, followers.Length).ToArray();
        var spent = new List<int>();
        for (int t = 0; t < 60 && served.Contains(-1); t++)
        {
            world.Step();
            spent.Add(NavSystem.ExpansionsPerTick - world.Nav.BudgetLeft);
            for (int i = 0; i < followers.Length; i++)
                if (served[i] < 0 && followers[i].Nav is { Waypoints.Count: > 0 })
                    served[i] = t;
        }
        return (served, spent, world.StateHash());
    }
}
