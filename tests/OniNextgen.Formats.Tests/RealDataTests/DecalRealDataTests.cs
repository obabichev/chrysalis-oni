using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using Xunit.Abstractions;

namespace OniNextgen.Formats.Tests.RealDataTests;

/// <summary>The environment decals (particles.md §13, R-Decal) on the real levels, both sets.</summary>
public class DecalRealDataTests(ITestOutputHelper output)
{
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void The_block_lesson_square_is_eight_floor_bands_around_its_trigger_volume()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var armory = Armory.Load(data);
            using var level = LevelDataLoader.Load(data, 1, armory);
            var collision = BoxCollisionWorld.Flat(level.Player!.Placement.Position.Y);
            var world = new LevelWorld(level, collision, collision, new LevelWorldOptions { Scripts = false });
            var surfaces = DecalSurfaces.Build(level.Level.Environment!);

            // Level 1 has 24 bands: three squares of eight.
            var all = world.EnvironmentParticles.All.Where(p => p.ClassName == "d_WH_DCTRBND").ToList();
            Assert.Equal(24, all.Count);
            var flag = level.Objects.Flags[7041].Position;   // where dum_train_block stands (patrol_56)
            var bands = all.Where(p => Vector3.Distance(p.Transform.Translation, flag) < 40).ToList();
            Assert.Equal(8, bands.Count);
            var min = new Vector2(float.MaxValue);
            var max = new Vector2(float.MinValue);
            foreach (var band in bands)
            {
                // Alive from the start, a Decal, 13 × 2.5 half size: a 26 × 5 rectangle on the floor at y = −298.
                Assert.True(band.Live is { Alive: true } live && live.Class.Display == ParticleDisplayType.Decal);
                Assert.Equal(new Vector2(13, 2.5f), band.DecalScale);
                var mesh = DecalProjector.Project(surfaces, band.Transform, band.DecalScale, 60);
                Assert.NotEmpty(mesh.Indices);
                foreach (var engine in mesh.Positions)
                {
                    var p = engine / OniSpace.Scale;
                    Assert.Equal(-298 + DecalProjector.Lift, p.Y, 2);
                    min = Vector2.Min(min, new Vector2(p.X, p.Z));
                    max = Vector2.Max(max, new Vector2(p.X, p.Z));
                }
            }
            // trigger_volume_46 (train_block2 on entry, block_path on exit): corner (−651.6, −633.4), 46 × 46. The bands
            // frame it, half a band (2.5) outside to 2.5 inside each edge.
            var volume = level.Objects.Records.TriggerVolumes.Single(v => v.Name == "trigger_volume_46");
            var lo = new Vector2(volume.Corner.X, volume.Corner.Z);
            var hi = lo + new Vector2(volume.Size.X, volume.Size.Z);
            Assert.InRange(lo.X - min.X, 0, 5);
            Assert.InRange(lo.Y - min.Y, 0, 5);
            Assert.InRange(max.X - hi.X, 0, 5);
            Assert.InRange(max.Y - hi.Y, 0, 5);
            output.WriteLine($"{set}: bands span ({min.X:F1}, {min.Y:F1})..({max.X:F1}, {max.Y:F1}); volume ({lo.X:F1}, {lo.Y:F1})..({hi.X:F1}, {hi.Y:F1})");
        }
    }

    /// <summary>
    /// Every decal placement (PART, ENVP, OBOA) of every level: 560 per set, all but 26 find a surface facing their +Y
    /// within reach; those 26 (L2 8 light switches, L6 1, L10 4, L19 13) face +Y into their wall and draw nothing.
    /// </summary>
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Every_decal_placement_but_26_lies_on_a_surface()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var classes = ParticleCatalog.Load(data.Globals);
            int total = 0;
            var empty = new Dictionary<int, int>();
            foreach (int n in data.LevelNumbers)
            {
                using var files = data.OpenLevel(n);
                var env = LevelLoader.ReadEnvironment(files);
                var objects = LevelObjectsLoader.Load(files);
                var surfaces = DecalSurfaces.Build(env.Data);
                var placements = objects.Records.Particles.Select(p => (p.ClassName, LevelObjects.Transform(p.Position, p.Rotation), p.DecalScale))
                    .Concat(objects.EnvParticles.Select(e => (e.ClassName, e.Transform, e.DecalScale)))
                    .Concat(objects.Scenery.SelectMany(o => o.Particles).Select(e => (e.ClassName, e.Transform, e.DecalScale)));
                foreach (var (name, transform, scale) in placements)
                {
                    if (!classes.TryGetValue(name, out var c) || c.DisplayType != ParticleDisplayType.Decal) continue;
                    total++;
                    // The placed decals' Scale is 1 but d__PHASEBURN2's (2..3): its mean here.
                    float size = c.Scale.Kind == ParticleValueKind.FloatRandom ? (c.Scale.A + c.Scale.B) / 2 : c.Scale.A;
                    var mesh = DecalProjector.Project(surfaces, transform, scale * size, c.DecalWrapAngle.A);
                    if (mesh.TriangleCount == 0) empty[n] = empty.GetValueOrDefault(n) + 1;
                }
            }
            output.WriteLine($"{set}: {total} decals, no surface: {string.Join(", ", empty.Select(e => $"L{e.Key} {e.Value}"))}");
            Assert.Equal(560, total);
            Assert.Equal(new Dictionary<int, int> { [2] = 8, [6] = 1, [10] = 4, [19] = 13 }, empty);
        }
    }
}
