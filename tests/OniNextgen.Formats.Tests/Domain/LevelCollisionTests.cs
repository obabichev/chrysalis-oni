using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Formats.Tests.Domain;

public class LevelCollisionTests
{
    private static readonly Vector3[] Points = { new(0, 0, 0), new(10, 0, 0), new(10, 0, 10), new(0, 0, 10) };
    private static readonly Vector2[] Uvs = { Vector2.Zero };

    private static GunkQuad Quad(GunkFlags flags, int last = 3) => new(0, 1, 2, last, 0, 0, 0, 0, 0, 0, 0, 0, flags, -1);

    private static LevelCollision Build(params GunkQuad[] quads) =>
        LevelCollisionBuilder.Build(new EnvironmentData(Points, Uvs, quads, new ushort[quads.Length]));

    [Theory]
    [InlineData(GunkFlags.None, true)]
    [InlineData(GunkFlags.Invisible, true)]                                  // blocker boxes, hidden stair ramps
    [InlineData(GunkFlags.Stairs, true)]                                     // the walkable ramp
    [InlineData(GunkFlags.Invisible | GunkFlags.NoObjectCollision | GunkFlags.Impassable, true)]
    [InlineData(GunkFlags.Transparent | GunkFlags.TwoSided, true)]           // glass
    [InlineData(GunkFlags.Furniture, true)]
    [InlineData(GunkFlags.DoorFrame, false)]
    [InlineData(GunkFlags.Ghost, false)]
    [InlineData(GunkFlags.StairsUp, false)]
    [InlineData(GunkFlags.StairsDown, false)]
    [InlineData(GunkFlags.NoCollision, false)]
    [InlineData(GunkFlags.NoCharacterCollision, false)]                      // visible stair treads
    [InlineData(GunkFlags.Stairs | GunkFlags.NoCharacterCollision, false)]
    public void Only_the_0x880F_flags_keep_a_quad_out(GunkFlags flags, bool collides)
    {
        Assert.Equal(0x880Fu, (uint)LevelCollisionBuilder.NoCharacterCollision);
        Assert.Equal(collides, LevelCollisionBuilder.Collides(flags));
        Assert.Equal(collides ? 1 : 0, Build(Quad(flags)).QuadCount);
    }

    [Fact]
    public void Quads_and_triangles_are_triangulated_like_the_render_geometry_in_engine_space()
    {
        var collision = Build(Quad(GunkFlags.None), Quad(GunkFlags.Triangle, last: 2));
        Assert.Equal(2, collision.QuadCount);
        Assert.Equal(3, collision.TriangleCount);
        var p = Points.Select(OniSpace.ToEngine).ToArray();
        var expected = OniSpace.ReverseWinding
            ? new[] { p[0], p[2], p[1], p[0], p[3], p[2], p[0], p[2], p[1] }
            : new[] { p[0], p[1], p[2], p[0], p[2], p[3], p[0], p[1], p[2] };
        Assert.Equal(expected, collision.Faces);
    }

    [Fact]
    public void Invisible_quads_hidden_at_start_are_left_out_and_counted()
    {
        var quads = new[] { Quad(GunkFlags.Invisible), Quad(GunkFlags.None), Quad(GunkFlags.NoCollision) };
        var collision = LevelCollisionBuilder.Build(new EnvironmentData(Points, Uvs, quads, new ushort[3]), new HashSet<int> { 0, 2 });
        Assert.Equal(1, collision.QuadCount);
        Assert.Equal(1, collision.HiddenAtStart);   // quad 2 would not collide anyway
    }

    [Fact]
    public void Visible_quads_in_a_group_hidden_at_start_keep_colliding()
    {
        // Intro cutscenes show such groups again before the player gets control (collision.md §4.1), and they are drawn.
        var quads = new[] { Quad(GunkFlags.None), Quad(GunkFlags.Transparent | GunkFlags.TwoSided), Quad(GunkFlags.Invisible) };
        var collision = LevelCollisionBuilder.Build(new EnvironmentData(Points, Uvs, quads, new ushort[3]), new HashSet<int> { 0, 1, 2 });
        Assert.Equal(2, collision.QuadCount);
        Assert.Equal(1, collision.HiddenAtStart);
    }

    [Theory]
    [InlineData(GunkFlags.None, true)]
    [InlineData(GunkFlags.NoCharacterCollision, true)]                       // visible stair treads, console detail
    [InlineData(GunkFlags.Stairs | GunkFlags.NoCharacterCollision, true)]
    [InlineData(GunkFlags.TwoSided | GunkFlags.NoCharacterCollision, true)]  // cover crates' detail
    [InlineData(GunkFlags.Impassable, true)]                                 // crates
    [InlineData(GunkFlags.Transparent | GunkFlags.TwoSided, true)]           // glass
    [InlineData(GunkFlags.Stairs, true)]                                     // a visible ramp
    [InlineData(GunkFlags.Invisible, false)]                                 // blocker boxes, hidden ramps
    [InlineData(GunkFlags.Invisible | GunkFlags.NoObjectCollision | GunkFlags.Impassable, false)]
    [InlineData(GunkFlags.NoCollision, false)]
    [InlineData(GunkFlags.Ghost, false)]
    [InlineData(GunkFlags.StairsUp, false)]
    [InlineData(GunkFlags.StairsDown, false)]
    [InlineData(GunkFlags.DoorFrame | GunkFlags.Ghost, false)]
    public void Shots_skip_NoCollision_Ghost_and_Invisible_but_keep_NoCharacterCollision(GunkFlags flags, bool stops)
    {
        Assert.Equal(0x280Eu, (uint)LevelCollisionBuilder.NoShotCollision);
        Assert.Equal(stops, LevelCollisionBuilder.StopsShots(flags));
        var shots = LevelCollisionBuilder.BuildShots(new EnvironmentData(Points, Uvs, new[] { Quad(flags) }, new ushort[1]), new[] { "TXMPWALL" });
        Assert.Equal(stops ? 2 : 0, shots.TriangleCount);
    }

    [Fact]
    public void Every_shot_triangle_has_its_quad_texture()
    {
        var quads = new[] { Quad(GunkFlags.None), Quad(GunkFlags.Triangle, last: 2), Quad(GunkFlags.Invisible), Quad(GunkFlags.None), Quad(GunkFlags.None),
            Quad(GunkFlags.None) };
        var names = new[] { "TXMPfloor_01", "TXMPWH_Asphalt", null, "NOPREFIX" };
        var env = new EnvironmentData(Points, Uvs, quads, new ushort[] { 1, 0, 1, 2, 9, 3 });

        var shots = LevelCollisionBuilder.BuildShots(env, names);

        // Exact case, no prefix; a missing name or an out-of-range slot gives null.
        Assert.Equal(new[] { "WH_Asphalt", "WH_Asphalt", "floor_01", null, null, null, null, "NOPREFIX", "NOPREFIX" }, shots.FaceTextures);
        Assert.Equal(shots.FaceTextures.Length, shots.TriangleCount);
        var p = Points.Select(OniSpace.ToEngine).ToArray();
        Assert.Equal(OniSpace.ReverseWinding ? new[] { p[0], p[2], p[1], p[0], p[3], p[2] } : new[] { p[0], p[1], p[2], p[0], p[2], p[3] },
            shots.Faces.Take(6));                                                    // triangulated like the character mesh
        Assert.Equal(0, ShotCollision.Empty.TriangleCount);
    }

    [Fact]
    public void A_quad_with_an_out_of_range_point_is_left_out()
    {
        var collision = Build(new GunkQuad(0, 1, 2, 99, 0, 0, 0, 0, 0, 0, 0, 0, GunkFlags.None, -1), Quad(GunkFlags.None));
        Assert.Equal(1, collision.QuadCount);
    }
}
