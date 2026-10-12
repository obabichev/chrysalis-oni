using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Tests.Support;

namespace OniNextgen.Formats.Tests.RealDataTests;

public class LevelCollisionRealDataTests
{
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Collision_quad_counts_match_the_survey()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            Assert.Equal(23_075, LevelLoader.Load(data, 1).Collision.QuadCount);   // 23,084 minus 9 bare Invisible
            Assert.Equal(23_939, LevelLoader.Load(data, 19).Collision.QuadCount);  // 23,944 minus 5
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Level_1_training_partitions_do_not_collide()
    {
        // Quad 927 seals the start hall wall to wall; 3511 and 241 sit on the forcefield1/forcefield2 particles. The training
        // script sends the player across all three (docs/formats/collision.md §4.1).
        foreach (var (_, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            using var files = data.OpenLevel(1);
            var quads = LevelLoader.ReadEnvironment(files).Data.Quads;
            foreach (int i in new[] { 927, 3511, 241 })
            {
                Assert.True(LevelCollisionBuilder.IsBareInvisible(quads[i].Flags));
                Assert.False(LevelCollisionBuilder.Collides(quads[i].Flags));
            }
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Every_player_start_stands_on_a_colliding_floor()
    {
        var failures = new List<string>();
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            foreach (int n in data.LevelNumbers)
            {
                var collision = LevelLoader.Load(data, n).Collision;
                using var files = data.OpenLevel(n);
                var start = PlacementLoader.Read(files.Level).Single(p => p.IsPlayer);
                var feet = OniSpace.ToEngine(start.Position);
                float? gap = FloorGap(collision, feet);
                if (gap is not { } g || g > 0.1f) failures.Add($"{set} level {n}: floor gap {gap?.ToString("0.000") ?? "none"} m below {feet}");
            }
        }
        Assert.True(failures.Count == 0, string.Join("\n", failures));
    }

    /// <summary>Metres from the feet down to the highest colliding triangle under them (searching from 0.5 m above).</summary>
    private static float? FloorGap(LevelCollision collision, Vector3 feet)
    {
        float? best = null;
        for (int i = 0; i < collision.Faces.Length; i += 3)
        {
            var (a, b, c) = (collision.Faces[i], collision.Faces[i + 1], collision.Faces[i + 2]);
            var n = Vector3.Cross(b - a, c - a);
            if (MathF.Abs(n.Y) < 1e-6f) continue;
            // Barycentric test in the XZ plane, then the plane's height at the feet.
            float d = (b.Z - c.Z) * (a.X - c.X) + (c.X - b.X) * (a.Z - c.Z);
            float u = ((b.Z - c.Z) * (feet.X - c.X) + (c.X - b.X) * (feet.Z - c.Z)) / d;
            float v = ((c.Z - a.Z) * (feet.X - c.X) + (a.X - c.X) * (feet.Z - c.Z)) / d;
            if (u < 0 || v < 0 || u + v > 1) continue;
            float y = u * a.Y + v * b.Y + (1 - u - v) * c.Y;
            float gap = feet.Y - y;
            if (gap < -0.5f) continue;
            if (best is null || gap < best) best = gap;
        }
        return best;
    }
}
