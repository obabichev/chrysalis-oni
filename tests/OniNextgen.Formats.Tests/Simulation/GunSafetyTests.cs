using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>The line of fire (ai.md §4.1; ruling "The line of fire"): walls, glass and friends.</summary>
public class GunSafetyTests
{
    private static (CombatDriver D, Fighter Shooter, Fighter Target) Pair(BoxCollisionWorld? level = null)
    {
        var d = new CombatDriver(level, null, WeaponClasses.Library());
        var target = d.Add(Vector3.Zero, 0, team: Teams.Konoko, setup: CombatDriver.KonokoArmed);
        var shooter = d.Add(new Vector3(0, 0, 100), MathF.PI, team: Teams.Syndicate, setup: CombatDriver.KonokoArmed);
        d.Run(1);
        return (d, shooter, target);
    }

    private static Vector3 Chest(Fighter f) => LineOfSight.Pelvis(f) + new Vector3(0, 4, 0);

    [Fact]
    public void A_friend_in_the_line_of_fire_holds_the_trigger_until_the_line_clears()
    {
        var (d, shooter, target) = Pair();
        var from = shooter.Grip().Translation;
        Assert.True(GunSafety.ClearShot(d.World, shooter, target, from, Chest(target), out var none));
        Assert.Null(none);
        var friend = d.Add(new Vector3(3, 0, 50), 0, team: Teams.Syndicate, setup: CombatDriver.KonokoArmed);
        d.Run(1);
        Assert.False(GunSafety.ClearShot(d.World, shooter, target, from, Chest(target), out var inWay));
        Assert.Same(friend, inWay);
        friend.Controller.Teleport(new Vector3(5, 0, 50));          // 5 units across: clear
        d.Run(1);
        Assert.True(GunSafety.ClearShot(d.World, shooter, target, from, Chest(target), out _));
        friend.Controller.Teleport(new Vector3(0, 0, 120));         // behind the shooter: clear
        d.Run(1);
        Assert.True(GunSafety.ClearShot(d.World, shooter, target, from, Chest(target), out _));
        // A neutral or hostile character in the line is no friend: the original holds only for friends.
        var other = d.Add(new Vector3(0, 0, 50), 0, team: Teams.Konoko, setup: CombatDriver.KonokoArmed);
        d.Run(1);
        Assert.True(GunSafety.ClearShot(d.World, shooter, target, from, Chest(target), out _));
        Assert.Equal(4f, GunSafety.FriendRadius);
        Assert.Equal(8f, GunSafety.FriendHeight);
    }

    [Fact]
    public void A_friend_far_below_or_above_the_line_does_not_hold_it()
    {
        var (d, shooter, target) = Pair();
        var friend = d.Add(new Vector3(0, -12, 50), 0, team: Teams.Syndicate, setup: CombatDriver.KonokoArmed);
        d.Run(1);
        var from = shooter.Grip().Translation;
        Assert.Null(GunSafety.FriendInLine(d.World, shooter, target, from, Chest(target)));
        friend.Controller.Teleport(new Vector3(0, 0, 50));
        d.Run(1);
        Assert.Same(friend, GunSafety.FriendInLine(d.World, shooter, target, from, Chest(target)));
    }

    [Fact]
    public void Breakable_glass_does_not_block_the_line_but_a_wall_and_a_closed_door_do()
    {
        var wall = BoxCollisionWorld.Flat().Add(new Vector3(-50, 0, 49), new Vector3(50, 60, 51));
        var (d, shooter, target) = Pair(wall);
        Assert.False(GunSafety.ClearShot(d.World, shooter, target, shooter.Grip().Translation, Chest(target), out var friend));
        Assert.Null(friend);
        // The same slab as a breakable pane: the environment says it is glass, so the shot goes through; as a door
        // piece (not breakable) it blocks like the wall.
        // The pane is thin, as a level's glass quads are (a cast past it starts GlassStep behind the hit).
        var pane = new PieceKey(PieceKind.Glass, 7);
        var glass = BoxCollisionWorld.Flat().AddPiece(pane, new Box(new Vector3(-50, 0, 49.975f), new Vector3(50, 60, 50.025f)));
        (d, shooter, target) = Pair(glass);
        d.World.Particles.Environment = new Breakable(pane);
        Assert.True(GunSafety.ClearShot(d.World, shooter, target, shooter.Grip().Translation, Chest(target), out _));
        var door = new PieceKey(PieceKind.Door, 3);
        var shut = BoxCollisionWorld.Flat().AddPiece(door, new Box(new Vector3(-50, 0, 49), new Vector3(50, 60, 51)));
        (d, shooter, target) = Pair(shut);
        d.World.Particles.Environment = new Breakable(pane);
        Assert.False(GunSafety.ClearShot(d.World, shooter, target, shooter.Grip().Translation, Chest(target), out _));
    }

    /// <summary>An environment whose only breakable piece is <paramref name="pane"/>; damage does nothing.</summary>
    private sealed class Breakable(PieceKey pane) : IEnvironmentDamage
    {
        public bool IsBreakable(PieceKey piece) => piece == pane;
        public void Damage(PieceKey piece, Vector3 point, Vector3 direction) { }
        public void Blast(Vector3 center, float radius, float? push = null) { }
    }

    [Fact]
    public void The_margin_grows_with_the_shot_s_cone_up_to_its_cap()
    {
        // Measured on real data (Task 11): w2's shots leave in a cone of 4° + 1° × the class's inaccuracy, so a shot aimed
        // clear of a friend's 4 units still hit it. A cone of 7° at 50 units is 6 units across, capped at 4 more.
        var emitter = ParticleClasses.New("s_e01").Life(1)
            .Emit(ParticleClasses.Emitter(WeaponClasses.Shot, direction: EmitterDirection.Inaccurate, parameters: new[] { (5, ParticleClasses.F(4)), (6, ParticleClasses.F(1)) }))
            .Build();
        var particles = ParticleClasses.Library(emitter, ParticleClasses.Bolt(WeaponClasses.Shot));
        var cone = WeaponClasses.Make("cone", 10, Formats.Templates.WeaponFlags.Automatic,
            new[] { WeaponClasses.Slot("s_e01", 3.37f, usedAmmo: 1, shotDelay: 5, triggeredBy: 0) });
        var d = new CombatDriver(null, null, particles);
        var target = d.Add(Vector3.Zero, 0, team: Teams.Konoko, setup: CombatDriver.KonokoArmed);
        var shooter = d.Add(new Vector3(0, 0, 100), MathF.PI, team: Teams.Syndicate, setup: CombatDriver.KonokoArmed);
        shooter.Arm(new Weapon(cone, 10, true));
        shooter.Inaccuracy = 3;
        var friend = d.Add(new Vector3(6, 0, 50), 0, team: Teams.Syndicate, setup: CombatDriver.KonokoArmed);
        d.Run(1);
        Assert.InRange(GunSafety.ShotCone(d.World, shooter), MathF.Tan(6.9f * MathF.PI / 180), MathF.Tan(7.1f * MathF.PI / 180));
        var from = shooter.Grip().Translation;
        Assert.False(GunSafety.ClearShot(d.World, shooter, target, Chest(target)));                    // 6 < 4 + 4
        Assert.True(GunSafety.ClearShot(d.World, shooter, target, from, Chest(target), out _));        // the rule alone: 6 > 4
        friend.Controller.Teleport(new Vector3(11, 0, 50));   // the hand is a little to the side of the line
        d.Run(1);
        Assert.True(GunSafety.ClearShot(d.World, shooter, target, Chest(target)));                     // beyond the cap
        // A weapon without an Inaccurate emitter (the synthetic pistol): no margin.
        shooter.Arm(new Weapon(WeaponClasses.Pistol(), 10, true));
        Assert.Equal(0, GunSafety.ShotCone(d.World, shooter));
    }
}
