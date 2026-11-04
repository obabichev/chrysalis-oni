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

/// <summary>The actions only environment and effect classes use (particles.md §3.1: R-Drift, R-SpiralTangent, R-AttractGravity).</summary>
public class ParticleEnvironmentActionTests
{
    private static Vector3 Near(Vector3 v) => new(MathF.Round(v.X, 3), MathF.Round(v.Y, 3), MathF.Round(v.Z, 3));

    [Fact]
    public void RotateZ_spins_about_the_local_Z()
    {
        var world = World(New("spin").On(E.Update, A.RotateZ, I(0), F(90 * 60), I(0)).Build());
        var p = world.Spawn("spin", forward: Vector3.UnitY);
        var up = p.Up;
        world.Run(1);
        Assert.Equal(Near(up), Near(p.Up));          // Z stays
        Assert.Equal(0, Vector3.Dot(p.Forward, Vector3.UnitY), 3);   // Y turned a quarter
    }

    [Fact]
    public void MoveDrift_accelerates_along_its_direction_to_MaxSpeed_and_damps_the_rest()
    {
        // Steam: Acceleration 0.6 and MaxSpeed 12 (u/s), DirY 10 (not a unit vector), world space.
        var steam = New("steam").Life(10).On(E.Update, A.MoveDrift, F(0.6f), F(12), F(30), F(0), F(10), F(0), I(1)).Build();
        var world = World(steam);
        var p = world.Spawn("steam", velocity: new Vector3(1, 0, 0));
        world.Run(1);
        Assert.Equal(0.01f, p.Velocity.Y, 4);       // 0.6 u/s more in a tick, in u/tick
        Assert.Equal(0.5f, p.Velocity.X, 3);        // 30 per second: half in a tick
        world.Run(100);
        Assert.Equal(0.2f, p.Velocity.Y, 3);        // 12 u/s and no more
        Assert.Equal(0, p.Velocity.X, 3);
    }

    [Fact]
    public void MoveDrift_with_no_MaxSpeed_keeps_accelerating_and_keeps_a_faster_speed()
    {
        var world = World(New("free").Life(10).On(E.Update, A.MoveDrift, F(60), F(0), F(0), F(0), F(1), F(0), I(1)).Build(),
            New("slowed").Life(10).On(E.Update, A.MoveDrift, F(60), F(60), F(0), F(0), F(1), F(0), I(1)).Build());
        var free = world.Spawn("free");
        var fast = world.Spawn("slowed", velocity: new Vector3(0, 5, 0));
        world.Run(10);
        Assert.Equal(10, free.Velocity.Y, 3);
        Assert.Equal(5, fast.Velocity.Y, 3);        // above MaxSpeed already: the drift does not brake it
    }

    [Fact]
    public void MoveDrift_in_local_space_follows_the_frame()
    {
        var world = World(New("local").Life(10).On(E.Update, A.MoveDrift, F(60), F(0), F(0), F(0), F(1), F(0), I(0)).Build());
        var p = world.Spawn("local", forward: Vector3.UnitX);
        world.Run(1);
        Assert.Equal(1, p.Velocity.X, 3);
    }

    [Fact]
    public void KillBeyondPoint_kills_past_the_value_on_its_axis_and_side()
    {
        var snow = New("snow").Life(100).On(E.Update, A.MoveLine).On(E.Update, A.KillBeyondPoint, I(3), F(45)).Build();
        var up = New("up").Life(100).On(E.Update, A.MoveLine).On(E.Update, A.KillBeyondPoint, I(4), F(5)).Build();
        var world = World(snow, up);
        var flake = world.Spawn("snow", new Vector3(0, 50, 0), velocity: new Vector3(0, -1, 0));
        var other = world.Spawn("up", velocity: new Vector3(0, 0, 1));
        world.Run(4);
        Assert.True(flake.Alive);
        Assert.True(other.Alive);
        world.Run(2);
        Assert.False(flake.Alive);                  // below y 45 (−Y)
        Assert.False(other.Alive);                  // past z 5 (+Z)
    }

    [Fact]
    public void SpiralTangent_pushes_sideways_and_advances_theta()
    {
        // env_snow_p01: Theta a variable, Radius and RotateSpeed inputs; pushed 60 u/s = 1 unit a tick.
        var snow = New("snow").Life(100).Var("theta", F(0))
            .On(E.Update, A.SpiralTangent, V("theta"), F(60), F(90 * 60)).Build();
        var world = World(snow);
        var p = world.Spawn("snow", forward: Vector3.UnitZ);
        world.Run(1);
        Assert.Equal(90, p.Float("theta"), 2);
        Assert.Equal(1, p.Position.Length(), 3);
    }

    [Fact]
    public void AttractGravity_pulls_harder_when_near_and_a_negative_one_repels()
    {
        var pull = New("pull").Life(100).On(E.Update, A.AttractGravity, F(100), F(0), I(0)).Build();
        var push = New("push").Life(100).On(E.Update, A.AttractGravity, F(-100), F(0.5f), I(1)).Build();
        var d = new CombatDriver(particles: Library(pull, push));
        var target = d.Add(Vector3.Zero, 0);
        var chest = target.HitSpheres()[(int)Bone.Chest].Center;

        var far = d.World.Spawn("pull", chest + new Vector3(20, 0, 0));
        var near = d.World.Spawn("pull", chest + new Vector3(10, 0, 0));
        var away = d.World.Spawn("push", chest + new Vector3(1, 5, 0));
        far.Attractor = near.Attractor = away.Attractor = target;
        d.World.Run(1);
        chest = target.HitSpheres()[(int)Bone.Chest].Center;
        Assert.Equal(-0.25f, far.Velocity.X, 2);     // 100 / 20²
        Assert.Equal(-1f, near.Velocity.X, 2);       // 100 / 10²
        Assert.Equal(0.5f, away.Velocity.X, 2);      // capped; height ignored
        Assert.Equal(0, away.Velocity.Y, 3);
    }

    [Fact]
    public void SetTextureTick_keeps_its_tick()
    {
        var world = World(New("flash").On(E.Update, A.SetTextureTick, F(7)).Build());
        var p = world.Spawn("flash");
        world.Run(1);
        Assert.Equal(7, p.TextureTick);
    }
}
