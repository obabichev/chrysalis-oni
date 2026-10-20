using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using static OniNextgen.Formats.Tests.Support.ControllerDriver;
using S = OniNextgen.Formats.Templates.AnimationState;
using T = OniNextgen.Formats.Templates.AnimationType;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>
/// Weapons leaving the hand in a fight (docs/formats/weapons.md §3.4, §4: R-Drop, R-DisarmHand, R-Disarm) with Konoko's
/// synthetic armed set: disarm throws, plain throws and knockdowns that drop the gun, and death.
/// </summary>
public class DisarmTests
{
    /// <summary>A pistol-carrying opponent: Konoko's armed set under another name.</summary>
    private static readonly FighterSetup Striker = new() { Name = "striker", Moves = CombatAnimations.KonokoArmed(), Shape = StickHitShape.Instance };

    /// <summary>A left-handed opponent (ninja-like): its pistol stand is LeftPistol, so it holds the gun in its left fist.</summary>
    private static readonly FighterSetup Ninja = new()
    {
        Name = "ninja",
        Moves = new MovementSet(MoveAnimations.KonokoArmedAnimations().Concat(CombatAnimations.KonokoCombat())
            .Append(MoveAnimations.Move("NINPISidle1", T.Stand, S.Standing, S.Standing, 60, varient: AnimationVarient.LeftPistol,
                flags: AnimationFlags.DoAim))),
        Shooter = ShooterStats.Default with { LeftHanded = true },
        Shape = StickHitShape.Instance,
    };

    /// <summary>
    /// Konoko (unarmed unless <paramref name="konokoWeapon"/>) at the origin facing +Z, an opponent <paramref name="distance"/>
    /// ahead facing her with a pistol (7 rounds), drawn or holstered.
    /// </summary>
    private static (CombatDriver D, Fighter K, Fighter V, Weapon Gun) Opponent(float distance, FighterSetup? setup = null, bool drawn = true,
        WeaponClass? konokoWeapon = null, int? health = null)
    {
        var d = new CombatDriver(null, null, WeaponClasses.Library());
        var k = d.Add(Vector3.Zero, 0, setup: CombatDriver.KonokoArmed);
        var v = d.Add(new Vector3(0, 0, distance), MathF.PI, team: Teams.Syndicate, setup: setup ?? Striker, health: health);
        if (konokoWeapon is not null) k.Arm(new Weapon(konokoWeapon, konokoWeapon.Data.MaxShots));
        var gun = new Weapon(WeaponClasses.Pistol(), 7);
        v.Arm(gun, drawn);
        d.Run(2);
        return (d, k, v, gun);
    }

    /// <summary>Forward + punch (or kick) once.</summary>
    private static void Grab(CombatDriver d, Fighter k, bool kick = false)
    {
        d.Press(k, punch: !kick, kick: kick, direction: North);
        d.Run(1);
    }

    [Fact]
    public void Konoko_disarms_a_striker_holding_a_pistol()
    {
        // weapons.md §8: KONPISthrow_fw_p + _tgt; the weapon changes hands at Konoko's frame 97; the victim takes 20 at
        // its frame 80 and ends FallenBack; the magazine is kept.
        var (d, k, v, gun) = Opponent(12);
        Grab(d, k);
        Assert.Equal("KONPISthrow_fw_p", k.Controller.Animation.ShortName);
        Assert.Equal("KONPISthrow_fw_p_tgt", v.Controller.Animation.ShortName);
        Assert.Same(v, k.Disarming);
        var thrown = new List<HitEvent>();
        void Collect(CombatWorld w) => thrown.AddRange(w.Hits.Where(h => h.Outcome == HitOutcome.Thrown));
        d.Run(95, Collect);
        Assert.Equal(96, k.Controller.Frame);
        Assert.Same(gun, v.Weapon);
        Assert.Null(k.Weapon);
        d.Run(1, Collect);
        Assert.Same(gun, k.Weapon);
        Assert.True(k.Armed);
        Assert.Null(v.Weapon);
        Assert.Null(k.Disarming);
        Assert.Equal(7, gun.Magazine);
        Assert.Equal(AnimationVarient.RightPistol, k.Controller.WeaponVarient);
        Assert.All(gun.SlotParticles, p => Assert.True(p!.Alive));
        Assert.Empty(d.World.Items);
        d.Run(200, Collect);
        var hit = Assert.Single(thrown);
        Assert.Equal((20, 80, k), (hit.Damage, hit.Frame, hit.Attacker));
        Assert.Equal(180, v.Health);
        Assert.Equal(S.FallenBack, v.Controller.State);
        Assert.Same(gun, k.Weapon);
    }

    [Fact]
    public void A_left_handed_ninja_is_disarmed_through_the_mirror_rule()
    {
        var (d, k, v, gun) = Opponent(12, Ninja);
        Assert.Equal(AnimationVarient.LeftPistol, v.Controller.WeaponVarient);
        // Every disarm target is RightPistol: a strict lookup finds nothing for the ninja's LeftPistol.
        Assert.Empty(k.Moves.Candidates(S.Standing, T.Thrown11, v.Controller.Varient));
        Grab(d, k);
        Assert.Equal("KONPISthrow_fw_p", k.Controller.Animation.ShortName);
        Assert.Equal("KONPISthrow_fw_p_tgt", v.Controller.Animation.ShortName);
        d.RunUntil(() => k.Weapon is not null, 200);
        Assert.Equal(97, k.Controller.Frame);
        Assert.Same(gun, k.Weapon);
        Assert.Equal(AnimationVarient.RightPistol, k.Controller.WeaponVarient);   // in Konoko's right hand now
        Assert.Null(v.Weapon);
    }

    [Fact]
    public void A_holstered_weapon_cannot_be_stolen()
    {
        var (d, k, v, gun) = Opponent(12, drawn: false);
        Grab(d, k);
        Assert.Equal("KONCOMthrow_fw_p", k.Controller.Animation.ShortName);   // the plain throw
        Assert.Equal("KONCOMthrow_fw_p_tgt", v.Controller.Animation.ShortName);
        Assert.Null(k.Disarming);
        d.Run(200);
        Assert.Null(k.Weapon);
        Assert.Same(gun, v.Weapon);
        Assert.True(v.Holstered);

        // Out of the plain throw's reach (12) but inside the disarm's (15): no throw at all.
        var (e, x, y, _) = Opponent(13.5f, drawn: false);
        Grab(e, x);
        Assert.Equal("KONCOMpunch_fw", x.Controller.Animation.ShortName);
        Assert.Null(y.ThrownBy);
    }

    [Fact]
    public void An_armed_thrower_throws_without_disarming()
    {
        var (d, k, v, gun) = Opponent(12, konokoWeapon: WeaponClasses.Pistol());
        var own = k.Weapon;
        Grab(d, k);
        Assert.Equal("KONCOMthrow_fw_p", k.Controller.Animation.ShortName);
        Assert.Equal("KONCOMthrow_fw_p_tgt", v.Controller.Animation.ShortName);   // no DropWeapon: she keeps it
        Assert.Null(k.Disarming);
        d.Run(200);
        Assert.Same(own, k.Weapon);
        Assert.Same(gun, v.Weapon);
        Assert.Empty(d.World.Items);
    }

    [Fact]
    public void Plain_throw_target_drops_the_weapon()
    {
        // The forward kick throw has no disarm; its target (Thrown2) carries DropWeapon: the gun leaves the hand at once.
        var (d, k, v, gun) = Opponent(12);
        Grab(d, k, kick: true);
        Assert.Equal("KONCOMthrow_fw_k", k.Controller.Animation.ShortName);
        Assert.Equal("KONCOMthrow_fw_k_tgt", v.Controller.Animation.ShortName);
        Assert.Null(v.Weapon);
        var item = Assert.Single(d.World.Items);
        Assert.Same(gun, item.Weapon);
        Assert.Equal(7, gun.Magazine);
        Assert.All(gun.SlotParticles, Assert.Null);
        d.Run(200);
        Assert.Null(k.Weapon);
        Assert.True(item.Landed);
    }

    [Fact]
    public void A_knocked_down_partner_drops_its_gun_and_cannot_fire_while_down()
    {
        // Review Focus 4: the partner holds the trigger all along; Konoko's forward punch (KnockdownHead) floors it.
        var (d, k, p, gun) = Opponent(16);
        d.Hold(p, new CombatIntent(MovementIntent.None, Fire: true));
        d.Run(20);
        Assert.True(gun.ShotsFired > 0);
        d.Press(k, punch: true, direction: North);
        HitEvent? hit = null;
        d.RunUntil(() => (hit = d.World.Hits.FirstOrDefault(h => h.Victim == p)) is not null, 40);
        Assert.Equal(T.KnockdownHead, hit!.Reaction);
        Assert.Null(p.Weapon);   // dropped at the knockdown's start
        var item = Assert.Single(d.World.Items);
        Assert.Same(gun, item.Weapon);
        int fired = gun.ShotsFired;

        // Down, it cannot fire, reload or pick the gun up; on its feet again it is unarmed.
        d.Hold(p, new CombatIntent(MovementIntent.None, Fire: true, Reload: true, PickUp: true));
        d.RunUntil(() => Reactions.StanceOf(p.Controller) == Stance.Fallen, 60);
        d.Run(30);
        Assert.Equal(fired, gun.ShotsFired);
        Assert.Equal(0, p.LastFire.Shots);
        Assert.Null(p.Weapon);
        d.Hold(p, new CombatIntent(new MovementIntent(new Vector2(0, -1))));
        d.RunUntil(() => Reactions.StanceOf(p.Controller) == Stance.Standing, 200);
        Assert.Null(p.Weapon);
        Assert.Equal(AnimationVarient.None, p.Controller.WeaponVarient);

        // Konoko walks to the gun, which has landed by now, and picks it up.
        Assert.True(item.Landed);
        d.Hold(p, CombatIntent.None);
        var to = item.Position - k.Position;
        d.Hold(k, new CombatIntent(Move(Vector2.Normalize(new Vector2(to.X, to.Z)))));
        d.RunUntil(() => Pickups.InReach(k, item), 200);
        d.Hold(k, CombatIntent.None).Run(20);
        int at = d.World.Tick + 1;
        d.Scripts[k.Id] = t => t == at ? new CombatIntent(MovementIntent.None, PickUp: true) : CombatIntent.None;
        d.RunUntil(() => k.Weapon is not null, 60);
        Assert.Same(gun, k.Weapon);
        Assert.Empty(d.World.Items);
    }

    [Fact]
    public void Death_drops_the_weapon()
    {
        foreach (bool drawn in new[] { true, false })
        {
            // The jab deals 4: a partner with 4 health dies of it, drawn or holstered.
            var (d, k, v, gun) = Opponent(10, drawn: drawn, health: 4);
            d.Press(k, punch: true);
            d.RunUntil(() => !v.Alive, 30);
            Assert.Null(v.Weapon);
            var item = Assert.Single(d.World.Items);
            Assert.Same(gun, item.Weapon);
            Assert.All(gun.SlotParticles, Assert.Null);
            d.RunUntil(() => item.Landed, 100);
            Assert.Contains(item, d.World.Items);
        }
    }
}
