using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Scripting;
using OniNextgen.Simulation;
using Xunit.Abstractions;

namespace OniNextgen.Formats.Tests.RealDataTests;

/// <summary>
/// The power states against the real data (hud.md §8): the class numbers, the DisableShield animations, the game settings'
/// over-health numbers, the super particles, and the bosses of levels 8, 12 and 19 in their own levels: each takes the
/// shield its script gives it, many shots to bring down, and its death still runs the level's chain.
/// </summary>
public class PowerRealDataTests(ITestOutputHelper output)
{
    private static LevelWorld World(LevelData level)
    {
        var floor = BoxCollisionWorld.Flat(0);
        var world = new LevelWorld(level, floor, floor, new LevelWorldOptions { AutoDismissModals = true });
        world.Start();
        return world;
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void The_constants_are_the_datas()
    {
        foreach (var (_, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var health = GameSettingsHealth.Read(data.Globals);
            Assert.Equal(Fighter.OverhealthMinDamage, health.OverhypoBase);
            Assert.Equal(Fighter.OverhealthMaxDamage, health.OverhypoMax);
            Assert.Equal(Fighter.MaxOverhealth, health.BoostedHealth);
        }
    }

    /// <summary>What each script's boss is: class, health as it stands after the script's chr_set_health, protection.</summary>
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void A_boss_takes_its_scripts_shield_and_falls_to_many_shots_only()
    {
        foreach (var (set, folder) in RealData.DataSets())
        foreach (var (number, name, health, protect, superShield) in new[]
        {
            (8, "barabus", 300, 0.5f, false), (12, "OutroNinja", 400, 0.5f, false),
            (19, "Muro", 250, 0.75f, false), (19, "MutantMuro", 325, 0.85f, true),
        })
        {
            using var data = GameData.Open(folder);
            using var level = LevelDataLoader.Load(data, number, Armory.Load(data));
            var world = World(level);
            var her = world.Player!;
            world.Scripts.Execute($"ai2_spawn {name}");
            world.Scripts.Execute($"chr_boss_shield {name}");
            Assert.Equal(0, world.Log.Errors);
            var boss = world.Characters.Find(BslValue.Of(name))!.Fighter;
            Assert.Equal((health, protect, superShield), (boss.Health, boss.Setup.Shooter.BossShieldProtect, boss.Stats.SuperShield));
            Assert.True(boss.BossShield);
            // A pistol-sized shot takes its share; the one-shot kill of the harness takes only that share of it too.
            int taken = boss.TakeShot(new ShotDamage(her, "test", 20, 0, 0, ParticleDamageType.Normal, System.Numerics.Vector3.UnitZ, true))!.Damage;
            Assert.Equal((int)MathF.Round(20 * (1 - protect)), taken);
            int shots = 1;
            while (boss.Alive && !(boss.Unkillable && boss.Health == 1) && shots < 2000)
            {
                boss.TakeShot(new ShotDamage(her, "test", 20, 0, 0, ParticleDamageType.Normal, System.Numerics.Vector3.UnitZ, true));
                shots++;
            }
            output.WriteLine($"{set} {name}: {shots} shots of 20, at {boss.Position}, script flags: unkillable {boss.Unkillable}");
            Assert.True(!boss.Alive || boss.Unkillable);   // level 12's OutroNinja: its defeated function ends the fight
            Assert.True(shots >= health / 20 * 2, $"{shots} shots");
        }
    }

    /// <summary>Which placed characters start with a force shield or a cloak (hud.md §8 "AIs").</summary>
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Placed_shields_and_cloaks()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            int shields = 0;
            using (var dream = LevelDataLoader.Load(data, 13, Armory.Load(data), new LevelDataOptions(Scripts: false)))
                Assert.Equal(9999, dream.Placements.First(p => p.Name == "ghost_1").Cloak);
            foreach (int number in data.LevelNumbers)
            {
                using var level = LevelDataLoader.Load(data, number, Armory.Load(data), new LevelDataOptions(Scripts: false));
                foreach (var p in level.Placements.Where(p => p.Shield > 0 || p.Cloak > 0))
                {
                    output.WriteLine($"{set} L{number} {p.Name} ({p.ClassName}): shield {p.Shield} cloak {p.Cloak} scripts die {p.Scripts.Die}");
                    if (p.Shield > 0) shields++;
                }
            }
            Assert.True(shields > 0);
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Muros_heavy_attacks_are_the_shields_open_windows_and_konoko_has_the_daodan_particles()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            using var level = LevelDataLoader.Load(data, 19, Armory.Load(data));
            string[] Open(string cls) => level.Setups[cls].Moves.Animations.Where(a => a.Has(AnimationFlags.DisableShield)).Select(a => a.Name).Order(StringComparer.Ordinal).ToArray();
            Assert.Equal(new[] { "TRAMMURCOMpunch_heavy" }, Open("muro_generic"));
            Assert.Equal(new[] { "TRAMMUTCOMcomb_p_p_p_p", "TRAMMUTCOMkick_heavy", "TRAMMUTCOMpunch_heavy", "TRAMMUTCOMrun_punch" }, Open("mutantmuro"));
            Assert.True(level.Setups["muro_generic"].Stats.Daodan);
            Assert.False(level.Setups["mutantmuro"].Stats.Daodan);
            Assert.True(level.Setups["mutantmuro"].Stats.KnockdownResistant);
            var konoko = level.Setups.Values.First(s => s.Stats.Daodan && s != level.Setups["muro_generic"]);
            string[] Glow(FighterSetup s) => s.Effects.Particles.Values.Where(p => p.BodyPart >= 0 && p.BodyPart < Bones.Count).Select(p => p.ClassName).Order(StringComparer.Ordinal).ToArray();
            Assert.Equal(new[] { "super_e01", "super_e01", "superglow_e01" }, Glow(konoko));
            Assert.Equal(new[] { "murosuper_e01", "murosuper_e01", "murosuperglow_e01" }, Glow(level.Setups["muro_generic"]));
            output.WriteLine($"{set}: ok");
        }
    }

    /// <summary>
    /// The real Mutant Muro, by his own melee profile, against a Konoko who only stands there: his attacks include the
    /// DisableShield ones, so the windows the level intends do come.
    /// </summary>
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Mutant_muro_opens_his_shield_in_a_fight()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            using var level = LevelDataLoader.Load(data, 19, Armory.Load(data));
            var placement = level.Placements.First(p => p.Name == "MutantMuro");
            var world = new CombatWorld(BoxCollisionWorld.Flat());
            var konoko = world.Spawn(level.Setups.Values.First(s => s.Stats.Daodan), System.Numerics.Vector3.Zero, 0, IdleBrain.Instance, 0, health: 100_000);
            var melee = new MeleeAi(MeleeKit.Compile(level.MeleeProfiles[placement.MeleeId], level.Setups["mutantmuro"].Moves), MeleeSettings.Normal, new Random(5));
            var muro = world.Spawn(level.Setups["mutantmuro"], new System.Numerics.Vector3(0, 0, 15), MathF.PI,
                new DelegateBrain((w, self) => melee.Think(w, self, konoko)), Teams.Syndicate, health: 100_000);
            muro.BossShield = true;
            int open = 0, up = 0;
            for (int i = 0; i < 3600; i++)
            {
                world.Step();
                if (muro.BossShieldUp) up++;
                else open++;
            }
            output.WriteLine($"{set}: {open} ticks open, {up} up, Konoko lost {100_000 - konoko.Health}");
            Assert.True(open > 0, "the shield never opened");
            Assert.True(konoko.Health < 100_000, "he never hit her");
        }
    }
}
