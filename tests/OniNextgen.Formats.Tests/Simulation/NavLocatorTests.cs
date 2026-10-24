using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>
/// Ruling "Room location" (amended in Task 1): the original's point-in-room test by volume [L] (rooms without a BSP are
/// their box), its preferences, and our fallback by box, floor and a passable grid cell.
/// </summary>
public class NavLocatorTests
{
    private static NavLocator Locator(LevelNavigation nav) => new(NavGraph.Build(nav, Array.Empty<DoorState>()));

    private static NavRoom Box(int index, float x0, float x1, float y0, float y1, BnvFlags flags = BnvFlags.Room) =>
        new(index, flags, new Vector3(x0, y0, 0), new Vector3(x1, y1, 40), null, default, 0, Array.Empty<int>());

    [Fact]
    public void A_point_inside_one_box_locates_to_it()
    {
        // Room 0 x −2..8, room 1 x 8..18 (the seam's centre line), both z −2..2 and y 0..30.
        var nav = NavWorlds.FromMap(4, "..|..");
        var locator = Locator(nav);
        Assert.Equal(0, locator.RoomAt(new Vector3(2, 0, 0)));
        Assert.Equal(1, locator.RoomAt(new Vector3(14, 0, 0)));
        Assert.Equal(1, locator.RoomAt(new Vector3(14, 25, 0)));       // in the air, in the volume
        Assert.Equal(1, locator.RoomAt(new Vector3(22.9f, 0, 0)));     // just outside a wall (under 5 units)
        Assert.Equal(-1, locator.RoomAt(new Vector3(23.1f, 0, 0)));
        // Above the ceiling or under the floor is outside a flat plane: only the fallback by grid may take it (floor 40
        // below, 8 above at most).
        Assert.Equal(1, locator.RoomAt(new Vector3(14, 35, 0)));
        Assert.Equal(-1, locator.RoomAt(new Vector3(14, 41, 0)));
        Assert.Equal(-1, locator.RoomAt(new Vector3(14, -9, 0)));
        Assert.True(locator.Contains(nav.Rooms[0], new Vector3(2, 0, 0)));
        Assert.False(locator.Contains(nav.Rooms[1], new Vector3(2, 0, 0)));
        Assert.False(locator.Contains(nav.Rooms[1], new Vector3(14, 35, 0)));   // Contains has no fallback
    }

    [Fact]
    public void Stacked_rooms_and_stair_landings_locate_by_the_nearest_floor_below()
    {
        // Room 0: the ground x 0..40 (y 0..30); room 1: a floor over it (y 30..60); room 2: stairs x 40..80 rising from
        // y 0 to 30 (−0.75 x + y + 30 = 0, stair height 30); room 3: the landing x 80..120 (y 30..60); room 4: a room under
        // the landing (y 0..25).
        var rooms = new[]
        {
            Box(0, 0, 40, 0, 30),
            Box(1, 0, 40, 30, 60),
            Box(2, 40, 80, 0, 60, BnvFlags.Room | BnvFlags.Stairs) with { StairPlane = new Vector4(-0.75f, 1, 0, 30), StairHeight = 30 },
            Box(3, 80, 120, 30, 60),
            Box(4, 80, 120, 0, 25),
        };
        var locator = Locator(new LevelNavigation(rooms, Array.Empty<NavConnection>()));
        Assert.Equal(0, locator.RoomAt(new Vector3(10, 0, 10)));
        Assert.Equal(1, locator.RoomAt(new Vector3(10, 30, 10)));      // standing on the upper floor
        Assert.Equal(0, locator.RoomAt(new Vector3(10, 20, 10)));      // mid-air under it: still the ground room
        Assert.Equal(2, locator.RoomAt(new Vector3(60, 15, 10)));      // on the stairs (the plane gives 15)
        Assert.Equal(2, locator.RoomAt(new Vector3(60, 40, 10)));      // a jump over the stairs, within their height
        Assert.Equal(3, locator.RoomAt(new Vector3(100, 30, 10)));     // on the landing, not the room under it
        Assert.Equal(4, locator.RoomAt(new Vector3(100, 1, 10)));
        // At the top of the stairs both hold the point: a stair room beats another, whatever the hint.
        Assert.Equal(2, locator.RoomAt(new Vector3(80, 30, 10)));
        Assert.Equal(2, locator.RoomAt(new Vector3(80, 30, 10), hint: 3));
        // Under the stair plane the stair room does not hold it (nor does any other here).
        Assert.Equal(-1, locator.RoomAt(new Vector3(60, 5, 10)));
    }

    [Fact]
    public void At_a_seam_the_room_it_lies_in_wins_then_the_smaller_then_the_hint()
    {
        var nav = NavWorlds.FromMap(4,
            "...|...",
            "...|...");
        var locator = Locator(nav);
        var seam = new Vector3(12, 0, 0);
        Assert.Equal(0, locator.RoomAt(seam));                       // on both boxes' face: equal, the lower index
        Assert.Equal(1, locator.RoomAt(seam, hint: 1));
        Assert.Equal(1, locator.RoomAt(seam + new Vector3(0.5f, 0, 0), hint: 0));   // in room 1, just outside room 0

        var wider = Locator(NavWorlds.FromMap(4,
            "...|.....",
            "...|....."));
        Assert.Equal(0, wider.RoomAt(seam, hint: 1));                // the smaller box wins before the hint
    }

    [Fact]
    public void A_point_in_no_volume_falls_back_to_a_room_whose_grid_walks_there()
    {
        // One room (box −2..42 square) whose volume is only the half x + z ≤ 40 (a BSP of one plane).
        var nav = NavWorlds.FromMap(4,
            "...........",
            "...........",
            "...........",
            "...........",
            "...........",
            "...........",
            "...........",
            "...........",
            "...........",
            "..........~",
            ".........~~");
        float k = 1 / MathF.Sqrt(2);
        var volumes = new NavVolumes(new[] { new Vector4(k, 0, k, -40 * k) }, new[] { new BnvBspNode(0, -1, -1) });
        var room = nav.Rooms[0] with { BspRoot = 0 };
        var locator = Locator(new LevelNavigation(new[] { room }, nav.Connections) { Volumes = volumes });
        Assert.True(locator.Contains(room, new Vector3(10, 0, 10)));
        Assert.False(locator.Contains(room, new Vector3(30, 0, 30)));    // 14 units outside the diagonal
        Assert.Equal(0, locator.RoomAt(new Vector3(10, 0, 10)));
        Assert.Equal(0, locator.RoomAt(new Vector3(30, 0, 30)));         // the grid is clear there: ours takes it
        Assert.Equal(-1, locator.RoomAt(new Vector3(40, 0, 40)));        // danger there: nothing
    }

    [Fact]
    public void A_point_outside_every_room_is_minus_one()
    {
        var locator = Locator(NavWorlds.FromMap(4, "..|..", "..|.."));
        Assert.Equal(-1, locator.RoomAt(new Vector3(-10, 0, 0)));
        Assert.Equal(-1, locator.RoomAt(new Vector3(2, 0, 100), hint: 0));
        Assert.Equal(-1, locator.RoomAt(new Vector3(1000, 0, -1000)));
    }

    [Fact]
    public void Empty_navigation_locates_nothing()
    {
        var locator = new NavLocator(NavGraph.Empty);
        Assert.Equal(-1, locator.RoomAt(Vector3.Zero));
        Assert.Equal(-1, locator.RoomAt(new Vector3(5, 5, 5), hint: 0));
    }
}
