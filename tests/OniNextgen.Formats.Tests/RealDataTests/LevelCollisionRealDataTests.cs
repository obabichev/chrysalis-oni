using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Tests.Support;
using Xunit.Abstractions;

namespace OniNextgen.Formats.Tests.RealDataTests;

public class LevelCollisionRealDataTests(ITestOutputHelper output)
{
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Collision_quad_counts_match_the_survey()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var level1 = LevelLoader.Load(data, 1).Collision;
            var level19 = LevelLoader.Load(data, 19).Collision;
            // The mask alone (spec §8.1); the start script then hides the invisible ones among these quads (collision.md §4.1).
            Assert.Equal(23_084, level1.QuadCount + level1.HiddenAtStart);
            Assert.Equal(23_944, level19.QuadCount + level19.HiddenAtStart);
            Assert.Equal(1, level1.HiddenAtStart);
            Assert.Equal(5, level19.HiddenAtStart);     // group 915; the drawn vehicles of groups 151..409 stay solid
            foreach (int n in data.LevelNumbers)
            {
                var level = LevelLoader.Load(data, n);
                output.WriteLine($"{set} level {n}: start script {Path.GetFileName(level.StartScript.SourcePath) ?? "none"}, " +
                                 $"hidden groups [{string.Join(",", level.StartScript.HiddenGroups.Order())}], " +
                                 $"{level.Collision.QuadCount} colliding quads, {level.Collision.HiddenAtStart} hidden at start");
                Assert.NotNull(level.StartScript.SourcePath);
                // Visible quads of start-hidden groups (L8 doors 321..325, L9 100..104, L18 171..174) keep colliding.
                if (n is not (1 or 19)) Assert.Equal(0, level.Collision.HiddenAtStart);
            }
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Shot_collision_builds_for_every_level_with_named_textures()
    {
        var counts = new List<(int Level, int Triangles, int Listed)>();
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            ImpactData impacts;
            using (var level0 = InstanceFile.Open(data.FilePath(0))) impacts = ImpactDataLoader.Load(level0);
            foreach (int n in data.LevelNumbers)
            {
                var level = LevelLoader.Load(data, n);
                var shots = level.ShotCollision;
                var textures = shots.FaceTextures;
                int unnamed = textures.Count(t => t is null);
                int listed = textures.Count(t => t is not null && impacts.TextureMaterials.ContainsKey(t));
                var materials = textures.Where(t => t is not null).Select(impacts.MaterialOf).Distinct().Count();
                output.WriteLine($"{set} level {n}: {shots.TriangleCount} shot triangles (character mesh {level.Collision.TriangleCount}), " +
                                 $"{unnamed} unnamed, {listed} in DBMT, {materials} materials");
                Assert.Equal(shots.TriangleCount, textures.Length);
                Assert.Equal(0, unnamed);
                Assert.DoesNotContain(textures, t => t!.StartsWith("TXMP", StringComparison.Ordinal));
                Assert.True(listed >= shots.TriangleCount * 0.85, $"{set} level {n}: only {listed} of {shots.TriangleCount} in DBMT");
                Assert.True(materials >= 9, $"{set} level {n}: {materials} materials");
                Assert.True(shots.TriangleCount > level.Collision.TriangleCount);   // treads and detail in, blockers out
                counts.Add((n, shots.TriangleCount, listed));
            }
        }
        // AE = vanilla; level 1: 52,677 shot triangles, 52,271 of them on textures DBMT lists (exact case).
        Assert.All(counts.Where(c => c.Level == 1), c => Assert.Equal((52_677, 52_271), (c.Triangles, c.Listed)));
        Assert.Equal(28, counts.Count);
        Assert.Equal(counts.Take(14), counts.Skip(14));
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Level_1_start_hides_quad_927_and_keeps_the_forcefields()
    {
        foreach (var (_, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            using var files = data.OpenLevel(1);
            var env = LevelLoader.ReadEnvironment(files);
            Assert.Equal(987, env.QuadGroups.Count);
            Assert.Equal(2010, env.QuadGroups[927]);   // the start-hall partition (env_show 2010 0 in main)
            Assert.Equal(2011, env.QuadGroups[3511]);  // forcefield1
            Assert.Equal(2012, env.QuadGroups[241]);   // forcefield2

            var level = LevelLoader.Load(data, 1);
            Assert.Equal(new[] { 2010 }, level.StartScript.HiddenGroups);
            var withAll = LevelCollisionBuilder.Build(env.Data);
            var hidden = LevelCollisionBuilder.Build(env.Data, new HashSet<int> { 927 });
            Assert.Equal(withAll.QuadCount - 1, level.Collision.QuadCount);
            Assert.Equal(hidden.Faces, level.Collision.Faces);   // only 927 is out; 3511 and 241 stay in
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
