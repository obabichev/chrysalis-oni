using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using Xunit.Abstractions;

namespace OniNextgen.Formats.Tests.RealDataTests;

/// <summary>
/// R-HeldBeam (weapons.md §7), both sets: in the player's hands the wave motion cannon's beam stays on while fire1 is held,
/// on the real classes, with her real animations and the player's brain: charge, one unbroken beam, cells at the data's
/// rate, a tail, and the ways it ends. Other holders keep the data's single beam.
/// </summary>
public class HeldBeamRealDataTests(ITestOutputHelper output)
{
    /// <summary>The tick of the pull's first shot: DelayBeforeFiring.</summary>
    private const int Charge = 75;

    private sealed class Cues : ISoundSink
    {
        public readonly List<SoundCue> All = new();
        public void Cue(SoundCue cue) => All.Add(cue);
    }

    private sealed record Rig(string Set, LevelWorld World, Fighter K, Weapon Weapon, Armory Armory, Cues Cues)
    {
        public Particle Beam => Weapon.SlotParticles[0]!;
        public Particle ChargeUp => Weapon.SlotParticles[1]!;
        public int Live(string name) => World.Combat.Particles.Particles.Count(p => p.Alive && p.Class.Name == name);

        /// <summary>One tick with the trigger as given.</summary>
        public void Tick(bool fire, bool drop = false, float yaw = 0)
        {
            World.PlayerBrain.Input = new PlayerInput(0, 0, yaw, Fire: fire, DropWeapon: drop);
            World.Step();
        }
    }

    /// <summary>Konoko on a flat level 1 with the player's brain, the cannon drawn, standing still for a moment.</summary>
    private static IEnumerable<Rig> Rigs(int magazine = 20)
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var armory = Armory.Load(data);
            using var level = LevelDataLoader.Load(data, 1, armory);
            var collision = BoxCollisionWorld.Flat(level.Player!.Placement.Position.Y);
            var world = new LevelWorld(level, collision, collision, new LevelWorldOptions { Scripts = false });
            world.Start();
            var k = world.Player!;
            var weapon = new Weapon(armory.Weapons["w11_ba1"], magazine);
            k.Arm(weapon);
            var cues = new Cues();
            world.Combat.Particles.Sounds = cues;
            var rig = new Rig(set, world, k, weapon, armory, cues);
            for (int i = 0; i < 40; i++) rig.Tick(false);
            yield return rig;
        }
    }

    /// <summary>Holds the trigger for <paramref name="ticks"/> ticks from the pull.</summary>
    private static void Hold(Rig r, int ticks)
    {
        for (int t = 0; t < ticks; t++) r.Tick(true);
    }

    private static void Shoot(Rig r, string className, float speedPerTick = 15)
    {
        var barrel = r.K.Barrel()!.Value;
        var chest = r.K.Position + new Vector3(0, 10, 0);
        var from = chest + new Vector3(barrel.Direction.X, 0, barrel.Direction.Z) * 30;
        var fly = Vector3.Normalize(chest - from);
        var cls = r.World.Combat.Particles.Library.Find(className)!;
        var q = ParticleMath.Frame(fly, Vector3.UnitY);
        r.World.Combat.Particles.Create(cls, from, q, fly * speedPerTick, null);
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void The_charge_shows_and_sounds_from_the_pull()
    {
        foreach (var r in Rigs())
        {
            r.Tick(true);
            Assert.False(r.ChargeUp.Hidden);
            Assert.Contains(r.Cues.All, c => c.Name == "benrgy_fire");
            Hold(r, 30);
            Assert.True(r.Live("w12_ba2_p02") > 20, $"{r.Set}: {r.Live("w12_ba2_p02")} spirals");
            Assert.Equal(20, r.Weapon.Magazine);
            Assert.True(r.Beam.Hidden);
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void A_held_trigger_keeps_one_unbroken_beam_on_for_as_long_as_the_cells_last()
    {
        foreach (var r in Rigs())
        {
            int hiddenTicks = 0, on = 0, gap = 0, maxGap = 0;
            Hold(r, Charge + 1);   // the shot's tick
            Assert.Equal(17, r.Weapon.Magazine);
            int emitted = 0;
            Particle? last = null;
            for (int t = Charge + 1; t < 340; t++)
            {
                r.Tick(true);
                on++;
                if (r.Beam.Hidden) hiddenTicks++;
                if (r.Beam.Emitters[0].LastEmitted is { } newest && newest != last)
                {
                    last = newest;
                    emitted++;
                    maxGap = Math.Max(maxGap, gap);
                    gap = 0;
                }
                else gap++;
            }
            int starts = r.Cues.All.Count(c => c.Kind == SoundCueKind.AmbientStart && c.Name == "benrgy_fly");
            output.WriteLine($"{r.Set}: mag {r.Weapon.Magazine}, emitted {emitted} in {on}, max gap {maxGap}");
            Assert.Equal(0, hiddenTicks);
            Assert.Equal(1, starts);   // the sound never restarts
            Assert.DoesNotContain(r.Cues.All, c => c.Kind == SoundCueKind.AmbientStop && c.Name == "benrgy_fly");
            Assert.InRange(maxGap, 1, 3);   // every 2.4 ticks
            Assert.Equal(1, r.Weapon.ShotsFired);   // one shot: nothing restarts
            Assert.True(r.ChargeUp.Hidden);   // no second charge
            Assert.InRange(emitted, (int)(on / 2.4f) - 2, (int)(on / 2.4f) + 2);
            Assert.InRange(r.Weapon.Magazine, 0, 2);
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Cells_drain_at_three_per_0_71_seconds_and_the_beam_stops_when_they_are_gone()
    {
        foreach (var r in Rigs())
        {
            int firstShot = -1, off = -1;
            var levels = new List<(int Tick, int Magazine)>();
            int previous = r.Weapon.Magazine;
            for (int t = 0; t < 500 && off < 0; t++)
            {
                r.Tick(true);
                if (firstShot < 0 && r.Weapon.ShotsFired > 0) firstShot = t;
                if (r.Weapon.Magazine != previous) levels.Add((t, previous = r.Weapon.Magazine));
                if (firstShot >= 0 && r.Beam.Hidden) off = t;
            }
            output.WriteLine($"{r.Set}: shot {firstShot}, off {off}, {string.Join(" ", levels)}");
            Assert.Equal(Charge, firstShot);
            Assert.Equal(0, r.Weapon.Magazine);
            Assert.Equal(18, levels.Count);   // 3 at the shot, then one at a time
            // 20 cells at 3 per 42.6 ticks: 284 ticks of beam.
            Assert.InRange(off - firstShot, 283, 286);
            Assert.InRange(levels[1].Tick - firstShot, 42, 44);
            for (int i = 2; i < levels.Count; i++) Assert.InRange(levels[i].Tick - levels[i - 1].Tick, 14, 15);
            Assert.Single(r.Cues.All, c => c.Kind == SoundCueKind.AmbientStop && c.Name == "benrgy_fly");
            Assert.True(r.Live("w12_ba2_p01") > 0);   // the tail flies on
            int count = r.Weapon.ShotsFired;
            Hold(r, 200);
            Assert.Equal(count, r.Weapon.ShotsFired);
            Assert.True(r.Beam.Hidden);
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void A_tap_gives_one_normal_beam()
    {
        foreach (var r in Rigs())
        {
            r.Tick(true);
            int on = 0;
            for (int t = 1; t < 240; t++)
            {
                r.Tick(false);
                if (!r.Beam.Hidden) on++;
            }
            Assert.Equal(1, r.Weapon.ShotsFired);
            Assert.InRange(on, 41, 43);   // 0.71 s
            Assert.Equal(17, r.Weapon.Magazine);
            Assert.True(r.Weapon.Phase == WeaponPhase.Ready, $"{r.Weapon.Phase}");   // ready 150 ticks after the shot, as the data says
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void A_tap_on_the_last_cells_still_gives_its_beam()
    {
        // Before: the magazine under one shot's ammo stopped the firing on the shot's own tick: 3 cells for no beam.
        foreach (var r in Rigs(magazine: 5))
        {
            r.Tick(true);
            int on = 0;
            for (int t = 1; t < 150; t++)
            {
                r.Tick(false);
                if (!r.Beam.Hidden) on++;
            }
            Assert.InRange(on, 41, 43);
            Assert.Equal(2, r.Weapon.Magazine);
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Released_during_the_first_beam_it_runs_out_released_later_it_stops_at_once_with_a_tail()
    {
        foreach (var r in Rigs())
        {
            Hold(r, Charge + 10);
            int on = 0;
            for (int t = 0; t < 60; t++)
            {
                r.Tick(false);
                if (!r.Beam.Hidden) on++;
            }
            Assert.InRange(on, 31, 33);   // the rest of the 42.6 ticks
            Assert.Equal(17, r.Weapon.Magazine);
        }
        foreach (var r in Rigs())
        {
            Hold(r, Charge + 100);
            int magazine = r.Weapon.Magazine;
            Assert.False(r.Beam.Hidden);
            Assert.InRange(magazine, 12, 13);   // 3, then (100 − 42.6) / 14.2
            r.Tick(false);
            Assert.True(r.Beam.Hidden);
            Assert.True(r.Live("w12_ba2_p01") > 5);   // the tail
            Assert.Single(r.Cues.All, c => c.Kind == SoundCueKind.AmbientStop && c.Name == "benrgy_fly");
            var lastEmitted = r.Beam.Emitters[0].LastEmitted;
            for (int t = 0; t < 30; t++) r.Tick(false);
            Assert.Same(lastEmitted, r.Beam.Emitters[0].LastEmitted);   // nothing after the release
            Assert.Equal(magazine, r.Weapon.Magazine);
            // The data's gap between a beam's end and the next: 150 − 42.6 ticks, then the 75 ticks' charge.
            int fired = r.Weapon.ShotsFired, wait = 0;
            while (r.Weapon.ShotsFired == fired && wait++ < 400) r.Tick(true);
            Assert.InRange(wait + 31, 107 + Charge - 1, 107 + Charge + 2);
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void A_trigger_held_through_the_wait_pulls_when_the_gun_is_ready()
    {
        foreach (var r in Rigs())
        {
            r.Tick(true);
            for (int t = 1; t < Charge + 60; t++) r.Tick(false);   // a beam, its wait running
            int wait = 0;
            while (r.Weapon.ShotsFired == 1 && wait++ < 300) r.Tick(true);
            Assert.Equal(2, r.Weapon.ShotsFired);
            Assert.InRange(wait, 90 + Charge - 1, 90 + Charge + 1);   // 150 − 60 of the wait, then the charge
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Her_aim_steers_the_beam_while_held()
    {
        foreach (var r in Rigs())
        {
            Hold(r, Charge + 60);
            var before = r.Beam.Emitters[0].LastEmitted!.Velocity;
            for (int t = 0; t < 12; t++) r.Tick(true, yaw: 0.05f * (t + 1));
            var after = r.Beam.Emitters[0].LastEmitted!.Velocity;
            float turned = MathF.Acos(Math.Clamp(Vector3.Dot(Vector3.Normalize(before), Vector3.Normalize(after)), -1, 1));
            output.WriteLine($"{r.Set}: turned {turned * 57.3f:0.0}°");
            Assert.True(turned > 0.05f, $"{r.Set}: {turned}");
            Assert.False(r.Beam.Hidden);
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void The_barrel_stays_on_the_crosshair_through_the_beam()
    {
        // The Screamer recoil overlay lifted the barrel 12.7° for 35 of the beam's 42.6 ticks: the beam left the crosshair.
        foreach (var r in Rigs())
        {
            float rest = r.K.Barrel()!.Value.Direction.Y, most = 0;
            for (int t = 0; t < Charge + 60; t++)
            {
                r.Tick(true);
                most = Math.Max(most, MathF.Abs(r.K.Barrel()!.Value.Direction.Y - rest));
            }
            Assert.True(most < 0.01f, $"{r.Set}: barrel moved {most}");
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Past_its_first_length_it_hurts_at_the_data_s_rate()
    {
        // The gun at a fixed grip, aimed at the chest of a dummy 40 units ahead: every particle (25 a second) lands for 2–8.
        var grip = new Matrix4x4(0, 0, 1, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 10, 0, 1);
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var armory = Armory.Load(data);
            var d = new CombatDriver(null, null, armory.Particles);
            var shooter = d.Add(Vector3.Zero, 0);
            var victim = d.Add(new Vector3(0, 0, 40), MathF.PI, team: Teams.Syndicate);
            victim.Health = 100000;
            var weapon = new Weapon(armory.Weapons["w11_ba1"], 20) { HoldSustains = true };
            weapon.Attach(d.World.Particles, shooter);
            weapon.SetLive(true);
            var hits = new List<ShotEvent>();
            for (int t = 0; t < Charge + 180; t++)
            {
                weapon.Step(new WeaponInput(true), grip, new Vector3(0, 10, 40));
                d.World.Step();
                victim.Controller.Teleport(new Vector3(0, 0, 40));
                if (t >= Charge + 120) hits.AddRange(d.World.Shots);
            }
            output.WriteLine($"{set}: {hits.Count} hits in a second, {hits.Sum(h => h.Damage)} damage");
            Assert.InRange(hits.Count, 24, 26);
            Assert.All(hits, h => Assert.Equal("w12_ba2_p01", h.ParticleClass));
            Assert.All(hits, h => Assert.InRange(h.Damage, 2, 8));
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Dropping_it_mid_beam_stops_the_beam_and_its_sound()
    {
        foreach (var r in Rigs())
        {
            Hold(r, Charge + 80);
            r.Tick(true, drop: true);
            for (int t = 0; t < 60 && r.K.Weapon is not null; t++) r.Tick(true);
            Assert.Null(r.K.Weapon);
            Assert.Single(r.Cues.All, c => c.Kind == SoundCueKind.AmbientStop && c.Name == "benrgy_fly");
            int magazine = r.Weapon.Magazine;
            for (int t = 0; t < 60; t++) r.Tick(true);
            Assert.Equal(magazine, r.Weapon.Magazine);
            Assert.DoesNotContain(r.World.Combat.Particles.Particles, p => p.Alive && p.Class.Name == "w12_ba2_e02" && !p.Hidden);
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void A_cinematic_holster_mid_beam_stops_it()
    {
        foreach (var r in Rigs())
        {
            Hold(r, Charge + 80);
            r.K.ForceHolster(true);
            for (int t = 0; t < 60; t++) r.Tick(true);
            Assert.True(r.Beam.Hidden);
            Assert.Single(r.Cues.All, c => c.Kind == SoundCueKind.AmbientStop && c.Name == "benrgy_fly");
            int magazine = r.Weapon.Magazine;
            for (int t = 0; t < 60; t++) r.Tick(true);
            Assert.Equal(magazine, r.Weapon.Magazine);
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void A_bullet_stops_the_beam()
    {
        foreach (var r in Rigs())
        {
            Hold(r, Charge + 80);
            Assert.False(r.Beam.Hidden);
            int health = r.K.Health;
            Shoot(r, "w1_tap_p01");
            for (int t = 0; t < 12 && r.K.Health == health; t++) r.Tick(true);
            Assert.True(r.K.Health < health, $"{r.Set}: not hit");
            Assert.False(Reactions.Disables(r.K.Controller));   // the flinch alone does not stop a gun (R-FireGate); the beam stops anyway
            r.Tick(true);
            Assert.True(r.Beam.Hidden);
            Assert.Single(r.Cues.All, c => c.Kind == SoundCueKind.AmbientStop && c.Name == "benrgy_fly");
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Being_knocked_down_stops_the_beam()
    {
        foreach (var r in Rigs())
        {
            Hold(r, Charge + 80);
            Assert.False(r.Beam.Hidden);
            int health = r.K.Health;
            Shoot(r, "w11_ba1_p01");   // its blast blows her up
            for (int t = 0; t < 30 && r.K.Health == health; t++) r.Tick(true);
            Assert.True(r.K.Health < health, $"{r.Set}: not hit, {r.Live("w11_ba1_p01")} shells");
            r.Tick(true);
            Assert.True(r.Weapon.SlotParticles[0] is null or { Hidden: true });   // a blow-up also makes her drop it
            int magazine = r.Weapon.Magazine;
            for (int t = 0; t < 40; t++) r.Tick(true);
            Assert.Equal(magazine, r.Weapon.Magazine);
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Other_holders_keep_the_data_s_single_beam()
    {
        foreach (var r in Rigs())
        {
            var ai = r.World.Combat.Spawn(r.K.Setup, r.K.Position + new Vector3(50, 0, 0), 0, new HeldTrigger(), team: 0, health: 1000);
            var gun = new Weapon(r.Armory.Weapons["w11_ba1"], 20);
            ai.Arm(gun);
            int on = 0;
            for (int t = 0; t < 400; t++)
            {
                r.Tick(false);
                if (gun.SlotParticles[0] is { Hidden: false }) on++;
            }
            Assert.Equal(20 - 3, gun.Magazine);   // no new pull without a press, however long it is held
            Assert.Equal(1, gun.ShotsFired);
            Assert.InRange(on, 41, 43);
        }
    }

    private sealed class HeldTrigger : IBrain
    {
        public CombatIntent Think(CombatWorld world, Fighter self) => new(MovementIntent.None, Fire: true);
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Only_the_wave_motion_cannon_has_it()
    {
        foreach (var (_, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var armory = Armory.Load(data);
            Assert.Equal(new[] { "w11_ba1" }, armory.Weapons.Values.Where(SustainedBeam.Applies).Select(w => w.Name));
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Close_up_the_ribbon_keeps_reaching_the_target()
    {
        // A particle lives 3.4 ticks at 40 units: the ribbon's far end fell back to the muzzle between one's hit and the next's birth.
        foreach (var r in Rigs())
        {
            var barrel = r.K.Barrel()!.Value;
            var at = r.K.Position + new Vector3(barrel.Direction.X, 0, barrel.Direction.Z) * 40;
            var dummy = r.World.Combat.Spawn(r.K.Setup, at, r.K.Facing + MathF.PI, IdleBrain.Instance, team: Teams.Syndicate, health: 100000);
            for (int t = 0; t < Charge + 6; t++) r.Tick(true);
            float shortest = float.MaxValue;
            var particles = r.World.Combat.Particles;
            for (int t = 0; t < 30; t++)
            {
                r.Tick(true);
                dummy.Controller.Teleport(at);
                var muzzle = r.Beam.Position;
                float reach = 0;
                foreach (var p in particles.Particles.Where(p => p.Alive && (p == r.Beam || p.Class.Name == "w12_ba2_p01")))
                    if (particles.Look(p).LinkPosition is { } end) reach = Math.Max(reach, Vector3.Distance(muzzle, end));
                shortest = Math.Min(shortest, reach);
            }
            output.WriteLine($"{r.Set}: the ribbon always reaches {shortest:0.0} units from the muzzle");
            Assert.True(shortest > 12, $"{r.Set}: {shortest}");
        }
    }
}
