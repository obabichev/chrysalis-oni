using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>R-Nav, the two-level planner: routes over the room graph with the door rules, lazy refinement, path and sound distances.</summary>
public class NavPlannerTests
{
    /// <summary>
    /// Three rooms in a row, 4-unit cells: room 0 (x −2..8), a ghost seam at x 8 (z −2..6), room 1 (x 8..20), a door frame at
    /// x 20 (z −2..10, midpoint (20, 0, 4)), room 2 (x 20..30).
    /// </summary>
    private static LevelNavigation Row() => NavWorlds.FromMap(4,
        "..|..D..",
        "..|..D..",
        "..=..D..");

    private static readonly Vector3 DoorAt = new(20, 0, 4);

    private static NavPlanner Planner(LevelNavigation nav, IReadOnlyList<DoorState>? doors = null)
    {
        var graph = NavGraph.Build(nav, doors ?? Array.Empty<DoorState>());
        return new NavPlanner(graph, new NavLocator(graph), new StaticNavOverlay(graph));
    }

    private static NavRoute Route(NavPlanner planner, Vector3 from, Vector3 to)
    {
        var plan = planner.Plan(from, to, null);
        Assert.Equal(NavFailure.None, plan.Failure);
        return plan.Route!;
    }

    [Fact]
    public void Same_room_route_has_one_leg()
    {
        var route = Route(Planner(Row()), new Vector3(0, 0, 0), new Vector3(4, 0, 4));
        Assert.Equal(new[] { new NavLeg(0, -1, new Vector3(4, 0, 4)) }, route.Legs);
        Assert.Equal(new Vector3(4, 0, 4), route.Goal);
        Assert.Equal(MathF.Sqrt(32), route.Length, 4);
        Assert.Equal(0, route.Version);
    }

    [Fact]
    public void A_route_crosses_rooms_through_their_connections_in_order()
    {
        var nav = Row();
        var route = Route(Planner(nav), new Vector3(0, 0, 0), new Vector3(28, 0, 4));
        Assert.Equal(new[] { 0, 1, 2 }, route.Legs.Select(l => l.Room));
        Assert.Equal((0, 1), (nav.Connections[route.Legs[0].Exit].From, nav.Connections[route.Legs[0].Exit].To));
        Assert.Equal((1, 2), (nav.Connections[route.Legs[1].Exit].From, nav.Connections[route.Legs[1].Exit].To));
        Assert.Equal(-1, route.Legs[2].Exit);
        Assert.Equal(8, route.Legs[0].Crossing.X, 4);
        Assert.Equal(20, route.Legs[1].Crossing.X, 4);
        // Crossings lie on the edges, the inset (3) inside their ends.
        Assert.InRange(route.Legs[0].Crossing.Z, 1, 3);
        Assert.InRange(route.Legs[1].Crossing.Z, 1, 7);
        float walked = Vector3.Distance(Vector3.Zero, route.Legs[0].Crossing) + Vector3.Distance(route.Legs[0].Crossing, route.Legs[1].Crossing)
                       + Vector3.Distance(route.Legs[1].Crossing, route.Goal);
        Assert.Equal(walked, route.Length, 4);
    }

    [Fact]
    public void The_cheaper_of_two_doorways_is_taken()
    {
        var nav = NavWorlds.FromMap(4,
            "....|....",
            "....=....",
            "....=....",
            "....=....",
            "....|....");
        var planner = Planner(nav);
        var top = Route(planner, new Vector3(0, 0, 0), new Vector3(32, 0, 0));
        Assert.Equal(0, nav.Connections[top.Legs[0].Exit].Midpoint.Z);
        var bottom = Route(planner, new Vector3(0, 0, 16), new Vector3(32, 0, 16));
        Assert.Equal(16, nav.Connections[bottom.Legs[0].Exit].Midpoint.Z);
    }

    [Fact]
    public void A_locked_door_is_no_edge_and_a_closed_unlocked_one_is()
    {
        var locked = Planner(Row(), NavWorlds.DoorStates(NavWorlds.Door(1, DoorAt, DoorFlags.InitialLocked)));
        Assert.Equal(NavFailure.NoRoute, locked.Plan(new Vector3(0, 0, 0), new Vector3(28, 0, 4), null).Failure);
        Assert.Null(locked.PathDistance(new Vector3(0, 0, 0), new Vector3(28, 0, 4), 1000, null));
        Assert.NotNull(locked.PathDistance(new Vector3(0, 0, 0), new Vector3(14, 0, 4), 1000, null));

        var doors = NavWorlds.DoorStates(NavWorlds.Door(1, DoorAt));
        Assert.Equal(DoorPhase.Closed, doors[0].Phase);
        Assert.Equal(3, Route(Planner(Row(), doors), new Vector3(0, 0, 0), new Vector3(28, 0, 4)).Legs.Count);
    }

    [Fact]
    public void A_locked_oneway_door_is_an_edge_only_towards_its_open_side()
    {
        // The door plane faces along x (turned 90°): rooms 1 and 2 lie on its two sides; Reverse swaps the open side.
        bool[] Ways(DoorFlags flags)
        {
            var planner = Planner(Row(), NavWorlds.DoorStates(NavWorlds.Door(1, DoorAt, DoorFlags.InitialLocked | DoorFlags.OneWay | flags, 90)));
            return new[]
            {
                planner.Plan(new Vector3(14, 0, 4), new Vector3(28, 0, 4), null).Failure == NavFailure.None,
                planner.Plan(new Vector3(28, 0, 4), new Vector3(14, 0, 4), null).Failure == NavFailure.None,
            };
        }
        var plain = Ways(0);
        var reversed = Ways(DoorFlags.Reverse);
        Assert.Single(plain, w => w);
        Assert.Equal(plain.Select(w => !w), reversed);
    }

    [Fact]
    public void A_jammed_door_is_no_edge()
    {
        var planner = Planner(Row(), NavWorlds.DoorStates(NavWorlds.Door(1, DoorAt, DoorFlags.Jammed)));
        Assert.Equal(NavFailure.NoRoute, planner.Plan(new Vector3(14, 0, 4), new Vector3(28, 0, 4), null).Failure);
    }

    [Fact]
    public void No_route_is_no_route_not_a_straight_line()
    {
        var planner = Planner(NavWorlds.FromMap(4, "..=..", "..=.."));
        var plan = planner.Plan(new Vector3(0, 0, 0), new Vector3(14, 0, 0), null);
        Assert.Equal((NavFailure.NoRoute, (NavRoute?)null), (plan.Failure, plan.Route));
        Assert.Null(planner.PathDistance(new Vector3(0, 0, 0), new Vector3(14, 0, 0), 1000, null));
    }

    [Fact]
    public void Start_or_goal_outside_every_room_fails_with_its_reason()
    {
        var planner = Planner(Row());
        Assert.Equal(NavFailure.StartOutside, planner.Plan(new Vector3(-50, 0, 0), new Vector3(28, 0, 4), null).Failure);
        Assert.Equal(NavFailure.GoalOutside, planner.Plan(new Vector3(0, 0, 0), new Vector3(28, 0, 60), null).Failure);
        var none = new NavPlanner(NavGraph.Empty, new NavLocator(NavGraph.Empty), new StaticNavOverlay());
        Assert.Equal(NavFailure.NoNavigation, none.Plan(Vector3.Zero, Vector3.One, null).Failure);
        Assert.Null(none.PathDistance(Vector3.Zero, Vector3.One, 1000, null));
    }

    [Fact]
    public void A_mid_air_goal_routes_to_the_floor_below_it()
    {
        var route = Route(Planner(Row()), new Vector3(0, 0, 0), new Vector3(28, 25, 4));
        Assert.Equal(2, route.Legs[^1].Room);
        Assert.Equal(new Vector3(28, 0, 4), route.Goal);
        Assert.Equal(route.Goal, route.Legs[^1].Crossing);
    }

    [Fact]
    public void Path_distance_is_at_least_the_straight_distance_and_bounded_by_the_limit()
    {
        var planner = Planner(Row());
        var from = new Vector3(0, 0, 0);
        var to = new Vector3(28, 0, 4);
        // Into the ghost edge's midpoint (8, 0, 2), across room 1 to the door frame's (20, 0, 4), on to the goal.
        float expected = Vector3.Distance(from, new Vector3(8, 0, 2)) + Vector3.Distance(new Vector3(8, 0, 2), DoorAt) + Vector3.Distance(DoorAt, to);
        Assert.Equal(expected, planner.PathDistance(from, to, 1000, null)!.Value, 4);
        Assert.True(expected >= Vector3.Distance(from, to));
        Assert.Null(planner.PathDistance(from, to, expected - 0.1f, null));
        Assert.Equal(4, planner.PathDistance(from, new Vector3(4, 0, 0), 10, null));
        Assert.Null(planner.PathDistance(from, new Vector3(4, 0, 0), 3, null));
    }

    [Fact]
    public void Sound_through_a_closed_door_passes_gunfire_only_at_double_length()
    {
        var planner = Planner(Row(), NavWorlds.DoorStates(NavWorlds.Door(1, DoorAt)));
        var noise = new Vector3(14, 0, 4);
        var hearer = new Vector3(28, 0, 4);
        // 6 up to the door frame's midpoint, then 8 beyond it, doubled.
        Assert.Equal(6 + 2 * 8, planner.SoundField(noise, 300, AiSoundType.Gunshot).DistanceTo(hearer, 2)!.Value, 4);
        Assert.Null(planner.SoundField(noise, 300, AiSoundType.Melee).DistanceTo(hearer, 2));
        Assert.Null(planner.SoundField(noise, 21, AiSoundType.Gunshot).DistanceTo(hearer, 2));
    }

    [Fact]
    public void Sound_through_an_open_door_or_a_frame_without_a_door_counts_plain_length()
    {
        var noise = new Vector3(14, 0, 4);
        var hearer = new Vector3(28, 0, 4);
        Assert.Equal(14, Planner(Row()).SoundField(noise, 300, AiSoundType.Melee).DistanceTo(hearer, 2)!.Value, 4);

        // Konoko stands at the origin, within the door's activation radius: it opens.
        var world = DoorTests.World(null, NavWorlds.Door(1, DoorAt));
        for (int i = 0; i < 60; i++) world.Step();
        Assert.False(world.Doors.All[0].Closed);
        var open = Planner(Row(), world.Doors.All);
        Assert.Equal(14, open.SoundField(noise, 300, AiSoundType.Melee).DistanceTo(hearer, 2)!.Value, 4);
    }

    [Fact]
    public void A_sound_field_answers_many_hearers_from_one_search()
    {
        var planner = Planner(Row());
        var noise = new Vector3(0, 0, 0);
        var field = planner.SoundField(noise, 1000, AiSoundType.Gunshot);
        int expanded = planner.Expanded;
        Assert.True(expanded > 0);
        Assert.Equal(expanded, field.Expanded);
        var hearers = new[] { (new Vector3(4, 0, 4), 0), (new Vector3(14, 0, 0), 1), (new Vector3(28, 0, 4), 2), (new Vector3(24, 0, 8), 2) };
        var heard = hearers.Select(h => field.DistanceTo(h.Item1, h.Item2)).ToList();
        foreach (var ((point, _), distance) in hearers.Zip(heard))
            Assert.Equal(planner.PathDistance(noise, point, 1000, null)!.Value, distance!.Value, 3);
        Assert.Null(field.DistanceTo(new Vector3(28, 0, 4), -1));
    }

    [Fact]
    public void Refining_a_room_without_a_grid_goes_straight()
    {
        var nav = Row();
        var rooms = nav.Rooms.ToArray();
        rooms[1] = rooms[1] with { Grid = null };
        var planner = Planner(new LevelNavigation(rooms, nav.Connections));
        var route = Route(planner, new Vector3(0, 0, 0), new Vector3(28, 0, 4));
        var waypoints = new List<Vector2>();
        var search = new RoomGridSearch(64);
        Assert.Equal(NavSearchStatus.Found, planner.Refine(route, 1, route.Legs[0].Crossing, null, search, waypoints));
        Assert.Equal(new[] { new Vector2(route.Legs[1].Crossing.X, route.Legs[1].Crossing.Z) }, waypoints);
        Assert.Equal(0, planner.RefineExpanded);
    }

    [Fact]
    public void Refining_crosses_impassable_designer_marks_only_when_nothing_else_works()
    {
        // The start's cell is walled in by impassable cells (a designer's no-go mark) on every side.
        var nav = NavWorlds.FromMap(4,
            "#######|..",
            "#.#....|..",
            "###....|..",
            "#######|..");
        var planner = Planner(nav);
        var route = Route(planner, new Vector3(4, 0, 4), new Vector3(36, 0, 4));
        var waypoints = new List<Vector2>();
        var search = new RoomGridSearch(nav.Rooms.Max(r => r.Grid!.Cells.Length));
        var status = planner.Refine(route, 0, new Vector3(4, 0, 4), null, search, waypoints);
        Assert.NotEqual(NavSearchStatus.NoPath, status);
        Assert.Equal(new Vector2(route.Legs[0].Crossing.X, route.Legs[0].Crossing.Z), waypoints[^1]);
        Assert.True(planner.RefineExpanded > search.Expanded);    // the first try failed and counts too
    }
}
