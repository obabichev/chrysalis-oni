using System.Numerics;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using static OniNextgen.Formats.Tests.Support.ParticleClasses;
using A = OniNextgen.Formats.Templates.ParticleActionType;
using E = OniNextgen.Formats.Templates.ParticleEvent;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>Attractors and steering (docs/formats/particles.md §3.1, §5.2: R-AttractSelect, R-Homing, R-Spring, R-AvoidWalls).</summary>
public class ParticleAttractorTests
{
    private static ParticleAttractor Attract(AttractorTarget target, AttractorSelector selector = AttractorSelector.Distance,
        float maxDistance = 300, float maxAngle = 180, float angleSelectMin = 3) =>
        new(target, selector, "", F(maxDistance), F(maxAngle), F(angleSelectMin), F(20), F(3));

    private static CombatDriver Range(ICollisionWorld? level, params ParticleClassRecord[] classes) => new(level, null, Library(classes));

    /// <summary>Where homing particles aim: the centre of the chest sphere.</summary>
    private static Vector3 Chest(Fighter f)
    {
        var spheres = new Sphere[Bones.Count];
        StickHitShape.Instance.Spheres(f.Controller, spheres);
        return spheres[(int)Bone.Chest].Center;
    }

    private static float Degrees(Vector3 a, Vector3 b) =>
        MathF.Acos(Math.Clamp(Vector3.Dot(Vector3.Normalize(a), Vector3.Normalize(b)), -1, 1)) * 180 / MathF.PI;

    [Fact]
    public void Homing_turns_at_most_TurnSpeed_per_tick()
    {
        // w6_vdg_p01: AttractHoming at 2000°/s = 33.3° per tick toward a target 90° off its course.
        var homer = New("homer").Life(30).Attractor(Attract(AttractorTarget.Characters))
            .On(E.Update, A.MoveLine)
            .On(E.Update, A.FindAttractor, F(1))
            .On(E.Update, A.AttractHoming, F(2000), I(0), I(0))
            .Build();
        var d = Range(null, homer);
        var target = d.Add(new Vector3(60, 0, 0), 0);
        var p = d.World.Spawn("homer", new Vector3(0, 10, 0), velocity: new Vector3(0, 0, 5));
        Assert.Same(target, p.Attractor);   // found when it was made

        var before = p.Velocity;
        Assert.True(Degrees(before, Chest(target) - p.Position) > 80);
        d.Run(1);
        Assert.Equal(2000f / 60, Degrees(before, p.Velocity), 2);
        Assert.Equal(5f, p.Velocity.Length(), 4);
        Assert.Equal(Vector3.Normalize(p.Velocity), p.Forward, new Vector3Comparer(1e-4f));
        for (int i = 0; i < 6; i++)
        {
            before = p.Velocity;
            d.Run(1);
            Assert.True(Degrees(before, p.Velocity) <= 2000f / 60 + 0.01f);
        }
        Assert.True(Degrees(p.Velocity, Chest(target) - p.Position) < 1, "on course for the chest");
    }

    [Fact]
    public void Nearest_hostile_is_chosen_by_distance_and_angle_selectors()
    {
        var byDistance = New("near").Life(30).Attractor(Attract(AttractorTarget.Hostiles, maxDistance: 200, maxAngle: 60)).Build();
        var byAngle = New("aligned").Life(30).Attractor(Attract(AttractorTarget.Hostiles, AttractorSelector.Angle, 200, 60)).Build();
        var anyone = New("anyone").Life(30).Attractor(Attract(AttractorTarget.Characters, maxDistance: 200, maxAngle: 60)).Build();
        var d = Range(null, byDistance, byAngle, anyone);
        var owner = d.Add(Vector3.Zero, 0);
        var friend = d.Add(new Vector3(0, 0, 20), MathF.PI);               // nearest of all, but on the owner's team
        var ahead = d.Add(new Vector3(0, 0, 150), MathF.PI, team: Teams.Syndicate);     // dead ahead, far
        var aside = d.Add(new Vector3(40, 0, 50), MathF.PI, team: Teams.Syndicate);     // nearer, about 39° off
        d.Add(new Vector3(0, 0, 250), MathF.PI, team: Teams.Syndicate);                 // beyond MaxDistance
        d.Add(new Vector3(-30, 0, 5), MathF.PI, team: Teams.Syndicate);                 // beyond MaxAngle
        d.Run(1);

        Particle Make(string name) => d.World.Spawn(name, new Vector3(0, 10, 0), forward: Vector3.UnitZ, owner: owner);
        Assert.Same(aside, Make("near").Attractor);
        Assert.Same(ahead, Make("aligned").Attractor);
        Assert.Same(friend, Make("anyone").Attractor);   // Characters: anyone but the owner
        Assert.NotSame(owner, Make("anyone").Attractor);
    }

    [Fact]
    public void No_attractor_through_walls_when_flagged()
    {
        var blind = New("blind").Life(30).Flags2(ParticleFlags2.DontAttractThroughWalls).Attractor(Attract(AttractorTarget.Characters)).Build();
        var seeing = New("seeing").Life(30).Attractor(Attract(AttractorTarget.Characters)).Build();
        var level = BoxCollisionWorld.Flat().Add(new Vector3(-50, 0, 30), new Vector3(50, 50, 32));
        var d = Range(level, blind, seeing);
        var target = d.Add(new Vector3(0, 0, 60), MathF.PI);
        d.Run(1);

        Assert.Null(d.World.Spawn("blind", new Vector3(0, 10, 0), forward: Vector3.UnitZ).Attractor);
        Assert.Same(target, d.World.Spawn("seeing", new Vector3(0, 10, 0), forward: Vector3.UnitZ).Attractor);
    }

    [Fact]
    public void Spring_acceleration_is_capped()
    {
        // w9_scr_p01: AttractSpring AccelRate 3, MaxAccel 1, DesiredDistance 5 (per second; per tick ÷ 60).
        var spring = New("spring").Life(30).Attractor(Attract(AttractorTarget.Characters))
            .On(E.Update, A.AttractSpring, F(3), F(1), F(5))
            .Build();
        var d = Range(null, spring);
        var target = d.Add(new Vector3(0, 0, 100), MathF.PI);
        d.Run(1);
        var chest = Chest(target);
        var far = d.World.Spawn("spring", chest - new Vector3(0, 0, 50), forward: Vector3.UnitZ);
        var close = d.World.Spawn("spring", chest - new Vector3(0, 0, 5.2f), forward: Vector3.UnitZ);

        d.Run(1);
        Assert.Equal(new Vector3(0, 0, 1f / 60), far.Velocity, new Vector3Comparer(1e-5f));        // 3/60 × 45 is capped at 1/60
        Assert.Equal(new Vector3(0, 0, 3f / 60 * 0.2f), close.Velocity, new Vector3Comparer(1e-5f)); // 0.2 beyond the desired distance
        d.Run(1);
        Assert.Equal(2f / 60, far.Velocity.Z, 5);   // without MoveLine it stays put and keeps accelerating
    }

    [Fact]
    public void AvoidWalls_turns_away_from_a_wall_ahead()
    {
        // w7_scc_p01's AvoidWalls: sense 35 ahead, turn at 90°/s (1.5° per tick), decay 360°/s².
        var dodger = New("dodger").Life(30).Flags(ParticleFlags1.CollideWithWalls)
            .Var("x", F(0)).Var("y", F(0)).Var("z", F(0)).Var("turn", F(0)).Var("walls", F(0))
            .On(E.Update, A.MoveLine)
            .On(E.Update, A.AvoidWalls, new[] { "x", "y", "z", "turn" }, F(0), F(35), F(90), F(360))
            .On(E.HitWall, A.AnimateLinear, new[] { "walls" }, F(60))
            .Build();
        var level = BoxCollisionWorld.Flat().Add(new Vector3(-200, 0, 50), new Vector3(200, 100, 52));
        var d = Range(level, dodger);
        var toward = d.World.Spawn("dodger", new Vector3(0, 10, 0), velocity: new Vector3(0.25f, 0, 1));
        var open = d.World.Spawn("dodger", new Vector3(0, 10, -10), velocity: new Vector3(0, 0, -1));

        var turns = new List<float>();
        for (int i = 0; i < 120; i++)
        {
            var before = toward.Velocity;
            d.Run(1);
            turns.Add(Degrees(before, toward.Velocity));
        }
        Assert.All(turns, t => Assert.True(t <= 1.5f + 1e-3f, $"turned {t}° in a tick"));
        Assert.Equal(1.5f, turns.Max(), 2);
        Assert.Equal(0f, toward.Float("walls"));
        Assert.True(toward.Velocity.Z < 0.2f, $"heading {toward.Velocity} still into the wall");
        Assert.Equal(Vector3.UnitY, new Vector3(toward.Float("x"), toward.Float("y"), toward.Float("z")), new Vector3Comparer(1e-4f));
        Assert.Equal(new Vector3(0, 0, -1), open.Velocity);
        Assert.Equal(0f, open.Float("turn"));
    }

    [Fact]
    public void Attractor_direction_emits_toward_the_target()
    {
        // w6_vdg_e01: one arc per hostile in its 60° cone (at least one), each homing on the one it was emitted toward.
        var arc = New("arc").Life(0.15f).Attractor(Attract(AttractorTarget.EmittedTowards)).On(E.Update, A.MoveLine).Build();
        var shell = New("vdg").Attractor(Attract(AttractorTarget.Hostiles, AttractorSelector.Angle, 75, 60))
            .Emit(Emitter("arc", direction: EmitterDirection.Attractor, speed: 500,
                flags: EmitterFlags.OnePerAttractor | EmitterFlags.AtLeastOne))
            .On(E.Pulse, A.EmitParticles, I(0), I(1))
            .Build();
        var d = Range(null, arc, shell);
        var owner = d.Add(Vector3.Zero, 0);
        var left = d.Add(new Vector3(20, 0, 40), MathF.PI, team: Teams.Syndicate);
        var right = d.Add(new Vector3(-30, 0, 50), MathF.PI, team: Teams.Syndicate);
        d.Run(1);
        var vdg = d.World.Spawn("vdg", new Vector3(0, 10, 0), forward: Vector3.UnitZ, owner: owner);

        d.World.Particles.Send(vdg, E.Pulse);
        var arcs = d.World.Particles.Particles.Where(p => p.Class.Name == "arc").ToList();
        Assert.Equal(2, arcs.Count);
        foreach (var (a, target) in arcs.Zip(new[] { left, right }))
        {
            Assert.Same(target, a.Attractor);
            Assert.Equal(Vector3.Normalize(Chest(target) - a.Position), Vector3.Normalize(a.Velocity), new Vector3Comparer(1e-4f));
            Assert.Equal(500f / 60, a.Velocity.Length(), 3);
        }

        d.World.Remove(left);
        d.World.Remove(right);
        d.World.Particles.Send(vdg, E.Pulse);
        var lone = d.World.Particles.Particles.Where(p => p.Class.Name == "arc").Except(arcs).Single();   // AtLeastOne
        Assert.Null(lone.Attractor);
        Assert.Equal(new Vector3(0, 0, 500f / 60), lone.Velocity, new Vector3Comparer(1e-4f));
        Assert.All(arcs, a => Assert.Null(a.Attractor));   // nothing homes on a fighter that left the world
    }
}
