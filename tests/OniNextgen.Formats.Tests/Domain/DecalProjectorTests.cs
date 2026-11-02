using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Formats.Tests.Domain;

public class DecalProjectorTests
{
    /// <summary>
    /// A 100 × 100 floor at y = 0 facing +Y (counter-clockwise from above, the Oni front), lit red at x = −50 and blue at
    /// x = +50, and a wall at x = 10 facing −X.
    /// </summary>
    private static EnvironmentData Room(GunkFlags floorFlags = GunkFlags.None)
    {
        var points = new[]
        {
            new Vector3(-50, 0, -50), new Vector3(-50, 0, 50), new Vector3(50, 0, 50), new Vector3(50, 0, -50),
            new Vector3(10, 0, -50), new Vector3(10, 0, 50), new Vector3(10, 50, 50), new Vector3(10, 50, -50),
        };
        var uvs = new[] { Vector2.Zero, Vector2.UnitX, Vector2.One, Vector2.UnitY };
        uint red = 0xFF0000, blue = 0x0000FF;
        var floor = new GunkQuad(0, 1, 2, 3, 0, 1, 2, 3, red, red, blue, blue, floorFlags, -1);
        var wall = new GunkQuad(4, 5, 6, 7, 0, 1, 2, 3, 0, 0, 0, 0, GunkFlags.None, -1);
        return new EnvironmentData(points, uvs, new[] { floor, wall }, new ushort[] { 0, 0 });
    }

    private static Matrix4x4 FloorDecal(Vector3 at, float yawDegrees = 0) =>
        Matrix4x4.CreateRotationY(yawDegrees * MathF.PI / 180f) * Matrix4x4.CreateTranslation(at);

    private static Vector3 Oni(Vector3 engine) => engine / OniSpace.Scale;

    [Fact]
    public void A_floor_decal_covers_its_rectangle_lifted_off_the_floor()
    {
        var mesh = DecalProjector.Project(DecalSurfaces.Build(Room()), FloorDecal(new Vector3(-20, 0, 5)), new Vector2(13, 2.5f), 60);

        Assert.NotEmpty(mesh.Indices);
        var points = mesh.Positions.Select(Oni).ToArray();
        Assert.All(points, p => Assert.Equal(DecalProjector.Lift, p.Y, 3));
        Assert.Equal(-33, points.Min(p => p.X), 3);
        Assert.Equal(-7, points.Max(p => p.X), 3);
        Assert.Equal(2.5f, points.Min(p => p.Z), 3);
        Assert.Equal(7.5f, points.Max(p => p.Z), 3);
        // Two triangles of the quad clipped to the rectangle: area 26 × 5.
        Assert.Equal(26 * 5, Area(mesh), 2);
    }

    [Fact]
    public void Texture_runs_U_along_the_decal_minus_X_and_V_along_its_minus_Z()
    {
        var mesh = DecalProjector.Project(DecalSurfaces.Build(Room()), FloorDecal(new Vector3(-20, 0, 5), 90), new Vector2(13, 2.5f), 60);

        // Turned 90° about Y, the decal's X is the level's −Z and its Z the level's +X.
        for (int i = 0; i < mesh.Positions.Length; i++)
        {
            var p = Oni(mesh.Positions[i]);
            Assert.Equal((1 + (p.Z - 5) / 13) / 2, mesh.Uvs[i].X, 3);
            Assert.Equal((1 - (p.X + 20) / 2.5f) / 2, mesh.Uvs[i].Y, 3);
        }
        Assert.Equal(0, mesh.Uvs.Min(u => u.X), 3);
        Assert.Equal(1, mesh.Uvs.Max(u => u.Y), 3);
    }

    [Fact]
    public void The_light_under_each_corner_comes_from_the_quad()
    {
        var mesh = DecalProjector.Project(DecalSurfaces.Build(Room()), FloorDecal(new Vector3(0, 0, 0)), new Vector2(50, 50), 60);

        for (int i = 0; i < mesh.Positions.Length; i++)
        {
            float x = Oni(mesh.Positions[i]).X;
            Assert.Equal((50 - x) / 100, mesh.Light[i].X, 3);
            Assert.Equal((x + 50) / 100, mesh.Light[i].Z, 3);
        }
    }

    [Fact]
    public void Faces_beyond_the_wrap_angle_take_nothing()
    {
        // At the wall's foot: the floor faces the decal, the wall (90° away) does not.
        var mesh = DecalProjector.Project(DecalSurfaces.Build(Room()), FloorDecal(new Vector3(8, 0, 0)), new Vector2(10, 10), 60);
        Assert.All(mesh.Positions.Select(Oni), p => Assert.Equal(DecalProjector.Lift, p.Y, 3));

        // A decal on the wall (its +Y along −X) lies on the wall only.
        var onWall = Matrix4x4.CreateRotationZ(MathF.PI / 2) * Matrix4x4.CreateTranslation(10, 20, 0);
        var wall = DecalProjector.Project(DecalSurfaces.Build(Room()), onWall, new Vector2(5, 5), 60);
        Assert.NotEmpty(wall.Indices);
        Assert.All(wall.Positions.Select(Oni), p => Assert.Equal(10 - DecalProjector.Lift, p.X, 3));
    }

    [Theory]
    [InlineData(GunkFlags.NoDecals)]
    [InlineData(GunkFlags.Invisible)]
    [InlineData(GunkFlags.Ghost)]
    public void Quads_without_decals_or_not_drawn_take_none(GunkFlags flags)
    {
        var mesh = DecalProjector.Project(DecalSurfaces.Build(Room(flags)), FloorDecal(new Vector3(-20, 0, 5)), new Vector2(13, 2.5f), 60);
        Assert.Empty(mesh.Indices);
    }

    [Fact]
    public void A_decal_out_of_reach_of_every_surface_is_empty()
    {
        var mesh = DecalProjector.Project(DecalSurfaces.Build(Room()), FloorDecal(new Vector3(-20, 40, 5)), new Vector2(13, 2.5f), 60);
        Assert.Same(DecalMesh.Empty, mesh);
    }

    [Fact]
    public void Triangles_face_like_the_level()
    {
        var mesh = DecalProjector.Project(DecalSurfaces.Build(Room()), FloorDecal(new Vector3(-20, 0, 5)), new Vector2(13, 2.5f), 60);
        for (int i = 0; i < mesh.Indices.Length; i += 3)
        {
            var a = mesh.Positions[mesh.Indices[i]];
            var n = Vector3.Cross(mesh.Positions[mesh.Indices[i + 1]] - a, mesh.Positions[mesh.Indices[i + 2]] - a);
            // Engine winding is reversed from Oni's (LevelGeometryBuilder): the floor's front normal is −Y in that order.
            Assert.True(OniSpace.ReverseWinding ? n.Y < 0 : n.Y > 0);
        }
    }

    private static float Area(DecalMesh mesh)
    {
        float area = 0;
        for (int i = 0; i < mesh.Indices.Length; i += 3)
        {
            var a = Oni(mesh.Positions[mesh.Indices[i]]);
            area += Vector3.Cross(Oni(mesh.Positions[mesh.Indices[i + 1]]) - a, Oni(mesh.Positions[mesh.Indices[i + 2]]) - a).Length() / 2;
        }
        return area;
    }
}
