using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Textures;

namespace OniNextgen.Simulation;

/// <summary>
/// Builds a challenge room (challenge spec §1) through the paths the story levels take. Every box face but the bottom
/// becomes level quads (<see cref="GunkQuad"/>): tiles of at most <see cref="TileUnits"/>, wound as Oni's (counter-
/// clockwise seen from outside), with planar UVs and the level's lights baked into their vertex colours. The story's
/// <see cref="LevelGeometryBuilder"/> and <see cref="LevelCollisionBuilder"/> then make the drawn groups and the
/// character, shot and sight collision, and <see cref="ChallengeNavBuilder"/> makes the navigation. Nothing is invisible
/// or passable: every quad collides, stops shots and blocks sight.
/// </summary>
public static class ChallengeRoomBuilder
{
    /// <summary>The largest tile, in Oni units (4 m): the vertex light is sampled at least this often.</summary>
    public const float TileUnits = 40;

    /// <summary>What a texture the data lacks becomes (spec §1: "a neutral fallback"): 8 × 8 mid grey, not the viewer's magenta checkerboard.</summary>
    public static readonly Texture Neutral = new("challenge_neutral", 8, 8,
        Enumerable.Repeat(new byte[] { 128, 128, 128, 255 }, 64).SelectMany(b => b).ToArray(), TextureFlags.None, false);

    /// <summary>The level: geometry, collision, navigation, bounds and the textures in <see cref="TextureOrder"/>'s slots.</summary>
    /// <param name="textures">Decoded textures keyed by full TXMP name (<c>TXMPCRATE_A1</c>), case ignored.</param>
    /// <param name="log">One line per texture the data lacks, and per quad the geometry builder skipped.</param>
    public static Level Build(ChallengeLevel level, IReadOnlyDictionary<string, Texture> textures, Action<string> log)
    {
        var order = TextureOrder(level);
        var env = Environment(level, order);
        var names = order.Select(n => (string?)("TXMP" + n)).ToArray();
        var slots = new Texture?[order.Count];
        for (int i = 0; i < order.Count; i++)
        {
            if (textures.TryGetValue("TXMP" + order[i], out var texture)) slots[i] = texture;
            else
            {
                slots[i] = Neutral;
                log($"challenge {level.Name}: texture {order[i]} is not in the data; a neutral grey stands in");
            }
        }
        var issues = new List<LoadIssue>();
        var min = new Vector3(level.Shapes.Min(s => s.Min.X), level.Shapes.Min(s => s.Min.Y), level.Shapes.Min(s => s.Min.Z));
        var max = new Vector3(level.Shapes.Max(s => s.Max.X), level.Shapes.Max(s => s.Max.Y), level.Shapes.Max(s => s.Max.Z));
        return new Level
        {
            Number = level.Number,
            Name = level.Name,
            Geometry = LevelGeometryBuilder.Build(env, $"challenge {level.Name}", m =>
            {
                issues.Add(new LoadIssue(m));
                log(m);
            }),
            Textures = slots,
            TextureNames = names,
            Issues = issues,
            UnresolvedPlaceholders = Array.Empty<string>(),
            Collision = LevelCollisionBuilder.Build(env),
            ShotCollision = LevelCollisionBuilder.BuildShots(env, names),
            SightCollision = LevelCollisionBuilder.BuildSight(env),
            Navigation = LevelNavigation.Empty,   // Task 3: ChallengeNavBuilder.Build(level)
            Environment = env,
            BoundsMin = min,
            BoundsMax = max,
        };
    }

    /// <summary>The distinct texture names in order of first use (case ignored): the level's texture slots.</summary>
    public static IReadOnlyList<string> TextureOrder(ChallengeLevel level) =>
        level.Shapes.Select(s => s.Texture).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>The room's quads (Oni units): each shape's faces, tiled, in shape order.</summary>
    public static EnvironmentData Environment(ChallengeLevel level, IReadOnlyList<string> textureOrder)
    {
        var points = new List<Vector3>();
        var uvs = new List<Vector2>();
        var quads = new List<GunkQuad>();
        var slots = new List<ushort>();
        foreach (var shape in level.Shapes)
        {
            ushort slot = (ushort)textureOrder.ToList().FindIndex(n => string.Equals(n, shape.Texture, StringComparison.OrdinalIgnoreCase));
            foreach (var (origin, a, b, normal) in Faces(shape.Min, shape.Max))
            {
                int na = Tiles(a.Length()), nb = Tiles(b.Length());
                var flags = MathF.Abs(normal.Y) > 0.5f ? GunkFlags.Horizontal : GunkFlags.Vertical;
                for (int i = 0; i < na; i++)
                for (int j = 0; j < nb; j++)
                {
                    var o = origin + a * i / na + b * j / nb;
                    var corners = new[] { o, o + a / na, o + a / na + b / nb, o + b / nb };
                    int first = points.Count;
                    var light = new uint[4];
                    for (int c = 0; c < 4; c++)
                    {
                        points.Add(corners[c]);
                        uvs.Add(Uv(corners[c], normal, shape.UvScale));
                        light[c] = Light(level, corners[c], normal);
                    }
                    quads.Add(new GunkQuad(first, first + 1, first + 2, first + 3, first, first + 1, first + 2, first + 3,
                        light[0], light[1], light[2], light[3], flags, 0));
                    slots.Add(slot);
                }
            }
        }
        return new EnvironmentData(points.ToArray(), uvs.ToArray(), quads.ToArray(), slots.ToArray());
    }

    /// <summary>
    /// A box's faces but the bottom one (nothing is ever seen from below in a challenge room): origin O and edges A, B
    /// with A × B along the outward normal, so the corners O, O+A, O+A+B, O+B wind counter-clockwise from outside (Oni's
    /// front faces).
    /// </summary>
    public static IEnumerable<(Vector3 Origin, Vector3 A, Vector3 B, Vector3 Normal)> Faces(Vector3 min, Vector3 max)
    {
        var d = max - min;
        yield return (new Vector3(min.X, max.Y, min.Z), new Vector3(0, 0, d.Z), new Vector3(d.X, 0, 0), Vector3.UnitY);
        yield return (new Vector3(max.X, min.Y, min.Z), new Vector3(0, d.Y, 0), new Vector3(0, 0, d.Z), Vector3.UnitX);
        yield return (min, new Vector3(0, 0, d.Z), new Vector3(0, d.Y, 0), -Vector3.UnitX);
        yield return (new Vector3(min.X, min.Y, max.Z), new Vector3(d.X, 0, 0), new Vector3(0, d.Y, 0), Vector3.UnitZ);
        yield return (min, new Vector3(0, d.Y, 0), new Vector3(d.X, 0, 0), -Vector3.UnitZ);
    }

    private static int Tiles(float length) => Math.Max(1, (int)MathF.Ceiling(length / TileUnits - 1e-4f));

    /// <summary>Planar UVs in metres × repeats per metre: X–Z on floors and tops, the wall's run and −height on sides (V grows downward, as Oni's).</summary>
    private static Vector2 Uv(Vector3 p, Vector3 normal, float perMetre)
    {
        var m = p * OniSpace.Scale;
        var uv = MathF.Abs(normal.Y) > 0.5f ? new Vector2(m.X, m.Z)
            : MathF.Abs(normal.X) > 0.5f ? new Vector2(m.Z, -m.Y)
            : new Vector2(m.X, -m.Y);
        return uv * perMetre;
    }

    /// <summary>
    /// The baked light at <paramref name="at"/> on a face turned to <paramref name="normal"/> (0x00RRGGBB): the ambient
    /// colours, plus each point light × max(0, n·l) × (1 − d / range)², plus each sun × max(0, −n·dir), clamped to 1. A
    /// level without lights is lit at full.
    /// </summary>
    public static uint Light(ChallengeLevel level, Vector3 at, Vector3 normal)
    {
        var sum = level.Lights.Count == 0 ? Vector3.One : Vector3.Zero;
        foreach (var light in level.Lights)
        {
            switch (light.Kind)
            {
                case ChallengeLightKind.Ambient:
                    sum += light.Color;
                    break;
                case ChallengeLightKind.Sun:
                    sum += light.Color * MathF.Max(0, -Vector3.Dot(normal, light.Direction));
                    break;
                default:
                {
                    var to = light.At - at;
                    float d = to.Length();
                    if (d >= light.Range) break;
                    float facing = d < 1e-3f ? 1 : MathF.Max(0, Vector3.Dot(normal, to / d));
                    float falloff = 1 - d / light.Range;
                    sum += light.Color * facing * falloff * falloff;
                    break;
                }
            }
        }
        static uint Channel(float v) => (uint)Math.Clamp((int)MathF.Round(v * 255), 0, 255);
        return Channel(sum.X) << 16 | Channel(sum.Y) << 8 | Channel(sum.Z);
    }

    /// <summary>The room as boxes (Oni units), for the tests and the real-data checks (no Godot): every shape, its texture on its faces.</summary>
    public static BoxCollisionWorld BoxWorld(ChallengeLevel level)
    {
        var world = new BoxCollisionWorld();
        foreach (var s in level.Shapes) world.Add(s.Min, s.Max, s.Texture);
        return world;
    }
}
