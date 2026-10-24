using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>R-Nav, the room graph (ai.md §5 "Algorithm"; rulings "Graph", "Doors on the graph").</summary>
public class NavGraphTests
{
    /// <summary>Three rooms in a row, 4-unit cells: room 0 (x 0–4), a ghost seam at x 8, room 1 (x 12–16), a door frame at x 20 (rows 0–2), room 2.</summary>
    private static LevelNavigation Row() => NavWorlds.FromMap(4,
        "..|..D..",
        "..|..D..",
        "..=..D..");

    private static int Find(NavGraph graph, int from, int to) =>
        Enumerable.Range(0, graph.Connections.Count).Single(c => graph.Connections[c].From == from && graph.Connections[c].To == to);

    [Fact]
    public void Graph_nodes_are_room_flagged_bnvs_and_noai_rooms_are_skipped()
    {
        var nav = Row();
        var graph = NavGraph.Build(nav, Array.Empty<DoorState>());
        Assert.Equal(3, graph.Rooms.Count);
        Assert.All(Enumerable.Range(0, 3), r => Assert.True(graph.IsNode(r)));
        Assert.False(graph.IsNode(3));
        Assert.False(graph.IsEmpty);

        var flags = new[] { BnvFlags.Room | BnvFlags.NonAI, BnvFlags.None, BnvFlags.Room | BnvFlags.Stairs };
        var changed = new LevelNavigation(nav.Rooms.Select((r, i) => r with { Flags = flags[i] }).ToList(), nav.Connections);
        var other = NavGraph.Build(changed, Array.Empty<DoorState>());
        Assert.Equal(new[] { false, false, true }, Enumerable.Range(0, 3).Select(other.IsNode));

        var none = new LevelNavigation(nav.Rooms.Select(r => r with { Flags = BnvFlags.Room | BnvFlags.NonAI }).ToList(), nav.Connections);
        Assert.True(NavGraph.Build(none, Array.Empty<DoorState>()).IsEmpty);
        Assert.True(NavGraph.Empty.IsEmpty);
        Assert.Empty(NavGraph.Empty.Rooms);
    }

    [Fact]
    public void Every_connection_has_its_reverse_through_the_same_quad()
    {
        var graph = NavGraph.Build(Row(), Array.Empty<DoorState>());
        Assert.Equal(4, graph.Connections.Count);
        for (int c = 0; c < graph.Connections.Count; c++)
        {
            int r = graph.Reverse(c);
            Assert.NotEqual(-1, r);
            Assert.Equal((graph.Connections[c].From, graph.Connections[c].To, graph.Connections[c].Quad),
                (graph.Connections[r].To, graph.Connections[r].From, graph.Connections[r].Quad));
        }
        Assert.Equal(NavConnectionKind.Ghost, graph.Connections[Find(graph, 0, 1)].Kind);
        Assert.Equal(NavConnectionKind.Door, graph.Connections[Find(graph, 1, 2)].Kind);

        // A connection whose reverse is missing (level 3 has one) is used one way.
        var nav = Row();
        var oneWay = new LevelNavigation(nav.Rooms, nav.Connections.Take(1).ToList());
        Assert.Equal(-1, NavGraph.Build(oneWay, Array.Empty<DoorState>()).Reverse(0));
    }

    [Fact]
    public void Crossing_cost_is_the_straight_distance_between_midpoints()
    {
        var graph = NavGraph.Build(Row(), Array.Empty<DoorState>());
        int into1 = Find(graph, 0, 1), outOf1 = Find(graph, 1, 2);
        // The ghost edge runs x 8, z −2..6 (midpoint z 2); the door frame x 20, z −2..10 (midpoint z 4).
        Assert.Equal(new Vector3(8, 0, 2), graph.Connections[into1].Midpoint);
        Assert.Equal(new Vector3(20, 0, 4), graph.Connections[outOf1].Midpoint);
        Assert.Equal(Vector3.Distance(new Vector3(8, 0, 2), new Vector3(20, 0, 4)), graph.CrossingCost(into1, outOf1), 4);
        Assert.Equal(graph.CrossingCost(into1, outOf1), graph.CrossingCost(graph.Reverse(outOf1), graph.Reverse(into1)), 4);
        // Both connections must touch the same room.
        Assert.Throws<ArgumentException>(() => graph.CrossingCost(outOf1, into1));
    }

    [Fact]
    public void A_door_within_half_the_width_of_a_connection_midpoint_belongs_to_both_directions()
    {
        // The door frame is 12 wide (z −2..10) at x 20: a door within 6 units of (20, 0, 4) is linked.
        var near = NavWorlds.Door(1, new Vector3(21, 0, 9));
        var far = NavWorlds.Door(2, new Vector3(20, 0, 10.5f));
        var doors = NavWorlds.DoorStates(far, near);
        var graph = NavGraph.Build(Row(), doors);
        int there = Find(graph, 1, 2), back = Find(graph, 2, 1);
        Assert.Same(doors[1], graph.DoorOn(there));
        Assert.Same(doors[1], graph.DoorOn(back));
        Assert.Equal(new[] { there, back }.Order(), graph.ConnectionsOf(doors[1]));
        Assert.Empty(graph.ConnectionsOf(doors[0]));

        // The original links any connection, not only door frames: a door within half a wide ghost edge is on it too.
        var ghost = NavWorlds.DoorStates(NavWorlds.Door(3, new Vector3(8, 0, 4)));
        var withGhost = NavGraph.Build(Row(), ghost);
        Assert.Equal(new[] { Find(withGhost, 0, 1), Find(withGhost, 1, 0) }.Order(), withGhost.ConnectionsOf(ghost[0]));
    }

    [Fact]
    public void A_frame_without_a_door_is_an_open_connection_and_a_door_on_no_frame_is_ignored()
    {
        var doors = NavWorlds.DoorStates(NavWorlds.Door(1, new Vector3(100, 0, 100)));
        var graph = NavGraph.Build(Row(), doors);
        Assert.All(Enumerable.Range(0, graph.Connections.Count), c => Assert.Null(graph.DoorOn(c)));
        Assert.Empty(graph.ConnectionsOf(doors[0]));
    }

    [Fact]
    public void A_connection_takes_one_door_the_first_in_object_order()
    {
        // Two doors in the same frame: the first in object order takes both directions, the second gets nothing.
        var doors = NavWorlds.DoorStates(NavWorlds.Door(1, new Vector3(20, 0, 4)), NavWorlds.Door(2, new Vector3(20, 0, 3)));
        var graph = NavGraph.Build(Row(), doors);
        Assert.Equal(new[] { Find(graph, 1, 2), Find(graph, 2, 1) }.Order(), graph.ConnectionsOf(doors[0]));
        Assert.Empty(graph.ConnectionsOf(doors[1]));
    }

    [Fact]
    public void The_walking_crossing_is_the_edge_point_nearest_the_line_kept_inside_by_the_inset()
    {
        var edge = new NavConnection(0, 1, 0, NavConnectionKind.Ghost, new Vector3(0, 2, -20), new Vector3(0, 4, 20));
        // The straight line crosses the edge: that point (the height follows the edge).
        Assert.Equal(new Vector3(0, 3.25f, 5), NavGraph.Crossing(edge, new Vector3(-10, 0, 5), new Vector3(10, 0, 5), 3));
        Assert.Equal(new Vector3(0, 3, 0), NavGraph.Crossing(edge, new Vector3(-10, 0, -10), new Vector3(10, 0, 10), 3));
        // It passes beyond an end: the end, kept the inset inside.
        Assert.Equal(-17, NavGraph.Crossing(edge, new Vector3(-10, 0, -30), new Vector3(10, 0, -30), 3).Z, 4);
        // It does not reach the edge: the edge point nearest the segment, kept inside.
        Assert.Equal(17, NavGraph.Crossing(edge, new Vector3(-10, 0, 30), new Vector3(-5, 0, 40), 3).Z, 4);
        Assert.Equal(8, NavGraph.Crossing(edge, new Vector3(-10, 0, 8), new Vector3(-4, 0, 8), 3).Z, 4);
        // An edge narrower than twice the inset: its midpoint.
        var narrow = new NavConnection(0, 1, 0, NavConnectionKind.Door, new Vector3(0, 0, -2), new Vector3(0, 0, 2));
        Assert.Equal(Vector3.Zero, NavGraph.Crossing(narrow, new Vector3(-10, 0, 1.5f), new Vector3(10, 0, 1.5f), 3));
    }

    [Fact]
    public void Floor_of_a_stair_room_follows_its_plane()
    {
        // y = 0.5 x + 2: −0.5 x + y − 2 = 0 (the data's planes grow upwards: b > 0).
        var stairs = new NavRoom(0, BnvFlags.Room | BnvFlags.Stairs, new Vector3(0, 2, 0), new Vector3(40, 22, 10), null,
            new Vector4(-0.5f, 1, 0, -2), 20, Array.Empty<int>());
        Assert.Equal(7, NavGraph.FloorAt(stairs, new Vector2(10, 5)), 4);
        Assert.Equal(22, NavGraph.FloorAt(stairs, new Vector2(40, 0)), 4);
        var flat = stairs with { Flags = BnvFlags.Room, StairPlane = default };
        Assert.Equal(2, NavGraph.FloorAt(flat, new Vector2(10, 5)));
        var level = stairs with { StairPlane = new Vector4(1, 0, 0, 0) };   // a plane without height: the box floor
        Assert.Equal(2, NavGraph.FloorAt(level, new Vector2(10, 5)));
    }
}
