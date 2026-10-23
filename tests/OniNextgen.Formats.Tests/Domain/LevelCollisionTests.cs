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

    [Fact]
    public void Piece_quads_collide_in_their_own_faces_and_doors_ignore_NoCollision()
    {
        var env = LevelPiecesTests.Env();
        var pieces = LevelPiecesTests.Build();
        var door = new PieceKey(PieceKind.Door, 7233);

        var collision = LevelCollisionBuilder.Build(env, new HashSet<int> { 8 }, pieces);
        var shots = LevelCollisionBuilder.BuildShots(env, LevelPiecesTests.TextureNames, pieces);

        // Characters: the wall and the unbreakable glass stay static; the door's NoCollision quad 1 collides, its
        // NoCharacterCollision quad 2 does not; the hidden blocker 8 is counted and kept in its piece.
        Assert.Equal((2, 4, 1), (collision.QuadCount, collision.TriangleCount, collision.HiddenAtStart));
        Assert.Equal(new[] { door, new PieceKey(PieceKind.Group, 101), new PieceKey(PieceKind.Group, 2010),
            new PieceKey(PieceKind.Glass, 4), new PieceKey(PieceKind.Glass, 5) }, collision.Pieces.Keys);
        Assert.Equal(2, collision.Pieces[door].TriangleCount);
        Assert.All(collision.Pieces.Values, p => Assert.All(p.Textures, Assert.Null));

        // Shots: every door quad; the invisible blocker never stops shots; textures per triangle.
        Assert.Equal(4, shots.Pieces[door].TriangleCount);
        Assert.Equal(new[] { "WALL", "WALL", "WALL", "WALL" }, shots.Pieces[door].Textures);
        Assert.False(shots.Pieces.ContainsKey(new PieceKey(PieceKind.Group, 2010)));
        Assert.Equal(new[] { "GLASS_A", "GLASS_A" }, shots.Pieces[new PieceKey(PieceKind.Glass, 4)].Textures);
        Assert.Equal(new[] { "WALL", "WALL", "GLASS02", "GLASS02" }, shots.FaceTextures);

        // Without pieces nothing changes: doors pass, the blocker collides unless hidden.
        Assert.Equal(6, LevelCollisionBuilder.Build(env).QuadCount);
        Assert.Empty(LevelCollisionBuilder.Build(env).Pieces);
    }

    [Theory]
    [InlineData(GunkFlags.None, true)]
    [InlineData(GunkFlags.NoCharacterCollision, true)]                       // stair treads, console detail
    [InlineData(GunkFlags.NoCollision, true)]                                // drawn pass-through quads: black fills, cables
    [InlineData(GunkFlags.Impassable | GunkFlags.Furniture, true)]
    [InlineData(GunkFlags.TwoSided, true)]
    [InlineData(GunkFlags.Transparent | GunkFlags.TwoSided, false)]          // glass, chain-link
    [InlineData(GunkFlags.Transparent, false)]
    [InlineData(GunkFlags.Invisible, false)]                                 // blocker boxes, force fields
    [InlineData(GunkFlags.Ghost, false)]                                     // undrawn portal panels
    [InlineData(GunkFlags.StairsUp, false)]
    [InlineData(GunkFlags.StairsDown, false)]
    [InlineData(GunkFlags.DoorFrame | GunkFlags.Ghost, false)]
    public void Sight_set_drops_transparent_quads_and_keeps_walls(GunkFlags flags, bool blocks)
    {
        Assert.Equal(0x208Eu, (uint)LevelCollisionBuilder.NoSightCollision);
        Assert.Equal(blocks, LevelCollisionBuilder.BlocksSight(flags));
        var sight = LevelCollisionBuilder.BuildSight(new EnvironmentData(Points, Uvs, new[] { Quad(flags) }, new ushort[1]));
        Assert.Equal(blocks ? 2 : 0, sight.TriangleCount);
        Assert.Equal(blocks ? 6 : 0, sight.Faces.Length);
        Assert.Equal(0, SightCollision.Empty.TriangleCount);
    }

    [Fact]
    public void Force_fields_and_other_invisible_quads_never_block_sight()
    {
        // The original's sight test skips invisible, transparent and broken-glass quads only [L]. Level 1's force
        // fields (quads 3511 and 241) are invisible barriers; bit 0x20 is the camera's runtime see-through mark, set on
        // no quad of the data, so it is neither named nor special here.
        Assert.False(Enum.IsDefined(typeof(GunkFlags), 0x20u));
        Assert.True(LevelCollisionBuilder.BlocksSight((GunkFlags)0x20));
        var forceField = GunkFlags.Invisible | GunkFlags.Vertical | GunkFlags.ProjectionBit0;
        Assert.False(LevelCollisionBuilder.BlocksSight(forceField));

        var env = new EnvironmentData(Points, Uvs, new[] { Quad(GunkFlags.None), Quad(forceField) }, new ushort[2]);
        var pieces = new LevelPieces(new[] { new LevelPiece(new PieceKey(PieceKind.Group, 2011), new[] { 1 }, 2011, false) });
        var sight = LevelCollisionBuilder.BuildSight(env, pieces);
        Assert.Equal(2, sight.TriangleCount);
        Assert.Empty(sight.Pieces);
    }

    [Fact]
    public void Door_pieces_block_sight_and_glass_pieces_never_do()
    {
        var env = LevelPiecesTests.Env();
        var sight = LevelCollisionBuilder.BuildSight(env, LevelPiecesTests.Build());
        var door = new PieceKey(PieceKind.Door, 7233);

        // Static: the wall (quad 0); the unbreakable glass 6 and the door-frame marker 7 are see-through.
        Assert.Equal(2, sight.TriangleCount);
        // Both door quads block although they carry NoCollision; the group's wall blocks, its invisible blocker
        // (group 2010) and every glass pane do not.
        Assert.Equal(new[] { door, new PieceKey(PieceKind.Group, 101) }, sight.Pieces.Keys);
        Assert.Equal(4, sight.Pieces[door].TriangleCount);
        Assert.Equal(2, sight.Pieces[new PieceKey(PieceKind.Group, 101)].TriangleCount);
        Assert.All(sight.Pieces.Values, p => Assert.All(p.Textures, Assert.Null));

        // A breakable pane stays out even without the Transparent flag (R-Glass decides by its material).
        var quads = env.Quads.ToArray();
        quads[5] = LevelPiecesTests.Quad();
        var opaque = env with { Quads = quads };
        var pieces = LevelPiecesBuilder.Build(opaque, LevelPiecesTests.Groups, LevelPiecesTests.TextureNames, LevelPiecesTests.Impacts);
        Assert.Equal(new PieceKey(PieceKind.Glass, 5), pieces.Of(5));
        Assert.Equal(2, LevelCollisionBuilder.BuildSight(opaque, pieces).TriangleCount);
        Assert.False(LevelCollisionBuilder.BuildSight(opaque, pieces).Pieces.ContainsKey(new PieceKey(PieceKind.Glass, 5)));

        // Without pieces the door quads block like walls (they are not transparent), so do the group's wall and quad 0.
        Assert.Equal(2 + 4 + 2, LevelCollisionBuilder.BuildSight(env).TriangleCount);
    }
}
