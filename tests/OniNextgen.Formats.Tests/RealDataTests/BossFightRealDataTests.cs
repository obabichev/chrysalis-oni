using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Scripting;
using OniNextgen.Simulation;
using Xunit.Abstractions;

namespace OniNextgen.Formats.Tests.RealDataTests;

/// <summary>
/// The boss fights (ai.md §4.6, hud.md §8 R-BossShield): each boss of the story levels with its real class, profile and
/// particles on a flat floor, Konoko made to last and standing where the band under test is.
/// </summary>
public class BossFightRealDataTests(ITestOutputHelper output)
{
    private const int Lasting = 100_000;

    private static (LevelWorld World, Fighter Her, Fighter Boss, ScriptedBrain Brain) Fight(LevelData level, string name, float distance, bool shield = true)
    {
        var floor = BoxCollisionWorld.Flat(0);
        var world = new LevelWorld(level, floor, floor, new LevelWorldOptions { AutoDismissModals = true });
        world.Start();
        var her = world.Player!;
        her.SetHealth(Lasting);
        Assert.True(world.Scripts.Execute($"ai2_spawn {name}").Ok);
        var c = world.Characters.Find(BslValue.Of(name))!;
        her.Controller.Teleport(Vector3.Zero);
        c.Fighter.Controller.Teleport(new Vector3(0, 0, distance));
        c.Fighter.Controller.SetFacing(MathF.PI);
        if (shield) world.Scripts.Execute($"chr_boss_shield {name}");
        world.Scripts.Execute($"ai2_attack {name} 0");
        return (world, her, c.Fighter, (ScriptedBrain)c.Brain!);
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Barabas_uses_his_cannon_by_range()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            using var level = LevelDataLoader.Load(data, 8, Armory.Load(data), new LevelDataOptions(Scripts: false));
            var (world, her, boss, brain) = Fight(level, "barabus", 110);
            her.Unstoppable = true;
            var seen = new HashSet<string>();
            int hurt = 0;
            for (int t = 0; t < 1800; t++)
            {
                world.Step();
                foreach (var s in world.Combat.Shots.Where(s => s.Victim == her)) { seen.Add(s.ParticleClass); hurt += s.Damage; }
            }
            output.WriteLine($"{set} 110 units: mode {brain.FightMode}, pulls {brain.Gun.Pulls}, shells {brain.Gun.SecondaryPulls}, hits [{string.Join(", ", seen)}], damage {hurt}, '{brain.Activity}', at {Vector2.Distance(boss.Ground, her.Ground):F0}");
            Assert.Equal(CombatMode.Shoot, brain.FightMode);
            Assert.InRange(brain.Gun.SecondaryPulls, 1, brain.Gun.Pulls - 1);
            Assert.True(hurt > 0);

            (world, her, boss, brain) = Fight(level, "barabus", 300);
            float was = Vector2.Distance(boss.Ground, her.Ground);
            for (int t = 0; t < 300; t++) world.Step();
            output.WriteLine($"{set} 300 units: mode {brain.FightMode}, pulls {brain.Gun.Pulls}, shells {brain.Gun.SecondaryPulls}, from {was:F0} to {Vector2.Distance(boss.Ground, her.Ground):F0}, '{brain.Activity}'");
            Assert.Equal(CombatMode.BossAdvance, brain.FightMode);
            Assert.Equal(brain.Gun.Pulls, brain.Gun.SecondaryPulls);
            Assert.True(brain.Gun.Pulls > 0);
            Assert.True(Vector2.Distance(boss.Ground, her.Ground) < was - 20);

            (world, her, boss, brain) = Fight(level, "barabus", 20);
            her.Unstoppable = true;
            bool melee = false, stomp = false;
            int stomps = 0, wave = 0;
            for (int t = 0; t < 3600; t++)
            {
                world.Step();
                melee |= brain.HandToHand;
                bool now = boss.Controller.Animation.Name.Contains("kick_heavy", StringComparison.Ordinal);
                if (now && !stomp) stomps++;
                stomp = now;
                wave += world.Combat.Shots.Count(s => s.Owner == boss && s.ParticleClass.StartsWith("barwave", StringComparison.Ordinal));
            }
            output.WriteLine($"{set} 20 units: melee {melee}, stomps {stomps}, wave hits {wave}, her health {her.Health}");
            Assert.True(melee);
            Assert.True(stomps > 0, "Sonic Stomp never played");
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Level_8s_volumes_call_his_jet_functions()
    {
        // ai.md §4.6: the only callers of the four functions (and so of ai2_barabbas_retrievegun) are trigger volumes.
        string[] jets = { "BarabasNorth", "BarabasSouth", "BarabasEast", "BarabasWest" };
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            using var level = LevelDataLoader.Load(data, 8, Armory.Load(data));
            var functions = level.Scripts!.Files.SelectMany(f => f.Functions).ToList();
            var calls = functions.SelectMany(f => TriggerVolumeRealDataTests.Calls(f.Body)).Select(c => c.Name).ToHashSet(StringComparer.Ordinal);
            Assert.DoesNotContain(calls, jets.Contains);
            var volumes = level.Objects.Records.TriggerVolumes.Where(v => jets.Contains(v.Entry) || jets.Contains(v.Inside) || jets.Contains(v.Exit)).ToList();
            foreach (var v in volumes)
                output.WriteLine($"{set} {v.Name} id {v.VolumeId} parent {v.ParentId} corner {v.Corner} rot {v.Rotation} size {v.Size} entry {v.Entry} inside {v.Inside} exit {v.Exit} team {v.TeamMask:X} flags {v.Flags}");
            Assert.All(jets, j => Assert.Contains(volumes, v => v.Entry == j));
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Barabas_gets_his_dropped_cannon_back_by_script()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            using var level = LevelDataLoader.Load(data, 8, Armory.Load(data), new LevelDataOptions(Scripts: false));
            var (world, _, boss, _) = Fight(level, "barabus", 110);
            world.Step();
            var cannon = boss.Weapon!;
            boss.Drop();
            Assert.Null(boss.Weapon);
            Assert.True(world.Scripts.Execute("ai2_barabbas_retrievegun barabus").Ok);
            Assert.Same(cannon, boss.Weapon);
            Assert.DoesNotContain(world.Combat.Items, i => !i.Gone && i.Weapon == cannon);
            output.WriteLine($"{set}: he has {boss.Weapon!.Class.Name}");
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Mutant_Muro_throws_his_thunderbolt_at_long_range_and_opens_his_shield_in_melee()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            using var level = LevelDataLoader.Load(data, 19, Armory.Load(data), new LevelDataOptions(Scripts: false));
            var (world, her, boss, brain) = Fight(level, "MutantMuro", 200);
            int bolts = 0, damage = 0, first = -1;
            float nearest = 200;
            var at = her.Position;
            for (int t = 0; t < 600; t++)
            {
                world.Step();
                foreach (var s in world.Combat.Shots.Where(s => s.Victim == her && s.ParticleClass.StartsWith("w13", StringComparison.Ordinal)))
                {
                    if (first < 0) first = t;
                    bolts++;
                    damage += s.Damage;
                }
                nearest = MathF.Min(nearest, Vector2.Distance(boss.Ground, her.Ground));
            }
            output.WriteLine($"{set}: thunderbolts {brain.Boss.Thunderbolts}, bolts hit {bolts} (first at tick {first}), damage {damage}, nearest {nearest:F0}, her drift {Vector3.Distance(at, her.Position):F0}, '{brain.Activity}' anim {boss.Controller.Animation.Name} state {boss.Controller.State}");
            Assert.True(brain.Boss.Thunderbolts > 0);
            Assert.True(bolts > 0);

            (world, her, boss, brain) = Fight(level, "MutantMuro", 25);
            her.Unstoppable = true;
            int open = 0, windows = 0;
            bool up = true, wave = false;
            var kinds = new SortedSet<string>();
            for (int t = 0; t < 3600; t++)
            {
                world.Step();
                if (boss.Controller.Animation.IsAttack) kinds.Add(boss.Controller.Animation.Name);
                if (!boss.BossShieldUp) open++;
                if (!boss.BossShieldUp && up) windows++;
                up = boss.BossShieldUp;
                wave |= world.Combat.Shots.Any(s => s.Owner == boss && s.ParticleClass.StartsWith("barwave", StringComparison.Ordinal));
            }
            output.WriteLine($"{set}: in 60 s of melee {windows} open windows, {open} ticks open; wave hit {wave}; attacks {string.Join(", ", kinds)}");
            Assert.True(windows > 0);
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void The_super_ninja_throws_fireballs_far_off_and_teleports_at_medium_range()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            using var level = LevelDataLoader.Load(data, 12, Armory.Load(data), new LevelDataOptions(Scripts: false));
            var (world, her, boss, brain) = Fight(level, "OutroNinja", 200);
            var at = her.Position;
            int hits = 0, damage = 0;
            for (int t = 0; t < 900; t++)
            {
                world.Step();
                foreach (var s in world.Combat.Shots.Where(s => s.Victim == her && s.ParticleClass.StartsWith("w10", StringComparison.Ordinal))) { hits++; damage += s.Damage; }
            }
            output.WriteLine($"{set}: fireballs {brain.Boss.Fireballs}, teleports {brain.Boss.Teleports}, hits {hits}, damage {damage}, at {Vector2.Distance(boss.Ground, her.Ground):F0}");
            Assert.True(brain.Boss.Fireballs > 0);
            Assert.True(hits > 0, "no fireball reached her");

            (world, her, boss, brain) = Fight(level, "OutroNinja", 70);
            float before = Vector2.Distance(boss.Ground, her.Ground), after = before;
            for (int t = 0; t < 200 && brain.Boss.Teleports == 0; t++) world.Step();
            Assert.Equal(1, brain.Boss.Teleports);
            for (int t = 0; t < 40; t++) world.Step();
            after = Vector2.Distance(boss.Ground, her.Ground);
            output.WriteLine($"{set}: teleported from {before:F0} to {after:F0}, anim {boss.Controller.Animation.Name}");
            Assert.InRange(after, 15, 35);
            for (int t = 0; t < 120; t++) world.Step();
            Assert.False(boss.Controller.ScriptLocked);
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void The_thrower_of_a_striker_throw_gets_up_from_where_it_leaves_him()
    {
        // STRCOMthrow_fw ends in the state LieBack (combat.md): with no way out of it Barabas lay there for the rest of the fight.
        foreach (var (_, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            using var level = LevelDataLoader.Load(data, 3, Armory.Load(data), new LevelDataOptions(Scripts: false));
            var (world, her, boss, _) = Fight(level, "Barabus", 15, shield: false);
            her.Unstoppable = true;
            world.Step();
            var throwAnim = boss.Moves.Animations.First(a => a.ToState == AnimationState.LieBack);
            boss.Controller.Play(throwAnim, 0);
            for (int t = 0; t < throwAnim.FrameCount + 2; t++) world.Step();
            for (int t = 0; t < 600 && boss.Controller.State == AnimationState.LieBack; t++) world.Step();
            Assert.NotEqual(AnimationState.LieBack, boss.Controller.State);
        }
    }

    /// <summary>Barabas just struck down to 100 health, Konoko 110 units off: nothing strikes him while the test runs.</summary>
    private static (LevelWorld World, Fighter Her, Fighter Boss) Hurt(LevelData level, string name)
    {
        var (world, her, boss, _) = Fight(level, name, 110, shield: false);
        her.Unstoppable = true;
        boss.SetHealth(100);
        boss.LastStruck = world.Tick;
        return (world, her, boss);
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Left_alone_Barabas_powers_up_and_heals()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            foreach (var (number, name) in new[] { (3, "Barabus"), (8, "barabus") })
            {
                using var level = LevelDataLoader.Load(data, number, Armory.Load(data), new LevelDataOptions(Scripts: false));
                var (world, _, boss) = Hurt(level, name);
                int struck = boss.LastStruck;
                int first = -1;
                bool powerup = false;
                for (int t = 0; t < 3600 && boss.Health <= 200; t++)
                {
                    world.Step();
                    powerup |= boss.Controller.Animation.Type == AnimationType.Powerup;
                    if (first < 0 && boss.Health > 100) first = t;
                }
                output.WriteLine($"{set} {name}: first point after {first} ticks, health {boss.Health}");
                Assert.True(powerup, "BARABpowerup never played");
                Assert.InRange(first, BossMoves.HealQuietTicks, BossMoves.HealQuietTicks + 300);   // a shot under way plays out first
                Assert.True(boss.Health > 200, "he never healed 100 points");

                for (int t = 0; t < 20_000 && boss.Health < boss.MaxHealth; t++) world.Step();
                for (int t = 0; t < 2000; t++)
                {
                    world.Step();
                    Assert.True(boss.Health <= boss.MaxHealth, "healed over his maximum");
                }
                Assert.Equal(boss.MaxHealth, boss.Health);
                Assert.Equal(struck, boss.LastStruck);
            }
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void A_blow_ends_his_healing_and_starts_the_quiet_again()
    {
        foreach (var (_, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            using var level = LevelDataLoader.Load(data, 3, Armory.Load(data), new LevelDataOptions(Scripts: false));
            var (world, her, boss) = Hurt(level, "Barabus");
            for (int t = 0; t < 2000 && boss.Health < 110; t++) world.Step();
            Assert.Equal(AnimationType.Powerup, boss.Controller.Animation.Type);

            // She is put next to him and strikes until a blow lands.
            her.Controller.Teleport(boss.Position + new Vector3(boss.Forward.X, 0, boss.Forward.Y) * 12);
            her.Controller.SetFacing(boss.Controller.Facing + MathF.PI);
            her.Controller.TryStart(AnimationType.Punch, force: true);
            for (int t = 0; t < 60 && !world.Combat.Hits.Any(h => h.Victim == boss); t++) world.Step();
            Assert.Contains(world.Combat.Hits, h => h.Victim == boss);
            Assert.NotEqual(AnimationType.Powerup, boss.Controller.Animation.Type);
            her.Controller.Teleport(new Vector3(0, 0, -400));   // gone: only the clock runs now
            int health = boss.Health, struckAt = world.Tick;
            for (int t = 0; t < 180; t++) world.Step();
            Assert.True(boss.Health <= health, $"healing went on after the blow: {health} to {boss.Health}");
            Assert.Equal(struckAt, boss.LastStruck);
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Defeated_he_does_not_heal_and_steady_blows_still_beat_him()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            using var level = LevelDataLoader.Load(data, 3, Armory.Load(data), new LevelDataOptions(Scripts: false));
            var (world, her, boss, _) = Fight(level, "Barabus", 15, shield: false);
            her.Unstoppable = true;
            Assert.True(world.Scripts.Execute("chr_unkillable Barabus 1").Ok);
            var rng = new Random(1);
            int t = 0;
            for (; t < 40_000 && !boss.DefeatedFired; t++)
            {
                // A blow from the side every 2 s, wherever he went.
                if (t % 120 == 0)
                {
                    her.Controller.Teleport(boss.Position + new Vector3(boss.Forward.X, 0, boss.Forward.Y) * 12);
                    her.Controller.SetFacing(boss.Controller.Facing + MathF.PI);
                    her.Controller.TryStart(AnimationType.Punch, force: true);
                }
                world.Step();
            }
            output.WriteLine($"{set}: defeated after {t} ticks");
            Assert.True(boss.DefeatedFired, $"still {boss.Health} health after {t} ticks");
            int at = boss.Health;
            her.Controller.Teleport(new Vector3(0, 0, -400));
            for (int i = 0; i < BossMoves.HealQuietTicks + 600; i++) world.Step();
            Assert.Equal(at, boss.Health);
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void His_class_has_a_flail_for_a_blow_in_the_air()
    {
        foreach (var (_, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            using var level = LevelDataLoader.Load(data, 3, Armory.Load(data), new LevelDataOptions(Scripts: false));
            var (world, _, boss, _) = Fight(level, "Barabus", 110, shield: false);
            world.Step();
            boss.Controller.Teleport(boss.Position + new Vector3(0, 30, 0));
            for (int t = 0; t < 3 && boss.Controller.OnFloor; t++) world.Step();
            Assert.False(boss.Controller.OnFloor);
            Assert.True(boss.Controller.Flail(), "no flail for his class");
            output.WriteLine(boss.Controller.Animation.Name + " " + boss.Controller.State);
            Assert.Contains("flail", boss.Controller.Animation.Name);
            Assert.Equal(AnimationState.Falling, boss.Controller.State);
        }
    }

    /// <summary>
    /// How long each boss lasts against a Konoko who keeps up plain blows, invincible, under both readings of the protect
    /// amount (hud.md §8, the numbers of the ruling): A is ours, the amount protects; B multiplies by it.
    /// </summary>
    [RealDataFact(RealData.AeVar)]
    public void Fight_length_under_both_readings()
    {
        foreach (var (set, folder) in RealData.DataSets().Take(1))
        {
            using var data = GameData.Open(folder);
            foreach (var (number, name, className, health, herHealth) in new[]
            {
                (3, "Barabus", "barabus", 0, 200), (8, "barabus", "barabus", 0, 200), (12, "OutroNinja", "super_ninja_1", 0, 200),
                (19, "Muro", "muro_generic", 500, 400), (19, "MutantMuro", "mutantmuro", 0, 400),
            })
            foreach (bool protects in new[] { true, false })
            {
                using var level = LevelDataLoader.Load(data, number, Armory.Load(data), new LevelDataOptions(Scripts: false));
                if (!protects && number == 19)
                {
                    var setups = (Dictionary<string, FighterSetup>)level.Setups;
                    var setup = setups[className];
                    setups[className] = setup with { Shooter = setup.Shooter with { BossShieldProtect = 1 - setup.Shooter.BossShieldProtect } };
                }
                var (world, her, boss, _) = Fight(level, name, 15, shield: number != 3);
                if (health > 0) boss.SetHealth(health);
                her.SetHealth(herHealth);
                her.Invincible = true;
                int start = boss.Health, ticks = 0, blows = 0, openTicks = 0, openBlows = 0;
                const int Limit = 60 * 60 * 20;
                for (; ticks < Limit && boss.Alive && !boss.DefeatedFired; ticks++)
                {
                    var to = boss.Ground - her.Ground;
                    float yaw = MathF.Atan2(-to.X, -to.Y);
                    bool near = to.Length() <= 14;
                    int beat = ticks % 96;
                    world.PlayerBrain.Input = new PlayerInput(!near || ticks % 40 == 0 ? 1 : 0, 0, yaw,
                        Punch: near && beat % 16 < 2 && beat < 48, Kick: near && beat % 16 < 2 && beat >= 48, FaceCamera: true);
                    world.Step();
                    int landed = world.Combat.Hits.Count(h => h.Attacker == her && h.Victim == boss && h.Damage > 0);
                    blows += landed;
                    if (!boss.BossShieldUp)
                    {
                        openTicks++;
                        openBlows += landed;
                    }
                }
                output.WriteLine($"{set} L{number} {name} {(protects ? "A" : "B")}: from {start}, {ticks / 60.0:F0} s, {blows} blows landed, {openBlows} of them in {openTicks / 60.0:F0} s open, left {boss.Health}");
                if (protects) Assert.True(ticks < Limit, $"{name} outlasted the limit");
            }
        }
    }
}
