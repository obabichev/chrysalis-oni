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

    [Fact]
    public void A_quad_with_an_out_of_range_point_is_left_out()
    {
        var collision = Build(new GunkQuad(0, 1, 2, 99, 0, 0, 0, 0, 0, 0, 0, 0, GunkFlags.None, -1), Quad(GunkFlags.None));
        Assert.Equal(1, collision.QuadCount);
    }
}
