using System.Numerics;
using OniNextgen.Formats;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Formats.Tests.Domain;

public class LevelGeometryBuilderTests
{
    private static readonly Vector3[] Points = { new(0, 0, 0), new(10, 0, 0), new(10, 10, 0), new(0, 10, 0) };
    private static readonly Vector2[] Uvs = { new(0, 0), new(1, 0), new(1, 1), new(0, 1) };

    private static GunkQuad Quad(GunkFlags flags = GunkFlags.None, uint color = 0x0087897B) =>
        new(0, 1, 2, 3, 0, 1, 2, 3, color, color, color, color, flags, -1);

    private static GunkQuad Triangle() =>
        new(0, 1, 2, 2, 0, 1, 2, 2, 0, 0, 0, 0, GunkFlags.Triangle, -1);

    private static LevelGeometry Build(GunkQuad[] quads, ushort[] textures) =>
        LevelGeometryBuilder.Build(new EnvironmentData(Points, Uvs, quads, textures), "test");

    [Fact]
    public void Quad_becomes_two_triangles_with_converted_positions_uvs_and_colors()
    {
        var group = Assert.Single(Build(new[] { Quad() }, new ushort[] { 5 }).Groups);

        Assert.Equal(new MaterialKey(5, false, false), group.Material);
        Assert.Equal(Points.Select(OniSpace.ToEngine), group.Positions);
        Assert.Equal(Uvs.Select(OniSpace.ToEngineUv), group.Uvs);
        Assert.Equal(new byte[] { 135, 137, 123, 255 }, group.Colors[..4]);
        int[] expected = OniSpace.ReverseWinding ? new[] { 0, 2, 1, 0, 3, 2 } : new[] { 0, 1, 2, 0, 2, 3 };
        Assert.Equal(expected, group.Indices);
    }

    [Fact]
    public void Triangle_flag_emits_one_triangle_from_the_first_three_corners()
    {
        var group = Assert.Single(Build(new[] { Triangle() }, new ushort[] { 0 }).Groups);
        Assert.Equal(3, group.Positions.Length);
        Assert.Equal(3, group.Indices.Length);
    }

    [Fact]
    public void Quads_are_grouped_by_texture_and_material_flags()
    {
        var geometry = Build(
            new[] { Quad(), Quad(GunkFlags.Transparent), Quad(), Quad(GunkFlags.TwoSided), Quad() },
            new ushort[] { 5, 5, 7, 5, 5 });

        Assert.Equal(new[]
        {
            new MaterialKey(5, false, false), new MaterialKey(5, false, true),
            new MaterialKey(5, true, false), new MaterialKey(7, false, false),
        }, geometry.Groups.Select(g => g.Material));
        Assert.Equal(8, geometry.Groups[0].Positions.Length);
        Assert.Equal(10, geometry.TriangleCount);
    }

    [Fact]
    public void Invisible_quads_are_skipped_and_counted()
    {
        var geometry = Build(new[] { Quad(GunkFlags.Invisible), Quad() }, new ushort[] { 1, 1 });
        Assert.Equal(1, geometry.SkippedInvisibleQuads);
        Assert.Equal(2, geometry.TriangleCount);
    }

    [Theory]
    [InlineData(GunkFlags.Ghost)]
    [InlineData(GunkFlags.StairsUp)]
    [InlineData(GunkFlags.StairsDown)]
    [InlineData(GunkFlags.DoorFrame)]   // R-NoDoorFrames: the editor's _DOOR_FRAME markers
    public void Ghost_and_stair_marker_quads_are_skipped_and_counted(GunkFlags marker)
    {
        // Editor/AI marker panels (blue grid or NONE texture); the game never draws them.
        var geometry = Build(new[] { Quad(marker | GunkFlags.Transparent | GunkFlags.TwoSided), Quad(GunkFlags.Stairs) },
            new ushort[] { 1, 1 });
        Assert.Equal(1, geometry.SkippedInvisibleQuads);
        Assert.Equal(2, geometry.TriangleCount);
    }

    [Fact]
    public void OniSpace_conventions_are_the_visually_verified_ones()
    {
        // Verified in the viewer against AE level 1; see docs/formats/environment.md, "Coordinates".
        Assert.Equal(0.1f, OniSpace.Scale);
        Assert.False(OniSpace.MirrorZ);
        Assert.True(OniSpace.ReverseWinding);
        Assert.False(OniSpace.FlipV);
    }

    [Fact]
    public void Out_of_range_point_index_throws_with_quad_context()
    {
        var bad = Quad() with { P2 = 99 };
        var ex = Assert.Throws<OniFormatException>(() => Build(new[] { Quad(), bad }, new ushort[] { 0, 0 }));
        Assert.Contains("quad 1 corner 2", ex.Message);
    }

    [Fact]
    public void Quad_texture_count_must_match_quad_count() =>
        Assert.Throws<OniFormatException>(() => Build(new[] { Quad() }, Array.Empty<ushort>()));

    [Fact]
    public void Lenient_mode_skips_a_quad_with_out_of_range_indices_and_reports_it()
    {
        var messages = new List<string>();
        var bad = Quad() with { P2 = 99 };
        var badUv = Quad() with { T0 = 99 };
        var geometry = LevelGeometryBuilder.Build(
            new EnvironmentData(Points, Uvs, new[] { Quad(), bad, badUv, Quad() }, new ushort[] { 0, 0, 0, 0 }),
            "test", messages.Add);

        Assert.Equal(8, Assert.Single(geometry.Groups).Positions.Length);
        Assert.Equal(4, geometry.TriangleCount);
        Assert.Equal(2, messages.Count);
        Assert.Contains("quad 1 corner 2", messages[0]);
        Assert.Contains("quad 2 corner 0", messages[1]);
    }

    [Fact]
    public void Piece_quads_leave_the_static_mesh_and_are_grouped_per_piece()
    {
        var env = LevelPiecesTests.Env();
        var pieces = LevelPiecesTests.Build();

        var geometry = LevelGeometryBuilder.Build(env, "test", null, pieces);

        // Static: the wall (0) and the unbreakable glass (6); the door frame (7) and the blocker (8) are not drawn.
        Assert.Equal(new[] { new MaterialKey(0, false, false), new MaterialKey(2, true, false) }, geometry.Groups.Select(g => g.Material));
        Assert.Equal(2, geometry.SkippedInvisibleQuads);
        Assert.Equal(new[]
        {
            new PieceKey(PieceKind.Door, 7233), new PieceKey(PieceKind.Group, 101), new PieceKey(PieceKind.Glass, 4),
            new PieceKey(PieceKind.Glass, 5),
        }, geometry.Pieces.Keys);
        var door = Assert.Single(geometry.Pieces[new PieceKey(PieceKind.Door, 7233)]);
        Assert.Equal(8, door.Positions.Length);
        Assert.Equal(new MaterialKey(1, true, true), Assert.Single(geometry.Pieces[new PieceKey(PieceKind.Glass, 5)]).Material);
        Assert.Equal(7 * 2, geometry.TriangleCount);
        Assert.Equal(geometry.TriangleCount, LevelGeometryBuilder.Build(env, "test").TriangleCount);
        Assert.Empty(LevelGeometryBuilder.Build(env, "test").Pieces);
    }
}
