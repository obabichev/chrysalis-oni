using System.Numerics;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using static OniNextgen.Formats.Tests.Support.ParticleClasses;
using A = OniNextgen.Formats.Templates.ParticleActionType;
using E = OniNextgen.Formats.Templates.ParticleEvent;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>Emitters, links and emitter-control actions (docs/formats/particles.md §5, R-EmitAccum, R-Orphans, R-Prime).</summary>
public class ParticleEmitterTests
{
    private const EmitterFlags Threshold = EmitterFlags.IncreaseParticleCount | EmitterFlags.TurnOffAtThreshold;

    /// <summary>An immortal particle that does nothing (what the emitters under test create).</summary>
    private static ParticleClassRecord Dot(string name = "dot") => New(name).Build();

    private static int Count(CombatWorld world, string name) => world.Particles.Particles.Count(p => p.Alive && p.Class.Name == name);

    private static List<Particle> Children(CombatWorld world, string name = "dot") =>
        world.Particles.Particles.Where(p => p.Alive && p.Class.Name == name).ToList();

    [Fact]
    public void Continuous_0_04_s_over_60_ticks_emits_exactly_25()
    {
        var shell = New("shell").Emit(Emitter("dot", EmitterRate.Continuous, flags: EmitterFlags.InitiallyOn,
            parameters: (0, F(0.04f)))).Build();
        var world = World(shell, Dot());
        var p = world.Spawn("shell");

        world.Run(60);
        Assert.Equal(25, Count(world, "dot"));   // the first at once, then 24 at 2.4 ticks over the other 59
        Assert.Equal(25, p.Emitters[0].Count);
        Assert.Equal(59 - 24 * 2.4f, p.Emitters[0].Accumulator, 3);
    }

    /// <summary>
    /// R-EmitFirst: a Continuous emitter switched on emits at once, then counts its interval. Level 10's sprinklers
    /// (env_arc1_e00, 5.25 s) are started for 2 s by the script: counted from zero, they would never fire.
    /// </summary>
    [Fact]
    public void A_continuous_emitter_emits_at_once_when_activated_then_after_its_interval()
    {
        var shell = New("shell").On(E.Start, A.EmitActivate, I(0)).On(E.Stop, A.EmitDeactivate, I(0))
            .Emit(Emitter("dot", EmitterRate.Continuous, parameters: (0, F(5.25f)))).Build();
        var world = World(shell, Dot());
        var p = world.Spawn("shell");
        world.Run(30);
        Assert.Equal(0, Count(world, "dot"));   // off until activated

        world.Particles.Send(p, E.Start);
        world.Run(1);
        Assert.Equal(1, Count(world, "dot"));
        world.Run(314);
        Assert.Equal(1, Count(world, "dot"));
        world.Run(1);   // 315 ticks after the first
        Assert.Equal(2, Count(world, "dot"));

        world.Particles.Send(p, E.Stop);
        world.Particles.Send(p, E.Start);   // on again: at once
        world.Run(1);
        Assert.Equal(3, Count(world, "dot"));
    }

    [Fact]
    public void An_initially_on_continuous_emitter_emits_on_its_first_tick()
    {
        var shell = New("shell").Emit(Emitter("dot", EmitterRate.Continuous, flags: EmitterFlags.InitiallyOn,
            parameters: (0, F(2f)))).Build();
        var world = World(shell, Dot());
        world.Spawn("shell");
        world.Run(1);
        Assert.Equal(1, Count(world, "dot"));
        world.Run(119);
        Assert.Equal(1, Count(world, "dot"));
        world.Run(1);
        Assert.Equal(2, Count(world, "dot"));
    }

    [Fact]
    public void Distance_rate_emits_one_child_per_distance_moved()
    {
        // w5_sbg_p01's trail: one particle per 1.5 units travelled.
        var ball = New("ball").Life(30).On(E.Update, A.MoveLine)
            .Emit(Emitter("dot", EmitterRate.Distance, flags: EmitterFlags.InitiallyOn, parameters: (0, F(1.5f)))).Build();
        var world = World(new BoxCollisionWorld(), null, ball, Dot());
        world.Spawn("ball", velocity: new Vector3(0, 0, 2.5f));

        world.Run(9);   // 22.5 units
        Assert.Equal(15, Count(world, "dot"));
    }

    [Fact]
    public void Instant_with_threshold_1_emits_exactly_one()
    {
        // hitfle_e01: InitiallyOn, threshold 1, 6 copies = one burst of 6. A threshold of 5 emits 5 at once.
        var flash = New("flash").Emit(Emitter("dot", flags: EmitterFlags.InitiallyOn | Threshold, threshold: 1, copies: 6))
            .On(E.Pulse, A.EmitActivate, I(0)).Build();
        var burst = New("burst").Emit(Emitter("spark", flags: EmitterFlags.InitiallyOn | Threshold, threshold: 5)).Build();
        var world = World(flash, burst, Dot(), Dot("spark"));
        var f = world.Spawn("flash");
        world.Spawn("burst");

        world.Run(1);
        Assert.Equal((6, 5), (Count(world, "dot"), Count(world, "spark")));
        world.Run(10);
        Assert.Equal((6, 5), (Count(world, "dot"), Count(world, "spark")));
        Assert.False(f.Emitters[0].On);
        world.Particles.Send(f, E.Pulse);   // EmitActivate turns it on again with a fresh count
        world.Run(1);
        Assert.Equal(12, Count(world, "dot"));
    }

    [Fact]
    public void Copies_10_on_a_9_degree_ring()
    {
        // w7_scc_e01: 10 darts on a 9° ring at 250 u/s, emitted by Pulse.
        var shell = New("scc").Emit(Emitter("dot", direction: EmitterDirection.Ring, speed: 250, copies: 10,
                flags: EmitterFlags.OrientToVelocity, parameters: [(5, F(9)), (6, F(0))]))
            .On(E.Pulse, A.EmitParticles, I(0), I(1)).Build();
        var world = World(shell, Dot());
        var p = world.Spawn("scc", new Vector3(0, 10, 0), forward: Vector3.UnitZ);

        world.Particles.Send(p, E.Pulse);
        var darts = Children(world);
        Assert.Equal(10, darts.Count);
        var arounds = new List<float>();
        foreach (var d in darts)
        {
            Assert.Equal(250f / 60, d.Velocity.Length(), 4);
            Assert.Equal(9f, MathF.Acos(Vector3.Normalize(d.Velocity).Z) * 180 / MathF.PI, 3);
            Assert.Equal(Vector3.Normalize(d.Velocity), d.Forward, new Vector3Comparer(1e-4f));   // OrientToVelocity
            arounds.Add(MathF.Atan2(d.Velocity.Y, d.Velocity.X) * 180 / MathF.PI);
        }
        var sorted = arounds.Select(a => (a + 360) % 360).OrderBy(a => a).ToList();
        for (int i = 1; i < 10; i++) Assert.Equal(36f, sorted[i] - sorted[i - 1], 2);   // evenly spaced
    }

    [Fact]
    public void Cone_and_inaccurate_directions_stay_inside_their_angle()
    {
        var shell = New("shell")
            .Emit(Emitter("dot", direction: EmitterDirection.Cone, speed: 60, parameters: (5, F(10))))
            .Emit(Emitter("spark", direction: EmitterDirection.Inaccurate, speed: 60, parameters: [(5, F(4)), (6, F(2))]))
            .On(E.Pulse, A.EmitParticles, I(0), I(200))
            .On(E.Pulse, A.EmitParticles, I(1), I(200)).Build();
        var world = World(shell, Dot(), Dot("spark"));
        var p = world.Spawn("shell", forward: Vector3.UnitX);

        world.Particles.Send(p, E.Pulse);
        float Angle(Particle c) => MathF.Acos(Math.Clamp(Vector3.Normalize(c.Velocity).X, -1, 1)) * 180 / MathF.PI;
        var cone = Children(world).Select(Angle).ToList();
        var inaccurate = Children(world, "spark").Select(Angle).ToList();
        Assert.Equal((200, 200), (cone.Count, inaccurate.Count));
        Assert.All(cone, a => Assert.InRange(a, 0, 10.001f));
        Assert.Contains(cone, a => a > 7);
        Assert.All(inaccurate, a => Assert.InRange(a, 0, 6.001f));   // BaseAngle 4 + Inaccuracy 2 × the shooter's 1
        Assert.Contains(inaccurate, a => a > 4.5f);
    }

    [Fact]
    public void Children_start_in_the_parents_frame_along_local_Y()
    {
        var shell = New("shell")
            .Emit(Emitter("dot", speed: 60, position: EmitterPosition.Offset, parameters: [(2, F(1)), (3, F(5)), (4, F(0))]))
            .Emit(Emitter("spark", speed: 60, position: EmitterPosition.Circle, parameters: [(2, F(2)), (3, F(2))]))
            .On(E.Pulse, A.EmitParticles, I(0), I(1))
            .On(E.Pulse, A.EmitParticles, I(1), I(20)).Build();
        var world = World(shell, Dot(), Dot("spark"));
        var parent = world.Spawn("shell", new Vector3(10, 20, 30), forward: Vector3.UnitX);   // local Y = +X, Z = +Y, X = Y × Z = +Z
        var cmp = new Vector3Comparer(1e-4f);

        world.Particles.Send(parent, E.Pulse);
        var child = Assert.Single(Children(world));
        Assert.Equal(new Vector3(15, 20, 31), child.Position, cmp);   // offset (1, 5, 0) in the parent's frame
        Assert.Equal(new Vector3(1, 0, 0), child.Velocity, cmp);
        Assert.Equal(Vector3.UnitX, child.Forward, cmp);                // Orientation LocalPosY
        Assert.Equal(Vector3.UnitY, child.Up, cmp);                     // OrientationUp LocalPosZ
        Assert.Same(parent, child.Parent);
        Assert.All(Children(world, "spark"), s =>
        {
            var d = s.Position - parent.Position;
            Assert.Equal(2f, d.Length(), 3);
            Assert.Equal(0f, d.X, 3);                                   // the circle lies across local Y
        });
    }

    [Fact]
    public void Linked_child_follows_with_LockPositionToLink_and_gets_BrokenLink_when_the_link_dies()
    {
        var mover = New("mover").Life(1).On(E.Update, A.MoveLine)
            .Emit(Emitter("follower", link: new EmitterLink(EmitterLinkKind.This, -1)))
            .On(E.Pulse, A.EmitParticles, I(0), I(1)).Build();
        var follower = New("follower").Flags2(ParticleFlags2.LockPositionToLink).Var("broken", F(0))
            .On(E.BrokenLink, A.SetVariable, new[] { "broken" }, F(1)).Build();
        var world = World(new BoxCollisionWorld(), null, mover, follower);
        var m = world.Spawn("mover", velocity: new Vector3(0, 0, 2));
        world.Particles.Send(m, E.Pulse);
        var f = Assert.Single(Children(world, "follower"));

        Assert.Same(m, f.Link);
        world.Run(5);
        Assert.Equal(m.Position, f.Position);
        Assert.Equal(new Vector3(0, 0, 10), f.Position);
        Assert.Equal(m.Position, world.Particles.Look(f).LinkPosition);
        world.Particles.Kill(m, raiseDie: false);
        world.Run(1);
        Assert.Equal((1f, null, true), (f.Float("broken"), f.Link, f.Alive));
        world.Run(1);
        Assert.Equal(new Vector3(0, 0, 10), f.Position);   // stays where its link died
        Assert.Equal(new Vector3(0, 0, 10), world.Particles.Look(f).LinkPosition);   // R-BeamHold: the ribbon reaches there a moment longer
        world.Run(ParticleWorld.RibbonHoldTicks);
        Assert.Null(world.Particles.Look(f).LinkPosition);
    }

    [Fact]
    public void Children_outlive_their_parent()
    {
        var parent = New("parent").Life(1).Emit(Emitter("dot", flags: EmitterFlags.InitiallyOn | Threshold, threshold: 3))
            .On(E.Pulse, A.Die).Build();
        var world = World(parent, Dot());
        var p = world.Spawn("parent");

        world.Run(1);
        world.Particles.Send(p, E.Pulse);
        world.Run(100);
        Assert.False(p.Alive);
        Assert.Equal(3, Count(world, "dot"));
        Assert.All(Children(world), c => Assert.Same(p, c.Parent));
    }

    [Fact]
    public void Damage_owner_passes_only_through_HasDamageOwner()
    {
        var root = New("root")
            .Emit(Emitter("owned"))
            .Emit(Emitter("plain"))
            .On(E.Pulse, A.EmitParticles, I(0), I(1))
            .On(E.Pulse, A.EmitParticles, I(1), I(1)).Build();
        var owned = New("owned").Flags(ParticleFlags1.HasDamageOwner)
            .Emit(Emitter("leaf", flags: EmitterFlags.InitiallyOn | Threshold, threshold: 1)).Build();
        var plain = New("plain")
            .Emit(Emitter("leaf", flags: EmitterFlags.InitiallyOn | Threshold, threshold: 1)).Build();
        var leaf = New("leaf").Flags(ParticleFlags1.HasDamageOwner).Build();
        var d = new CombatDriver(particles: Library(root, owned, plain, leaf));
        var konoko = d.Add(Vector3.Zero, 0);
        var world = d.World;
        var r = world.Spawn("root", owner: konoko);

        world.Particles.Send(r, E.Pulse);
        d.Run(1);
        Assert.Same(konoko, Assert.Single(Children(world, "owned")).Owner);
        Assert.Null(Assert.Single(Children(world, "plain")).Owner);
        var leaves = Children(world, "leaf");
        Assert.Equal(2, leaves.Count);
        Assert.Same(konoko, leaves.Single(l => l.Parent!.Class.Name == "owned").Owner);
        Assert.Null(leaves.Single(l => l.Parent!.Class.Name == "plain").Owner);   // the chain is broken
    }

    [Fact]
    public void SuperBallTrigger_primes_a_young_ball_only()
    {
        // w5_sbg_e01: Pulse fires a ball; Stop (trigger release) primes it when it is younger than FuseTime (0.5 s here).
        var gun = New("sbg").Emit(Emitter("ball", speed: 150))
            .On(E.Pulse, A.EmitParticles, I(0), I(1))
            .On(E.Stop, A.SuperBallTrigger, I(0), F(0.5f)).Build();
        var ball = New("ball").Life(30).Build();
        var world = World(gun, ball);
        var g = world.Spawn("sbg");

        world.Particles.Send(g, E.Pulse);
        var young = g.Emitters[0].LastEmitted!;
        world.Run(10);
        world.Particles.Send(g, E.Stop);
        Assert.True(young.Primed);

        world.Particles.Send(g, E.Pulse);
        var old = g.Emitters[0].LastEmitted!;
        world.Run(30);
        world.Particles.Send(g, E.Stop);
        Assert.NotSame(young, old);
        Assert.False(old.Primed);
    }

    [Fact]
    public void KillLastEmitted_chops_the_previous_flash()
    {
        var gun = New("gun").Emit(Emitter("flash"))
            .On(E.Pulse, A.KillLastEmitted, I(0))
            .On(E.Pulse, A.EmitParticles, I(0), I(1)).Build();
        var flash = New("flash").Life(1).Var("died", F(0)).On(E.Die, A.SetVariable, new[] { "died" }, F(1)).Build();
        var world = World(gun, flash);
        var g = world.Spawn("gun");

        world.Particles.Send(g, E.Pulse);
        var first = g.Emitters[0].LastEmitted!;
        world.Run(3);
        world.Particles.Send(g, E.Pulse);
        var second = g.Emitters[0].LastEmitted!;
        Assert.Equal((false, 0f), (first.Alive, first.Float("died")));
        Assert.True(second.Alive);
        Assert.Single(Children(world, "flash"));
    }
}
