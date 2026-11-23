using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Formats.Templates;
using OniNextgen.Simulation;
using S = OniNextgen.Formats.Templates.AnimationState;
using T = OniNextgen.Formats.Templates.AnimationType;

namespace OniNextgen.Formats.Tests.RealDataTests;

/// <summary>The combat rules against the real data (docs/formats/combat.md §9, throws-and-inputs.md §9).</summary>
public class CombatRealDataTests
{
    /// <summary>Health of a few classes from the survey (combat.md §7), AE = vanilla.</summary>
    private static readonly Dictionary<string, int> SurveyHealth = new()
    {
        ["konoko_generic"] = 200, ["striker_easy_1"] = 40, ["striker_med_1"] = 55, ["comguy_1"] = 35, ["thug_wh_1"] = 25,
        ["muro_generic"] = 250, ["mutantmuro"] = 325, ["super_ninja_1"] = 400, ["elite_hard_1"] = 120,
    };

    /// <summary>Every class placed in every level of every available data set.</summary>
    private static IEnumerable<(string Set, int Level, CombatClass Class)> PlacedClasses()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            foreach (int level in data.LevelNumbers)
            foreach (var c in CombatClassLoader.LoadPlaced(data, level))
                yield return (set, level, c);
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Every_placed_class_loads_with_its_health_and_sane_attack_parts()
    {
        var seen = new HashSet<(string, string)>();
        foreach (var (set, level, c) in PlacedClasses())
        {
            Assert.True(c.Stats.Health > 0, $"{set} level {level} {c.Name}: health {c.Stats.Health}");
            if (SurveyHealth.TryGetValue(c.Name, out int health)) Assert.Equal(health, c.Stats.Health);
            if (!seen.Add((set, c.Name))) continue;
            foreach (var a in c.Moves.Animations)
            foreach (var part in a.Attacks)
            {
                string where = $"{set} {c.Name} {a.ShortName} part {part.Start}-{part.End}";
                Assert.True(part.Start <= part.End && part.Start < a.FrameCount, where);
                Assert.True(part.Damage > 0, where);
                Assert.True(MathF.Abs(part.Knockback - 0.4f * part.Damage) < 1e-3f, $"{where}: knockback {part.Knockback}"); // R-Knockback
            }
        }
        foreach (var group in seen.GroupBy(x => x.Item1))
            Assert.True(group.Count() > 100, $"{group.Key}: only {group.Count()} classes placed");
    }

    /// <summary>Konoko and a striker from AE level 1, loaded once for the duel oracles.</summary>
    private static readonly Lazy<(CombatClass Konoko, CombatClass Striker)> Level1 = new(() =>
    {
        using var data = GameData.Open(RealData.DataSets().First().Folder);
        var classes = CombatClassLoader.LoadPlaced(data, 1);
        return (classes.First(c => c.Name == "konoko_generic"), classes.First(c => c.Name == "striker_easy_1"));
    });

    /// <summary>Konoko at the origin facing +Z, a striker <paramref name="distance"/> ahead (negative: behind) facing her.</summary>
    private static (CombatWorld World, Fighter Konoko, Fighter Striker) Duel(float distance, float strikerFacing = MathF.PI)
    {
        var world = new CombatWorld(BoxCollisionWorld.Flat());
        var konoko = world.Spawn(FighterSetup.From(Level1.Value.Konoko), Vector3.Zero, 0, IdleBrain.Instance, team: 0);
        var striker = world.Spawn(FighterSetup.From(Level1.Value.Striker), new Vector3(0, 0, distance), strikerFacing, IdleBrain.Instance, team: Teams.Syndicate);
        return (world, konoko, striker);
    }

    private static List<HitEvent> Jab(CombatWorld world, Fighter konoko, int ticks = 30)
    {
        konoko.Brain = new DelegateBrain((w, _) => new CombatIntent(MovementIntent.None, Punch: w.Tick == 1));
        var hits = new List<HitEvent>();
        for (int i = 0; i < ticks; i++)
        {
            world.Step();
            hits.AddRange(world.Hits);
        }
        return hits;
    }

    [RealDataFact(RealData.AeVar)]
    public void Konokos_jab_reaches_a_striker_where_the_survey_says()
    {
        var (near, konoko, striker) = Duel(12);
        var hit = Assert.Single(Jab(near, konoko));
        Assert.Equal("KONCOMcomb_p", hit.Attack.ShortName);
        Assert.InRange(hit.Frame, 8, 11);
        Assert.Equal(4, hit.Damage);
        Assert.Equal(36, striker.Health);

        var (far, k2, s2) = Duel(23);
        Assert.Empty(Jab(far, k2));
        var (behind, k3, s3) = Duel(-12, strikerFacing: 0);
        Assert.Empty(Jab(behind, k3));
        Assert.Equal((40, 40), (s2.Health, s3.Health));
    }

    /// <summary>Konoko attacks with <paramref name="type"/> (from <paramref name="from"/>); the striker guards (locked on her) or not.</summary>
    private static HitEvent? Strike(Formats.Templates.AnimationType type, bool guard, Formats.Templates.AnimationState from = S.Standing,
        float strikerTurn = 0, float distance = 12)
    {
        var (world, konoko, striker) = Duel(distance);
        if (guard) striker.Brain = new DelegateBrain((_, _) => new CombatIntent(MovementIntent.None, Target: konoko));
        for (int i = 0; i < 40; i++) world.Step();
        if (strikerTurn != 0)
        {
            striker.Brain = IdleBrain.Instance;
            striker.Controller.SetFacing(MathF.PI + strikerTurn * MathF.PI / 180);
        }
        konoko.Controller.TryStart(type, from, force: true);
        for (int i = 0; i < 80; i++)
        {
            world.Step();
            if (world.Hits.Count > 0) return world.Hits[0];
        }
        return null;
    }

    [RealDataFact(RealData.AeVar)]
    public void A_striker_follows_the_block_rule()
    {
        var blocked = Strike(T.Punch, guard: true)!;
        Assert.Equal((HitOutcome.Blocked, 0), (blocked.Outcome, blocked.Damage));
        Assert.StartsWith("STRCOMblock", blocked.Victim.Controller.Animation.ShortName);
        Assert.Equal(8, blocked.Part.StunLength);
        Assert.Equal(HitOutcome.Hit, Strike(T.Punch, guard: false)!.Outcome);        // plain idle
        Assert.Equal(HitOutcome.Hit, Strike(T.Punch, guard: true, strikerTurn: 30)!.Outcome);
        Assert.Equal(HitOutcome.Hit, Strike(T.Kick3Fw, guard: true)!.Outcome);       // Unblockable
        var low = Strike(T.KickLow, guard: true, S.Crouch)!;
        Assert.Equal(("KONCOMcrouch_kick1", HitOutcome.Hit), (low.Attack.ShortName, low.Outcome));              // Low
        var heavy = Strike(T.Punch, guard: true, S.CrouchStart, distance: 20)!;
        Assert.Equal("KONCOMpunch_heavy", heavy.Attack.ShortName);
        Assert.Equal((HitOutcome.Blocked, 10), (heavy.Outcome, heavy.Damage));                                   // HalfDamage
    }

    [RealDataFact(RealData.AeVar)]
    public void Konoko_throws_a_striker_with_her_own_target_animation_and_the_data_placement()
    {
        var (world, konoko, striker) = Duel(10);
        konoko.Brain = new DelegateBrain((w, _) => new CombatIntent(new MovementIntent(new Vector2(0, 1)), Punch: w.Tick == 2));
        var thrown = new List<HitEvent>();
        for (int i = 0; i < 2; i++) world.Step();
        Assert.Equal("KONCOMthrow_fw_p", konoko.Controller.Animation.ShortName);
        Assert.Equal("KONCOMthrow_fw_p_tgt", striker.Controller.Animation.ShortName);
        var spot = Throws.Spot(konoko, konoko.Controller.Animation.Throw!) - konoko.Position;
        Assert.True(Vector3.Distance(new Vector3(-0.67f, 0, 9.76f), spot) < 0.01f, $"spot {spot}");
        konoko.Brain = IdleBrain.Instance;
        for (int i = 0; i < 200; i++)
        {
            world.Step();
            thrown.AddRange(world.Hits.Where(h => h.Outcome == HitOutcome.Thrown));
        }
        var hit = Assert.Single(thrown);
        Assert.Equal((20, 42), (hit.Damage, hit.Frame));
        Assert.Equal(20, striker.Health);
        Assert.Equal(S.FallenFront, striker.Controller.State);
    }

    [RealDataFact(RealData.AeVar)]
    public void Konoko_disarms_a_striker_holding_w1_tap()
    {
        // weapons.md §8: facing, 12 units: KONPISthrow_fw_p + KONPISthrow_fw_p_tgt; the weapon changes hands at Konoko's
        // frame 97; the victim takes 20 at its frame 80 and ends FallenBack.
        using var data = GameData.Open(RealData.DataSets().First().Folder);
        var armory = Armory.Load(data);
        var world = new CombatWorld(BoxCollisionWorld.Flat(), null, armory.Particles);
        var konoko = world.Spawn(FighterSetup.From(Level1.Value.Konoko), Vector3.Zero, 0, IdleBrain.Instance, team: 0);
        var striker = world.Spawn(FighterSetup.From(Level1.Value.Striker), new Vector3(0, 0, 12), MathF.PI, IdleBrain.Instance, team: Teams.Syndicate);
        var gun = armory.Create("w1_tap");
        striker.Arm(gun);
        konoko.Brain = new DelegateBrain((w, _) => new CombatIntent(new MovementIntent(new Vector2(0, 1)), Punch: w.Tick == 3));
        for (int i = 0; i < 3; i++) world.Step();
        Assert.Equal("KONPISthrow_fw_p", konoko.Controller.Animation.ShortName);
        Assert.Equal("KONPISthrow_fw_p_tgt", striker.Controller.Animation.ShortName);
        konoko.Brain = IdleBrain.Instance;
        var thrown = new List<HitEvent>();
        int? stolenAt = null;
        for (int i = 0; i < 250; i++)
        {
            world.Step();
            thrown.AddRange(world.Hits.Where(h => h.Outcome == HitOutcome.Thrown));
            if (stolenAt is null && konoko.Weapon is not null) stolenAt = konoko.Controller.Frame;
        }
        Assert.Equal(97, stolenAt);
        Assert.Same(gun, konoko.Weapon);
        Assert.Equal(gun.Class.Data.MaxShots, gun.Magazine);
        Assert.Null(striker.Weapon);
        var hit = Assert.Single(thrown);
        Assert.Equal((20, 80), (hit.Damage, hit.Frame));
        Assert.Equal(S.FallenBack, striker.Controller.State);
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Rifle_disarms_exist_only_for_Konokos_family()
    {
        // weapons.md §4: pistol disarms for every fighting family, rifle disarms (KONRIFthrow_fw_p, KONRIFthrow_bk_p)
        // only in Konoko's collection (Konoko, CopfemA, the generic women, Shinatama, red, ...): 31 placed classes per set.
        foreach (var group in EveryPlacedClass().GroupBy(x => x.Set))
        {
            var rifle = new SortedSet<string>(StringComparer.Ordinal);
            int classes = 0;
            foreach (var (set, c) in group)
            {
                classes++;
                List<string> Disarms(AnimationVarient hand) => c.Moves.Animations
                    .Where(a => a.Throw is { } t && c.Moves.Animations.Any(x => x.Type == t.TargetType
                        && x.Has(AnimationFlags.ThrowTarget) && (x.Varient & hand) != 0))
                    .Select(a => a.ShortName).Distinct().OrderBy(n => n, StringComparer.Ordinal).ToList();
                Assert.NotEmpty(Disarms(AnimationVarient.RightPistol | AnimationVarient.LeftPistol));
                var rifles = Disarms(AnimationVarient.RightRifle | AnimationVarient.LeftRifle);
                if (rifles.Count == 0) continue;
                Assert.Equal(new[] { "KONRIFthrow_bk_p", "KONRIFthrow_fw_p" }, rifles);
                rifle.Add(c.Name);
            }
            Assert.Equal(31, rifle.Count);
            Assert.Contains("konoko_generic", rifle);
            Assert.Contains("red_easy_1", rifle);
            Assert.DoesNotContain("striker_easy_1", rifle);
            Assert.True(classes > 100, $"{group.Key}: {classes} classes");
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Every_throw_pair_puts_both_fighters_on_one_floor_and_turns_the_victim_by_0_or_180_degrees()
    {
        int pairs = 0;
        var seen = new HashSet<(string, string)>();
        foreach (var (set, _, c) in PlacedClasses())
        foreach (var thrower in c.Moves.Animations.Where(a => a.Throw is not null))
        {
            if (!seen.Add((set, thrower.Name))) continue;
            var info = thrower.Throw!;
            Assert.True(MathF.Abs(info.Angle) < 1e-4f || MathF.Abs(info.Angle - MathF.PI) < 1e-4f, $"{set} {thrower.ShortName}: angle {info.Angle}");
            var target = c.Moves.Animations.FirstOrDefault(a => a.Type == info.TargetType && a.Varient == thrower.Varient);
            if (target is null) continue;   // e.g. a disarm whose target needs the victim's weapon varient (milestone 4b)
            Assert.True(MathF.Abs(info.Position.Y - (target.Heights[0] - thrower.Heights[0])) < 1e-3f,
                $"{set} {thrower.ShortName}: y {info.Position.Y}, heights {target.Heights[0]} − {thrower.Heights[0]}");
            pairs++;
        }
        Assert.True(pairs > 40, $"only {pairs} throw pairs checked");
    }

    /// <summary>
    /// Placed classes with no standing punch or kick (civilian women, Shinatama, the zombie Shinzom): they spar by moving
    /// and blocking only (a documented fallback; the same in AE and vanilla).
    /// </summary>
    private static readonly string[] NoAttackClasses =
        { "SH_dream_lab", "SH_generic", "Shinzom_generic", "bdfem_1", "bdfem_2", "bdfem_3", "bdfem_4" };

    /// <summary>Every (state, type) the reaction, block and death rules can ask for (combat.md §4–5, §7).</summary>
    private static readonly (S State, T Type)[] Reactions =
    {
        (S.Standing, T.HitHead), (S.Standing, T.HitBody), (S.Standing, T.HitFoot), (S.Standing, T.HitHeadBehind),
        (S.Standing, T.HitBodyBehind), (S.Standing, T.HitFootBehind), (S.Standing, T.KnockdownHead), (S.Standing, T.KnockdownBody),
        (S.Standing, T.KnockdownFoot), (S.Standing, T.KnockdownHeadBehind), (S.Standing, T.KnockdownBodyBehind),
        (S.Standing, T.KnockdownFootBehind), (S.Standing, T.Stagger), (S.Standing, T.StaggerBehind), (S.Standing, T.Block),
        (S.Crouch, T.HitCrouch), (S.Crouch, T.Block), (S.FallenBack, T.HitFallen), (S.FallenFront, T.HitFallen),
        (S.FallenBack, T.Stand), (S.FallenFront, T.Stand), (S.Falling, T.LandDead),
    };

    /// <summary>Each distinct class once per data set.</summary>
    private static IEnumerable<(string Set, CombatClass Class)> EveryPlacedClass()
    {
        var seen = new HashSet<(string, string)>();
        foreach (var (set, _, c) in PlacedClasses())
            if (seen.Add((set, c.Name))) yield return (set, c);
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Every_placed_class_has_every_reaction_get_up_and_death_the_rules_ask_for()
    {
        var noAttacks = new SortedSet<string>(StringComparer.Ordinal);
        int classes = 0;
        foreach (var (set, c) in EveryPlacedClass())
        {
            classes++;
            var missing = Reactions.Where(r => c.Moves.Candidates(r.State, r.Type, AnimationVarient.Combat).Count == 0)
                .Select(r => $"{r.State}/{r.Type}").ToList();
            foreach (var fallen in new[] { S.FallenBack, S.FallenFront })
                if (!SparringBrain.GetupOrder.Any(t => c.Moves.Candidates(fallen, t, AnimationVarient.Combat).Count > 0))
                    missing.Add($"{fallen}/get-up");
            Assert.True(missing.Count == 0, $"{set} {c.Name}: no {string.Join(", ", missing)}");
            if (c.Moves.Candidates(S.Standing, T.Punch, AnimationVarient.Combat).Count == 0
                && c.Moves.Candidates(S.Standing, T.Kick, AnimationVarient.Combat).Count == 0)
                noAttacks.Add(c.Name);
        }
        Assert.Equal(NoAttackClasses, noAttacks);
        Assert.True(classes >= 200, $"{classes} classes in both sets");
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Every_placed_class_spars_with_Konoko_both_get_hurt_and_they_never_overlap()
    {
        var konoko = new Dictionary<string, CombatClass>();
        foreach (var (set, c) in EveryPlacedClass().ToList())
        {
            if (!konoko.ContainsKey(set))
            {
                using var data = GameData.Open(RealData.DataSets().First(s => s.Set == set).Folder);
                konoko[set] = CombatClassLoader.LoadPlaced(data, 1).First(k => k.Name == "konoko_generic");
            }
            var world = new CombatWorld(BoxCollisionWorld.Flat());
            var k = world.Spawn(FighterSetup.From(konoko[set]), Vector3.Zero, 0, IdleBrain.Instance, team: 0);
            var p = world.Spawn(FighterSetup.From(c), new Vector3(0, 0, 40), MathF.PI,
                new SparringBrain(new SparringSettings { Aggression = 1, Seed = 2 }), team: Teams.Syndicate, health: 1000);
            // Konoko keeps attacking (jab, jab, jab, then a sweep), so she is not always in her blocking stance.
            k.Brain = new DelegateBrain((w, _) =>
            {
                int t = w.Tick % 90;
                return new CombatIntent(new MovementIntent(Vector2.Zero, Crouch: t == 60), Punch: t is 0 or 10 or 30, Kick: t == 60, Target: p);
            });
            float closest = float.MaxValue;
            for (int i = 0; i < 1200; i++)
            {
                world.Step();
                if (k.Collides && p.Collides) closest = MathF.Min(closest, Vector2.Distance(k.Ground, p.Ground));
            }
            string where = $"{set} {c.Name}: Konoko {k.Health}, partner {p.Health}/1000, closest {closest:0.00}";
            Assert.True(p.Health < 1000, where);
            Assert.True(k.Health < 200 || NoAttackClasses.Contains(c.Name), where);
            Assert.True(closest >= 7f - 0.01f, where);
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Every_placed_class_spars_armed_with_its_placement_weapon()
    {
        // R-AIWeapon on the data: every class placed with a weapon holds that weapon with one shot left and one spare
        // clip and cell, 45 units from Konoko on a flat floor (inside every real weapon's shooting band); Konoko fires
        // an endless w1_tap at its chest. The partner must fire, reload and be hurt by her shots. Barabus's w11_ba1
        // (BarabbasWeapon) never reloads: it starts full and must fire twice.
        int runs = 0;
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var armory = Armory.Load(data);
            var weapons = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (int level in data.LevelNumbers)
            {
                using var files = data.OpenLevel(level);
                foreach (var placement in PlacementLoader.Read(files.Level).Where(p => p.HasWeapon && armory.Find(p.Weapon) is not null))
                    weapons.TryAdd(placement.ClassName, placement.Weapon);
            }
            var konoko = CombatClassLoader.LoadPlaced(data, 1).First(k => k.Name == "konoko_generic");
            foreach (var (_, c) in EveryPlacedClass().Where(x => x.Set == set && weapons.ContainsKey(x.Class.Name)))
            {
                runs++;
                var world = new CombatWorld(BoxCollisionWorld.Flat(), null, armory.Particles);
                var k = world.Spawn(FighterSetup.From(konoko), Vector3.Zero, 0, IdleBrain.Instance, team: 0, health: 100000);
                var p = world.Spawn(FighterSetup.From(c), new Vector3(0, 0, 45), MathF.PI,
                    new SparringBrain(new SparringSettings { Aggression = 1, Seed = 2 }), team: Teams.Syndicate, health: 100000);
                k.Arm(armory.Create("w1_tap", infiniteAmmo: true));
                var weaponClass = armory.Find(weapons[c.Name])!;
                bool reloads = (weaponClass.Data.Flags & WeaponFlags.BarabbasWeapon) == 0;
                int lastShot = weaponClass.Data.Slots.Where(s => s.IsShot && s.TriggeredBy != 1).Max(s => s.UsedAmmo);
                var gun = new Weapon(weaponClass, reloads ? lastShot : weaponClass.Data.MaxShots);
                p.Arm(gun);
                p.Inventory.Clips = p.Inventory.Cells = 1;
                k.Brain = new DelegateBrain((_, _) =>
                {
                    Span<Sphere> spheres = stackalloc Sphere[Bones.Count];
                    p.Shape.Spheres(p.Controller, spheres);
                    return new CombatIntent(MovementIntent.None, Target: p, Fire: true, AimPoint: spheres[(int)Bone.Chest].Center);
                });
                int hurt = 0;
                for (int i = 0; i < 900; i++)
                {
                    world.Step();
                    hurt += world.Shots.Where(s => s.Owner == k && s.Victim == p).Sum(s => s.Damage);
                }
                string where = $"{set} {c.Name} with {weaponClass.Name}: shots {gun.ShotsFired}, magazine {gun.Magazine}, "
                               + $"spares {p.Inventory.Clips + p.Inventory.Cells}, hurt {hurt}";
                Assert.True(gun.ShotsFired >= 2, where);                           // the last round, then after the reload
                Assert.True(p.Inventory.Clips + p.Inventory.Cells == (reloads ? 1 : 2), where);   // one of the two spares spent
                Assert.True(hurt > 0, where);
            }
        }
        Assert.Equal(56 * RealData.DataSets().Count(), runs);   // 56 classes are placed armed in each set
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void The_players_shots_during_a_punch_follow_the_swung_barrel()
    {
        static float Degrees(Vector3 a, Vector3 b) =>
            MathF.Acos(Math.Clamp(Vector3.Dot(Vector3.Normalize(a), Vector3.Normalize(b)), -1, 1)) * 180 / MathF.PI;
        // Playtest 4 (weapons.md R-AimPoint, R-FireGate): Konoko holds w2_sap's trigger through a punch; every shot in
        // the move leaves along the barrel as the punch swings it, far off the aim.
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var armory = Armory.Load(data);
            var konoko = CombatClassLoader.LoadPlaced(data, 1).First(k => k.Name == "konoko_generic");
            var world = new CombatWorld(BoxCollisionWorld.Flat(), null, armory.Particles);
            var brain = new PlayerBrain();
            var k = world.Spawn(FighterSetup.From(konoko), Vector3.Zero, 0, brain, team: 0);
            k.Arm(armory.Create("w2_sap", infiniteAmmo: true));
            var eye = new Vector3(0, 18, -25);
            var aim = new AimRay(eye, Vector3.Normalize(new Vector3(0, 14, 300) - eye));
            brain.Input = new PlayerInput(0, 0, MathF.PI, Aim: aim);
            for (int i = 0; i < 90; i++) world.Step();
            var steady = k.Barrel()!.Value.Direction;
            brain.Input = brain.Input with { Punch = true };
            world.Step();
            brain.Input = brain.Input with { Punch = false, Fire = true };
            int shots = 0;
            float swung = 0;
            for (int i = 0; i < 40; i++)
            {
                world.Step();
                if (!k.Controller.Animation.IsAttack || k.LastFire.Shots == 0) continue;
                shots++;
                var weapon = k.Weapon!;
                var bolt = weapon.SlotParticles[weapon.BarrelSlot]!.Emitters[0].LastEmitted!;
                var barrel = k.Barrel()!.Value.Direction;
                swung = MathF.Max(swung, Degrees(barrel, steady));
                // The shot's slot frame is the barrel ray (the laser's) of its tick: the barrel now differs by the recoil
                // this shot added and the recoil overlay it started (< 1.5°), the bolt by w2's emitter spread too (< 6°),
                // while the punch swings the barrel 40–90° off the aim.
                var slot = weapon.SlotParticles[weapon.BarrelSlot]!;
                Assert.True(Degrees(slot.Forward, barrel) < 1.5f, $"{set}: shot {shots} slot");
                Assert.True(Degrees(bolt.Velocity, barrel) < 6, $"{set}: shot {shots} bolt");
            }
            Assert.True(shots >= 2, $"{set}: {shots} shots during the punch");
            Assert.True(swung > 30, $"{set}: the punch swings the barrel {swung}°");
        }
    }

    [RealDataFact(RealData.AeVar)]
    public void A_player_aiming_by_the_crosshair_hits_with_every_weapon_as_an_ai_turned_shot_does()
    {
        // Playtest 4 (R-AimPoint, R-AiAimTurn): Konoko fires one shot at a konoko 40 units ahead, as the player (the shot
        // leaves along the barrel; the aim is moved by 0.3 of the barrel's error to the chest each tick, as a player
        // brings the crosshair onto him) and as an AI (the shot turns to the chest). Every weapon hurts him as much,
        // except w9_scr: its swarm homes on him by itself and hurts by where its fragments land, which swings several
        // times either way with the tick it is fired on (measured: 22–134 against 31–70 before R-EmitFirst, 157–790
        // after, the same particle counts), so it only has to hurt him both ways.
        var (_, folder) = RealData.DataSets().First();
        using var data = GameData.Open(folder);
        var armory = Armory.Load(data);
        var konoko = CombatClassLoader.LoadPlaced(data, 1).First(k => k.Name == "konoko_generic");
        foreach (var name in new[] { "w1_tap", "w2_sap", "w3_phr", "w4_psm", "w5_sbg", "w6_vdg", "w7_scc", "w8_mbo", "w9_scr", "w11_ba1" })
        {
            int Hurt(bool player)
            {
                var world = new CombatWorld(BoxCollisionWorld.Flat(), null, armory.Particles);
                var target = world.Spawn(FighterSetup.From(konoko), new Vector3(0, 0, 40), MathF.PI, IdleBrain.Instance, team: 1, health: 100000);
                Vector3 Chest()
                {
                    Span<Sphere> s = stackalloc Sphere[Bones.Count];
                    target.Shape.Spheres(target.Controller, s);
                    return s[(int)Bone.Chest].Center;
                }
                bool fire = false;
                var brain = new PlayerBrain();
                IBrain b = player ? brain : new DelegateBrain((_, _) => new CombatIntent(MovementIntent.None, Fire: fire, AimPoint: Chest()));
                var k = world.Spawn(FighterSetup.From(konoko), Vector3.Zero, 0, b, team: 0, health: 100000);
                k.Arm(armory.Create(name, infiniteAmmo: true));
                var eye = new Vector3(3, 18, -20);
                float yawOff = 0, pitchOff = 0;
                int hurt = 0;
                for (int t = 0; t < 400; t++)
                {
                    var line = Vector3.Normalize(Chest() - eye);
                    float yaw = MathF.Atan2(-line.X, -line.Z) + yawOff, pitch = MathF.Asin(line.Y) + pitchOff;
                    fire = t == 150;
                    brain.Input = new PlayerInput(0, 0, MathF.PI, Fire: fire,
                        Aim: new AimRay(eye, new Vector3(-MathF.Sin(yaw) * MathF.Cos(pitch), MathF.Sin(pitch), -MathF.Cos(yaw) * MathF.Cos(pitch))));
                    world.Step();
                    if (k.Barrel() is { } barrel)
                    {
                        var to = Vector3.Normalize(Chest() - barrel.Origin);
                        yawOff += 0.3f * (MathF.Atan2(-to.X, -to.Z) - MathF.Atan2(-barrel.Direction.X, -barrel.Direction.Z));
                        pitchOff += 0.3f * (MathF.Asin(to.Y) - MathF.Asin(barrel.Direction.Y));
                    }
                    hurt += world.Shots.Where(s => s.Victim == target).Sum(s => s.Damage);
                }
                return hurt;
            }
            int asPlayer = Hurt(player: true), asAi = Hurt(player: false);
            Assert.True(asAi > 0 && (name == "w9_scr" ? asPlayer > 0 : asPlayer >= 0.75f * asAi), $"{name}: player {asPlayer}, AI-turned {asAi}");
        }
    }

    [RealDataFact(RealData.AeVar)]
    public void Konokos_real_combos_and_special_moves_follow_the_survey_oracles()
    {
        List<string> Play(Func<int, CombatIntent> script, int ticks)
        {
            var world = new CombatWorld(BoxCollisionWorld.Flat());
            var k = world.Spawn(FighterSetup.From(Level1.Value.Konoko), Vector3.Zero, 0, new DelegateBrain((w, _) => script(w.Tick)));
            var played = new List<string>();
            for (int i = 0; i < ticks; i++)
            {
                world.Step();
                played.Add(k.Controller.Animation.ShortName);
            }
            return played;
        }
        static CombatIntent Press(bool kick = false, Vector2 direction = default, bool crouch = false, bool jump = false) =>
            new(new MovementIntent(direction, Crouch: crouch, Jump: jump), Punch: !kick, Kick: kick);
        static CombatIntent Hold(Vector2 direction = default, bool crouch = false) => new(new MovementIntent(direction, Crouch: crouch));
        static List<string> Chain(List<string> played) => played.Distinct().Where(n => n.StartsWith("KONCOM")).ToList();
        var north = new Vector2(0, 1);

        var pp = Play(t => t is 1 or 6 ? Press() : CombatIntent.None, 40);
        Assert.Equal(17, pp.IndexOf("KONCOMcomb_p_p") + 1);                                   // at the jab's end, linked
        Assert.Equal(new[] { "KONCOMcomb_p", "KONCOMcomb_p_p", "KONCOMcomb_p_p_p" },
            Chain(Play(t => t is 1 or 10 or 25 ? Press() : CombatIntent.None, 100)).Take(3));
        Assert.Contains("KONCOMcomb_p_p_k", Play(t => t is 1 or 10 ? Press() : t == 25 ? Press(kick: true) : CombatIntent.None, 120));
        Assert.Equal(new[] { "KONCOMcomb_k", "KONCOMcomb_k_k", "KONCOMcomb_k_k_k" },
            Chain(Play(t => t is 1 or 20 or 45 ? Press(kick: true) : CombatIntent.None, 140)).Take(3));
        Assert.Contains("KONCOMcomb_k_k_kfw", Play(t => t is 1 or 20 ? Press(kick: true) : t == 45 ? Press(kick: true, north) : CombatIntent.None, 160));
        Assert.Equal("KONCOMpunch_fw", Play(t => t == 1 ? Press(direction: north) : Hold(north), 2)[0]);
        Assert.Contains("KONCOMpunch_heavy", Play(t => t <= 30 ? Hold(crouch: true) : t == 32 ? Press() : CombatIntent.None, 40));
        Assert.Contains("KONCOMkick_low1", Play(t => t == 3 ? Press(kick: true, crouch: true) : Hold(crouch: true), 6));
        Assert.Contains("KONOKOjump_fw_crouch",
            Play(t => t < 40 ? Hold(north) : t == 40 ? Press(kick: false, north, jump: true) with { Punch = false }
                : t == 50 ? new CombatIntent(new MovementIntent(north, Crouch: true)) : Hold(north), 60));
    }
}
