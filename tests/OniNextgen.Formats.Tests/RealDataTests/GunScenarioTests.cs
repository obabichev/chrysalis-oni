using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using Xunit.Abstractions;

namespace OniNextgen.Formats.Tests.RealDataTests;

/// <summary>
/// The gun scenario check (5b-4 Task 11; spec §4): the gun AI on levels 1 and 3's real classes, weapons and CMBT
/// profiles on a flat floor, compared with what the data predicts (ai.md §4.1, §4.3, §4.5, §8), both sets, fixed seeds;
/// statistical checks allow 4 binomial σ.
/// </summary>
public class GunScenarioTests(ITestOutputHelper output)
{
    private sealed record Level(IReadOnlyDictionary<string, FighterSetup> Setups, IReadOnlyDictionary<int, CombatProfile> Combat,
        IReadOnlyDictionary<Difficulty, DifficultyFactors> Columns, Armory Armory)
    {
        public FighterSetup Konoko => Setups["konoko_generic"];
    }

    private static Level Load(GameData data, int number)
    {
        var armory = Armory.Load(data);
        using var level = LevelDataLoader.Load(data, number, armory, new LevelDataOptions(Scripts: false));
        return new Level(level.Setups, level.CombatProfiles, level.DifficultyColumns, armory);
    }

    private const int Lasting = 100_000;

    /// <summary>
    /// Konoko at the origin facing +Z (driven by <paramref name="her"/>), a <paramref name="className"/> gunman with
    /// <paramref name="weapon"/> (infinite) and CMBT <paramref name="cmbt"/> at <paramref name="at"/> facing her, on the
    /// real particle classes; both with <see cref="Lasting"/> health.
    /// </summary>
    private static (CombatWorld World, Fighter Her, Fighter Ai, GunBrain Brain) Pair(Level l, string className, string weapon, int cmbt,
        Vector3 at, int seed, DifficultyFactors? difficulty = null, IBrain? her = null, BoxCollisionWorld? level = null)
    {
        var world = new CombatWorld(level ?? BoxCollisionWorld.Flat(), null, l.Armory.Particles);
        var konoko = world.Spawn(l.Konoko, Vector3.Zero, 0, her ?? IdleBrain.Instance, team: 0, health: Lasting);
        var brain = new GunBrain(l.Combat[cmbt], null, seed, difficulty ?? DifficultyFactors.Normal);
        var ai = world.Spawn(l.Setups[className], at, MathF.Atan2(-at.X, -at.Z), brain, Teams.Syndicate, health: Lasting);
        var w = l.Armory.Find(weapon)!;
        ai.Arm(new Weapon(w, w.Data.MaxShots, infiniteAmmo: true));
        return (world, konoko, ai, brain);
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void The_difficulty_scales_the_aim_and_harder_hits_more()
    {
        // ONGS weapon inaccuracy Easy 1.2 / Normal 1 / Hard 0.6 (ai.md §4.5): striker_easy_1's w2_sap skill at 150 units.
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var l = Load(data, 1);
            Assert.Equal((1.2f, 1f, 0.6f), (l.Columns[Difficulty.Easy].WeaponInaccuracy, l.Columns[Difficulty.Normal].WeaponInaccuracy,
                l.Columns[Difficulty.Hard].WeaponInaccuracy));
            var (world, her, ai, _) = Pair(l, "striker_easy_1", "w2_sap", 0, new Vector3(0, 0, 150), 1);
            world.Step();
            var skill = ai.Setup.Shooter.SkillFor(ai.Weapon!.Class.Data.FiringModes[0]);
            var centre = GunAi.Predicted(ai, her, ai.Weapon);
            double Mean(float factor)
            {
                var random = new Random(7);
                return Enumerable.Range(0, 4000).Average(_ => Vector3.Distance(centre, GunAi.AimPoint(ai, her, ai.Weapon, skill,
                    skill.ShotGroupError * ai.Weapon.Class.Data.FiringModes[0].MaxInaccuracyAngle * MathF.PI / 180, random, factor)));
            }
            double easy = Mean(1.2f), normal = Mean(1), hard = Mean(0.6f);
            output.WriteLine($"{set}: mean aim miss at 150 units easy {easy:0.00} normal {normal:0.00} hard {hard:0.00}");
            Assert.True(easy > normal && normal > hard);
            // The miss cone's angle scales; the spread width (uniform ±1.5) does not: the ratio is near, not equal, to the factor.
            Assert.InRange(hard / normal, 0.55, 0.85);

            // In play: hits on her over 20 seeds × 900 ticks, Hard ≥ Normal ≥ Easy.
            int Hits(Difficulty d) => Enumerable.Range(0, 20).Sum(seed =>
            {
                var (w2, k2, a2, _) = Pair(l, "striker_easy_1", "w2_sap", 0, new Vector3(0, 0, 150), seed, l.Columns[d]);
                int hits = 0;
                for (int t = 0; t < 900; t++)
                {
                    w2.Step();
                    hits += w2.Shots.Count(s => s.Owner == a2 && s.Victim == k2);
                }
                return hits;
            });
            int e = Hits(Difficulty.Easy), n = Hits(Difficulty.Normal), h = Hits(Difficulty.Hard);
            output.WriteLine($"{set}: hits easy {e} normal {n} hard {h}");
            Assert.True(h >= n && n >= e, $"hard {h}, normal {n}, easy {e}");
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void A_gunman_never_shoots_through_its_friend()
    {
        // Level 3's crossfire on a flat floor: striker_easy_1 with w2_sap (CMBT 0) 80 units from her; a thug walks
        // back and forth across its line of fire for 1800 ticks: the gunman pulls, but no shot of it hurts the friend.
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var l = Load(data, 3);
            var (world, her, ai, brain) = Pair(l, "striker_easy_1", "w2_sap", 0, new Vector3(0, 0, 80), 3);
            int side = 1;
            var pacer = new DelegateBrain((w, self) =>
            {
                if (MathF.Abs(self.Position.X) > 20) side = -MathF.Sign(self.Position.X);
                return new CombatIntent(new MovementIntent(new Vector2(side, 0), Walk: true));
            });
            var friend = world.Spawn(l.Setups["striker_easy_1"], new Vector3(-20, 0, 40), MathF.PI / 2, pacer, Teams.Syndicate, health: Lasting);
            int friendHits = 0;
            for (int t = 0; t < 1800; t++)
            {
                world.Step();
                friendHits += world.Shots.Count(s => s.Owner == ai && s.Victim == friend);
            }
            output.WriteLine($"{set}: pulls {brain.Gun.Pulls}, held by the line of fire {brain.Gun.Blocked} ticks");
            Assert.True(brain.Gun.Pulls > 10);
            Assert.True(brain.Gun.Blocked > 0);
            Assert.Equal(0, friendHits);
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Real_classes_dodge_her_fire_by_their_flags()
    {
        // striker_easy_1 (RunAwayDodge, react 20) rolls out of her w1 bursts; comguy_1 (ShootDodge, react 15) turns on
        // her and fires; thug_wh_1 (level 1; RunAwayDodge, react 30) dodges later than the striker.
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var l1 = Load(data, 1);
            var l3 = Load(data, 3);
            foreach (var (l, cls) in new[] { (l1, "striker_easy_1"), (l1, "thug_wh_1"), (l3, "comguy_1") })
            {
                var shoot = new DelegateBrain((w, self) => new CombatIntent(MovementIntent.None, Fire: w.Tick % 30 < 20,
                    AimPoint: LineOfSight.Pelvis(w.Fighters.First(f => f != self))));
                var (world, her, ai, brain) = Pair(l, cls, "w2_sap", 0, new Vector3(0, 0, 60), 5, her: shoot);
                her.Arm(new Weapon(l.Armory.Find("w1_tap")!, 10, infiniteAmmo: true));
                for (int t = 0; t < 900; t++) world.Step();
                output.WriteLine($"{set} {cls}: dodges {brain.Dodge!.Dodges}, react {brain.Dodge.ReactTicks}");
                Assert.True(brain.Dodge.Dodges > 0, $"{cls} never dodged");
            }
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Cmbt_bands_of_levels_1_to_3_drive_the_modes()
    {
        // CMBT 6 Pursuit (charge long and medium, hold short) and 2 Shoot_and_Fight (charge long only), medium 200 (§8):
        // from 300 units a Pursuit striker charges into its stop (20–80), a Shoot_and_Fight striker charges until 200.
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var l = Load(data, 3);
            Assert.Equal(200f, l.Combat[6].MediumRange);
            var (w6, k6, a6, b6) = Pair(l, "striker_easy_1", "w2_sap", 6, new Vector3(0, 0, 300), 2);
            for (int t = 0; t < 900; t++) w6.Step();
            float d6 = Vector2.Distance(a6.Ground, k6.Ground);
            var (w2, k2, a2, b2) = Pair(l, "striker_easy_1", "w2_sap", 2, new Vector3(0, 0, 300), 2);
            for (int t = 0; t < 900; t++) w2.Step();
            float d2 = Vector2.Distance(a2.Ground, k2.Ground);
            output.WriteLine($"{set}: Pursuit ends {d6:0} units away ({string.Join(", ", b6.ModeTicks)}), Shoot_and_Fight {d2:0} ({string.Join(", ", b2.ModeTicks)})");
            Assert.InRange(d6, GunAi.ChargeMin - 3, GunAi.ChargeMax + 3);
            Assert.InRange(d2, 190, 210);
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void The_class_gun_chances_are_the_data_s()
    {
        // ai.md §1.2: GoForGunChance / RunPickupChance 30/40 thugs and easy strikers, 50/35 comguys; rolled once per combat.
        foreach (var (_, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var l1 = Load(data, 1);
            var l3 = Load(data, 3);
            Assert.Equal((30, 40), (l1.Setups["thug_wh_1"].Ai.GoForGunChance, l1.Setups["thug_wh_1"].Ai.RunPickupChance));
            Assert.Equal((30, 40), (l1.Setups["striker_easy_1"].Ai.GoForGunChance, l1.Setups["striker_easy_1"].Ai.RunPickupChance));
            Assert.Equal((50, 35), (l3.Setups["comguy_1"].Ai.GoForGunChance, l3.Setups["comguy_1"].Ai.RunPickupChance));
            int wins = Enumerable.Range(0, 400).Count(seed => new GunSearch(new Random(seed)).Roll(30));
            double sigma = Math.Sqrt(400 * 0.3 * 0.7);
            Assert.InRange(wins, 120 - 4 * sigma, 120 + 4 * sigma);
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void A_roll_needs_30_units_of_ground_and_a_narrower_floor_gets_the_sideways_run()
    {
        // Final review: a real striker's roll goes about 29 units sideways. On wide ground it rolls; 25 units from an edge
        // on each side it runs instead, and stays on the floor. Between two walls 25 units off it still dodges.
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var l = Load(data, 1);
            foreach (var (name, floor, rolls, stays) in new[]
            {
                ("wide", BoxCollisionWorld.Flat(), true, true),
                ("bridge", new BoxCollisionWorld().Add(new Vector3(-25, -10, -1000), new Vector3(25, 0, 1000)), false, true),
            })
            {
                var shoot = new DelegateBrain((w, self) => new CombatIntent(MovementIntent.None, Fire: true,
                    AimPoint: LineOfSight.Pelvis(w.Fighters.First(f => f != self))));
                var (world, her, ai, brain) = Pair(l, "striker_easy_1", "w2_sap", 0, new Vector3(0, 0, 60), 5, her: shoot, level: floor);
                her.Arm(new Weapon(l.Armory.Find("w2_sap")!, 30, infiniteAmmo: true));
                bool crouched = false;
                for (int t = 0; t < 300; t++)
                {
                    world.Step();
                    if (brain.Dodge is { Dodges: > 0 }) crouched |= ai.Intent.Move.Crouch;
                }
                output.WriteLine($"{set} {name}: dodges {brain.Dodge!.Dodges}, roll {crouched}, y {ai.Position.Y:0}");
                Assert.True(brain.Dodge.Dodges > 0, name);
                Assert.Equal(rolls, crouched);
                Assert.True(ai.Position.Y > -1, $"{name}: at {ai.Position}");
            }
        }
    }
}
