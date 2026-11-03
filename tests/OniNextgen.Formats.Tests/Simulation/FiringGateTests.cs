using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using static OniNextgen.Formats.Tests.Support.ParticleClasses;
using A = OniNextgen.Formats.Templates.ParticleActionType;
using E = OniNextgen.Formats.Templates.ParticleEvent;
using S = OniNextgen.Formats.Templates.AnimationState;
using T = OniNextgen.Formats.Templates.AnimationType;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>
/// When a fighter may fire or start a reload (weapons.md R-Fire, R-Reload; final review of milestone 4b): not while
/// stunned, staggered, in a hit or knockdown reaction (a melee attack of her own does not stop the trigger); a shot on a thrown victim (R-ThrowHit,
/// R-Death); the Heavy flag (w11_ba1: no run or jump, spec §7.1).
/// </summary>
public class FiringGateTests
{
    private const ParticleFlags1 Hurts = ParticleFlags1.CollideWithWalls | ParticleFlags1.CollideWithChars | ParticleFlags1.HasDamageOwner;

    /// <summary>A self-immune bolt whose HitCharacter list is one DamageChar, then Chop.</summary>
    private static ParticleClassRecord Bolt(string name, float damage, float stun, float knockback, ParticleDamageType type) =>
        New(name).Life(30).Flags(Hurts)
            .On(E.Update, A.MoveLine)
            .On(E.HitWall, A.Chop)
            .On(E.HitCharacter, A.DamageChar, F(damage), F(stun), F(knockback), I((int)type), I(1))
            .On(E.HitCharacter, A.Chop)
            .Build();

    private static ParticleLibrary Library(params ParticleClassRecord[] extra) =>
        ParticleClasses.Library(WeaponClasses.Particles().Concat(extra).ToArray());

    /// <summary>An armed Konoko at the origin facing +Z holding the SMG (a shot every 5 ticks while held).</summary>
    private static (CombatDriver D, Fighter K) Armed(WeaponClass weapon, params ParticleClassRecord[] extra) =>
        Armed(weapon, weapon.Data.MaxShots, extra);

    private static (CombatDriver D, Fighter K) Armed(WeaponClass weapon, int magazine, params ParticleClassRecord[] extra)
    {
        var d = new CombatDriver(null, null, Library(extra));
        var k = d.Add(Vector3.Zero, 0, setup: CombatDriver.KonokoArmed);
        k.Arm(new Weapon(weapon, magazine));
        return (d, k);
    }

    /// <summary>A bolt flying at her from 40 units ahead (−Z).</summary>
    private static void ShootAt(CombatDriver d, string name) =>
        d.World.Spawn(name, new Vector3(0, 10, 40), velocity: new Vector3(0, 0, -15));

    private static readonly CombatIntent Trigger = new(MovementIntent.None, Fire: true);

    [Fact]
    public void A_stunned_fighter_holding_the_trigger_fires_nothing_until_the_stun_ends()
    {
        var (d, k) = Armed(WeaponClasses.Smg(), Bolt("stunner", 1, 60, 0, ParticleDamageType.MinorStun));
        d.Hold(k, Trigger);
        d.Run(3);
        ShootAt(d, "stunner");
        d.RunUntil(() => k.LastShot is not null, 10);
        Assert.Equal(T.Stun, k.LastShot!.Reaction);

        int fired = k.Weapon!.ShotsFired, stunTicks = 0;
        d.Run(59, _ =>
        {
            if (k.Controller.Animation.Type == T.Stun) stunTicks++;
        });
        Assert.Equal(59, stunTicks);
        Assert.Equal(fired, k.Weapon.ShotsFired);
        d.Run(12);   // the stun is over: the held trigger fires again
        Assert.True(k.Weapon.ShotsFired > fired);
    }

    [Fact]
    public void A_staggered_fighter_fires_nothing_and_starts_no_reload()
    {
        // MajorStun: 30 ticks of stagger, then the stun (particles.md §6.2).
        var (d, k) = Armed(WeaponClasses.Smg(), 20, Bolt("vdg", 1, 100, 0, ParticleDamageType.MajorStun));
        k.Inventory.Clips = 1;
        d.Hold(k, Trigger);
        d.Run(3);
        ShootAt(d, "vdg");
        d.RunUntil(() => k.LastShot is not null, 10);
        Assert.Equal(T.Stagger, k.LastShot!.Reaction);
        int fired = k.Weapon!.ShotsFired;
        d.Scripts[k.Id] = t => new CombatIntent(MovementIntent.None, Fire: true, Reload: t % 2 == 0);   // R pressed again and again
        d.Run(90);
        Assert.Equal(fired, k.Weapon.ShotsFired);
        Assert.False(k.Reloading);
    }

    [Fact]
    public void A_fighter_in_a_melee_hit_reaction_does_not_fire()
    {
        var (d, k) = Armed(WeaponClasses.Smg());
        var b = d.Add(new Vector3(0, 0, 10), MathF.PI, team: Teams.Syndicate);
        d.Hold(k, Trigger);
        d.Run(2);
        d.Press(b, punch: true);
        d.RunUntil(() => k.LastHit is { } hit && hit.Victim == k, 40);
        var reaction = k.LastHit!.Reaction;
        Assert.NotNull(reaction);
        int fired = k.Weapon!.ShotsFired, reacting = 0;
        d.Run(40, _ =>
        {
            if (k.Controller.Animation.Type != reaction || k.Controller.CanInterrupt) return;
            reacting++;
            Assert.Equal(0, k.LastFire.Shots);
        });
        Assert.True(reacting >= 1, $"{reacting} reaction ticks");   // the jab's hit stun is 2 ticks
        Assert.True(k.Weapon.ShotsFired > fired);   // the hit stun is over: the held trigger fires again
    }

    [Fact]
    public void A_fighter_fires_during_her_own_melee_attack_as_in_oni()
    {
        // Playtest 4 (the user's ruling, original Oni): the trigger works mid-punch; the shot leaves along the swung barrel.
        var (d, k) = Armed(WeaponClasses.Smg());
        d.Run(2);
        int at = d.World.Tick + 1;
        d.Scripts[k.Id] = t => new CombatIntent(MovementIntent.None, Punch: t == at, Fire: t > at);
        int attacking = 0, shots = 0;
        d.Run(30, _ =>
        {
            if (!k.Controller.Animation.IsAttack) return;
            attacking++;
            shots += k.LastFire.Shots;
        });
        Assert.True(attacking > 5, $"{attacking} attack ticks");
        Assert.True(shots >= 2, $"{shots} shots during the punch");
    }

    [Fact]
    public void A_thrown_victim_hit_by_a_shot_takes_the_damage_only_and_the_throw_goes_on()
    {
        var d = new CombatDriver(null, null, Library(Bolt("tap", 9, 0, 1.2f, ParticleDamageType.Normal)));
        var k = d.Add(Vector3.Zero, 0);
        var v = d.Add(new Vector3(0, 0, 10), MathF.PI, team: Teams.Syndicate, health: 100);
        d.Run(2);
        d.Press(k, punch: true, direction: new Vector2(0, 1));
        d.Run(1);
        var throwAnimation = v.Controller.Animation;
        Assert.Equal("KONCOMthrow_fw_p_tgt", throwAnimation.ShortName);
        d.World.Spawn("tap", new Vector3(v.Position.X, 10, -20), velocity: new Vector3(0, 0, 15), owner: k);   // self-immune: passes k

        d.RunUntil(() => v.LastShot is not null, 10);
        var shot = v.LastShot!;
        Assert.Equal((9, (T?)null, false, 91), (shot.Damage, shot.Reaction, shot.Overlay, v.Health));
        Assert.Same(throwAnimation, v.Controller.Animation);
        Assert.Same(k, v.ThrownBy);
        Assert.False(v.Controller.Overlay(OverlaySlot.Hit).Active);
    }

    [Fact]
    public void A_lethal_shot_on_a_thrown_victim_lets_the_throw_finish_and_she_stays_down()
    {
        var d = new CombatDriver(null, null, Library(Bolt("tap", 9, 0, 0, ParticleDamageType.Normal)));
        var k = d.Add(Vector3.Zero, 0);
        var v = d.Add(new Vector3(0, 0, 10), MathF.PI, team: Teams.Syndicate, health: 5);
        d.Run(2);
        d.Press(k, punch: true, direction: new Vector2(0, 1));
        d.Run(1);
        var throwAnimation = v.Controller.Animation;
        d.World.Spawn("tap", new Vector3(v.Position.X, 10, -20), velocity: new Vector3(0, 0, 15), owner: k);

        d.RunUntil(() => v.LastShot is not null, 10);
        Assert.False(v.Alive);
        Assert.Null(v.LastShot!.Reaction);
        Assert.Same(throwAnimation, v.Controller.Animation);   // R-ThrowHit: the throw goes on
        Assert.Equal(int.MaxValue, v.Controller.HoldTicks);       // R-Death: and she stays down after it
        d.Hold(v, new CombatIntent(new MovementIntent(new Vector2(0, -1))));   // she would get up and run if she could
        d.Run(400);
        Assert.Equal(S.FallenFront, v.Controller.State);
        Assert.Equal("KONCOMfallen_front", v.Controller.Animation.ShortName);
    }

    [Fact]
    public void With_a_heavy_weapon_drawn_she_cannot_run_or_jump()
    {
        var run = new CombatIntent(new MovementIntent(new Vector2(0, 1), Sprint: true, Jump: true));
        var (d, k) = Armed(WeaponClasses.WaveMotion());
        d.Hold(k, run);
        bool left = false, sprinted = false;
        var types = new HashSet<T>();
        d.Run(60, _ =>
        {
            left |= !k.Controller.OnFloor;
            sprinted |= k.Controller.Varient.HasFlag(AnimationVarient.Sprint);
            types.Add(k.Controller.Animation.Type);
        });
        Assert.False(left);
        Assert.False(sprinted);
        Assert.Contains(T.Walk, types);
        Assert.DoesNotContain(T.Run, types);
        Assert.True(k.Position.Z > 5);   // she still walks

        var (d2, light) = Armed(WeaponClasses.Pistol());   // the same input with a light weapon runs and jumps
        d2.Hold(light, run);
        bool jumped = false;
        d2.Run(60, _ => jumped |= !light.Controller.OnFloor);
        Assert.True(jumped);
    }
}
