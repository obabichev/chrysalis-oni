using System.Numerics;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>The segment query shots use (ICollisionWorld.Cast) on the test world of boxes.</summary>
public class ShotCollisionTests
{
    /// <summary>A floor, wall A (z 10–12, "WALL_A") and wall B (z 20–22, "WALL_B"), both 40 units high.</summary>
    private static BoxCollisionWorld Corridor() => BoxCollisionWorld.Flat()
        .Add(new Vector3(-20, 0, 10), new Vector3(20, 40, 12), "WALL_A")
        .Add(new Vector3(-20, 0, 20), new Vector3(20, 40, 22), "WALL_B");

    [Fact]
    public void Ray_hits_the_nearest_box_face_with_its_normal_and_texture()
    {
        var world = Corridor();
        var hit = world.Cast(new Vector3(0, 5, 0), new Vector3(0, 5, 30))!.Value;
        Assert.Equal(new Vector3(0, 5, 10), hit.Point);
        Assert.Equal(-Vector3.UnitZ, hit.Normal);
        Assert.Equal(1 / 3f, hit.Fraction, 5);
        Assert.Equal("WALL_A", hit.Texture);

        var back = world.Cast(new Vector3(0, 5, 30), new Vector3(0, 5, 0))!.Value;   // from behind: wall B's far face
        Assert.Equal((new Vector3(0, 5, 22), Vector3.UnitZ, "WALL_B"), (back.Point, back.Normal, back.Texture));

        var down = world.Cast(new Vector3(3, 10, 5), new Vector3(3, -10, 5))!.Value;   // the floor slab's top
        Assert.Equal((new Vector3(3, 0, 5), Vector3.UnitY, (string?)null), (down.Point, down.Normal, down.Texture));
        Assert.Equal(0.5f, down.Fraction, 5);

        var slanted = world.Cast(new Vector3(0, 5, 0), new Vector3(10, 5, 20))!.Value;
        Assert.Equal((new Vector3(5, 5, 10), "WALL_A"), (slanted.Point, slanted.Texture));
    }

    [Fact]
    public void Segment_that_ends_short_of_a_wall_hits_nothing()
    {
        var world = Corridor();
        Assert.Null(world.Cast(new Vector3(0, 5, 0), new Vector3(0, 5, 9.9f)));
        Assert.Null(world.Cast(new Vector3(0, 5, 0), new Vector3(0, 5, 0)));                    // no length
        Assert.Null(world.Cast(new Vector3(0, 50, 0), new Vector3(0, 50, 30)));                  // over the walls
        Assert.Null(world.Cast(new Vector3(30, 5, 0), new Vector3(30, 5, 30)));                  // beside them
        Assert.Null(world.Cast(new Vector3(0, 5, 15), new Vector3(0, 5, 18)));                   // between them
    }

    [Fact]
    public void Ray_starting_inside_a_box_reports_the_entry_at_fraction_0()
    {
        var hit = Corridor().Cast(new Vector3(0, 5, 11), new Vector3(0, 5, 30))!.Value;
        Assert.Equal((new Vector3(0, 5, 11), 0f, "WALL_A"), (hit.Point, hit.Fraction, hit.Texture));
        Assert.Equal(-Vector3.UnitZ, hit.Normal);                                                // back along the segment
    }

    [Fact]
    public void Thin_wall_is_not_tunnelled_at_100_units_per_tick()
    {
        var world = BoxCollisionWorld.Flat().Add(new Vector3(-20, 0, 250), new Vector3(20, 40, 250.1f), "GLASS");
        var position = new Vector3(0, 5, 0);
        SurfaceHit? hit = null;
        for (int tick = 0; tick < 5 && hit is null; tick++)
        {
            var next = position + new Vector3(0, 0, 100);
            hit = world.Cast(position, next);
            position = next;
        }
        Assert.Equal((250f, "GLASS"), (hit!.Value.Point.Z, hit.Value.Texture));
        Assert.Equal(0.5f, hit.Value.Fraction, 5);                                               // in the third tick's sweep
    }
}
