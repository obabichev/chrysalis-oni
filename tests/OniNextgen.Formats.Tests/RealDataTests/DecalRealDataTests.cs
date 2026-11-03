using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using OniNextgen.Simulation.Presentation;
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

    /// <summary>Every action in the data runs now (particles.md §9): nothing is left to skip, in either set.</summary>
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void No_class_of_either_set_uses_an_action_the_engine_does_not_run()
    {
        foreach (var (_, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var armory = Armory.Load(data);
            var unknown = armory.Particles.Records.Values.SelectMany(r => r.Actions).Select(a => a.Type)
                .Where(t => !ParticleLibrary.Implemented.Contains(t)).Distinct().ToList();
            Assert.Empty(unknown);
        }
    }

    /// <summary>The inputs and outputs the new actions read arrive as the data's XML names them (particles.md §3.1).</summary>
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void The_new_actions_read_the_datas_parameters()
    {
        foreach (var (_, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var records = Armory.Load(data).Particles.Records;
            var spiral = records["env_snow_p01"].Actions.Single(a => a.Type == ParticleActionType.SpiralTangent);
            Assert.Empty(spiral.Outputs);
            Assert.Equal(new[] { "theta", "radius", "rotate" }, spiral.Inputs.Where(v => !v.IsNone).Select(v => v.Name));
            var kill = records["env_snow_p01"].Actions.Single(a => a.Type == ParticleActionType.KillBeyondPoint);
            Assert.Equal((3f, 45f), (kill.Inputs[0].A, kill.Inputs[1].A));
            var drift = records["env_steam3_p01"].Actions.Single(a => a.Type == ParticleActionType.MoveDrift);
            Assert.Empty(drift.Outputs);
            Assert.Equal(new[] { 0.6f, 12f, 0.9f, 0f, 10f, 0f, 1f }, drift.Inputs.Take(7).Select(v => v.A));
            var attract = records["env_rat_p02"].Actions.Single(a => a.Type == ParticleActionType.AttractGravity);
            Assert.Equal(new[] { -0.5f, -1f, 1f }, attract.Inputs.Take(3).Select(v => v.A));
            var rotate = records["glass_shard"].Actions.Single(a => a.Type == ParticleActionType.RotateZ);
            Assert.Equal("rotate_z", rotate.Inputs[1].Name);
        }
    }

    /// <summary>
    /// The budget: the cap's worth of impact decals (a mix as heavy as the data allows, scorches included) on level 19's
    /// surfaces. Projection and the mesh rebuild stay small enough for a frame (best of 3; machines under load are slow).
    /// </summary>
    [RealDataFact(RealData.AeVar)]
    public void A_full_cap_of_decals_costs_little_of_a_frame()
    {
        var (_, folder) = RealData.DataSets().First();
        using var data = GameData.Open(folder);
        var armory = Armory.Load(data);
        using var level = LevelDataLoader.Load(data, 19, armory);
        var collision = BoxCollisionWorld.Flat(level.Player!.Placement.Position.Y);
        var world = new LevelWorld(level, collision, collision, new LevelWorldOptions { Scripts = false });
        var surfaces = DecalSurfaces.Build(level.Level.Environment!);
        var particles = world.Combat.Particles;
        var env = level.Level.Environment!;
        var classes = new[] { "d__BULLETHOLE", "d__PHASEBURN", "d__BULLETHOLE", "d__PHASEBURN2" }.Select(n => particles.Library.Find(n)!).ToArray();
        var model = new ImpactDecals(particles, surfaces);
        int placed = 0, cap = world.Combat.Settings.MaxImpactDecals;
        for (int q = 0; q < env.Quads.Length && placed < cap; q += Math.Max(1, env.Quads.Length / (cap * 2)))
        {
            var normal = surfaces.Normals[q];
            if (normal == Vector3.Zero) continue;
            particles.CreateImpactDecal(classes[placed++ % classes.Length], env.Points[env.Quads[q].P0],
                ParticleMath.Frame(normal, Vector3.UnitY), null, null);
        }
        Assert.Equal(cap, placed);

        var clock = System.Diagnostics.Stopwatch.StartNew();
        var frames = new List<double>();
        while (model.Shown < particles.ImpactDecals.Count(d => d.Alive) && frames.Count < cap)
        {
            int before = model.Shown;
            clock.Restart();
            model.Sync();
            frames.Add(clock.Elapsed.TotalMilliseconds);
            if (model.Shown == before && frames.Count > cap / ImpactDecals.MaxProjectionsPerSync + 1) break;   // the rest found no surface
        }
        // Every group rebuilt (the worst a fade can do), best of 3; then a frame where nothing changed.
        double rebuild = double.MaxValue, idle = double.MaxValue;
        for (int i = 0; i < 3; i++)
        {
            foreach (var d in particles.ImpactDecals)
            {
                d.Fading = true;
                d.FadeTicks = 1000;
                d.LifeLeft = 900 - i * 100;
            }
            clock.Restart();
            model.Sync();
            rebuild = Math.Min(rebuild, clock.Elapsed.TotalMilliseconds);
            clock.Restart();
            model.Sync();
            idle = Math.Min(idle, clock.Elapsed.TotalMilliseconds);
        }
        frames.Sort();
        output.WriteLine($"{model.Shown} decals, {model.Triangles} triangles; projection frame median {frames[frames.Count / 2]:0.00} ms, worst {frames[^1]:0.00} ms; " +
                         $"full rebuild {rebuild:0.00} ms, idle {idle:0.000} ms");
        Assert.True(model.Shown > cap / 2, $"{model.Shown} decals found a surface");
        Assert.True(frames[frames.Count / 2] < 4, $"projection frame median {frames[frames.Count / 2]} ms");
        Assert.True(idle < 1, $"idle {idle} ms");
        Assert.True(rebuild < 8, $"rebuild {rebuild} ms");
    }
}
