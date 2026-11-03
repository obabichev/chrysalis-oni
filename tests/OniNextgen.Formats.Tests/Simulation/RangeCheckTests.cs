using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using static OniNextgen.Formats.Tests.Support.ParticleClasses;
using A = OniNextgen.Formats.Templates.ParticleActionType;
using E = OniNextgen.Formats.Templates.ParticleEvent;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>The automated range check (milestone 4b spec §4): what it counts and when it fails.</summary>
public class RangeCheckTests
{
    private const string Hurt = "hurt";

    /// <summary>A bolt that takes 5 hit points from a character it touches and stops at walls.</summary>
    private static ParticleClassRecord HurtingBolt() => New(Hurt).Life(30)
        .Flags(ParticleFlags1.CollideWithWalls | ParticleFlags1.CollideWithChars | ParticleFlags1.HasDamageOwner)
        .On(E.Update, A.MoveLine)
        .On(E.HitWall, A.Chop)
        .On(E.HitCharacter, A.DamageChar, F(5), F(0), F(0), I(0), I(1))
        .On(E.HitCharacter, A.Chop)
        .Build();

    /// <summary>
    /// Konoko and a partner 40 units apart facing each other, both holding <paramref name="weapon"/> (its shot slots fire
    /// hurting bolts), each aiming at the other's chest with the trigger held.
    /// </summary>
    private static (CombatDriver D, Fighter K, Fighter P) Range(WeaponClass weapon, int magazine, int clips = 1,
        ICollisionWorld? level = null, CombatSettings? settings = null, bool infinite = false)
    {
        var records = weapon.Data.Slots.Select(s => WeaponClasses.Counter(s.ClassName, s.IsShot ? Hurt : null))
            .Append(HurtingBolt()).Append(Bolt("bolt")).ToArray();
        var d = new CombatDriver(level, settings, Library(records));
        var k = d.Add(Vector3.Zero, 0, setup: CombatDriver.KonokoArmed);
        var p = d.Add(new Vector3(0, 0, 40), MathF.PI, team: Teams.Syndicate, setup: CombatDriver.KonokoArmed);
        k.Arm(new Weapon(weapon, magazine, infinite));
        k.Inventory.Clips = clips;
        p.Arm(new Weapon(weapon, weapon.Data.MaxShots));
        d.Hold(k, new CombatIntent(MovementIntent.None, Fire: true, AimPoint: new Vector3(0, 10, 40)));
        d.Hold(p, new CombatIntent(MovementIntent.None, Fire: true, AimPoint: new Vector3(0, 10, 0)));
        return (d, k, p);
    }

    [Fact]
    public void Passes_when_both_sides_hit_and_a_reload_happened()
    {
        var (d, k, p) = Range(WeaponClasses.Pistol(), magazine: 3);
        var check = new RangeCheck(k, new[] { p });
        Assert.False(check.Engaged);
        d.Run(150, check.Record);
        Assert.True(check.Engaged);   // reloaded and fired: a scripted range's partners fire from here on
        Assert.Empty(check.Failures(windowed: false));
        Assert.Equal((1, 0), (check.Reloads, k.Inventory.Clips));   // the trigger held through the third shot reloads
        Assert.True(check.Shots > 3);
        Assert.Equal(check.Shots, check.AmmoUsed);
        Assert.True(check.PlayerDamage > 0 && check.PartnerDamage > 0);
        Assert.Equal((0, 0), (check.Tunnelled, check.Dropped));
        Assert.StartsWith("ok · 150 ticks · ", check.Summary(windowed: false));
        Assert.EndsWith("fps n/a (heavy fire n/a)", check.Summary(windowed: false));

        var (d2, k2, p2) = Range(WeaponClasses.Pistol(), magazine: 3, clips: 0);
        var noSpare = new RangeCheck(k2, new[] { p2 });
        d2.Run(150, noSpare.Record);
        Assert.Equal(new[] { "konoko never reloaded" }, noSpare.Failures(windowed: false));
    }

    [Fact]
    public void Fails_on_a_tunnelled_particle()
    {
        var level = BoxCollisionWorld.Flat();
        var d = new CombatDriver(level, null, Library(Bolt("bolt")));
        var k = d.Add(Vector3.Zero, 0, setup: CombatDriver.KonokoArmed);
        var check = new RangeCheck(k, Array.Empty<Fighter>());
        var bolt = d.World.Spawn("bolt", new Vector3(50, 10, 0), velocity: new Vector3(0, 0, 15));
        d.Run(1, check.Record);
        d.World.Step();   // 15 → 30
        Assert.Equal(0, check.Tunnelled);
        // A wall appears across the segment it just flew without hitting it: what a particle passing through looks like.
        level.Add(new Vector3(40, 0, 20), new Vector3(60, 30, 22), "wall");
        check.Record(d.World);
        Assert.Equal(1, check.Tunnelled);
        Assert.True(bolt.Alive);
        Assert.Contains("1 particles crossed a wall without a hit", check.Failures(windowed: false));
        d.Run(1, check.Record);   // the next segment starts behind the wall: nothing more
        Assert.Equal(1, check.Tunnelled);

        var hitting = d.World.Spawn("bolt", new Vector3(50, 10, -30), velocity: new Vector3(0, 0, 15));
        d.Run(5, check.Record);   // it stops at the wall with a hit: not tunnelled
        Assert.False(hitting.Alive);
        Assert.Equal(1, check.Tunnelled);
    }

    [Fact]
    public void Fails_on_dropped_particles()
    {
        var (d, k, p) = Range(WeaponClasses.Smg(), magazine: 30, settings: new CombatSettings { MaxParticles = 2 });   // the two slots fill it
        var check = new RangeCheck(k, new[] { p });
        d.Run(60, check.Record);
        Assert.True(check.Dropped > 0);
        Assert.Equal(d.World.Particles.Dropped, check.Dropped);
        Assert.Contains($"{check.Dropped} particles dropped", check.Failures(windowed: false));
    }

    [Fact]
    public void A_short_dip_passes_and_a_sustained_one_fails_only_when_windowed()
    {
        var (d, k, p) = Range(WeaponClasses.Pistol(), magazine: 3);
        var check = new RangeCheck(k, new[] { p });
        d.Run(150, check.Record);
        check.RecordFps(45, 10);   // few particles: not heavy fire
        Assert.Null(check.HeavyFireFps);
        for (int i = 0; i < RangeCheck.SustainedFrames - 1; i++) check.RecordFps(23, RangeCheck.HeavyFireParticles);
        check.RecordFps(120, 300);   // the stall ends: the run restarts
        for (int i = 0; i < RangeCheck.SustainedFrames - 1; i++) check.RecordFps(30, 300);
        check.RecordFps(120, 0);
        Assert.Equal(RangeCheck.SustainedFrames - 1, check.LowFpsFrames);
        Assert.Equal(23.0, check.HeavyFireFps);   // the minimum is still reported
        Assert.Empty(check.Failures(windowed: true));

        for (int i = 0; i < RangeCheck.SustainedFrames; i++) check.RecordFps(52, 300);
        check.RecordFps(120, 0);   // the end reading is fine: only the sustained dip fails
        Assert.Equal(new[] { $"23 FPS for {RangeCheck.SustainedFrames} frames during heavy fire" }, check.Failures(windowed: true));
        Assert.Empty(check.Failures(windowed: false));

        var heavy = new RangeCheck(k, new[] { p }, heavyFire: true);
        d.Run(1, heavy.Record);
        Assert.Equal(new[] { $"heavy fire peaked at {heavy.PeakParticles} particles" }, heavy.Failures(windowed: false)
            .Where(f => f.StartsWith("heavy", StringComparison.Ordinal)));
        Assert.Contains("no FPS read during heavy fire", heavy.Failures(windowed: true));
    }

    [Fact]
    public void The_end_frame_rate_is_averaged_over_the_settle_frames()
    {
        var (d, k, p) = Range(WeaponClasses.Pistol(), magazine: 3);
        var check = new RangeCheck(k, new[] { p });
        d.Run(150, check.Record);
        check.RecordFps(30, 0);
        Assert.Equal(30.0, check.Fps);   // before the settle: the latest reading
        check.BeginSettle();
        check.RecordFps(40, 0);
        check.RecordFps(100, 0);
        check.RecordFps(100, 0);
        check.RecordFps(100, 0);
        Assert.Equal(85.0, check.Fps);   // not the last reading, not the earlier 30
        Assert.Empty(check.Failures(windowed: true));
        for (int i = 0; i < 6; i++) check.RecordFps(30, 0);
        Assert.Equal(new[] { "52 FPS" }, check.Failures(windowed: true));
        Assert.Empty(check.Failures(windowed: false));
    }

    [Fact]
    public void Ammo_used_matches_shots_times_used_ammo()
    {
        var slot = WeaponClasses.Slot("double_e01", 3.37f, usedAmmo: 2, shotDelay: 12, triggeredBy: 0);
        var twice = WeaponClasses.Make("double", 10, WeaponFlags.Automatic, new[] { slot });
        var (d, k, p) = Range(twice, magazine: 10);
        var check = new RangeCheck(k, new[] { p });
        d.Run(40, check.Record);
        Assert.Equal(4, check.Shots);   // ticks 1, 13, 25, 37
        Assert.Equal(8, check.AmmoUsed);
        Assert.Equal(2, k.Weapon!.Magazine);
        Assert.DoesNotContain(check.Failures(windowed: false), f => f.StartsWith("ammo", StringComparison.Ordinal));

        var (d2, k2, p2) = Range(twice, magazine: 10, infinite: true);   // InfiniteAmmo spends nothing
        var infinite = new RangeCheck(k2, new[] { p2 });
        d2.Run(40, infinite.Record);
        Assert.Equal((4, 0, 10), (infinite.Shots, infinite.AmmoUsed, k2.Weapon!.Magazine));
        Assert.DoesNotContain(infinite.Failures(windowed: false), f => f.StartsWith("ammo", StringComparison.Ordinal));
    }

    [Fact]
    public void An_ai_partner_s_pulls_modes_and_dodges_are_counted_and_judged()
    {
        var brain = new GunBrain(CombatChoiceTests.StandAndFire, null, 3, DifficultyFactors.Normal);
        var (d, k, p) = GunAiTests.Range(WeaponClasses.Smg(), 60, brain, GunAiTests.Striker);
        k.Arm(new Weapon(WeaponClasses.Pistol(), 10, true));
        var check = new RangeCheck(k, new[] { p });
        d.Run(400, w => check.Record(w));
        Assert.Equal(brain.Gun.Pulls, check.AiPulls);
        Assert.True(check.AiModes[CombatMode.Shoot] > 0);
        Assert.Contains(" · ai pulls ", check.Summary(false));
        // Fewer than 3 pulls fails the run.
        var idle = new GunBrain(CombatChoiceTests.StandAndFire, null, 3, DifficultyFactors.Normal) { HoldFire = true };
        var (d2, k2, p2) = GunAiTests.Range(WeaponClasses.Smg(), 60, idle, GunAiTests.Striker);
        var held = new RangeCheck(k2, new[] { p2 });
        d2.Run(100, w => held.Record(w));
        Assert.Contains(held.Failures(false), f => f.StartsWith("AI partner pulled 0", StringComparison.Ordinal));
    }
}
