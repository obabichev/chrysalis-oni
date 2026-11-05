using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Scripting;
using OniNextgen.Simulation;
using Xunit.Abstractions;

namespace OniNextgen.Formats.Tests.RealDataTests;

/// <summary>
/// Nobody a player fights may be left unbeatable (scripted-characters.md §10.4, R-NoEndlessFight), on the real levels: the
/// placed Unkillable characters, what ends each, and the Switzerland bomber of level 4.
/// </summary>
public class UnkillableRealDataTests(ITestOutputHelper output)
{
    /// <summary>A level on a flat floor, from its last save point so its intro holds neither her nor the AIs; she cannot run out of health.</summary>
    private static (LevelWorld World, Fighter Her) World(LevelData level)
    {
        var floor = BoxCollisionWorld.Flat(0);
        int last = ScriptGraph.Of(level.Scripts!.Files).LastSavePoint;
        var world = new LevelWorld(level, floor, floor, new LevelWorldOptions { AutoDismissModals = true, SavePoint = last });
        world.Start();
        for (int i = 0; i < 600 && !world.InputLock.InputEnabled || world.Cutscene.InCutscene && i < 600; i++) world.Step();
        var her = world.Player!;
        her.SetHealth(50000);
        her.Controller.Teleport(Vector3.Zero);
        return (world, her);
    }

    private static Fighter Spawn(LevelWorld world, string name, float distance = 12)
    {
        Assert.True(world.Scripts.Execute($"ai2_spawn {name} force").Ok, name);
        var f = world.Characters.Find(BslValue.Of(name))!.Fighter;
        f.Controller.Teleport(new Vector3(0, 0, distance));
        f.Controller.SetFacing(MathF.PI);
        return f;
    }

    /// <summary>Her real punches, with the player's brain, until he goes down; she keeps within reach (standing in for walking). Returns the blows that landed and the die events.</summary>
    private static (int Landed, int Died, int Fired) Punch(LevelWorld world, Fighter her, Fighter him, int ticks)
    {
        int landed = 0, died = 0, fired = 0;
        for (int t = 0; t < ticks && him.Alive; t++)
        {
            var to = him.Position - her.Position;
            if (new Vector2(to.X, to.Z).Length() > 14) her.Controller.Teleport(him.Position - Vector3.Normalize(new Vector3(to.X, 0, to.Z)) * 12);
            her.Controller.SetFacing(MathF.Atan2(to.X, to.Z));
            world.PlayerBrain.Input = new PlayerInput(0, 0, 0, Punch: t % 30 == 0);
            world.Step();
            landed += world.Combat.Hits.Count(h => h.Attacker == her && h.Victim == him);
            fired += world.Combat.Shots.Count(s => s.Owner == him && s.Victim == her) + world.Combat.Hits.Count(h => h.Attacker == him && h.Victim == her);
            died += world.Combat.CharacterEvents.Count(e => e.Fighter == him && e.Kind == CharacterEventKind.Died);
        }
        return (landed, died, fired);
    }

    private static void ShootDown(Fighter her, Fighter him, int limit = 3000)
    {
        for (int i = 0; i < limit && him.Alive && !(him.Unkillable && him.Health <= 1); i++)
            him.TakeShot(new ShotDamage(her, "test", 50, 0, 0, ParticleDamageType.Normal, Vector3.UnitZ, true));
    }

    /// <summary>The rule's whole reach: who of the placed Unkillable stops being so, per set.</summary>
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void The_rule_frees_only_the_hostile_ones_nothing_ends()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var armory = Armory.Load(data);
            var freed = new List<string>();
            int flagged = 0;
            foreach (int number in data.LevelNumbers)
            {
                using var level = LevelDataLoader.Load(data, number, armory);
                foreach (var p in level.Placements.Where(p => p.Unkillable))
                {
                    flagged++;
                    var (world, _) = World(level);
                    if (world.Characters.Find(BslValue.Of(p.Name)) is not { Fighter.Alive: true }) Spawn(world, p.Name, 60);
                    if (!world.Characters.Find(BslValue.Of(p.Name))!.Fighter.Unkillable) freed.Add($"{number}:{p.Name}");
                }
            }
            output.WriteLine($"{set}: {flagged} flagged, freed: {string.Join(" ", freed)}");
            // AE's mod also keeps the placement NinjaZip, which none of its scripts spawns.
            Assert.Equal(set == "ae" ? new[] { "10:D2_f25", "12:B_SuperNinja", "12:D_SuperNinja", "12:E_SuperNinja", "12:NinjaZip" } : new[] { "10:D2_f25" }, freed.Order(StringComparer.Ordinal));
        }
    }

    /// <summary>Level 10's TCTF swat: a real fight (he shoots her, her blows land), and he goes down once, with no script naming him later.</summary>
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Level_10s_swat_is_fought_and_goes_down()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            using var level = LevelDataLoader.Load(data, 10, Armory.Load(data));
            Assert.True(level.Placements.Single(p => p.Name == "D2_f25").Unkillable);
            var (world, her) = World(level);
            var swat = Spawn(world, "D2_f25", 60);
            int errors = world.Log.Errors;
            int firedFirst = 0;
            for (int t = 0; t < 900 && firedFirst == 0; t++)
            {
                world.Step();
                firedFirst += world.Combat.Shots.Count(s => s.Owner == swat) + world.Combat.Hits.Count(h => h.Attacker == swat);
            }
            Assert.True(firedFirst > 0, "he never fought her");
            var (landed, died, fired) = Punch(world, her, swat, 18000);
            output.WriteLine($"{set}: he hit {firedFirst}+{fired}, her blows {landed}, died {died}, health {swat.Health}");
            Assert.True(landed > 0, "no blow of hers landed");
            Assert.False(swat.Alive);
            Assert.Equal(1, died);
            for (int t = 0; t < 300; t++) world.Step();
            Assert.Equal(errors, world.Log.Errors);
        }
    }

    /// <summary>AE's level 12 mod fights the fake Mukades (ai2_attack, guns) with no way to end them, and its ending is the real one's alone.</summary>
    [RealDataFact(RealData.AeVar)]
    public void The_fake_mukades_of_aes_level_12_go_down_and_the_real_one_is_still_defeated()
    {
        using var data = GameData.Open(Environment.GetEnvironmentVariable(RealData.AeVar)!);
        using var level = LevelDataLoader.Load(data, 12, Armory.Load(data));
        var (world, her) = World(level);
        foreach (var name in new[] { "E_SuperNinja", "D_SuperNinja", "B_SuperNinja" })
        {
            var fake = Spawn(world, name, 30);
            world.Scripts.Execute($"chr_boss_shield {name}");
            ShootDown(her, fake);
            Assert.False(fake.Alive, name);
        }
        var real = Spawn(world, "OutroNinja", 30);
        ShootDown(her, real);
        Assert.Equal((true, 1, true), (real.Alive, real.Health, real.DefeatedFired));
    }

    /// <summary>Level 4's bomber (team Switzerland): her fists land, he goes down and blows up, and the volume's bait still runs without an error. The other bomber, for comparison.</summary>
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Level_4s_bombers_go_down_to_her_fists()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            foreach (var name in new[] { "mad_bomber_1", "mad_bomber_2" })
            {
                using var data = GameData.Open(folder);
                using var level = LevelDataLoader.Load(data, 4, Armory.Load(data));
                var (world, her) = World(level);
                var bomber = Spawn(world, name);
                int errors = world.Log.Errors;
                var (landed, died, _) = Punch(world, her, bomber, 3600);
                output.WriteLine($"{set} {name}: team {bomber.Team}, blows {landed}, died {died}, health {bomber.Health}, her {her.Health}");
                Assert.True(landed > 0, "no blow landed");
                Assert.Equal((false, 1), (bomber.Alive, died));
                int before = her.Health;
                for (int t = 0; t < 400; t++) world.Step();
                Assert.Null(world.Characters.Find(BslValue.Of(name)));   // the countdown's blast and the body's delete
                Assert.True(her.Health < before, "the blast hit her");
                if (name == "mad_bomber_1")
                {
                    Assert.True(world.Scripts.HasFunction("mad_bomber_bait"));
                    world.RunEvent("mad_bomber_bait", her, "test");   // the volume that sends him off comes later
                }
                for (int t = 0; t < 60; t++) world.Step();
                output.WriteLine($"{set} {name}: script errors {world.Log.Errors - errors}");
                Assert.Equal(errors, world.Log.Errors);
            }
        }
    }

    /// <summary>The friends of the story stay protected: lethal damage leaves 1 health, they live, and the scripts' commands on them still work.</summary>
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void The_protected_stay_protected()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var armory = Armory.Load(data);
            foreach (var (number, name, deleted) in new[]
            {
                (1, "Bay6_Neutral_2", false), (8, "a_v3", false), (13, "shinatama_3", true), (11, "WindowNinjaRun", true),
            })
            {
                using var level = LevelDataLoader.Load(data, number, armory);
                var (world, her) = World(level);
                var ally = Spawn(world, name, 30);
                ShootDown(her, ally);
                for (int t = 0; t < 60; t++) world.Step();
                output.WriteLine($"{set} {name}: health {ally.Health}, unkillable {ally.Unkillable}");
                Assert.Equal((true, 1, true), (ally.Alive, ally.Health, ally.Unkillable));
                if (deleted)
                {
                    Assert.True(world.Scripts.Execute($"chr_delete {name}").Ok);
                    Assert.Null(world.Characters.Find(BslValue.Of(name)));
                }
            }
        }
    }

    /// <summary>Vanilla level 12's scripted super ninjas keep the flag: hurt to 1 health, the delete that ends each scene still finds them.</summary>
    [RealDataFact(RealData.VanillaVar)]
    public void Vanilla_level_12s_scene_ninjas_stay_protected_for_their_delete()
    {
        using var data = GameData.Open(Environment.GetEnvironmentVariable(RealData.VanillaVar)!);
        using var level = LevelDataLoader.Load(data, 12, Armory.Load(data));
        foreach (var name in new[] { "B_SuperNinja", "D_SuperNinja", "E_SuperNinja", "NinjaZip" })
        {
            var (world, her) = World(level);
            var ninja = Spawn(world, name, 30);
            ShootDown(her, ninja);
            Assert.Equal((true, 1), (ninja.Alive, ninja.Health));
            Assert.True(world.Scripts.Execute($"chr_delete {name}").Ok);
            Assert.Null(world.Characters.Find(BslValue.Of(name)));
        }
    }

    /// <summary>Shinatama on level 10 (Switzerland, unarmed): from a later save point no script makes her invincible, and her blows still pass through.</summary>
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void An_unarmed_switzerland_story_character_takes_no_blow()
    {
        foreach (var (_, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            using var level = LevelDataLoader.Load(data, 10, Armory.Load(data));
            var (world, her) = World(level);
            var shin = world.Characters.Find(BslValue.Of("ShinShin"))?.Fighter ?? Spawn(world, "ShinShin");
            shin.Controller.Teleport(new Vector3(0, 0, 12));
            world.Scripts.Execute("chr_invincible ShinShin 0");
            int health = shin.Health;
            var (landed, _, _) = Punch(world, her, shin, 600);
            Assert.Equal((0, health, true), (landed, shin.Health, shin.Alive));
        }
    }

    /// <summary>Those whose defeated function ends the fight: it runs, once, and he is removed by it (the door of level 13's first room opens).</summary>
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void A_defeated_function_ends_the_fight()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var armory = Armory.Load(data);
            foreach (var (number, name) in new[] { (13, "griffin"), (13, "IntroMuro"), (3, "Tower_MB_1"), (3, "Barabus") })
            {
                using var level = LevelDataLoader.Load(data, number, armory);
                var (world, her) = World(level);
                var boss = Spawn(world, name, 60);
                int errors = world.Log.Errors;
                ShootDown(her, boss);
                Assert.Equal((true, 1, true), (boss.Alive, boss.Health, boss.DefeatedFired));
                int t = 0;
                for (; t < 6000 && world.Characters.Find(BslValue.Of(name)) is not null; t++) world.Step();
                output.WriteLine($"{set} {name}: gone after {t} ticks, script errors {world.Log.Errors - errors}");
                Assert.Null(world.Characters.Find(BslValue.Of(name)));
                Assert.Equal(errors, world.Log.Errors);
            }
        }
    }
}
