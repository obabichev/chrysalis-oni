using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using static OniNextgen.Formats.Tests.Support.ParticleClasses;
using A = OniNextgen.Formats.Templates.ParticleActionType;
using E = OniNextgen.Formats.Templates.ParticleEvent;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>Particles against the level (docs/formats/particles.md §4, §7: R-PartCollide, R-Bounce, R-Prime, R-ImpactOrient, R-Impact).</summary>
public class ParticleWallTests
{
    /// <summary>A floor (top at y 0) and a wall across +Z from z 100 to 102, textured <paramref name="texture"/>.</summary>
    private static BoxCollisionWorld Range(string? texture = null, float thickness = 2) => BoxCollisionWorld.Flat()
        .Add(new Vector3(-50, 0, 100), new Vector3(50, 50, 100 + thickness), texture);

    private static List<Particle> Alive(CombatWorld world, string name) =>
        world.Particles.Particles.Where(p => p.Alive && p.Class.Name == name).ToList();

    [Fact]
    public void A_bolt_stops_at_the_wall_and_runs_HitWall_once()
    {
        var slug = New("slug").Life(30).Flags(ParticleFlags1.CollideWithWalls).Var("hits", F(0))
            .On(E.Update, A.MoveLine)
            .On(E.HitWall, A.AnimateLinear, new[] { "hits" }, F(60))
            .On(E.HitWall, A.StickToWall).Build();
        var world = World(Range(), null, slug, Bolt());
        var s = world.Spawn("slug", new Vector3(0, 10, 0), velocity: new Vector3(0, 0, 15));
        var b = world.Spawn("bolt", new Vector3(5, 10, 0), velocity: new Vector3(0, 0, 15));

        world.Run(6);
        Assert.Equal(90f, s.Position.Z, 3);
        Assert.Null(s.LastHit);
        world.Run(1);   // 90 → 105 crosses the wall face at 100
        var hit = s.LastHit!.Value;
        Assert.Equal(new Vector3(0, 10, 100), hit.Point, new Vector3Comparer(1e-4f));
        Assert.Equal(-Vector3.UnitZ, hit.Normal);
        Assert.Equal((ImpactData.DefaultMaterial, (Fighter?)null, -1), (hit.Material, hit.Victim, hit.Bone));
        Assert.Equal(100 - ParticleCollision.SurfaceGap, s.Position.Z, 4);
        Assert.Equal((1f, true, Vector3.Zero), (s.Float("hits"), s.Stopped, s.Velocity));
        Assert.False(b.Alive);   // the bolt's HitWall chops it at the same face
        Assert.Equal(new Vector3(5, 10, 100), b.LastHit!.Value.Point, new Vector3Comparer(1e-4f));

        world.Run(10);
        Assert.Equal(1f, s.Float("hits"));
        Assert.Equal(100 - ParticleCollision.SurfaceGap, s.Position.Z, 4);
    }

    [Fact]
    public void W8_mbo_speed_does_not_tunnel_a_one_unit_wall()
    {
        var world = World(BoxCollisionWorld.Flat().Add(new Vector3(-50, 0, 150), new Vector3(50, 50, 151)), null, Bolt());
        var b = world.Spawn("bolt", new Vector3(0, 10, 0), velocity: new Vector3(0, 0, 100));   // 6000 u/s

        world.Run(1);
        Assert.True(b.Alive);
        world.Run(1);   // 100 → 200 through a wall 1 unit thick
        Assert.False(b.Alive);
        Assert.Equal(150f, b.LastHit!.Value.Point.Z, 4);
    }

    [Fact]
    public void Bounce_reflects_with_direct_and_glancing_elasticity()
    {
        // w5_sbg_p01: ElasticDirect 0.64, ElasticGlancing 0.713.
        var ball = New("ball").Life(30).Flags(ParticleFlags1.CollideWithWalls)
            .On(E.Update, A.MoveLine)
            .On(E.HitWall, A.Bounce, F(0.64f), F(0.713f)).Build();
        var world = World(ball);
        var b = world.Spawn("ball", new Vector3(0, 1.5f, 0), velocity: new Vector3(1, -2, 0));
        var cmp = new Vector3Comparer(1e-4f);

        world.Run(1);   // y 1.5 → −0.5 crosses the floor at x 0.75
        Assert.Equal(new Vector3(0.75f, 0, 0), b.LastHit!.Value.Point, cmp);
        Assert.Equal(new Vector3(0.713f, 1.28f, 0), b.Velocity, cmp);
        Assert.Equal(new Vector3(0.75f, ParticleCollision.SurfaceGap, 0), b.Position, cmp);
        world.Run(1);
        Assert.Null(b.LastHit);
        Assert.Equal(1.28f + ParticleCollision.SurfaceGap, b.Position.Y, 4);
    }

    [Fact]
    public void Primed_ball_explodes_instead_of_bouncing()
    {
        // The SBG: Pulse fires a ball straight down at 150 u/s; releasing the trigger at once primes it (R-Prime).
        var gun = New("sbg").Emit(Emitter("ball", speed: 150))
            .On(E.Pulse, A.EmitParticles, I(0), I(1))
            .On(E.Stop, A.SuperBallTrigger, I(0), F(0.5f)).Build();
        var ball = New("ball").Life(30).Flags(ParticleFlags1.CollideWithWalls).Var("exploded", F(0))
            .On(E.Update, A.MoveLine)
            .On(E.HitWall, A.Bounce, F(0.64f), F(0.713f))
            .On(E.Explode, A.SetVariable, new[] { "exploded" }, F(1))
            .On(E.Explode, A.Die).Build();
        var world = World(gun, ball);
        var g = world.Spawn("sbg", new Vector3(0, 9, 0), forward: -Vector3.UnitY);

        world.Particles.Send(g, E.Pulse);
        var held = g.Emitters[0].LastEmitted!;
        world.Particles.Send(g, E.Pulse);
        var clicked = g.Emitters[0].LastEmitted!;
        world.Particles.Send(g, E.Stop);   // primes the last ball only
        Assert.Equal((false, true), (held.Primed, clicked.Primed));

        world.Run(4);   // 2.5 units per tick from 9 units up
        Assert.Equal((false, 1f), (clicked.Alive, clicked.Float("exploded")));
        Assert.Equal((true, 0f), (held.Alive, held.Float("exploded")));
        Assert.Equal(2.5f * 0.64f, held.Velocity.Y, 4);   // bounced
    }

    [Fact]
    public void StickToWall_stops_on_the_surface()
    {
        var casing = New("casing").Life(30).Flags(ParticleFlags1.CollideWithWalls)
            .On(E.Update, A.MoveLine)
            .On(E.Update, A.MoveGravity, F(1))
            .On(E.HitWall, A.StickToWall).Build();
        var world = World(casing);
        var c = world.Spawn("casing", new Vector3(0, 3, 0), velocity: new Vector3(0.5f, 0, 0));

        for (int i = 0; i < 60 && !c.Stopped; i++) world.Step();
        Assert.True(c.Stopped);
        var rest = c.Position;
        Assert.Equal(ParticleCollision.SurfaceGap, rest.Y, 4);
        world.Run(30);
        Assert.Equal((rest, Vector3.Zero, true), (c.Position, c.Velocity, c.Alive));
    }

    [Fact]
    public void ImpactEffect_spawns_the_material_entries_for_the_modifier()
    {
        // w1_tap on Metal: a sound-only Impact entry on Metal, the flash as a Damage entry on Solid (Light; Heavy has
        // another), a Projectile entry on Default (R-Impact per component).
        var particle = (string name, int orientation, int location, float offset) =>
            new ImpactEffectParticle(name, orientation, location, offset, false, false);
        var table = new ImpactEffectTable(new[] { "Bullet", "w1_tap" }, new[] { "Default", "Solid", "Metal" }, new[]
        {
            new ImpactEffect(1, 2, ImpactComponent.Impact, ImpactModifier.Any, "ting", Array.Empty<ImpactEffectParticle>()),
            new ImpactEffect(1, 1, ImpactComponent.Damage, ImpactModifier.Light, null, new[] { particle("flash", 3, 1, 2) }),
            new ImpactEffect(1, 1, ImpactComponent.Damage, ImpactModifier.Heavy, null, new[] { particle("bigflash", 3, 0, 0) }),
            new ImpactEffect(0, 0, ImpactComponent.Projectile, ImpactModifier.Any, null, new[] { particle("spark", 0, 0, 0) }),
        });
        var impacts = new ImpactData(table,
            new Dictionary<string, string?> { ["w1_tap"] = "Bullet", ["Bullet"] = null },
            new Dictionary<string, string?> { ["Metal"] = "Solid", ["Solid"] = "Default", ["Default"] = null },
            new Dictionary<string, string> { ["STEEL_A"] = "Metal" });
        ParticleClassRecord Shot(string name, int modifier) => New(name).Life(30).Flags(ParticleFlags1.CollideWithWalls)
            .On(E.Update, A.MoveLine)
            .On(E.HitWall, A.ImpactEffect, N("w1_tap"), I(modifier))
            .On(E.HitWall, A.Chop).Build();
        var records = new[] { Shot("light", 3), Shot("heavy", 1), New("flash").Build(), New("bigflash").Build(), New("spark").Build() };
        var (reached, _) = ParticleLibrary.Reachable(records.ToDictionary(r => r.Name), new[] { "light" }, impacts);
        Assert.Equal(new[] { "bigflash", "flash", "light", "spark" }, reached.OrderBy(n => n, StringComparer.Ordinal));
        var world = new CombatWorld(Range("STEEL_A"), null, Library(impacts, records));
        var cmp = new Vector3Comparer(1e-4f);

        var light = world.Spawn("light", new Vector3(0, 10, 90), velocity: new Vector3(0, 0, 15));
        world.Run(1);
        Assert.Equal("Metal", light.LastHit!.Value.Material);
        var flash = Assert.Single(Alive(world, "flash"));
        Assert.Equal(new Vector3(0, 10, 98), flash.Position, cmp);   // Location 1: 2 units off the wall
        Assert.Equal(-Vector3.UnitZ, flash.Forward, cmp);            // Orientation 3: along the normal
        Assert.Same(light, Assert.Single(Alive(world, "spark")).Parent);
        Assert.Empty(Alive(world, "bigflash"));

        world.Spawn("heavy", new Vector3(0, 10, 90), velocity: new Vector3(0, 0, 15));
        world.Run(1);
        Assert.Single(Alive(world, "bigflash"));
        Assert.Single(Alive(world, "flash"));
        Assert.Equal(2, Alive(world, "spark").Count);
    }

    [Fact]
    public void CollisionEffect_is_pushed_off_the_wall_and_faces_the_normal()
    {
        var shot = New("shot").Life(30).Flags(ParticleFlags1.CollideWithWalls | ParticleFlags1.HasDamageOwner)
            .On(E.Update, A.MoveLine)
            .On(E.HitWall, A.CollisionEffect, N("puff"), F(0.5f), I(3), I(1))
            .On(E.HitWall, A.CollisionEffect, N("streak"), F(0), I(2), I(0))
            .On(E.HitWall, A.CollisionEffect, N("nowhere"), F(0), I(3), I(0))
            .On(E.HitWall, A.Chop).Build();
        var library = Library(shot, New("puff").Flags(ParticleFlags1.HasDamageOwner).Build(), New("streak").Build());
        var d = new CombatDriver(Range(), null, library);
        var konoko = d.Add(new Vector3(0, 0, -40), 0);
        var world = d.World;
        var cmp = new Vector3Comparer(1e-4f);
        Assert.Contains(library.Warnings, w => w.Contains("nowhere"));

        world.Spawn("shot", new Vector3(0, 10, 90), velocity: new Vector3(0, -3, 12), owner: konoko);
        d.Run(1);   // reaches the wall face at z 100 two and a half units lower
        var puff = Assert.Single(Alive(world, "puff"));
        Assert.Equal(new Vector3(0, 7.5f, 99.5f), puff.Position, cmp);
        Assert.Equal(-Vector3.UnitZ, puff.Forward, cmp);
        Assert.Equal((Vector3.Zero, konoko), (puff.Velocity, puff.Owner));
        var streak = Assert.Single(Alive(world, "streak"));
        Assert.Equal(Vector3.Normalize(new Vector3(0, -3, -12)), streak.Forward, cmp);   // Orientation 2: reflected
        Assert.Null(streak.Owner);                                                      // no HasDamageOwner
    }

    [Fact]
    public void Particles_without_CollideWithWalls_pass_through()
    {
        var ghost = New("ghost").Life(30).On(E.Update, A.MoveLine).On(E.HitWall, A.Chop).Build();
        var world = World(Range(), null, ghost);
        var g = world.Spawn("ghost", new Vector3(0, 10, 0), velocity: new Vector3(0, 0, 15));

        world.Run(10);
        Assert.True(g.Alive);
        Assert.Equal(150f, g.Position.Z, 3);
        Assert.Null(g.LastHit);
    }
}
