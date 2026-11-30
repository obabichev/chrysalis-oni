using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Textures;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Challenges;

/// <summary>The room builder (challenge spec §1): boxes become the story's quads, collision, shot and sight geometry and baked light.</summary>
public class ChallengeRoomTests
{
    // An 8 × 8 m floor (top at 0), a wall along its north edge, a 1 m crate.
    private const string Room = """
        name room
        number 90
        floor at=0,-1,0 size=8,1,8 tex=FLOOR uv=0.5
        wall at=0,-1,-4.5 size=8,4,1 tex=WALL
        box at=2,0,2 size=1,1,1 tex=CRATE
        light ambient color=0.5,0.5,0.5
        spawn north at=0,0,-3
        player_start at=0,0,3 facing=180
        wave 1
          spawn a class=konoko_generic at=north
        """;

    private static ChallengeLevel Level(string text = Room) => ChallengeParser.Parse(text, "room.level");

    private static Texture Plain(string name) => new(name, 4, 4, new byte[64], TextureFlags.None, false);

    private static Dictionary<string, Texture> All(params string[] names) =>
        names.ToDictionary(n => "TXMP" + n, Plain, StringComparer.OrdinalIgnoreCase);

    [Fact]
    public void Each_face_turns_away_from_its_box_and_none_faces_down()
    {
        var min = new Vector3(-10, 0, -20);
        var max = new Vector3(10, 30, 20);
        var centre = (min + max) / 2;
        var faces = ChallengeRoomBuilder.Faces(min, max).ToList();
        Assert.Equal(5, faces.Count);
        foreach (var (origin, a, b, normal) in faces)
        {
            Assert.Equal(1f, Vector3.Dot(Vector3.Normalize(Vector3.Cross(a, b)), normal), 4);   // corners O, O+A, O+A+B, O+B wind counter-clockwise from outside
            Assert.True(Vector3.Dot(normal, origin + (a + b) / 2 - centre) > 0);
            Assert.NotEqual(-1f, normal.Y);
        }
    }

    [Fact]
    public void Faces_are_cut_into_tiles_of_at_most_4_m_with_planar_uvs()
    {
        var level = Level();
        var env = ChallengeRoomBuilder.Environment(level, ChallengeRoomBuilder.TextureOrder(level));
        // Floor: top 2 × 2, four sides 2 × 1 each = 12; wall: top 2, its ends 1 + 1, its long sides 2 + 2 = 8; crate: 5.
        Assert.Equal(25, env.Quads.Length);
        Assert.Equal(env.Quads.Length, env.QuadTextures.Length);
        var first = env.Quads[0];   // the floor's top, its corner at (-40, 0, -40) units
        Assert.Equal(new Vector3(-40, 0, -40), env.Points[first.P0]);
        Assert.True(Vector2.Distance(new Vector2(-2, -2), env.TexCoords[first.T0]) < 1e-4f);   // -4 m × 0.5 repeats per metre
        Assert.Equal(Formats.Templates.GunkFlags.Horizontal, first.Flags);
        Assert.Equal(new[] { "FLOOR", "WALL", "CRATE" }, ChallengeRoomBuilder.TextureOrder(level));
    }

    [Fact]
    public void The_level_collides_shoots_and_blocks_sight_where_it_is_drawn()
    {
        var log = new List<string>();
        var level = ChallengeRoomBuilder.Build(Level(), All("FLOOR", "WALL", "CRATE"), log.Add);
        Assert.Empty(log);
        Assert.Equal(50, level.Geometry.TriangleCount);
        Assert.Equal(3, level.Geometry.Groups.Count);
        Assert.Equal(50, level.Collision.TriangleCount);
        Assert.Equal(50, level.ShotCollision.TriangleCount);
        Assert.Equal(50, level.SightCollision.TriangleCount);
        Assert.Equal(new[] { "CRATE", "FLOOR", "WALL" }, level.ShotCollision.FaceTextures.OfType<string>().Distinct().Order());
        Assert.Equal(new[] { "TXMPFLOOR", "TXMPWALL", "TXMPCRATE" }, level.TextureNames);
        Assert.Equal((new Vector3(-40, -10, -50), new Vector3(40, 30, 40)), (level.BoundsMin, level.BoundsMax));
        Assert.NotNull(level.Environment);
        // Engine metres for the collision, as the loader builds it: the floor's top is at y 0.
        Assert.Contains(level.Collision.Faces, p => Vector3.Distance(p, new Vector3(-4, 0, -4)) < 1e-4f);
    }

    [Fact]
    public void The_box_world_has_the_same_floors()
    {
        var world = ChallengeRoomBuilder.BoxWorld(Level());
        Assert.Equal(0f, world.FindFloor(new Vector3(0, 5, 0), 10, 50));
        Assert.Equal(10f, world.FindFloor(new Vector3(20, 15, 20), 10, 50));   // the crate's top, 1 m
    }

    [Fact]
    public void A_texture_the_data_lacks_is_neutral_grey_with_a_log_line()
    {
        var log = new List<string>();
        var level = ChallengeRoomBuilder.Build(Level(), All("FLOOR", "WALL"), log.Add);
        Assert.Same(ChallengeRoomBuilder.Neutral, level.Textures[2]);
        Assert.NotNull(level.Textures[0]);
        Assert.Equal(128, ChallengeRoomBuilder.Neutral.Rgba[0]);
        Assert.Contains(log, l => l.Contains("CRATE") && l.Contains("neutral"));
    }

    [Theory]
    [InlineData("light ambient color=0.5,0.5,0.5", 0f, 1f, 0x808080u)]
    [InlineData("light point at=0,5,0 color=1,1,1 range=10", 0f, 1f, 0x404040u)]   // 50 units of 100: (1 - 0.5)² = 0.25
    [InlineData("light point at=0,5,0 color=1,1,1 range=10", 1f, 0f, 0x000000u)]   // a wall facing +X: the light is straight above
    [InlineData("light sun dir=0,-1,0 color=1,0.5,0", 0f, 1f, 0xFF8000u)]
    [InlineData("light sun dir=0,-1,0 color=1,1,1", 1f, 0f, 0x000000u)]
    public void Vertex_light_is_ambient_plus_facing_point_and_sun_light(string light, float nx, float ny, uint expected)
    {
        var level = Level(Room.Replace("light ambient color=0.5,0.5,0.5", light));
        Assert.Equal(expected, ChallengeRoomBuilder.Light(level, Vector3.Zero, new Vector3(nx, ny, 0)));
    }
}
