using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using static OniNextgen.Formats.Tests.Support.ControllerDriver;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>
/// Fighters carrying and firing weapons (docs/formats/weapons.md §2.1 R-Grip, §7 R-AimPoint, R-Reload, R-ReloadCancel;
/// plan R-WorldOrder, R-MuzzleSweep): the grip, the aim, the shooting phase, recoil and reload overlays, spares.
/// </summary>
public class ArmedFighterTests
{
    /// <summary>An armed Konoko (synthetic stances and overlays, the stick shape's fists) at the origin facing +Z.</summary>
    private static (CombatDriver D, Fighter K) Armed(WeaponClass? weapon = null, ICollisionWorld? level = null, int? magazine = null,
        int clips = 0, bool drawn = true)
    {
        var d = new CombatDriver(level, null, WeaponClasses.Library());
        var k = d.Add(Vector3.Zero, 0, setup: CombatDriver.KonokoArmed);
        var w = weapon ?? WeaponClasses.Pistol();
        k.Arm(new Weapon(w, magazine ?? w.Data.MaxShots), drawn);
        k.Inventory.Clips = clips;
        return (d, k);
    }

    private static List<Particle> Shots(CombatDriver d) =>
        d.World.Particles.Particles.Where(p => p.Alive && p.Class.Name == WeaponClasses.Shot).ToList();

    [Fact]
    public void Muzzle_is_the_grip_times_the_slot()
    {
        // weapons.md §8: KONPISidle1 frame 0's right fist at (−2.07, 13.16, 4.54), X forward, Z up; w1's shot slot at
        // (3.37, −0.02, 0.67) in it lies at about (−1.96, 13.85, 7.90) in the character frame.
        var slot = WeaponClasses.Slot("pistol_e01", 3.37f, usedAmmo: 1, shotDelay: 12, triggeredBy: 0, height: 0.67f);
        slot = slot with { Transform = slot.Transform with { M42 = -0.02f } };
        var w1 = WeaponClasses.Make("w1", 10, WeaponFlags.Automatic, new[] { slot });

        var (d, k) = Armed(w1);
        Assert.Equal(StickHitShape.RightFist.Position, k.Grip().Translation, new Vector3Comparer(1e-4f));
        d.Run(1);
        var muzzle = k.Weapon!.SlotParticles[0]!;
        Assert.Equal(new Vector3(-1.96f, 13.85f, 7.90f), muzzle.Position, new Vector3Comparer(0.1f));
        Assert.Equal(Vector3.UnitZ, muzzle.Forward, new Vector3Comparer(0.06f));   // the barrel: about her forward

        var d2 = new CombatDriver(null, null, WeaponClasses.Library());
        var turned = d2.Add(new Vector3(10, 0, -5), MathF.PI / 2, setup: CombatDriver.KonokoArmed);
        turned.Arm(new Weapon(w1, 10));
        d2.Run(1);
        Assert.Equal(new Vector3(17.90f, 13.85f, -3.04f), turned.Weapon!.SlotParticles[0]!.Position, new Vector3Comparer(0.1f));
    }

    [Fact]
    public void Shots_go_to_the_aim_point_despite_the_camera_offset()
    {
        var level = BoxCollisionWorld.Flat().Add(new Vector3(-50, 0, 100), new Vector3(50, 60, 102), "wall");
        var (d, k) = Armed(level: level);
        var target = new Vector3(-6, 14, 100);
        var camera = new Vector3(8, 20, -25);   // behind her and off to the side
        var (point, character) = d.World.Aim(new AimRay(camera, target - camera), k);
        Assert.Null(character);
        Assert.Equal(target, point, new Vector3Comparer(1e-3f));

        d.Hold(k, new CombatIntent(MovementIntent.None, Fire: true, AimPoint: point));
        d.Run(1);
        var bolt = Assert.Single(Shots(d));
        d.Hold(k, new CombatIntent(MovementIntent.None, AimPoint: point));
        d.RunUntil(() => !bolt.Alive, 20);
        Assert.Equal(target, bolt.LastHit!.Value.Point, new Vector3Comparer(0.05f));
        Assert.NotNull(k.Aim);
        Assert.True(k.Aim!.Value.Yaw < 0);   // the point is to her right (−X)
    }

    [Fact]
    public void A_shot_fired_with_the_muzzle_through_a_wall_hits_the_near_side()
    {
        // Review Focus 1: the rifle's muzzle (9 units ahead of the fist) pokes through a wall 8 units ahead of her.
        var level = BoxCollisionWorld.Flat().Add(new Vector3(-20, 0, 8), new Vector3(20, 40, 9), "wall");
        var (d, k) = Armed(WeaponClasses.Rifle(), level);
        var (point, _) = d.World.Aim(new AimRay(new Vector3(0, 15, -20), Vector3.UnitZ), k);
        Assert.Equal(8, point.Z, 3);   // the crosshair is on the wall, behind the muzzle

        d.Hold(k, new CombatIntent(MovementIntent.None, Fire: true, AimPoint: point));
        d.Run(1);
        Assert.True(k.Weapon!.SlotParticles[0]!.Position.Z > 9);   // the muzzle is beyond the wall
        var bolt = k.Weapon.SlotParticles[0]!.Emitters[0].LastEmitted!;
        Assert.False(bolt.Alive);   // its first sweep ran from the grip
        Assert.Equal(8, bolt.LastHit!.Value.Point.Z, 3);
        Assert.Equal(-Vector3.UnitZ, bolt.LastHit!.Value.Normal, new Vector3Comparer(1e-4f));
        d.Run(30, _ => Assert.DoesNotContain(Shots(d), p => p.Position.Z > 8));
    }

    [Fact]
    public void Drawn_weapon_selects_the_armed_varient_and_holstered_does_not()
    {
        var (d, k) = Armed();
        d.Run(2);
        Assert.True(k.Armed);
        Assert.Equal(AnimationVarient.RightPistol, k.Controller.WeaponVarient);
        Assert.Equal("KONPISidle1", k.Controller.Animation.ShortName);
        Assert.True(k.Weapon!.Live);

        var (d2, rifle) = Armed(WeaponClasses.Rifle());
        d2.Run(2);
        Assert.Equal("KONRIFidle1", rifle.Controller.Animation.ShortName);

        var (d3, holstered) = Armed(drawn: false);
        d3.Run(2);
        Assert.True(holstered.Holstered);
        Assert.False(holstered.Armed);
        Assert.Equal(AnimationVarient.None, holstered.Controller.WeaponVarient);
        Assert.DoesNotContain("PIS", holstered.Controller.Animation.ShortName);
        Assert.False(holstered.Weapon!.Live);

        // A left-handed class whose set has only right-hand stances (ninjabot) holds it in the right fist.
        var lefty = new FighterSetup
        {
            Name = "lefty", Moves = CombatAnimations.KonokoArmed(), Shape = StickHitShape.Instance,
            Shooter = ShooterStats.Default with { LeftHanded = true },
        };
        var d4 = new CombatDriver(null, null, WeaponClasses.Library());
        var l = d4.Add(Vector3.Zero, 0, setup: lefty);
        l.Arm(new Weapon(WeaponClasses.Pistol(), 10));
        Assert.Equal(AnimationVarient.RightPistol, l.Controller.WeaponVarient);
        Assert.Equal(StickHitShape.RightFist.Position, l.Grip().Translation, new Vector3Comparer(1e-4f));
    }

    [Fact]
    public void Each_shot_restarts_the_recoil_overlay()
    {
        var (d, k) = Armed(WeaponClasses.Smg());   // a shot every 5 ticks, a 12-frame recoil
        d.Hold(k, new CombatIntent(MovementIntent.None, Fire: true));
        var frames = new List<(int Tick, int Frame)>();
        d.Run(16, w => frames.Add((w.Tick, k.Controller.Overlay(OverlaySlot.Weapon).Frame)));
        Assert.Equal("KONPISrecoil_autopistol", k.Controller.Overlay(OverlaySlot.Weapon).Animation!.ShortName);
        Assert.Equal(new[] { 0, 1, 2, 3, 4, 0, 1, 2, 3, 4, 0, 1, 2, 3, 4, 0 }, frames.Select(f => f.Frame));
        Assert.Equal(4, k.Weapon!.ShotsFired);
    }

    [Fact]
    public void Reload_refills_at_the_action_frame_and_fires_after_the_pause()
    {
        // w1: PauseBeforeReload 10, the reload overlay's action frame 50, PauseAfterReload 25 (weapons.md §8).
        var (d, k) = Armed(magazine: 3, clips: 1);
        d.Scripts[k.Id] = t => new CombatIntent(MovementIntent.None, Fire: t > 1, Reload: t == 1);
        int full = -1, firstShot = -1, overlayFrom = -1;
        d.Run(90, w =>
        {
            if (full < 0 && k.Weapon!.Magazine == 10) full = w.Tick;
            if (firstShot < 0 && k.LastFire.Shots > 0) firstShot = w.Tick;
            if (overlayFrom < 0 && k.Controller.Overlay(OverlaySlot.Weapon).Animation?.ShortName == "KONPISreload_autopis_o") overlayFrom = w.Tick;
            if (w.Tick < 60) Assert.True(k.Reloading);
        });
        Assert.Equal((10, 60, 85), (overlayFrom, full, firstShot));
        Assert.Equal(0, k.Inventory.Clips);
        Assert.False(k.Reloading);
        Assert.Equal(9, k.Weapon!.Magazine);   // one shot since 85 (the next is due at 97)
    }

    [Fact]
    public void Hit_or_throw_before_the_action_frame_cancels_the_reload_and_keeps_the_clip()
    {
        foreach (bool throwHer in new[] { false, true })
        {
            var d = new CombatDriver(null, null, WeaponClasses.Library());
            var k = d.Add(Vector3.Zero, 0, setup: CombatDriver.KonokoArmed);
            k.Arm(new Weapon(WeaponClasses.Pistol(), 3));
            k.Inventory.Clips = 1;
            var b = d.Add(new Vector3(0, 0, 10), MathF.PI, team: Teams.Syndicate);
            d.Scripts[k.Id] = t => new CombatIntent(MovementIntent.None, Reload: t == 1);
            d.Run(20);
            Assert.True(k.Reloading);
            d.Press(b, punch: true, direction: throwHer ? South : Vector2.Zero);   // her forward + punch close in: a throw
            d.RunUntil(() => k.LastHit is not null || k.ThrownBy is not null, 30);
            Assert.False(k.Reloading);
            Assert.Null(k.Controller.Overlay(OverlaySlot.Weapon).Animation);
            Assert.Equal((3, 1), (k.Weapon!.Magazine, k.Inventory.Clips));
            d.Run(60);
            Assert.Equal(3, k.Weapon.Magazine);   // never completed
        }
    }

    [Fact]
    public void Firing_empty_with_a_spare_reloads()
    {
        var (d, k) = Armed(magazine: 0, clips: 1);
        d.Scripts[k.Id] = t => new CombatIntent(MovementIntent.None, Fire: t == 1);
        d.Run(1);
        Assert.True(k.LastFire.Dry);
        Assert.True(k.Reloading);
        d.Run(59);
        Assert.Equal(0, k.Weapon!.Magazine);
        d.Run(1);   // the pause began after this tick's pull: full on tick 61
        Assert.Equal((10, 0), (k.Weapon.Magazine, k.Inventory.Clips));
    }

    [Fact]
    public void Holding_the_trigger_through_the_last_shot_reloads()
    {
        // R-Reload (auto-reload, ruled in Task 24): the trigger held when the magazine runs dry counts as an empty pull.
        var (d, k) = Armed(magazine: 2, clips: 1);
        d.Hold(k, new CombatIntent(MovementIntent.None, Fire: true));
        d.RunUntil(() => k.Weapon!.Magazine == 0, 40);
        Assert.Equal(2, k.Weapon!.ShotsFired);
        Assert.True(k.Reloading);
        d.RunUntil(() => k.Weapon.Magazine == 10, 70);
        Assert.Equal(0, k.Inventory.Clips);
        d.RunUntil(() => k.Weapon.ShotsFired == 3, 40);   // still held: fires again after the pause

        var (d2, dry) = Armed(magazine: 2);   // no spare: it stays empty and ready
        d2.Hold(dry, new CombatIntent(MovementIntent.None, Fire: true));
        d2.Run(60);
        Assert.Equal((0, false, WeaponPhase.Ready), (dry.Weapon!.Magazine, dry.Reloading, dry.Weapon.Phase));
    }

    [Fact]
    public void Firing_empty_without_spares_dry_fires()
    {
        var (d, k) = Armed(magazine: 0);
        d.Scripts[k.Id] = t => new CombatIntent(MovementIntent.None, Fire: t is 1 or 30);
        d.Run(1);
        Assert.True(k.LastFire.Dry);
        Assert.False(k.Reloading);
        d.Run(40);
        Assert.Equal(WeaponPhase.Ready, k.Weapon!.Phase);
        Assert.Equal(0, k.Weapon.ShotsFired);
        Assert.Empty(Shots(d));
        Assert.True(k.Armed);
    }

    [Fact]
    public void Removing_an_armed_fighter_leaves_no_slot_particles()
    {
        // Review Focus 2: the shooter leaves while its shot flies; a new armed fighter has exactly one set of slots.
        var (d, k) = Armed();
        var other = d.Add(new Vector3(30, 0, 0), 0, team: Teams.Syndicate, setup: CombatDriver.KonokoArmed);
        other.Arm(new Weapon(WeaponClasses.Rifle(), 2));
        d.Hold(k, new CombatIntent(MovementIntent.None, Fire: true));
        d.Run(1);
        var bolt = Assert.Single(Shots(d));
        var weapon = k.Weapon!;
        Assert.Equal(3, d.World.Particles.Particles.Count(p => p.IsSlot));

        d.World.Remove(k);
        Assert.Null(k.Weapon);
        Assert.All(weapon.SlotParticles, Assert.Null);
        Assert.Single(d.World.Particles.Particles, p => p.IsSlot);   // the other's rifle slot
        d.Run(5);
        Assert.True(bolt.Alive);
        Assert.Null(bolt.Owner);

        var again = d.Add(Vector3.Zero, 0, setup: CombatDriver.KonokoArmed);
        again.Arm(weapon);
        again.Arm(weapon);   // arming twice with the same weapon keeps one set
        Assert.Equal(3, d.World.Particles.Particles.Count(p => p.IsSlot));
    }

    [Fact]
    public void Aim_finds_the_level_or_a_character_or_5000_units()
    {
        var level = BoxCollisionWorld.Flat().Add(new Vector3(-50, 0, 100), new Vector3(50, 60, 102), "wall");
        var (d, k) = Armed(level: level);
        var partner = d.Add(new Vector3(30, 0, 50), MathF.PI, team: Teams.Syndicate);
        var eye = new Vector3(0, 10, 0);

        var (wall, none) = d.World.Aim(new AimRay(eye, Vector3.UnitZ), k);
        Assert.Equal(new Vector3(0, 10, 100), wall, new Vector3Comparer(1e-3f));
        Assert.Null(none);

        var at = partner.Position + new Vector3(0, 10, 0);
        var (body, someone) = d.World.Aim(new AimRay(eye, at - eye), k);
        Assert.Same(partner, someone);
        Assert.True(Vector3.Distance(at, body) < StickHitShape.Radius + 1e-3f);

        var (sky, nobody) = d.World.Aim(new AimRay(eye, Vector3.UnitY), k);
        Assert.Equal(new Vector3(0, 5010, 0), sky, new Vector3Comparer(1e-2f));
        Assert.Null(nobody);

        var (self, me) = d.World.Aim(new AimRay(eye, Vector3.UnitZ), null);   // from inside her own spheres
        Assert.Same(k, me);
        Assert.Equal(0, Vector3.Distance(eye, self), 3);
    }
}
