using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Game.Controls;
using OniNextgen.Simulation;
using W = OniNextgen.Formats.Templates.WeaponFlags;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>
/// Playtest 4 "barrel" (docs/formats/weapons.md R-AimPoint, R-AiAimTurn, R-LaserSight, R-Crosshair, R-BarrelFraming,
/// R-FireGate, R-Recoil): the player's shots leave along the barrel her pose holds, also in a melee move; the laser and
/// the crosshair use that same ray; an AI's shots still turn to its aim point; the camera framing is bounded and never
/// feeds back into the aim; recoil pitches the barrel or, with RecoilAffectsAiming, raises the player's aim.
/// </summary>
public class BarrelShotTests
{
    private const float Degree = MathF.PI / 180;

    private static (CombatDriver D, Fighter K, PlayerBrain Brain) Player(WeaponClass weapon, ShooterStats? shooter = null,
        int? magazine = null)
    {
        var d = new CombatDriver(null, null, WeaponClasses.Library());
        var setup = shooter is null ? CombatDriver.KonokoArmed : CombatDriver.KonokoArmed with { Shooter = shooter };
        var k = d.Add(Vector3.Zero, 0, setup: setup);
        k.Arm(new Weapon(weapon, magazine ?? weapon.Data.MaxShots));
        var brain = new PlayerBrain { Input = Aiming(new Vector3(0, 14, 300)) };
        k.Brain = brain;
        d.Run(60);   // in the combat stance, turned to the camera: a steady grip
        return (d, k, brain);
    }

    /// <summary>The camera behind her looking along +Z (yaw π), its centre ray toward <paramref name="point"/>.</summary>
    private static PlayerInput Aiming(Vector3 point, bool fire = false, bool punch = false)
    {
        var eye = new Vector3(0, 18, -25);
        return new PlayerInput(0, 0, MathF.PI, Fire: fire, Punch: punch, Aim: new AimRay(eye, Vector3.Normalize(point - eye)));
    }

    private static List<Particle> Shots(CombatDriver d) =>
        d.World.Particles.Particles.Where(p => p.Alive && p.Class.Name == WeaponClasses.Shot).ToList();

    private static void Near(Vector2 expected, Vector2? actual, float tolerance)
    {
        Assert.NotNull(actual);
        Assert.True(Vector2.Distance(expected, actual!.Value) <= tolerance, $"{actual} is not {expected}");
    }

    private static float Angle(Vector3 a, Vector3 b) =>
        MathF.Acos(Math.Clamp(Vector3.Dot(Vector3.Normalize(a), Vector3.Normalize(b)), -1, 1));

    [Fact]
    public void The_players_shot_leaves_along_the_barrel_not_toward_the_aim_point()
    {
        var (d, k, brain) = Player(WeaponClasses.Smg());
        d.Run(2);
        var barrel = k.Barrel()!.Value;
        var point = barrel.Origin + 200 * Vector3.Normalize(barrel.Direction + new Vector3(0.36f, 0.1f, 0));   // ~20° off
        brain.Input = Aiming(point, fire: true);
        d.Run(1);
        var bolt = Assert.Single(Shots(d));
        Assert.Equal(k.Barrel()!.Value.Direction, Vector3.Normalize(bolt.Velocity), new Vector3Comparer(1e-4f));
        Assert.True(Angle(bolt.Velocity, point - bolt.Position) > 15 * Degree);
        Assert.True(k.ShootsAlongBarrel);
    }

    [Fact]
    public void An_ai_shot_still_turns_to_its_aim_point()
    {
        var d = new CombatDriver(null, null, WeaponClasses.Library());
        var k = d.Add(Vector3.Zero, 0, setup: CombatDriver.KonokoArmed);
        k.Arm(new Weapon(WeaponClasses.Smg(), 30));
        d.Run(2);
        var barrel = k.Barrel()!.Value;
        var point = barrel.Origin + 200 * Vector3.Normalize(barrel.Direction + new Vector3(0.36f, 0.1f, 0));
        d.Hold(k, new CombatIntent(MovementIntent.None, Fire: true, AimPoint: point));
        d.Run(1);
        var bolt = Assert.Single(Shots(d));
        Assert.False(k.ShootsAlongBarrel);
        Assert.True(Angle(bolt.Velocity, point - bolt.Position) < 0.5f * Degree);
    }

    [Fact]
    public void The_laser_ray_is_the_shot_ray_recoil_included()
    {
        // A recoiling weapon without RecoilAffectsAiming: the recoil pitches the barrel; Barrel (the laser and the
        // crosshair) is the slot frame each shot leaves on.
        var smg = WeaponClasses.Make("kicker", 30, W.Automatic, new[] { WeaponClasses.Slot("smg_e01", 2.57f, usedAmmo: 1, shotDelay: 5, triggeredBy: 0) },
            recoilBase: 0.03f, recoilMax: 0.2f, recoilReturn: 0.002f, recoilFiringReturn: 0.001f);
        var (d, k, brain) = Player(smg);
        var level = k.Barrel()!.Value.Direction;
        brain.Input = Aiming(k.Barrel()!.Value.Origin + 200 * level, fire: true);
        float lastPitch = MathF.Asin(level.Y);
        for (int shot = 0; shot < 4; shot++)
        {
            AimRay before;   // the ray drawn on the tick before the shot leaves
            int ticks = 0;
            do
            {
                before = k.Barrel()!.Value;
                d.Run(1);
            } while (k.LastFire.Shots == 0 && ++ticks < 10);
            var bolt = k.Weapon!.SlotParticles[k.Weapon.BarrelSlot]!.Emitters[0].LastEmitted!;
            Assert.Equal(before.Direction, Vector3.Normalize(bolt.Velocity), new Vector3Comparer(2e-3f));
            float pitch = MathF.Asin(k.Barrel()!.Value.Direction.Y);
            Assert.True(pitch > lastPitch + 0.02f, $"shot {shot}: the laser rises with the recoil ({pitch} after {lastPitch})");
            lastPitch = pitch;
            Assert.Equal(0, k.AimKick);
        }
    }

    [Fact]
    public void Recoil_affects_aiming_raises_the_players_aim_not_the_barrel()
    {
        var (d, k, brain) = Player(WeaponClasses.Pistol());   // w1: RecoilAffectsAiming, base 0.0419
        var level = k.Barrel()!.Value.Direction;
        brain.Input = Aiming(k.Barrel()!.Value.Origin + 200 * level, fire: true);
        d.Run(1);
        Assert.Equal(1, k.LastFire.Shots);
        Assert.Equal(0.0418879f, k.AimKick, 5);   // the host raises the camera by this, for good
        Assert.Equal(level, k.Barrel()!.Value.Direction, new Vector3Comparer(1e-4f));   // the barrel itself does not pitch
        d.Run(1);
        Assert.Equal(0, k.AimKick);   // once per shot
    }

    [Fact]
    public void An_ais_recoil_is_its_base_less_the_compensation()
    {
        var skills = Enumerable.Repeat(ShooterStats.NeutralSkill, Oncc.WeaponSkillCount).ToArray();
        skills[1] = ShooterStats.NeutralSkill with { RecoilCompensation = 0.75f };   // the pistol's skill index (w1)
        var d = new CombatDriver(null, null, WeaponClasses.Library());
        var k = d.Add(Vector3.Zero, 0, setup: CombatDriver.KonokoArmed with { Shooter = ShooterStats.Default with { WeaponSkills = skills } });
        k.Arm(new Weapon(WeaponClasses.Pistol(), 10));
        d.Hold(k, new CombatIntent(MovementIntent.None, Fire: true, AimPoint: new Vector3(0, 14, 200)));
        d.Run(1);
        Assert.Equal(1, k.LastFire.Shots);
        Assert.Equal(0.0418879f * 0.25f, k.Weapon!.Recoil, 5);
        Assert.Equal(0, k.AimKick);
    }

    [Fact]
    public void She_fires_during_her_own_melee_move_along_the_swung_barrel_but_does_not_reload()
    {
        var (d, k, brain) = Player(WeaponClasses.Smg(), magazine: 20);
        k.Inventory.Clips = 1;
        d.Run(2);
        var steady = k.Barrel()!.Value;
        var point = steady.Origin + 200 * steady.Direction;
        brain.Input = Aiming(point, punch: true);
        d.Run(1);
        brain.Input = Aiming(point, fire: true) with { Reload = true };
        int attackShots = 0;
        d.Run(30, _ =>
        {
            if (!k.Controller.Animation.IsAttack) return;
            Assert.False(k.Reloading);   // R-FireGate: a reload waits for the move to end
            if (k.LastFire.Shots == 0) return;
            attackShots++;
            var bolt = k.Weapon!.SlotParticles[k.Weapon.BarrelSlot]!.Emitters[0].LastEmitted!;
            var barrel = k.Barrel()!.Value;
            Assert.Equal(barrel.Direction, Vector3.Normalize(bolt.Velocity), new Vector3Comparer(1e-3f));
        });
        Assert.True(attackShots >= 2, $"{attackShots} shots during the punch");
    }

    [Fact]
    public void The_barrel_slot_is_the_first_fire1_shot_slot()
    {
        Assert.Equal(0, new Weapon(WeaponClasses.Pistol(), 10).BarrelSlot);
        var only2 = WeaponClasses.Make("alt", 10, W.Automatic | W.SecondaryFire,
            new[] { WeaponClasses.Slot("flash", 1), WeaponClasses.Slot("b", 2, usedAmmo: 1, triggeredBy: 1), WeaponClasses.Slot("a", 3, usedAmmo: 1, triggeredBy: 0) }, modes: 2);
        Assert.Equal(2, new Weapon(only2, 10).BarrelSlot);
        Assert.Null(new Weapon(WeaponClasses.Make("none", 1, W.Automatic, new[] { WeaponClasses.Slot("flash", 1) }), 1).Barrel(Matrix4x4.Identity));
    }

    [Fact]
    public void The_crosshair_is_the_barrel_hit_projected_with_the_view()
    {
        var screen = new Vector2(1600, 900);
        Near(new Vector2(800, 450), BarrelFraming.Project(new Vector3(0, 0, -10), 70, screen), 1e-3f);
        // On the top edge at half the vertical field of view; to the right by the aspect.
        float t = MathF.Tan(35 * Degree);
        Near(new Vector2(800, 0), BarrelFraming.Project(new Vector3(0, 10 * t, -10), 70, screen), 1e-2f);
        Near(new Vector2(1600, 450), BarrelFraming.Project(new Vector3(10 * t * 1600 / 900, 0, -10), 70, screen), 1e-2f);
        Assert.Null(BarrelFraming.Project(new Vector3(0, 0, 5), 70, screen));   // behind the camera
    }

    [Fact]
    public void The_framing_follows_a_near_barrel_lets_go_of_a_far_one_and_stays_bounded()
    {
        static Vector3 At(float yawDegrees) => new(-MathF.Sin(yawDegrees * Degree), 0, -MathF.Cos(yawDegrees * Degree));
        Assert.Equal(5 * Degree, BarrelFraming.Wanted(At(5)).X, 4);   // to the left: + yaw
        Assert.Equal(0, BarrelFraming.Wanted(At(20)).X);                // a kick swung it: the camera stays
        float mid = BarrelFraming.Wanted(At(12.5f)).X;
        Assert.InRange(mid, 0.4f * 12.5f * Degree, 0.6f * 12.5f * Degree);
        Assert.Equal(Vector2.Zero, BarrelFraming.Wanted(null));

        var framing = new BarrelFraming();
        for (int i = 0; i < 240; i++) framing.Update(At(6), 1 / 60f);   // 4 s: settled, no overshoot
        Assert.Equal(6 * Degree, framing.Turn.X, 3);
        for (int i = 0; i < 1000; i++)
        {
            framing.Update(At(i % 40 - 20), 1 / 144f);
            Assert.True(MathF.Abs(framing.Turn.X) <= BarrelFraming.ReleaseAt);
        }
        for (int i = 0; i < 300; i++) framing.Update(null, 1 / 60f);
        Assert.True(framing.Turn.Length() < 0.01f * Degree);
    }

    [Fact]
    public void The_framing_starts_gently_and_a_run_s_sway_hardly_shows()
    {
        // Playtest 5: the camera moved too fast in different directions.
        static Vector3 At(float yawDegrees) => new(-MathF.Sin(yawDegrees * Degree), 0, -MathF.Cos(yawDegrees * Degree));
        var framing = new BarrelFraming();
        float last = 0;
        for (int i = 0; i < 6; i++) last = framing.Update(At(6), 1 / 60f).X;   // 0.1 s after the barrel moved
        Assert.True(last < 0.05f * 6 * Degree, $"{last / Degree}°");
        for (int i = 0; i < 240; i++)
        {
            float before = framing.Turn.X;
            framing.Update(At(6), 1 / 60f);
            Assert.True(MathF.Abs(framing.Turn.X - before) < 8f / 60 * Degree);   // under 8°/s for a 6° step
        }

        // A barrel swaying ±5° at 2 Hz moves the settled view well under a degree.
        framing.Clear();
        for (int i = 0; i < 300; i++) framing.Update(At(5 * MathF.Sin(i / 60f * 2 * MathF.Tau)), 1 / 60f);
        float low = float.MaxValue, high = float.MinValue;
        for (int i = 300; i < 420; i++)
        {
            float turn = framing.Update(At(5 * MathF.Sin(i / 60f * 2 * MathF.Tau)), 1 / 60f).X;
            low = MathF.Min(low, turn);
            high = MathF.Max(high, turn);
        }
        Assert.True(high - low < 1 * Degree, $"{(high - low) / Degree}°");
    }

    [Fact]
    public void A_swung_barrel_leaves_the_view_where_it_is_then_it_goes_back()
    {
        static Vector3 At(float yawDegrees) => new(-MathF.Sin(yawDegrees * Degree), 0, -MathF.Cos(yawDegrees * Degree));
        foreach (var swing in new (Vector3? Local, bool Swinging)[] { (null, true), (At(30), false) })
        {
            var framing = new BarrelFraming();
            for (int i = 0; i < 240; i++) framing.Update(At(6), 1 / 60f);
            for (int i = 0; i < 30; i++) framing.Update(swing.Local, 1 / 60f, swing.Swinging);   // a kick's half second
            Assert.Equal(6 * Degree, framing.Turn.X, 2);
            for (int i = 0; i < 360; i++) framing.Update(swing.Local, 1 / 60f, swing.Swinging);  // it never comes back
            Assert.True(framing.Turn.Length() < 0.1f * Degree);
        }
    }
}
