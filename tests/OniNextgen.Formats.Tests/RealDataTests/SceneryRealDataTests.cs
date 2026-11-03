using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using Xunit.Abstractions;

namespace OniNextgen.Formats.Tests.RealDataTests;

/// <summary>Scenery, glass and environment particles of levels 1 and 2 in a level world on a flat floor, both sets (level-objects.md oracles).</summary>
public class SceneryRealDataTests(ITestOutputHelper output)
{
    private static IEnumerable<(string Set, LevelWorld World, LevelData Data)> Worlds(int number, bool scripts = true, bool start = true)
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var armory = Armory.Load(data);
            using var level = LevelDataLoader.Load(data, number, armory);
            var collision = BoxCollisionWorld.Flat(level.Player!.Placement.Position.Y);
            var world = new LevelWorld(level, collision, collision, new LevelWorldOptions { Scripts = scripts });
            if (start) world.Start();
            yield return (set, world, level);
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void The_18_shooting_targets_count_as_broken_only_once_all_are_broken()
    {
        foreach (var (set, world, _) in Worlds(1))
        {
            var targets = Enumerable.Range(3001, 18).SelectMany(g => world.Pieces.Pieces.InGroup(g)).Where(world.Scenery.IsBreakable).ToList();
            Assert.Equal(18, targets.Count);
            Assert.Equal(0, world.Scenery.Broken(3001, 3018));
            foreach (var pane in targets.Take(17)) world.Scenery.Damage(pane, default, default);
            Assert.Equal(17, world.Scenery.Broken(3001, 3018));
            world.Scenery.Damage(targets[^1], default, default);
            Assert.Equal(18, world.Scenery.Broken(3001, 3018));
            Assert.Equal(18 * Scenery.ShardsPerCell, world.Combat.Particles.Particles.Count(p => p.Class.Name == Scenery.GlassShardClass));
            output.WriteLine($"{set}: env_broken(3001, 3018) 0 → 18, {18 * Scenery.ShardsPerCell} shards");
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Level_2s_main_hides_group_555_and_without_scripts_its_panes_stay()
    {
        foreach (var (set, world, _) in Worlds(2))
        {
            var panes = world.Pieces.Pieces.InGroup(555);
            Assert.Equal(12, panes.Count);   // its 12 glass panes (no plain quad: no group piece)
            Assert.All(panes, p => Assert.True(world.Scenery.IsBreakable(p)));
            Assert.All(panes, p => Assert.False(world.Pieces.Visible(p) || world.Pieces.Solid(p), $"{set} {p}"));
            Assert.False(world.Scenery.GroupVisible(555));
        }
        foreach (var (_, world, _) in Worlds(2, scripts: false))
            Assert.All(world.Pieces.Pieces.InGroup(555), p => Assert.True(world.Pieces.Visible(p)));
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Level_1s_forcefields_exist_at_the_start_and_do_stop_ends_their_emission()
    {
        foreach (var (set, world, _) in Worlds(1, start: false))
        {
            foreach (var tag in new[] { "forcefield1", "forcefield2" })
            {
                var field = world.EnvironmentParticles.All.Where(p => p.Tag == tag).ToList();
                Assert.Equal(3, field.Count);
                Assert.All(field, p => Assert.Equal("forcefield_e01", p.Live?.Class.Name));
                world.EnvironmentParticles.Send(tag, "do", "start");
                Assert.All(field, p => Assert.True(p.Live!.Emitters[0].On));
                world.EnvironmentParticles.Send(tag, "do", "stop");
                Assert.All(field, p => Assert.False(p.Live!.Emitters[0].On));
            }
            output.WriteLine($"{set}: forcefields 3 + 3");
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Level_1s_47_parts_not_created_at_the_start_stay_absent_until_created()
    {
        foreach (var (_, world, data) in Worlds(1, start: false))
        {
            var parts = world.EnvironmentParticles.All.Take(data.Objects.Records.Particles.Count).ToList();
            var absent = parts.Where(p => !p.CreatedAtStart).ToList();
            Assert.Equal(47, absent.Count);
            Assert.All(absent, p => Assert.Equal((false, (Particle?)null), (p.Created, p.Live)));
            Assert.Equal(456 - 47, parts.Count(p => p.Created));
            var tag = absent[0].Tag;
            world.EnvironmentParticles.Send(tag, "create", null);
            Assert.All(parts.Where(p => p.Tag == tag), p => Assert.True(p.Created));
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Every_environment_particle_class_of_levels_1_and_2_loads_with_the_listed_warnings()
    {
        var expected = new Dictionary<int, string[]>
        {
            [1] = new[]
            {
                "particle class d_WH_DCTRBLUEMON does not exist: what emits it is inert",
                "particle class d_WH_DCTRFIBGLAS does not exist: what emits it is inert",
                "particle class d_WH_DCTRSIGN1 does not exist: what emits it is inert",
                "particle class env_rat_p02: action AttractGravity is not implemented; skipped",
                "particle class glass_shard: action RotateZ is not implemented; skipped",
            },
            [2] = new[]
            {
                "particle class env_steam3_p01: action MoveDrift is not implemented; skipped",
                "particle class glass_shard: action RotateZ is not implemented; skipped",
            },
        };
        foreach (int number in new[] { 1, 2 })
            foreach (var (set, world, data) in Worlds(number, start: false))
            {
                var library = data.Particles!;
                foreach (var name in EnvironmentParticles.ClassNames(data.Objects))
                    Assert.True(library.Find(name) is not null || expected[number].Any(w => w.Contains(name + " does not exist")), name);
                // Beyond the weapons' own and the characters' melee effects' (R-AnimParticles, R-MeleeImpact).
                var armory = data.Armory.Particles;
                var characters = ParticleLibrary.Load(armory.Records, armory.Roots, armory.Impacts,
                    data.Classes.Values.SelectMany(c => c.Effects.ClassNames(armory.Impacts)));
                Assert.Equal(expected[number], library.Warnings.Except(characters.Warnings));
                output.WriteLine($"{set} level {number}: {library.Classes.Count} classes, {world.EnvironmentParticles.All.Count} environment particles");
            }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Main_creates_level_1s_window_and_level_2s_blenders()
    {
        foreach (var (_, world, _) in Worlds(1))
            Assert.Equal(new[] { 20 }, world.Scenery.Objects.Select(o => o.Object.ScriptId));
        foreach (var (_, world, _) in Worlds(2))
            Assert.Equal(Enumerable.Range(1201, 8), world.Scenery.Objects.Select(o => o.Object.ScriptId).Order());
    }

    /// <summary>R-Shade: every literal <c>env_shade</c> range has drawn pieces to shade, but level 11's.</summary>
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void The_groups_env_shade_names_have_pieces()
    {
        var call = new System.Text.RegularExpressions.Regex(@"^\s*env_shade\s+(\d+)\s+(\d+)", System.Text.RegularExpressions.RegexOptions.Multiline);
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            int calls = 0;
            foreach (int number in data.LevelNumbers)
            {
                var level = LevelLoader.Load(data, number);
                if (OniNextgen.Scripting.ScriptFolder.Find(data.Folder, level.Name) is not { } scripts) continue;
                foreach (var file in Directory.GetFiles(scripts, "*.bsl"))
                foreach (System.Text.RegularExpressions.Match m in call.Matches(File.ReadAllText(file)))
                {
                    int a = int.Parse(m.Groups[1].Value), b = int.Parse(m.Groups[2].Value);
                    var groups = Enumerable.Range(Math.Min(a, b), Math.Abs(a - b) + 1).ToList();
                    var drawn = groups.Select(g => level.Pieces.InGroup(g).Count(k => level.Pieces.All.First(p => p.Key == k).Drawn)).ToList();
                    output.WriteLine($"{set} L{number} {Path.GetFileName(file)}: env_shade {a} {b} → drawn pieces per group {string.Join(" ", drawn)}");
                    // Level 11's save-point branch shades 271–272, groups the level does not have (a copy from neuro): nothing to shade.
                    if (number == 11 && a == 271) Assert.All(drawn, n => Assert.Equal(0, n));
                    else Assert.Contains(drawn, n => n > 0);   // level 18 copies level 8's 321–325 but has only 321–322
                    calls++;
                }
            }
            Assert.True(calls >= 7);
        }
    }
}
