using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using S = OniNextgen.Formats.Templates.AnimationState;
using T = OniNextgen.Formats.Templates.AnimationType;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>
/// Items in the world (docs/formats/weapons.md §2.2, §5.3: R-PickupRadius, R-Pickup, R-Holster, R-Drop, R-Inventory,
/// R-ArmedMelee) with Konoko's synthetic armed set: pickups at their action frames, swaps, holster and draw, drops that
/// fall, hover and fade, carry limits and the controls.
/// </summary>
public class PickupTests
{
    private static (CombatDriver D, Fighter K) Konoko(WeaponClass? armed = null, CombatSettings? settings = null,
        ICollisionWorld? level = null, FighterSetup? setup = null)
    {
        var d = new CombatDriver(level, settings, WeaponClasses.Library());
        var k = d.Add(Vector3.Zero, 0, setup: setup ?? CombatDriver.KonokoArmed);
        if (armed is not null) k.Arm(new Weapon(armed, armed.Data.MaxShots));
        return (d, k);
    }

    /// <summary>A weapon of <paramref name="weaponClass"/> dropped at <paramref name="at"/>, run until it rests.</summary>
    private static WorldItem Lying(CombatDriver d, WeaponClass weaponClass, Vector3 at)
    {
        var item = d.World.AddItem(new Weapon(weaponClass, weaponClass.Data.MaxShots), at, placed: true);
        d.RunUntil(() => item.Landed, 100);
        return item;
    }

    /// <summary>One press of <paramref name="intent"/> on the next tick, nothing after.</summary>
    private static void Press(CombatDriver d, Fighter f, CombatIntent intent)
    {
        int at = d.World.Tick + 1;
        d.Scripts[f.Id] = t => t == at ? intent : CombatIntent.None;
    }

    private static readonly CombatIntent PickUp = new(MovementIntent.None, PickUp: true);
    private static readonly CombatIntent Holster = new(MovementIntent.None, Holster: true);

    [Fact]
    public void Unarmed_pickup_attaches_at_the_action_frame()
    {
        var (d, k) = Konoko();
        var item = Lying(d, WeaponClasses.Pistol(), new Vector3(0, 5, 3));
        Assert.Equal(0.5f, item.Position.Y, 4);   // the class's HoveringHeight above the floor
        Assert.Same(item, Pickups.Nearest(d.World, k));

        Press(d, k, PickUp);
        d.Run(1);
        Assert.Equal("KONPISpickup_pis_stand", k.Controller.Animation.ShortName);
        Assert.True(k.PickingUp);
        d.Run(13);   // frame 14
        Assert.Null(k.Weapon);
        d.Run(1);    // frame 15, the action frame
        Assert.Same(item.Weapon, k.Weapon);
        Assert.True(k.Armed);
        Assert.False(k.PickingUp);
        Assert.True(item.Gone);
        Assert.Empty(d.World.Items);
        Assert.All(k.Weapon!.SlotParticles, p => Assert.True(p!.Alive));
    }

    [Fact]
    public void Mid_height_uses_the_mid_pickup()
    {
        var level = BoxCollisionWorld.Flat().Add(new Vector3(-2, 0, 4), new Vector3(2, 9.5f, 8), "table");
        var (d, k) = Konoko(level: level);
        var item = Lying(d, WeaponClasses.Pistol(), new Vector3(0, 12, 5.5f));
        Assert.Equal(10, item.Position.Y, 4);
        Assert.True(Pickups.IsMid(k, item));

        Press(d, k, PickUp);
        d.Run(1);
        Assert.Equal("KONPISpickup_mid", k.Controller.Animation.ShortName);
        d.Run(14);
        Assert.Same(item.Weapon, k.Weapon);

        var high = Lying(d, WeaponClasses.Pistol(), new Vector3(0, 30, -5));   // nothing under it: on the floor, in reach
        Assert.True(Pickups.InReach(k, high));
        var shelf = BoxCollisionWorld.Flat().Add(new Vector3(-2, 0, 4), new Vector3(2, 15, 7), "shelf");
        var (d2, k2) = Konoko(level: shelf);
        var tooHigh = Lying(d2, WeaponClasses.Pistol(), new Vector3(0, 20, 5.5f));   // 15.5 above her feet
        Assert.False(Pickups.InReach(k2, tooHigh));
    }

    /// <summary>
    /// Playtest 4: level 1's training counter (9 units high, 6.4 deep) holds the rifle with its handle point 3.0 units
    /// from the near edge (flag 7045, w3_phr's world-axis handle offset); her 3.5-unit capsule keeps her feet 6.5 units
    /// from it while she leans on the counter. She reaches it from the floor with the Mid pickup; a weapon on the floor
    /// a step farther than the reach is not taken.
    /// </summary>
    [Fact]
    public void A_weapon_in_the_middle_of_a_counter_is_reached_from_beside_it()
    {
        var level = BoxCollisionWorld.Flat().Add(new Vector3(-10, 0, 4), new Vector3(10, 9, 10.4f), "counter");
        var (d, k) = Konoko(level: level);
        var onCounter = WeaponClasses.Make("phr", 10, WeaponFlags.None, Array.Empty<OnwcParticleSlot>(), hoveringHeight: -0.7f,
            handle: new Vector3(2.29f, 0, 0.46f));
        var item = Lying(d, onCounter, new Vector3(-2.29f, 12, 6.54f));   // handle point at (0, 7.0)
        Assert.Equal(8.3f, item.Position.Y, 4);
        d.Hold(k, new CombatIntent(new MovementIntent(Vector2.UnitY)));   // walk into the counter
        d.Run(40);
        d.Hold(k, CombatIntent.None);
        d.Run(20);
        Assert.InRange(k.Position.Z, 0.3f, 0.6f);   // against its side
        Assert.True(Pickups.InReach(k, item));
        Assert.True(Pickups.IsMid(k, item));

        Press(d, k, PickUp);
        d.Run(1);
        Assert.Equal("KONPISpickup_mid", k.Controller.Animation.ShortName);
        d.Run(14);
        Assert.Same(item.Weapon, k.Weapon);

        var (d2, k2) = Konoko();
        var far = Lying(d2, WeaponClasses.Pistol(), new Vector3(0, 0, Pickups.Radius + 0.5f));
        Assert.False(Pickups.InReach(k2, far));
        Assert.Null(Pickups.Nearest(d2.World, k2));
    }

    [Fact]
    public void Swap_drops_the_held_weapon_and_takes_the_new_one()
    {
        var (d, k) = Konoko(WeaponClasses.Pistol());
        var pistol = k.Weapon!;
        var rifle = Lying(d, WeaponClasses.Rifle(), new Vector3(0, 0, 3));
        var brain = new PlayerBrain();
        k.Brain = brain;
        brain.Input = new PlayerInput(0, 0, MathF.PI, Swap: true);   // Q with an item in reach: pick up
        d.Run(1);
        Assert.Null(k.Weapon);   // the pistol left her hand at once…
        var dropped = Assert.Single(d.World.Items, i => i.Weapon == pistol);
        Assert.Equal(StickHitShape.RightFist.Position.Y, dropped.PreviousPosition.Y, 3);   // …from the hand
        Assert.Equal("KONRIFpickup_rif_stand", k.Controller.Animation.ShortName);
        Assert.All(pistol.SlotParticles, Assert.Null);

        brain.Input = new PlayerInput(0, 0, MathF.PI, Swap: true);   // still held: no second press
        d.Run(14);
        Assert.Same(rifle.Weapon, k.Weapon);
        Assert.Equal(AnimationVarient.RightRifle, k.Controller.WeaponVarient);
        d.RunUntil(() => dropped.Landed, 60);
        Assert.Contains(dropped, d.World.Items);
    }

    [Fact]
    public void Clip_pickup_beyond_7_is_refused_and_the_item_stays()
    {
        var (d, k) = Konoko();
        k.Inventory.Clips = Inventory.Cap;
        var clip = d.World.AddItem(PowerUpKind.Ammo, new Vector3(0, 0, 3));
        d.Run(2);
        Press(d, k, PickUp);
        d.Run(30);
        Assert.False(k.PickingUp);
        Assert.Contains(clip, d.World.Items);
        Assert.Equal(7, k.Inventory.Clips);

        k.Inventory.Clips = 6;
        Press(d, k, PickUp);
        d.Run(1);
        Assert.Equal("KONOKOpickup_stand", k.Controller.Animation.ShortName);
        d.Run(19);   // PickupObject's action frame 20
        Assert.Equal(7, k.Inventory.Clips);
        Assert.Empty(d.World.Items);

        var (d2, armed) = Konoko(WeaponClasses.Pistol());
        d2.World.AddItem(PowerUpKind.EnergyCell, new Vector3(0, 0, 3));
        d2.Run(2);
        Press(d2, armed, PickUp);
        d2.Run(1);
        Assert.Equal("KONPISpickup_stand", armed.Controller.Animation.ShortName);   // with the weapon's varient
        d2.Run(18);
        Assert.Equal(1, armed.Inventory.Cells);
        Assert.True(armed.Armed);

        var partner = new Inventory { Uncapped = true, Clips = 40 };
        Assert.True(partner.TryAdd(PowerUpKind.Ammo));
        Assert.Equal(41, partner.Clips);
    }

    [Fact]
    public void Every_power_up_kind_is_picked_up_with_the_object_pickup()
    {
        // Ruling "Power-ups" (milestone 5a): hypos (capped at 7), shields and cloaks (counted) and the LSI (a flag) are
        // collectable like clips and cells, each with PickupObject at its action frame.
        foreach (var kind in Enum.GetValues<PowerUpKind>())
        {
            var (d, k) = Konoko();
            var item = d.World.AddItem(kind, new Vector3(0, 0, 3));
            d.Run(2);
            Assert.True(item.Collectable);
            Press(d, k, PickUp);
            d.Run(1);
            Assert.Equal("KONOKOpickup_stand", k.Controller.Animation.ShortName);
            d.Run(19);   // the action frame 20
            Assert.True(item.Gone, kind.ToString());
            var inv = k.Inventory;
            Assert.Equal(1, kind switch
            {
                PowerUpKind.Ammo => inv.Clips, PowerUpKind.EnergyCell => inv.Cells, PowerUpKind.Hypo => inv.Hypos,
                PowerUpKind.Shield => inv.Shields > 0 ? 1 : 0, PowerUpKind.Invisibility => inv.Cloaks > 0 ? 1 : 0, _ => inv.Lsi ? 1 : 0,
            });
        }

        var (d2, full) = Konoko();
        full.Inventory.Hypos = Inventory.Cap;
        var hypo = d2.World.AddItem(PowerUpKind.Hypo, new Vector3(0, 0, 3));
        d2.Run(2);
        Press(d2, full, PickUp);
        d2.Run(30);
        Assert.Contains(hypo, d2.World.Items);   // over the cap: it stays
        Assert.Equal(Inventory.Cap, full.Inventory.Hypos);
    }

    [Fact]
    public void A_hypo_heals_a_quarter_of_the_maximum_one_point_every_7_ticks_and_tab_uses_it()
    {
        // R-Hypo: Konoko's 200 health, at 100: a hypo sets 50 pending; one point at once, then one after each 6-tick pause.
        var (d, k) = Konoko();
        k.SetHealth(100);
        k.Inventory.Hypos = 2;
        var brain = new PlayerBrain();
        k.Brain = brain;
        brain.Input = new PlayerInput(0, 0, MathF.PI, Hypo: true);
        d.Run(1);
        Assert.Equal((1, 101, 49), (k.Inventory.Hypos, k.Health, k.PendingHypo));
        d.Run(7);   // still held: no second hypo
        Assert.Equal((1, 102, 48), (k.Inventory.Hypos, k.Health, k.PendingHypo));
        brain.Input = new PlayerInput(0, 0, MathF.PI);
        d.Run(7 * 48);
        Assert.Equal((150, 0), (k.Health, k.PendingHypo));

        // Near the maximum the rest of the hypo is rescaled as overhealth (1 × the maximum): 190 + 50 → 200 + 160.
        k.SetHealth(190);
        Assert.True(k.UseHypo());
        Assert.Equal((0, 170), (k.Inventory.Hypos, k.PendingHypo));
        Assert.False(k.UseHypo());   // none left
        d.Run(64 + 160);   // 10 points below the maximum on ticks 1, 8, … 64; 160 above it, one a tick
        Assert.Equal((360, 0), (k.Health, k.PendingHypo));
        d.Run(160 * 11);   // then one point every 11 ticks back down to the maximum
        Assert.Equal(200, k.Health);
    }

    [Fact]
    public void Holster_and_draw_move_the_weapon_at_their_action_frames()
    {
        var (d, k) = Konoko(WeaponClasses.Pistol());
        Press(d, k, Holster);
        d.Run(12);   // KONPISholster: action frame 13
        Assert.Equal("KONPISholster", k.Controller.Overlay(OverlaySlot.Weapon).Animation!.ShortName);
        Assert.True(k.Armed);
        d.Run(1);
        Assert.True(k.Holstered);
        Assert.False(k.Weapon!.Live);
        Assert.Equal(AnimationVarient.None, k.Controller.WeaponVarient);
        Assert.Equal("pistol 10/10 +0 clips holstered", k.WeaponState);

        Press(d, k, Holster);   // the same key draws
        d.Run(9);   // KONOKOdraw_pis: action frame 10
        Assert.Equal("KONOKOdraw_pis", k.Controller.Overlay(OverlaySlot.Weapon).Animation!.ShortName);
        Assert.True(k.Holstered);
        d.Run(1);
        Assert.True(k.Armed);
        Assert.True(k.Weapon.Live);
        Assert.Equal(AnimationVarient.RightPistol, k.Controller.WeaponVarient);

        // The striker family: no holster or draw overlay, full-body ones instead.
        var striker = new FighterSetup
        {
            Name = "striker", Shape = StickHitShape.Instance,
            Moves = new MovementSet(MoveAnimations.KonokoAnimations().Concat(CombatAnimations.KonokoCombat()).Concat(new[]
            {
                MoveAnimations.Move("STRPISidle1", T.Stand, S.Standing, S.Standing, 60, varient: AnimationVarient.RightPistol),
                CombatAnimations.Anim("STRPISholster", T.Holster, S.Standing, S.Standing, 30, varient: AnimationVarient.RightPistol, actionFrame: 15),
                CombatAnimations.Anim("STRIKEdraw_pis", T.DrawPistol, S.Standing, S.Standing, 30, varient: AnimationVarient.None, actionFrame: 12),
            })),
        };
        var (d2, s) = Konoko(WeaponClasses.Pistol(), setup: striker);
        d2.Run(2);   // in the pistol stance
        Press(d2, s, Holster);
        d2.Run(1);
        Assert.Equal("STRPISholster", s.Controller.Animation.ShortName);
        d2.Run(13);
        Assert.True(s.Armed);
        d2.Run(1);
        Assert.True(s.Holstered);
        Press(d2, s, Holster);   // inside the atomic holster animation: refused
        d2.Run(20);
        Assert.True(s.Holstered);
        Press(d2, s, Holster);
        d2.Run(11);
        Assert.Equal("STRIKEdraw_pis", s.Controller.Animation.ShortName);
        Assert.True(s.Holstered);
        d2.Run(1);
        Assert.True(s.Armed);
    }

    [Fact]
    public void NoHolster_weapons_cannot_be_holstered()
    {
        var (d, k) = Konoko(WeaponClasses.WaveMotion());
        Press(d, k, Holster);
        d.Run(40);
        Assert.True(k.Armed);
        Assert.Null(k.Controller.Overlay(OverlaySlot.Weapon).Animation);
    }

    [Fact]
    public void Holstering_before_the_reload_action_frame_keeps_the_clip()
    {
        // Review Focus 3 (the hit and throw variants: ArmedFighterTests).
        var (d, k) = Konoko();
        k.Arm(new Weapon(WeaponClasses.Pistol(), 3));
        k.Inventory.Clips = 1;
        Press(d, k, new CombatIntent(MovementIntent.None, Reload: true));
        d.Run(20);   // the reload overlay plays (from tick 10)
        Assert.True(k.Reloading);
        Press(d, k, Holster);
        d.Run(1);
        Assert.False(k.Reloading);
        Assert.Equal("KONPISholster", k.Controller.Overlay(OverlaySlot.Weapon).Animation!.ShortName);
        d.Run(60);
        Assert.True(k.Holstered);
        Assert.Equal((3, 1), (k.Weapon!.Magazine, k.Inventory.Clips));

        Press(d, k, Holster);
        d.Run(20);
        Press(d, k, new CombatIntent(MovementIntent.None, Reload: true));
        d.Run(60);
        Assert.Equal((10, 0), (k.Weapon.Magazine, k.Inventory.Clips));   // drawn again, the clip still reloads
    }

    [Fact]
    public void Two_fighters_reaching_one_weapon_on_the_same_tick_only_one_gets_it()
    {
        // Review Focus 5: both press on the same tick; the lower id takes it at the action frame, the other ends empty-handed.
        var d = new CombatDriver(null, null, WeaponClasses.Library());
        var a = d.Add(new Vector3(-3, 0, 0), MathF.PI / 2, setup: CombatDriver.KonokoArmed);
        var b = d.Add(new Vector3(3, 0, 0), -MathF.PI / 2, team: Teams.Syndicate, setup: CombatDriver.KonokoArmed);
        var item = Lying(d, WeaponClasses.Rifle(), Vector3.Zero);
        Press(d, a, PickUp);
        Press(d, b, PickUp);
        d.Run(1);
        Assert.True(a.PickingUp && b.PickingUp);
        d.Run(14);
        Assert.Same(item.Weapon, a.Weapon);
        Assert.Null(b.Weapon);
        Assert.False(b.PickingUp);
        Assert.Empty(d.World.Items);
        d.Run(40);
        Assert.Null(b.Weapon);
        Assert.Single(d.World.Particles.Particles, p => p.IsSlot);   // one rifle, one slot
    }

    [Fact]
    public void Dropped_weapon_stays_by_default()
    {
        var (d, k) = Konoko(WeaponClasses.Pistol());
        Press(d, k, new CombatIntent(MovementIntent.None, Drop: true));
        d.Run(1);
        var item = Assert.Single(d.World.Items);
        Assert.True(float.IsPositiveInfinity(item.FadeLeft));
        d.Run(Pickups.FreeTicks + Pickups.FadeTicks + 100);
        Assert.Contains(item, d.World.Items);
        Assert.Equal(1, item.Opacity);
    }

    [Fact]
    public void Dropped_weapon_falls_hovers_lies_4800_ticks_then_fades_over_600_unless_NoFade()
    {
        var fading = new CombatSettings { DisableFade = false };
        var (d, k) = Konoko(WeaponClasses.Pistol(), fading);
        Press(d, k, new CombatIntent(MovementIntent.None, Drop: true));
        d.Run(1);
        Assert.Null(k.Weapon);
        var item = Assert.Single(d.World.Items);
        Assert.False(item.Landed);
        Assert.Equal(5399, item.FadeLeft);
        d.RunUntil(() => item.Landed, 40);
        Assert.Equal(0.5f, item.Position.Y, 4);   // HoveringHeight above the floor
        while (d.World.Tick < 4800) d.Run(1);
        Assert.Equal(1, item.Opacity);            // 4800 ticks of free time: still opaque
        d.Run(300);
        Assert.Equal(0.5f, item.Opacity, 3);      // half way through the 600-tick fade
        while (d.World.Tick < 5399) d.Run(1);
        Assert.Contains(item, d.World.Items);
        d.Run(1);   // 5400 ticks after the drop
        Assert.True(item.Gone);
        Assert.Empty(d.World.Items);

        var (d2, heavy) = Konoko(WeaponClasses.WaveMotion(), fading);
        Press(d2, heavy, new CombatIntent(MovementIntent.None, Drop: true));
        d2.Run(6000);
        Assert.True(float.IsPositiveInfinity(Assert.Single(d2.World.Items).FadeLeft));
    }

    [Fact]
    public void Pickup_during_a_CanPickup_slide()
    {
        var (d, k) = Konoko();
        var item = Lying(d, WeaponClasses.Pistol(), new Vector3(0, 0, 3));
        var slide = CombatAnimations.Anim("KONOKOrun_slide", T.CrouchForward, S.None, S.RunSlide, 41, height: 2f,
            varient: AnimationVarient.Sprint | AnimationVarient.Combat, flags: AnimationFlags.CanPickup);
        k.Controller.Play(slide, 0);
        Press(d, k, PickUp);
        d.Run(1);
        Assert.Same(item.Weapon, k.Weapon);   // taken at once, the slide goes on
        Assert.Equal("KONOKOrun_slide", k.Controller.Animation.ShortName);
        Assert.False(k.PickingUp);
    }

    [Fact]
    public void F_with_a_rifle_plays_PunchRifle()
    {
        foreach (var (weapon, drawn, expected) in new[]
                 {
                     (WeaponClasses.Rifle(), true, "KONRIFcomb_p"), (WeaponClasses.Pistol(), true, "KONCOMcomb_p"),
                     (WeaponClasses.Rifle(), false, "KONCOMcomb_p"),
                 })
        {
            var (d, k) = Konoko();
            k.Arm(new Weapon(weapon, weapon.Data.MaxShots), drawn);
            d.Run(2);
            d.Press(k, punch: true);
            d.Run(1);
            Assert.Equal(expected, k.Controller.Animation.ShortName);
        }
    }

    [Fact]
    public void Left_mouse_fires_and_does_not_punch_when_armed()
    {
        var (d, k) = Konoko(WeaponClasses.Pistol());
        var brain = new PlayerBrain();
        k.Brain = brain;
        brain.Input = new PlayerInput(0, 0, MathF.PI, Fire: true);
        d.Run(30, _ => Assert.False(k.Controller.Animation.IsAttack));
        Assert.Equal(3, k.Weapon!.ShotsFired);
        Assert.Equal("pistol 7/10 +0 clips", k.WeaponState);

        brain.Input = new PlayerInput(0, 0, MathF.PI, Swap: true);   // holster, then left mouse punches
        d.Run(20);
        Assert.True(k.Holstered);
        brain.Input = new PlayerInput(0, 0, MathF.PI, Fire: true);
        d.Run(1);
        Assert.True(k.Controller.Animation.IsAttack);
        Assert.Equal(3, k.Weapon.ShotsFired);
    }
}
