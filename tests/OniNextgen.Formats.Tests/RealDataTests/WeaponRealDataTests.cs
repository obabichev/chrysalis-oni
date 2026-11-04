using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Game.Controls;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.RealDataTests;

/// <summary>
/// The 12 weapon classes of both data sets on our engine (docs/formats/weapons.md §1.1, particles.md §2.4, §9): the
/// armory loads, and every real weapon held at a fixed grip fires its own particle classes at a synthetic fighter on a
/// flat floor and hurts it; every level's placed weapons and power-ups go into a world and its characters are armed
/// (§5.2).
/// </summary>
public class WeaponRealDataTests
{
    /// <summary>The ten weapons that are placed or carried (w10_sni and w12_ba2 never are).</summary>
    public static readonly string[] Real =
        { "w1_tap", "w2_sap", "w3_phr", "w4_psm", "w5_sbg", "w6_vdg", "w7_scc", "w8_mbo", "w9_scr", "w11_ba1" };

    /// <summary>The weapon's X (barrel) along world +Z, its Y along +X, its Z up, the grip at chest height above the origin.</summary>
    private static readonly Matrix4x4 Grip = new(0, 0, 1, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 10, 0, 1);

    private static IEnumerable<(string Set, Armory Armory)> Armories()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            yield return (set, Armory.Load(data));
        }
    }

    /// <summary>A shooter at the origin facing +Z holding <paramref name="name"/> (live), and a victim <paramref name="distance"/> ahead facing her.</summary>
    private static (CombatDriver Driver, Fighter Shooter, Fighter Victim, Weapon Weapon) Range(Armory armory, string name,
        float distance = 40)
    {
        var d = new CombatDriver(null, null, armory.Particles);
        var shooter = d.Add(Vector3.Zero, 0);
        var victim = d.Add(new Vector3(0, 0, distance), MathF.PI, team: Teams.Syndicate);
        var weapon = armory.Create(name);
        weapon.Attach(d.World.Particles, shooter);
        weapon.SetLive(true);
        return (d, shooter, victim, weapon);
    }

    /// <summary>Steps the weapon (aimed at the victim's chest) and then the world, <paramref name="ticks"/> times; the shots that hurt someone.</summary>
    private static List<ShotEvent> Fire(CombatDriver d, Weapon weapon, int ticks, Func<int, WeaponInput> input)
    {
        var shots = new List<ShotEvent>();
        var aim = new Vector3(0, 10, d.World.Fighters[1].Position.Z);
        for (int t = 0; t < ticks; t++)
        {
            weapon.Step(input(t), Grip, aim);
            d.World.Step();
            shots.AddRange(d.World.Shots);
        }
        return shots;
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Armory_loads_every_weapon_and_the_reachable_particles()
    {
        var missing = new[] { "w2_sap_e04", "w6_vdg_e02", "w7_scc_e05" };
        foreach (var (set, armory) in Armories())
        {
            Assert.Equal(12, armory.Weapons.Count);
            Assert.Equal(160, armory.Particles.Classes.Count);
            Assert.Equal(4, armory.Particles.Warnings.Count);
            foreach (var w in armory.Weapons.Values)
            {
                foreach (var slot in w.Data.Slots)
                    Assert.True(missing.Contains(slot.ClassName) == (armory.Particles.Find(slot.ClassName) is null),
                        $"{set} {w.Name} slot {slot.ClassName}");
                var weapon = armory.Create(w.Name);
                Assert.Equal(w.Data.MaxShots, weapon.Magazine);
            }
            Assert.Equal(5, armory.Create("w1_tap", 50).Magazine);
        }
    }

    /// <summary>R-OurSight: the five carried weapons whose class names no crosshair texture, in both sets; they draw our own.</summary>
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void The_data_gives_five_weapons_no_crosshair()
    {
        foreach (var (set, armory) in Armories())
        {
            var none = Real.Where(name => armory.Create(name).Class.Crosshair is null).ToArray();
            Assert.Equal(new[] { "w4_psm", "w5_sbg", "w6_vdg", "w9_scr", "w11_ba1" }, none);
            foreach (string name in Real)
                Assert.Equal(armory.Create(name).Class.Crosshair is null, BarrelFraming.DrawsOurSight(armory.Create(name).Class.Crosshair is not null));
        }
    }

    /// <summary>R-OurSight: the SBG's arc sight marks where its ball first lands, not the straight barrel ray 30 units further on.</summary>
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void The_arc_sight_marks_where_the_superball_lands()
    {
        foreach (var (set, armory) in Armories())
        {
            var (d, shooter, _, weapon) = Range(armory, "w5_sbg", distance: 4000);
            Assert.Equal(new[] { "w5_sbg" }, Real.Where(n => armory.Create(n).Class.Data.FiringModes[0].ProjectileGravity > 0));
            var mode = weapon.Class.Data.FiringModes[0];
            var ray = weapon.Barrel(Grip)!.Value;
            var (mark, _) = d.World.AimArc(ray, mode.ProjectileSpeed, mode.ProjectileGravity, shooter);
            var straight = d.World.Aim(ray, shooter).Point;
            Assert.Equal(0, mark.Y, 1);   // on the floor; the barrel ray never meets it
            Assert.True(Vector3.Distance(straight, mark) > 1000, $"{set} straight {straight} arc {mark}");

            Particle? ball = null;
            float lowest = float.MaxValue, landedZ = 0;
            for (int t = 0; t < 300; t++)
            {
                Fire(d, weapon, 1, tick => new WeaponInput(tick == 0 && t == 0));
                ball ??= d.World.Particles.Particles.FirstOrDefault(p => p.Alive && p.Class.Name == "w5_sbg_p01");
                if (ball is not { Alive: true } || ball.Position.Y >= lowest) break;   // it bounced
                (lowest, landedZ) = (ball.Position.Y, ball.Position.Z);
            }
            Assert.True(ball is not null && lowest < 3, $"{set}: the ball's lowest {lowest}");
            Assert.True(Math.Abs(mark.Z - landedZ) < 6, $"{set}: the mark at z {mark.Z}, the ball landed at z {landedZ}");
        }
    }

    /// <summary>What a weapon still draws or emits at her hand: its visible slots that draw by themselves and its running emitters.</summary>
    private static List<string> EffectsOn(Weapon weapon) =>
        weapon.SlotParticles.Where(p => p is not null).SelectMany(p =>
        {
            bool drawn = !p!.Hidden && (p.Class.Data.Flags2 & ParticleFlags2.Invisible) == 0
                && p.Class.Display is not (ParticleDisplayType.Contrail or ParticleDisplayType.OrientedContrail);   // a contrail draws only to what it emitted
            return (drawn ? new[] { p.Class.Name + " drawn" } : Array.Empty<string>())
                .Concat(p.Emitters.Any(e => e.On) ? new[] { p.Class.Name + " emitting" } : Array.Empty<string>());
        }).ToList();

    /// <summary>R-HolsteredFx: a shot, put away during its cooldown, the cooldown runs out: nothing is left at her hand; drawn again it is back.</summary>
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Every_real_weapon_shows_no_effect_while_holstered_and_shows_them_again_when_drawn()
    {
        foreach (var (set, armory) in Armories())
            foreach (string name in Real)
            {
                var (d, _, _, weapon) = Range(armory, name);
                Fire(d, weapon, 5, _ => default);
                var drawn = EffectsOn(weapon);
                Fire(d, weapon, 2, t => new WeaponInput(t == 0));
                weapon.SetLive(false);
                Assert.Empty(EffectsOn(weapon).Select(e => $"{set} {name} at the holster: {e}"));
                Fire(d, weapon, 700, _ => default);
                Assert.Empty(EffectsOn(weapon).Select(e => $"{set} {name} after the cooldown: {e}"));
                weapon.SetLive(true);
                Fire(d, weapon, 1, _ => default);
                foreach (string effect in drawn) Assert.Contains(effect, EffectsOn(weapon));
            }
    }

    /// <summary>R-HolsteredFx: the mercury bow's empty reload arms its charge timer (DelayStart); a holster before it runs out must stop it.</summary>
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void A_weapon_holstered_during_an_empty_reload_stays_dark()
    {
        foreach (var (set, armory) in Armories())
            foreach (string name in Real.Where(n => (armory.Create(n).Class.Data.Flags & WeaponFlags.BarabbasWeapon) == 0))
            {
                var (d, _, _, weapon) = Range(armory, name);
                for (int t = 0; t < 40000 && !weapon.Empty; t++) Fire(d, weapon, 1, _ => new WeaponInput(t % 20 < 10));
                Assert.True(weapon.Empty, name);
                Fire(d, weapon, 700, _ => default);
                Assert.True(weapon.BeginReload(), name);
                Fire(d, weapon, 5, _ => default);
                weapon.CancelReload();
                weapon.SetLive(false);
                Fire(d, weapon, 400, _ => default);
                Assert.Empty(EffectsOn(weapon).Select(e => $"{set} {name}: {e}"));
            }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Every_real_weapon_fires_a_damaging_shot_on_a_box_range()
    {
        foreach (var (set, armory) in Armories())
            foreach (string name in Real)
            {
                // The scram cannon's ring of darts (9°) passes beside a stick figure 40 units away: point-blank for it.
                var (d, _, victim, weapon) = Range(armory, name, name == "w7_scc" ? 12 : 40);
                bool repeats = (weapon.Class.Data.Flags & (WeaponFlags.Automatic | WeaponFlags.DrainAmmo)) != 0;
                // Automatic weapons are held, the others pulled for one tick (an SBG ball released at once is primed).
                var shots = Fire(d, weapon, 600, t => new WeaponInput(repeats ? t % 150 < 140 : t % 150 == 0));
                Assert.True(weapon.ShotsFired > 0, $"{set} {name} never fired");
                Assert.True(weapon.Magazine < weapon.Class.Data.MaxShots, $"{set} {name} spent no ammo");
                Assert.True(victim.Health < victim.MaxHealth, $"{set} {name}: the victim was not hurt");
                Assert.Contains(shots, s => s.Victim == victim && armory.Particles.Find(s.ParticleClass) is not null);
                Assert.Empty(d.World.Particles.Warnings.Skip(armory.Particles.Warnings.Count));
            }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Wave_motion_cannon_charges_75_ticks_then_beams()
    {
        // w11_ba1 fire1: the w12_ba2_e03 charge slot starts (and shows) at the pull, the w12_ba2_e02 beam slot after its
        // DelayBeforeFiring of 75 ticks, when the first Pulse also stops the charge; the beam's w12_ba2_p01 particles
        // (MinorKnockdown) hit the victim. fire2: one w11_ba1_p01 grenade whose blast blows her up.
        foreach (var (set, armory) in Armories())
        {
            var (d, _, victim, weapon) = Range(armory, "w11_ba1");
            var charge = weapon.SlotParticles[1]!;
            Assert.Equal("w12_ba2_e03", charge.Class.Name);
            Fire(d, weapon, 10, _ => new WeaponInput(true));
            Assert.False(charge.Hidden);
            int firstBeam = -1;
            var shots = Fire(d, weapon, 200, t =>
            {
                if (firstBeam < 0 && d.World.Particles.Particles.Any(p => p.Class.Name == "w12_ba2_p01")) firstBeam = t + 10 - 1;
                return new WeaponInput(true);
            });
            Assert.Equal(77, firstBeam);   // Start at 75; the beam emitter's 2.4-tick interval (R-EmitAccum) emits on 77
            Assert.True(charge.Hidden);
            Assert.Equal(17, weapon.Magazine);
            Assert.Contains(shots, s => s.ParticleClass == "w12_ba2_p01" && s.Type == ParticleDamageType.MinorKnockdown && s.Victim == victim);

            var (d2, _, victim2, launcher) = Range(armory, "w11_ba1");
            var blasts = Fire(d2, launcher, 300, t => new WeaponInput(false, AltFire: t == 0));
            Assert.Equal(19, launcher.Magazine);
            Assert.Contains(blasts, s => s.ParticleClass == "w11_ba1_p01" && s.Type == ParticleDamageType.Blownup && s.Victim == victim2);
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Every_level_places_its_items_and_arms_its_characters()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var armory = Armory.Load(data);
            int weapons = 0, powerUps = 0, armed = 0;
            var playerArmed = new SortedSet<int>();
            foreach (int n in data.LevelNumbers)
            {
                using var file = InstanceFile.Open(data.FilePath(n));
                var w = PlacementLoader.ReadWeapons(file);
                var p = PlacementLoader.ReadPowerUps(file);
                var d = new CombatDriver(null, null, armory.Particles);
                LevelItems.Populate(d.World, w, p, armory);
                var items = d.World.Items;
                Assert.Equal(w.Count + p.Count, items.Count);
                Assert.Equal(w.Count + p.Count, items.Count(i => i.Collectable));   // every power-up kind (milestone 5a)
                Assert.All(items, i => Assert.True(float.IsPositiveInfinity(i.FadeLeft), $"{set} level {n} {i}"));
                Assert.All(items.Where(i => i.Weapon is not null), i => Assert.Equal(i.Weapon!.Class.Data.MaxShots, i.Weapon.Magazine));
                foreach (var c in PlacementLoader.Read(file))
                {
                    var f = d.Add(c.Position, 0, floorSearch: null);
                    armory.Equip(f, c, c.IsPlayer);
                    if (c.HasWeapon)
                    {
                        armed++;
                        Assert.Equal(c.Weapon, f.Weapon!.Class.Name);
                        Assert.Equal(Weapon.StartingMagazine(f.Weapon.Class.Data, c.AmmoPercentage), f.Weapon.Magazine);
                        Assert.True(f.Armed);
                        if (c.IsPlayer) playerArmed.Add(n);
                    }
                    else Assert.Null(f.Weapon);
                    Assert.Equal(c.IsPlayer ? Math.Min(c.SpareClips, Inventory.Cap) : c.SpareClips, f.Inventory.Clips);
                    Assert.Equal(c.IsPlayer ? Math.Min(c.SpareCells, Inventory.Cap) : c.SpareCells, f.Inventory.Cells);
                    Assert.Equal(c.IsPlayer ? Math.Min(c.SpareHypos, Inventory.Cap) : c.SpareHypos, f.Inventory.Hypos);
                    Assert.Equal(c.HasLsi, f.Inventory.Lsi);
                    d.World.Remove(f);
                }
                Assert.DoesNotContain(d.World.Particles.Particles, x => x.IsSlot);
                weapons += w.Count;
                powerUps += p.Count;
            }
            Assert.Equal((16, 143, 348), (weapons, powerUps, armed));
            Assert.Equal(new[] { 2, 3, 4, 18 }, playerArmed);

            var player = PlayerLoader.Load(data, 3)!;
            Assert.Equal(("w3_phr", 12), (Assert.Single(player.Weapons).WeaponClass, player.PowerUps.Count));
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void W12_ba2_fires_nothing_that_hurts()
    {
        // w12_ba2 (never placed or carried): its slot's Pulse makes one hidden w12_ba2_e03, and nothing ever sends that
        // particle Start or turns on its beam emitter (events go to the slots only), so no beam particle is made.
        foreach (var (set, armory) in Armories())
        {
            var (d, _, victim, weapon) = Range(armory, "w12_ba2");
            Fire(d, weapon, 120, t => new WeaponInput(t < 60));
            Assert.Equal(1, weapon.ShotsFired);
            var made = Assert.Single(d.World.Particles.Particles, p => p.Class.Name == "w12_ba2_e03");
            Assert.True(made.Hidden);
            Assert.DoesNotContain(d.World.Particles.Particles, p => p.Class.Name.StartsWith("w12_ba2_p", StringComparison.Ordinal));
            Assert.Equal(victim.MaxHealth, victim.Health);
        }
    }
}
