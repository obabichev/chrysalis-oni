using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using Xunit.Abstractions;

namespace OniNextgen.Formats.Tests.RealDataTests;

/// <summary>
/// The Mad Bomber on the real data, both sets (level-objects.md §6 R-ChargeGlass, scripted-characters.md §10.1 R-DeathParticle):
/// the charges level 3's ending and the other cutscenes explode break the glass they sit on; a dead bomber counts down three
/// seconds, blows up (the class's death particle) and its body goes.
/// </summary>
public class BomberRealDataTests(ITestOutputHelper output)
{
    private static IEnumerable<(string Set, LevelWorld World, LevelData Data)> Worlds(int number)
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            using var level = LevelDataLoader.Load(data, number, Armory.Load(data));
            var collision = BoxCollisionWorld.Flat(level.Player!.Placement.Position.Y);
            var world = new LevelWorld(level, collision, collision, new LevelWorldOptions { Scripts = true });
            world.Start();
            yield return (set, world, level);
        }
    }

    private static int BrokenPanes(LevelWorld world) =>
        world.Pieces.Pieces.Glass.Count(k => (world.Pieces.Reasons(k) & PieceHide.Broken) != 0);

    private static int Live(LevelWorld world, string name) =>
        world.Combat.Particles.Particles.Count(p => p.Alive && p.Class.Name == name);

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Only_the_mad_bomber_has_a_death_particle_and_a_delete_delay()
    {
        foreach (var (set, _, data) in Worlds(3))
        {
            Assert.Equal("mad_e01", data.Setups["mad_bomber"].Death.Particle);
            Assert.Equal(190, data.Setups["mad_bomber"].Death.DeleteDelay);
            foreach (var (name, setup) in data.Setups.Where(s => s.Key != "mad_bomber"))
                Assert.Equal(("", 0), (setup.Death.Particle, setup.Death.DeleteDelay));
            foreach (var sound in new[] { "mb_countdown", "sbg_explo", "madbomber_death" })
                Assert.NotNull(data.Sounds.Impulse(sound));
            foreach (var cls in new[] { "mad_e01", "mad_e02", "mad_e03", "mad_x01", "mad_p01", "mad_p02", "mad_p03" })
                Assert.NotNull(data.Particles!.Find(cls));
            output.WriteLine($"{set}: mad_bomber mad_e01, 190");
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void A_cutscene_charge_breaks_the_glass_it_sits_on()
    {
        foreach (var (number, tag) in new[]
        {
            (3, "BomberCharge01"),   // the tower window (group 777, which the cutscene has just shown)
            (3, "BomberCharge02"),   // the atrium roof
            (8, "LobbyWall"),        // the lobby's curtain wall
            (11, "WindowCharge"),    // the ninja's window
            (2, "OutroCharge"),      // a GlassCharge class: this one always worked
        })
        foreach (var (set, world, _) in Worlds(number))
        {
            world.Scripts.Execute("env_show 777 1");
            world.Scripts.Execute("env_show 778 0");
            world.Scripts.Execute("env_show 555 1");
            int before = BrokenPanes(world);
            Assert.True(world.Scripts.Execute($"particle {tag} do explode").Ok);
            int broken = BrokenPanes(world) - before;
            output.WriteLine($"{set} L{number} {tag}: {broken} panes");
            Assert.True(broken >= 1, $"{set} L{number} {tag} broke {broken}");
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Level_3s_tower_window_is_the_pane_the_first_charge_breaks()
    {
        foreach (var (_, world, _) in Worlds(3))
        {
            world.Scripts.Execute("env_show 777 1");
            world.Scripts.Execute("env_show 778 0");
            var pane = Assert.Single(world.Pieces.Pieces.InGroup(777), world.Scenery.IsBreakable);
            Assert.True(world.Scenery.Intact(pane));
            world.Scripts.Execute("particle BomberCharge01 do explode");
            Assert.False(world.Scenery.Intact(pane));
            Assert.False(world.Pieces.Visible(pane));
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void In_the_ending_the_tower_window_shatters_just_before_he_flies_through_it_and_he_crosses_no_intact_pane()
    {
        // The level's own `bomber` function, tick by tick. Tower_MB_1's chest (origin + 9) against every pane of the level.
        foreach (var (set, world, _) in Worlds(3))
        {
            for (int i = 0; i < 10; i++) world.Step();
            Assert.True(world.Scripts.Execute("ai2_spawn Tower_MB_1").Ok);
            Assert.True(world.Scripts.Execute("ai2_spawn BombComguy").Ok);
            Assert.True(world.Scripts.Execute("fork bomber").Ok);
            var bomber = world.Characters.All.Single(c => c.Name == "Tower_MB_1").Fighter;
            var tower = Assert.Single(world.Pieces.Pieces.InGroup(777), world.Scenery.IsBreakable);
            float towerZ = world.Scenery.PaneCenter(tower)!.Value.Z;
            int broke = -1, crossed = -1, shards = 0;
            float before = bomber.Position.Z;
            for (int t = 0; t < 4000 && crossed < 0; t++)
            {
                world.Step();
                if (broke < 0 && !world.Scenery.Intact(tower) && world.Scenery.IsBroken(tower))
                {
                    broke = world.Tick;
                    shards = Live(world, "glass_shard");
                    Assert.False(world.Pieces.Visible(world.Pieces.Pieces.InGroup(778).Single()));   // the solid window is gone with it
                }
                float now = bomber.Position.Z;
                if (MathF.Abs(now - before) < 30 && before < towerZ && now >= towerZ) crossed = world.Tick;
                before = now;
            }
            output.WriteLine($"{set}: the pane broke on {broke} with {shards} shards; he crossed on {crossed}");
            Assert.True(broke > 0 && crossed > 0, $"{set}: broke {broke}, crossed {crossed}");
            Assert.InRange(crossed - broke, 1, 15);
            Assert.True(shards >= 30, $"{set}: {shards} shards");
            Assert.Equal(0, world.Log.Errors);
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void A_dead_bomber_counts_three_seconds_blows_up_and_its_body_goes()
    {
        foreach (var (set, world, _) in Worlds(3))
        {
            for (int i = 0; i < 60; i++) world.Step();   // the level's own placed mad_x01 (day264) lives 0.25 s and fades 0.5 s at the start
            Assert.Equal(0, Live(world, "mad_x01"));
            Assert.True(world.Scripts.Execute("ai2_spawn Vat_MB_1").Ok);
            var bomber = world.Characters.All.Single(c => c.Name == "Vat_MB_1").Fighter;
            world.Scripts.Execute("ai2_spawn backdoor_striker_3");
            var near = world.Characters.All.Single(c => c.Name == "backdoor_striker_3").Fighter;
            near.Controller.Teleport(bomber.Position + new Vector3(30, 0, 0));
            near.Brain = IdleBrain.Instance;
            bomber.Brain = IdleBrain.Instance;
            int health = near.Health;
            Assert.True(world.Scripts.Execute("chr_set_health Vat_MB_1 0").Ok);
            int died = world.Tick;
            world.Step();
            Assert.Equal(1, Live(world, "mad_e01"));
            int blew = -1, gone = -1;
            for (int i = 0; i < 300 && gone < 0; i++)
            {
                world.Step();
                if (blew < 0 && Live(world, "mad_x01") > 0) blew = world.Tick - died;
                if (!world.Combat.Fighters.Contains(bomber)) gone = world.Tick - died;
            }
            output.WriteLine($"{set}: blew up after {blew} ticks, body gone after {gone}, neighbour {health} -> {near.Health}");
            Assert.InRange(blew, 175, 190);
            Assert.InRange(gone, 188, 195);
            Assert.True(near.Health <= health - 100 || !near.Alive, $"neighbour {health} -> {near.Health}");
            Assert.Null(world.Characters.Of(bomber));
            Assert.Equal(0, world.Log.Errors);
        }
    }
}
