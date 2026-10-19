using System.Numerics;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using static OniNextgen.Formats.Tests.Support.ParticleClasses;
using A = OniNextgen.Formats.Templates.ParticleActionType;
using E = OniNextgen.Formats.Templates.ParticleEvent;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>Movement and orientation actions (docs/formats/particles.md §3.1, R-MoveLine, R-PartGravity, R-Drag, R-Spiral).</summary>
public class ParticleMovementTests
{
    /// <summary>A particle of <paramref name="record"/> in the air (no floor nearby to matter), frame = identity (local +Y up).</summary>
    private static (CombatWorld World, Particle P) Fly(ParticleClassRecord record, Vector3 velocity, Quaternion? frame = null)
    {
        var world = World(new BoxCollisionWorld(), null, record);
        var p = world.Particles.Create(world.Particles.Library.Find(record.Name)!, new Vector3(0, 100, 0),
            frame ?? Quaternion.Identity, velocity, null)!;
        return (world, p);
    }

    [Fact]
    public void Without_MoveLine_a_particle_does_not_move()
    {
        var (world, p) = Fly(New("still").Life(1).Build(), new Vector3(0, 0, 15));
        world.Run(10);
        Assert.Equal(new Vector3(0, 100, 0), p.Position);
        Assert.Equal(new Vector3(0, 0, 15), p.Velocity);
    }

    [Fact]
    public void W1_tap_like_bolt_moves_15_units_per_tick()
    {
        // 900 u/s along its forward, set by the class itself.
        var tap = New("tap").Life(30)
            .On(E.Update, A.MoveLine)
            .On(E.Create, A.SetVelocity, F(900), I(0), I(1)).Build();
        var world = World(new BoxCollisionWorld(), null, tap);
        var p = world.Spawn("tap", new Vector3(0, 10, 0), forward: Vector3.UnitZ);

        Assert.Equal(15f, p.Velocity.Z, 4);
        world.Run(10);
        Assert.Equal(150f, p.Position.Z, 3);
        Assert.Equal(new Vector3(0, 10, 135), p.PreviousPosition, new Vector3Comparer(1e-3f));
    }

    [Fact]
    public void Gravity_fraction_half_falls_0_03_units_per_tick_squared()
    {
        var ball = New("ball").Life(30).On(E.Update, A.MoveLine).On(E.Update, A.MoveGravity, F(0.5f)).Build();
        var (world, p) = Fly(ball, Vector3.Zero);

        world.Run(10);
        Assert.Equal(-0.3f, p.Velocity.Y, 4);
        Assert.Equal(100 - 0.03f * 45, p.Position.Y, 3);   // moved before each tick's pull: 0.03 × (0 + 1 + … + 9)
    }

    [Fact]
    public void Drag_never_goes_below_the_minimum_speed()
    {
        // w7_scc_p00 darts: 250 u/s, resistance 5 per s, minimum 15 u/s.
        var dart = New("dart").Life(20).On(E.Update, A.MoveLine).On(E.Update, A.MoveResistance, F(5), F(15)).Build();
        var (world, p) = Fly(dart, new Vector3(0, 0, 250f / 60));

        world.Run(1);
        Assert.Equal(250f / 60 * (1 - 5f / 60), p.Velocity.Length(), 4);
        world.Run(200);
        Assert.Equal(0.25f, p.Velocity.Length(), 4);
        Assert.Equal(0.25f, p.Velocity.Z, 4);
    }

    [Fact]
    public void SetVelocity_follows_an_accelerating_speed_variable()
    {
        // w3_phr_p01: speed 0 → 10000 at 3000 per s, SetVelocity(speed, local, no sideways).
        var phase = New("phase").Life(10).Var("speed", F(0))
            .On(E.Update, A.AnimateToValue, new[] { "speed" }, F(3000), F(10000))
            .On(E.Update, A.SetVelocity, V("speed"), I(0), I(1))
            .On(E.Update, A.MoveLine).Build();
        var (world, p) = Fly(phase, Vector3.Zero, ParticleMath.Frame(Vector3.UnitX, Vector3.UnitY));

        world.Run(60);
        Assert.Equal(3000f, p.Float("speed"), 1);
        Assert.Equal(new Vector3(50, 0, 0), p.Velocity, new Vector3Comparer(1e-2f));
        Assert.Equal(50f * 61 / 2, p.Position.X, 0);   // 50/60 + 100/60 + … + 50
    }

    [Fact]
    public void RotateY_spins_360_degrees_per_second()
    {
        var spin = New("spin").Life(30).On(E.Update, A.RotateY, I(0), F(360), I(1)).Build();
        var (world, p) = Fly(spin, Vector3.UnitX);
        var cmp = new Vector3Comparer(1e-3f);

        world.Run(15);
        Assert.Equal(-Vector3.UnitZ, Vector3.Transform(Vector3.UnitX, p.Orientation), cmp);
        Assert.Equal(-Vector3.UnitZ, p.Velocity, cmp);           // RotateVelocity 1
        Assert.Equal(Vector3.UnitY, p.Forward, cmp);             // spinning about its own forward axis
        world.Run(45);
        Assert.Equal(Vector3.UnitX, Vector3.Transform(Vector3.UnitX, p.Orientation), cmp);
    }

    [Fact]
    public void StopIfSlow_brings_the_ball_to_rest()
    {
        // The SBG ball stops below 8 u/s; here a drag of 30 per s halves its speed every tick.
        var ball = New("ball").Life(30)
            .On(E.Update, A.MoveLine)
            .On(E.Update, A.MoveResistance, F(30), F(0))
            .On(E.Update, A.MoveGravity, F(0.5f))
            .On(E.Update, A.StopIfSlow, F(8)).Build();
        var (world, p) = Fly(ball, new Vector3(0, 0, 2.5f));

        world.Run(4);
        Assert.False(p.Stopped);
        for (int i = 0; i < 100 && !p.Stopped; i++) world.Step();
        var rest = p.Position;
        world.Run(30);
        Assert.Equal((true, Vector3.Zero, rest), (p.Stopped, p.Velocity, p.Position));
    }

    [Fact]
    public void Spiral_offset_circles_the_line_of_flight()
    {
        // w4_psm_p02-like: theta advances 360 per s (6° per tick) at radius 3 around a straight flight along +Z.
        var spiral = New("spiral").Life(10).Var("theta", F(0))
            .On(E.Update, A.MoveSpiral, new[] { "theta" }, F(3), F(360))
            .On(E.Update, A.MoveLine).Build();
        var (world, p) = Fly(spiral, new Vector3(0, 0, 1), ParticleMath.Frame(Vector3.UnitZ, Vector3.UnitY));
        var offsets = new List<Vector3>();

        for (int i = 0; i < 15; i++)
        {
            world.Run(1);
            Assert.Equal(3f, p.Offset.Length(), 4);
            Assert.Equal(0f, p.Offset.Z, 4);                                   // perpendicular to the flight
            Assert.Equal(new Vector3(0, 100, i + 1), p.Position, new Vector3Comparer(1e-4f));   // the line stays straight
            Assert.Equal(p.Position + p.Offset, world.Particles.Look(p).Position);
            offsets.Add(p.Offset);
        }
        Assert.Equal(90f, p.Float("theta"), 3);
        float six = 6 * MathF.PI / 180;
        var cmp = new Vector3Comparer(1e-4f);
        Assert.Equal(new Vector3(-3 * MathF.Cos(six), 3 * MathF.Sin(six), 0), offsets[0], cmp);   // local X = −world X here
        Assert.Equal(new Vector3(0, 3, 0), offsets[14], cmp);                                  // a quarter turn: along local Z
    }
}

/// <summary>Compares vectors component-wise within a tolerance.</summary>
public sealed class Vector3Comparer(float tolerance) : IEqualityComparer<Vector3>
{
    public bool Equals(Vector3 a, Vector3 b) => Vector3.Distance(a, b) <= tolerance;
    public int GetHashCode(Vector3 v) => 0;
}
