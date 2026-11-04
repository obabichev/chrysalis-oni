using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using static OniNextgen.Formats.Tests.Support.ParticleClasses;
using A = OniNextgen.Formats.Templates.ParticleActionType;
using E = OniNextgen.Formats.Templates.ParticleEvent;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>R-Glass (level-objects.md §6): panes break by particle damage and blasts, shards, StopIfBreakable, env_show, env_broken.</summary>
public class GlassTests
{
    private const ParticleFlags1 Walls = ParticleFlags1.CollideWithWalls;

    /// <summary>A shard: it falls straight for 2 s.</summary>
    private static readonly ParticleClassRecord Shard = New(Scenery.GlassShardClass).Life(2).On(E.Update, A.MoveLine).Build();

    /// <summary>A bullet that damages the wall it hits and dies there.</summary>
    private static readonly ParticleClassRecord Bullet = New("bullet").Life(2).Flags(Walls)
        .On(E.Update, A.MoveLine).On(E.HitWall, A.DamageEnvironment, F(10)).On(E.HitWall, A.Chop).Build();

    /// <summary>A bolt like w8_mbo: it damages the wall, flies on through breakable surfaces, dies on others.</summary>
    private static readonly ParticleClassRecord Piercer = New("piercer").Life(2).Flags(Walls)
        .On(E.Update, A.MoveLine).On(E.HitWall, A.DamageEnvironment, F(50)).On(E.HitWall, A.StopIfBreakable).On(E.HitWall, A.Chop)
        .Build();

    /// <summary>A bomb: one DamageBlast of radius 8 with environment damage, then Die.</summary>
    private static readonly ParticleClassRecord Bomb = New("bomb").Life(1)
        .On(E.Update, A.DamageBlast, F(0), F(0), F(0), F(8), F(0), I(0), I(0), I(1)).On(E.Update, A.Die).Build();

    /// <summary>A charge like charge_small and charge_medium: a blast of radius 8 on its Explode list, its DamageEnvironment input empty.</summary>
    private static readonly ParticleClassRecord Charge = New("charge").Life(0)
        .On(E.Explode, A.DamageBlast, F(0), F(0), F(0), F(8), F(0), I(0), I(1)).Build();

    private static PieceKey Glass(int quad) => new(PieceKind.Glass, quad);

    /// <summary>
    /// Two 10 × 10 panes in the plane z = 50: quad 1 over x −5…5 and quad 2 over x 10…20, both y 0…10 (pane 1 in group
    /// 7 with the plain quad 10 when <paramref name="grouped"/>), solid boxes in the collision world and their triangles
    /// in the shot collision; a static wall at z 80.
    /// </summary>
    private static (LevelWorld World, BoxCollisionWorld Collision) Panes(bool grouped = false, params string[] scripts)
    {
        var list = new List<LevelPiece>
        {
            new(Glass(1), new[] { 1 }, grouped ? 7 : null, true),
            new(Glass(2), new[] { 2 }, null, true),
        };
        if (grouped) list.Add(new LevelPiece(new PieceKey(PieceKind.Group, 7), new[] { 10 }, 7, true));
        var collision = BoxCollisionWorld.Flat()
            .AddPiece(Glass(1), new Box(new Vector3(-5, 0, 49.9f), new Vector3(5, 10, 50.1f)))
            .AddPiece(Glass(2), new Box(new Vector3(10, 0, 49.9f), new Vector3(20, 10, 50.1f)))
            .Add(new Vector3(-50, 0, 80), new Vector3(50, 30, 82));
        var shots = new ShotCollision(Array.Empty<Vector3>(), Array.Empty<string?>())
        {
            Pieces = new Dictionary<PieceKey, PieceFaces> { [Glass(1)] = Pane(-5), [Glass(2)] = Pane(10) },
        };
        var data = LevelWorlds.Data(scripts.Length > 0 ? scripts : new[] { "func void main(void) { }" },
            pieces: new LevelPieces(list), shots: shots, particles: Library(Shard, Bullet, Piercer, Bomb, Charge),
            objects: LevelWorlds.Objects(null, new[] { new ParticleObject(1, new Vector3(0, 5, 44), Vector3.Zero, "charge", "placed", 0, Vector2.Zero) }));
        var world = LevelWorlds.World(data, collision: collision);
        world.Start();
        return (world, collision);
    }

    /// <summary>A pane's two triangles in engine metres, corners (x, 0), (x + 10, 0), (x + 10, 10), (x, 10) at z 50.</summary>
    private static PieceFaces Pane(float x)
    {
        Vector3 P(float px, float py) => OniSpace.ToEngine(new Vector3(px, py, 50));
        var (p0, p1, p2, p3) = (P(x, 0), P(x + 10, 0), P(x + 10, 10), P(x, 10));
        return new PieceFaces(new[] { p0, p1, p2, p0, p2, p3 }, new string?[] { "glass", "glass" });
    }

    private static Particle Fire(LevelWorld world, string name, float x) =>
        world.Combat.Spawn(name, new Vector3(x, 5, 20), velocity: new Vector3(0, 0, 4));

    private static int Shards(LevelWorld world) => world.Combat.Particles.Particles.Count(p => p.Alive && p.Class.Name == Scenery.GlassShardClass);

    [Fact]
    public void A_placed_charge_set_off_by_the_scripts_breaks_the_pane_in_its_radius_but_its_class_elsewhere_does_not()
    {
        var (world, _) = Panes();
        var spawned = world.Combat.Spawn("charge", new Vector3(0, 5, 44));   // the class, not placed: as a weapon's blast
        world.Combat.Particles.Send(spawned!, E.Explode);
        Assert.True(world.Scenery.Intact(Glass(1)));
        Assert.True(world.Scripts.Execute("particle placed do explode").Ok);
        Assert.False(world.Scenery.Intact(Glass(1)));   // 6 units away
        Assert.True(world.Scenery.Intact(Glass(2)));    // 11.7 units away
    }

    [Fact]
    public void A_bullet_breaks_the_one_pane_it_hits_which_then_lets_everything_through_and_sheds_shards()
    {
        var (world, collision) = Panes();
        var bullet = Fire(world, "bullet", 0);
        int broke = -1;
        for (int i = 0; i < 12 && broke < 0; i++)
        {
            world.Step();
            if (world.Scenery.BrokenThisTick.Count > 0) broke = world.Tick - 1;
        }
        Assert.Equal(7, broke);   // 30 units at 4 per tick: the 8th step
        Assert.Equal((Glass(1), 7), Assert.Single(world.Scenery.BrokenThisTick));
        Assert.False(bullet.Alive);
        Assert.Equal((true, false, false), (world.Scenery.IsBroken(Glass(1)), world.Pieces.Visible(Glass(1)), collision.IsSolid(Glass(1))));
        Assert.Equal((false, true), (world.Scenery.IsBroken(Glass(2)), collision.IsSolid(Glass(2))));
        Assert.Equal(Scenery.ShardsPerCell, Shards(world));   // a 10 × 10 pane is one 15-unit cell
        Assert.All(world.Combat.Particles.Particles.Where(p => p.Class.Name == Scenery.GlassShardClass), s =>
            Assert.True(s.Position.X is >= -5 and <= 5 && s.Position.Y is >= 0 and <= 10 && MathF.Abs(s.Position.Z - 50) < 1e-3f));
        Assert.Null(collision.Cast(new Vector3(0, 5, 40), new Vector3(0, 5, 60)));

        world.Step();
        Assert.Empty(world.Scenery.BrokenThisTick);
    }

    [Fact]
    public void Stop_if_breakable_lets_a_bolt_fly_on_through_glass_but_not_through_a_wall()
    {
        var (world, _) = Panes();
        var through = Fire(world, "piercer", 0);
        for (int i = 0; i < 12; i++) world.Step();
        Assert.True(world.Scenery.IsBroken(Glass(1)));
        Assert.True(through.Alive);
        Assert.True(through.Position.Z > 60);
        for (int i = 0; i < 10; i++) world.Step();
        Assert.False(through.Alive);   // the wall at z 80 is not breakable: Chop
        Assert.InRange(through.Position.Z, 79, 80);
    }

    [Fact]
    public void A_blast_with_environment_damage_breaks_every_pane_it_touches()
    {
        var (world, _) = Panes();
        world.Combat.Spawn("bomb", new Vector3(0, 5, 44));   // 6 units from pane 1, 11.7 from pane 2
        world.Step();
        Assert.Equal((true, false), (world.Scenery.IsBroken(Glass(1)), world.Scenery.IsBroken(Glass(2))));
        var pushed = world.Combat.Particles.Particles.Where(p => p.Class.Name == Scenery.GlassShardClass).ToList();
        Assert.Equal(Scenery.ShardsPerCell, pushed.Count);
        Assert.All(pushed, s => Assert.True(s.Velocity.Z > 0));   // pushed off the pane, away from the blast's side
    }

    [Fact]
    public void Env_show_hides_a_group_with_its_glass_and_showing_it_repairs_the_glass()
    {
        var (world, collision) = Panes(grouped: true);
        var group = new PieceKey(PieceKind.Group, 7);
        world.Scenery.Damage(Glass(1), new Vector3(0, 5, 50), Vector3.UnitZ);
        Assert.True(world.Scenery.IsBroken(Glass(1)));

        world.Scripts.Execute("env_show 7 0");
        Assert.Equal((false, false, false), (world.Pieces.Visible(group), world.Pieces.Visible(Glass(1)), collision.IsSolid(Glass(1))));
        world.Scripts.Execute("env_show 7 1");
        Assert.Equal((true, true, true, false), (world.Pieces.Visible(group), world.Pieces.Visible(Glass(1)), collision.IsSolid(Glass(1)),
            world.Scenery.IsBroken(Glass(1))));
        Assert.True(world.Scenery.Intact(Glass(1)));

        world.Scenery.Damage(Glass(1), new Vector3(0, 5, 50), Vector3.UnitZ);   // breaks again once repaired
        Assert.True(world.Scenery.IsBroken(Glass(1)));
    }

    [Fact]
    public void Env_broken_counts_the_groups_of_a_range_without_an_intact_pane()
    {
        var pieces = new LevelPieces(Enumerable.Range(0, 3).Select(i => new LevelPiece(Glass(100 + i), new[] { 100 + i }, 3001 + i, true)));
        var data = LevelWorlds.Data(new[] { "func void check(void) { if (env_broken(3001, 3003) eq 2) dprint(\"two\"); }" }, pieces: pieces);
        var world = LevelWorlds.World(data);
        var lines = new List<string>();
        world.DebugPrinted += lines.Add;
        world.Start();
        Assert.Equal(0, world.Scenery.Broken(3001, 3003));

        world.Scenery.Damage(Glass(100), Vector3.Zero, Vector3.UnitZ);
        world.Scripts.Execute("env_show 3002 0");   // a hidden group counts as broken (the original's broken bit)
        // Either order; one group; groups without any pane count as broken too: (b − a + 1) − groups with an intact pane.
        Assert.Equal((2, 2, 1, 0, 4), (world.Scenery.Broken(3001, 3003), world.Scenery.Broken(3003, 3001), world.Scenery.Broken(3001, 3001),
            world.Scenery.Broken(3003, 3003), world.Scenery.Broken(3001, 3005)));
        world.Scripts.Execute("check");
        Assert.Equal(new[] { "two" }, lines);
    }

    [Fact]
    public void Without_a_level_world_nothing_breaks_and_stop_if_breakable_does_nothing()
    {
        var level = BoxCollisionWorld.Flat().AddPiece(Glass(1), new Box(new Vector3(-5, 0, 49.9f), new Vector3(5, 10, 50.1f)));
        var d = new CombatDriver(level, null, Library(Piercer));
        var bolt = d.World.Spawn("piercer", new Vector3(0, 5, 20), velocity: new Vector3(0, 0, 4));
        d.Run(12);
        Assert.False(bolt.Alive);
        Assert.True(level.IsSolid(Glass(1)));
    }
}
