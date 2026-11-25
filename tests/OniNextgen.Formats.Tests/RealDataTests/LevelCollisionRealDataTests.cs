using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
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
            var level1 = Unsplit(data, 1);
            var level19 = Unsplit(data, 19);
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

    /// <summary>The character mesh without switchable pieces (the milestone 3 mesh the survey counted).</summary>
    private static LevelCollision Unsplit(GameData data, int n)
    {
        using var files = data.OpenLevel(n);
        var env = LevelLoader.ReadEnvironment(files);
        var start = LevelStartScript.Find(data.Folder, env.Name);
        return LevelCollisionBuilder.Build(env.Data,
            env.QuadGroups.Where(kv => start.HiddenGroups.Contains(kv.Value)).Select(kv => kv.Key).ToHashSet());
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
                // The static mesh and the script groups and glass panes (doors stop shots only since milestone 5a).
                var textures = shots.FaceTextures
                    .Concat(shots.Pieces.Where(p => p.Key.Kind != PieceKind.Door).SelectMany(p => p.Value.Textures)).ToArray();
                int unnamed = textures.Count(t => t is null);
                int listed = textures.Count(t => t is not null && impacts.TextureMaterials.ContainsKey(t));
                var materials = textures.Where(t => t is not null).Select(impacts.MaterialOf).Distinct().Count();
                output.WriteLine($"{set} level {n}: {shots.TriangleCount} shot triangles (character mesh {level.Collision.TriangleCount}), " +
                                 $"{unnamed} unnamed, {listed} in DBMT, {materials} materials");
                Assert.Equal(shots.TriangleCount, shots.FaceTextures.Length);
                Assert.Equal(0, unnamed);
                Assert.DoesNotContain(textures, t => t!.StartsWith("TXMP", StringComparison.Ordinal));
                Assert.True(listed >= textures.Length * 0.85, $"{set} level {n}: only {listed} of {textures.Length} in DBMT");
                Assert.True(materials >= 9, $"{set} level {n}: {materials} materials");
                int character = level.Collision.TriangleCount
                    + level.Collision.Pieces.Where(p => p.Key.Kind != PieceKind.Door).Sum(p => p.Value.TriangleCount);
                Assert.True(textures.Length > character);   // treads and detail in, blockers out
                counts.Add((n, textures.Length, listed));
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
            Assert.Equal(withAll.QuadCount - 1, hidden.QuadCount);   // only 927 is out; 3511 and 241 stay in
            Assert.Equal(1, level.Collision.HiddenAtStart);
            // Since milestone 5a the groups are switchable pieces; the piece switch hides 2010 at start (it draws nothing).
            var partition = level.Pieces[new PieceKey(PieceKind.Group, 2010)]!;
            Assert.Equal(new[] { 927 }, partition.Quads);
            Assert.False(partition.Drawn);
            Assert.Equal(2, level.Collision.Pieces[partition.Key].TriangleCount);
            Assert.Equal(new PieceKey(PieceKind.Group, 2011), level.Pieces.Of(3511));
            Assert.Equal(new PieceKey(PieceKind.Group, 2012), level.Pieces.Of(241));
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

    /// <summary>
    /// Level 13 (play-through 4): after the intro hides the bedroom wall (groups 200, 201, 227, 999), Konoko walks west from
    /// her start to Muro. Two invisible, ungrouped, one-sided quads span the room there (3704 at x 934.3 where the wall was,
    /// 3679 at x 847.6 by Muro's wall 1010), both facing west, away from her; no script switches them. They are one-way gates
    /// (R-OneWayWall): she meets them from behind and passes, and cannot go back. Only the one-way faces may cross her way.
    /// </summary>
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Level_13_way_to_Muro_is_barred_only_by_one_way_walls_met_from_behind()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var level = LevelLoader.Load(data, 13);
            int crossings = 0;
            foreach (float z in new[] { 140f, 150f, 160f, 170f })
            foreach (float y in new[] { 100f, 120f })
            {
                var from = OniSpace.ToEngine(new Vector3(1000, y, z));
                var to = OniSpace.ToEngine(new Vector3(840, y, z));
                var blockers = Crossing(level.Collision.Faces, from, to).ToList();
                Assert.True(blockers.Count == 0, $"{set}: two-sided walls across the way at y {y} z {z}: {string.Join(", ", blockers)}");
                foreach (var front in Crossing(level.Collision.OneWayFaces, from, to))
                {
                    crossings++;
                    Assert.True(Vector3.Dot(front, to - from) > 0, $"{set}: a one-way wall faces her at y {y} z {z}");
                }
            }
            Assert.Equal(2 * 8, crossings);   // 3704 and 3679 on each of the eight lines
        }
    }

    /// <summary>
    /// The Oni-front normals of the triangles the segment crosses. Engine triangles are wound reversed
    /// (<see cref="OniSpace.ReverseWinding"/>), so the front is −(b − a) × (c − a).
    /// </summary>
    private static IEnumerable<Vector3> Crossing(Vector3[] faces, Vector3 from, Vector3 to)
    {
        for (int i = 0; i + 2 < faces.Length; i += 3)
        {
            var (a, b, c) = (faces[i], faces[i + 1], faces[i + 2]);
            var n = Vector3.Cross(b - a, c - a);
            float da = Vector3.Dot(n, from - a), db = Vector3.Dot(n, to - a);
            if (da * db > 0 || da == db) continue;
            var p = from + (to - from) * (da / (da - db));
            if (Vector3.Dot(Vector3.Cross(b - a, p - a), n) < 0 || Vector3.Dot(Vector3.Cross(c - b, p - b), n) < 0
                || Vector3.Dot(Vector3.Cross(a - c, p - c), n) < 0) continue;
            yield return -n;
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Sight_collision_builds_for_every_level()
    {
        var counts = new List<(int Level, int Static, int Pieces)>();
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            foreach (int n in data.LevelNumbers)
            {
                var level = LevelLoader.Load(data, n);
                var sight = level.SightCollision;
                int pieces = sight.Pieces.Values.Sum(p => p.TriangleCount);
                output.WriteLine($"{set} level {n}: {sight.TriangleCount} sight triangles + {pieces} in {sight.Pieces.Count} pieces " +
                                 $"(shots {level.ShotCollision.TriangleCount} + {level.ShotCollision.Pieces.Values.Sum(p => p.TriangleCount)})");
                Assert.True(sight.TriangleCount > 0);
                // Every door piece blocks sight as it stops shots; no glass pane does.
                Assert.Equal(level.ShotCollision.Pieces.Keys.Where(k => k.Kind == PieceKind.Door),
                    sight.Pieces.Keys.Where(k => k.Kind == PieceKind.Door));
                Assert.DoesNotContain(sight.Pieces.Keys, k => k.Kind == PieceKind.Glass);
                // No quad of the data carries bit 0x20 (the camera's runtime see-through mark [L]).
                using var files = data.OpenLevel(n);
                Assert.DoesNotContain(LevelLoader.ReadEnvironment(files).Data.Quads, q => ((uint)q.Flags & 0x20) != 0);
                counts.Add((n, sight.TriangleCount, pieces));
            }
        }
        // AE = vanilla. Levels 1 and 2 (measured): the static sight set has the shot set's triangles (50,893 / 34,581)
        // minus the shot-stopping transparent quads, plus the drawn NoCollision quads (black fills, cables) shots pass.
        Assert.Equal(28, counts.Count);
        Assert.Equal(counts.Take(14), counts.Skip(14));
        Assert.Equal((1, 51_150, 3_320), counts[0]);
        Assert.Equal((2, 34_865, 660), counts[1]);
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Level_1_glass_is_not_in_the_sight_set()
    {
        foreach (var (_, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var level = LevelLoader.Load(data, 1);
            Assert.Equal(18, level.Pieces.Glass.Count);   // GLASS_TARGET_BREAK panes
            Assert.All(level.Pieces.Glass, g =>
            {
                Assert.True(level.ShotCollision.Pieces.ContainsKey(g));
                Assert.False(level.SightCollision.Pieces.ContainsKey(g));
            });
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Level_1_force_fields_are_not_in_the_sight_set()
    {
        foreach (var (_, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            using var files = data.OpenLevel(1);
            var quads = LevelLoader.ReadEnvironment(files).Data.Quads;
            // forcefield1 / forcefield2 (collision.md §4.1): invisible barriers, without bit 0x20.
            Assert.Equal(GunkFlags.Invisible | GunkFlags.Vertical | GunkFlags.ProjectionBit0 | GunkFlags.ProjectionBit1, quads[3511].Flags);
            Assert.Equal(GunkFlags.Invisible | GunkFlags.Vertical | GunkFlags.ProjectionBit0, quads[241].Flags);

            var level = LevelLoader.Load(data, 1);
            foreach (int group in new[] { 2011, 2012 })
            {
                var key = new PieceKey(PieceKind.Group, group);
                Assert.True(level.Collision.Pieces.ContainsKey(key));         // they stop her
                Assert.False(level.ShotCollision.Pieces.ContainsKey(key));    // not shots
                Assert.False(level.SightCollision.Pieces.ContainsKey(key));   // nor AI sight [L]
            }
        }
    }
}
