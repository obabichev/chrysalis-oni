using System.Numerics;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using static OniNextgen.Formats.Tests.Support.ParticleClasses;
using A = OniNextgen.Formats.Templates.ParticleActionType;
using E = OniNextgen.Formats.Templates.ParticleEvent;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>The particle engine's core (docs/formats/particles.md §2–3): units, variables, lifetime, events, the library and the cap.</summary>
public class ParticleCoreTests
{
    [Fact]
    public void Seconds_convert_to_ticks_at_load()
    {
        var bolt = New("bolt").Life(30).Var("shortening", F(1))
            .On(E.Update, A.AnimateToValue, new[] { "shortening" }, F(-22.5f), F(0)).Build();
        var world = World(bolt);
        var p = world.Spawn("bolt");

        Assert.Equal(1800f, p.LifeLeft);
        world.Run(2);
        Assert.Equal(1798f, p.LifeLeft);
        Assert.Equal(0.25f, p.Float("shortening"), 4);   // −22.5 per s = −0.375 per tick
        world.Run(1);
        Assert.Equal(0f, p.Float("shortening"));         // 1 → 0 in 2.7 ticks, and it stays there
        world.Run(1);
        Assert.Equal(0f, p.Float("shortening"));
    }

    [Fact]
    public void Variables_initialise_once_and_random_parameters_draw_per_read()
    {
        var cls = New("dice").Var("fixed", ParticleValue.Random(0, 100)).Var("roll", F(0))
            .On(E.Update, A.SetVariable, new[] { "roll" }, ParticleValue.Random(0, 100)).Build();
        var world = World(cls);
        var a = world.Spawn("dice");
        var b = world.Spawn("dice");
        float fixedA = a.Float("fixed");

        Assert.NotEqual(fixedA, b.Float("fixed"));
        var rolls = new List<float>();
        for (int i = 0; i < 5; i++)
        {
            world.Run(1);
            Assert.Equal(fixedA, a.Float("fixed"));
            Assert.InRange(a.Float("roll"), 0, 100);
            rolls.Add(a.Float("roll"));
        }
        Assert.Equal(5, rolls.Distinct().Count());
    }

    [Fact]
    public void Lifetime_event_runs_then_the_particle_dies_unless_extended()
    {
        var plain = New("plain").Life(0.1f).Var("ran", F(0)).On(E.Lifetime, A.AnimateLinear, new[] { "ran" }, F(60)).Build();
        var extended = New("extended").Life(0.1f).On(E.Lifetime, A.SetLifetime, F(0.5f)).Build();
        var fading = New("fading").Life(0.1f).Var("ran", F(0))
            .On(E.Lifetime, A.AnimateLinear, new[] { "ran" }, F(60))
            .On(E.Lifetime, A.FadeOut, F(0.1f)).Build();
        var timer = New("timer").On(E.Start, A.SetLifetime, F(0.1f)).On(E.Lifetime, A.Hide).Build();
        var world = World(plain, extended, fading, timer);
        var p = world.Spawn("plain");
        var x = world.Spawn("extended");
        var f = world.Spawn("fading");
        var t = world.Spawn("timer");
        Assert.True(float.IsPositiveInfinity(t.LifeLeft));
        world.Particles.Send(t, E.Start);

        world.Run(5);
        Assert.True(p.Alive && x.Alive && f.Alive);
        world.Run(1);   // 6 ticks = 0.1 s
        Assert.Equal((false, 1f), (p.Alive, p.Float("ran")));
        Assert.Equal((true, 30f), (x.Alive, x.LifeLeft));
        Assert.Equal((true, 6f), (f.Alive, f.LifeLeft));
        Assert.Equal(1f, world.Particles.Look(f).Alpha);
        Assert.True(t.Alive && t.Hidden && float.IsPositiveInfinity(t.LifeLeft));   // an immortal class's timer

        world.Run(3);
        Assert.Equal(0.5f, world.Particles.Look(f).Alpha, 4);
        world.Run(3);
        Assert.Equal((false, 1f), (f.Alive, f.Float("ran")));   // the fade ends in death, not in a second Lifetime
        Assert.DoesNotContain(p, world.Particles.Particles);
    }

    [Fact]
    public void Die_raises_Die_and_Chop_does_not()
    {
        var cls = New("mortal").Var("died", F(0))
            .On(E.Pulse, A.Die)
            .On(E.Start, A.Chop)
            .On(E.Die, A.SetVariable, new[] { "died" }, F(1)).Build();
        var world = World(cls);
        var died = world.Spawn("mortal");
        var chopped = world.Spawn("mortal");

        world.Particles.Send(died, E.Pulse);
        world.Particles.Send(chopped, E.Start);

        Assert.Equal((false, 1f), (died.Alive, died.Float("died")));
        Assert.Equal((false, 0f), (chopped.Alive, chopped.Float("died")));
        Assert.Empty(world.Particles.Particles);
        world.Particles.Send(died, E.Pulse);   // the dead do nothing
    }

    [Fact]
    public void Enable_and_Disable_switch_update_actions_by_index()
    {
        var cls = New("switch").Life(1).Var("x", F(0)).Var("late", F(0))
            .On(E.Update, A.AnimateLinear, new[] { "x" }, F(60))
            .On(E.Update, A.AnimateLinear, new[] { "late" }, F(60))
            .On(E.Create, A.EnableAtTime, I(1), F(0.25f))
            .On(E.Pulse, A.DisableNow, I(0))
            .On(E.Start, A.EnableNow, I(0)).Build();
        var world = World(cls);
        var p = world.Spawn("switch");

        world.Run(10);
        Assert.Equal(10f, p.Float("x"));
        world.Particles.Send(p, E.Pulse);
        world.Run(10);
        Assert.Equal(10f, p.Float("x"));
        world.Particles.Send(p, E.Start);
        world.Run(10);
        Assert.Equal(20f, p.Float("x"));
        Assert.Equal(0f, p.Float("late"));    // held off until 0.25 s (15 ticks) of life are left
        world.Run(20);                       // 50 ticks: 10 left
        Assert.Equal(5f, p.Float("late"));
    }

    /// <summary>
    /// The lock light (level0 <c>locklight</c>): Update interpolates red → green by <c>blend</c>, then sets blend 0
    /// (action 1) and blend 1 (action 2); the class's action mask 0x6 starts both setters off, Start switches on the
    /// green setter, Stop the red one. A locked door's light is red until its script starts it.
    /// </summary>
    [Fact]
    public void The_class_action_mask_starts_update_actions_off_so_a_lock_light_starts_red()
    {
        const uint Red = 0xFFFF0000, Green = 0xFF00FF00;
        ParticleClassBuilder Light(uint mask) => New("locklight").ActionMask(mask)
            .Var("color", ParticleValue.Color(0xFF000000), ParticleVariableType.Color).Var("blend", F(0))
            .On(E.Update, A.ColorInterpolate, new[] { "color" }, ParticleValue.Color(Red), ParticleValue.Color(Green), V("blend"))
            .On(E.Update, A.SetVariable, new[] { "blend" }, F(0))
            .On(E.Update, A.SetVariable, new[] { "blend" }, F(1))
            .On(E.Start, A.DisableNow, I(1)).On(E.Start, A.EnableNow, I(2))
            .On(E.Stop, A.DisableNow, I(2)).On(E.Stop, A.EnableNow, I(1));
        var world = World(Light(0x6).Build());
        var p = world.Spawn("locklight");

        world.Run(5);
        Assert.Equal(Red, p.Color("color"));
        world.Particles.Send(p, E.Start);
        world.Run(2);
        Assert.Equal(Green, p.Color("color"));
        world.Particles.Send(p, E.Stop);
        world.Run(2);
        Assert.Equal(Red, p.Color("color"));

        var unmasked = World(Light(0).Build());   // without the mask both setters run: green from the second tick
        var q = unmasked.Spawn("locklight");
        unmasked.Run(5);
        Assert.Equal(Green, q.Color("color"));
    }

    [Fact]
    public void Hidden_particles_keep_running()
    {
        var cls = New("ghost").Flags2(ParticleFlags2.InitiallyHidden).Var("x", F(0))
            .On(E.Update, A.AnimateLinear, new[] { "x" }, F(60))
            .On(E.Pulse, A.Show)
            .On(E.Start, A.Hide).Build();
        var world = World(cls);
        var p = world.Spawn("ghost");

        Assert.True(p.Hidden);
        world.Run(3);
        Assert.Equal(3f, p.Float("x"));
        world.Particles.Send(p, E.Pulse);
        Assert.False(p.Hidden);
        world.Particles.Send(p, E.Start);
        world.Run(2);
        Assert.Equal((true, 5f), (p.Hidden, p.Float("x")));
    }

    [Fact]
    public void Same_seed_same_world()
    {
        var cls = New("noise").Life(ParticleValue.Random(0.1f, 0.5f)).Var("v", ParticleValue.BellCurve(0, 10))
            .On(E.Update, A.AnimateLinear, new[] { "v" }, ParticleValue.Random(-600, 600)).Build();
        List<(float, float)> Replay(int seed)
        {
            var world = World(null, new CombatSettings { ParticleSeed = seed }, cls);
            var all = Enumerable.Range(0, 20).Select(_ => world.Spawn("noise")).ToList();
            world.Run(15);
            return all.Select(p => (p.LifeLeft, p.Float("v"))).ToList();
        }

        Assert.Equal(Replay(1), Replay(1));
        Assert.NotEqual(Replay(1), Replay(2));
    }

    [Fact]
    public void Unknown_reached_action_fails_at_load_naming_class_and_action()
    {
        var drifting = New("drifter").On(E.Update, A.FloatAbovePlayer).Build();
        var records = new Dictionary<string, ParticleClassRecord> { ["drifter"] = drifting, ["fine"] = New("fine").Build() };

        var error = Assert.Throws<NotSupportedException>(() => ParticleLibrary.Load(records, new[] { "drifter" }));
        Assert.Contains("drifter", error.Message);
        Assert.Contains("FloatAbovePlayer", error.Message);
        Assert.NotNull(ParticleLibrary.Load(records, new[] { "fine" }).Find("fine"));   // not reached: no error
    }

    [Fact]
    public void Missing_class_is_inert_with_one_warning()
    {
        var shell = New("shell")
            .Emit(new ParticleEmitter("ghost", EmitterFlags.None, 0, 1, 1, new EmitterLink(EmitterLinkKind.None, -1),
                EmitterRate.Instant, EmitterPosition.Point, EmitterDirection.Straight, EmitterSpeed.Uniform,
                EmitterOrientation.LocalPosY, EmitterOrientation.LocalPosZ, new ParticleValue[12]))
            .Build();
        var records = new Dictionary<string, ParticleClassRecord> { ["shell"] = shell };

        var (found, missing) = ParticleLibrary.Reachable(records, new[] { "shell", "ghost" }, null);
        Assert.Equal(new[] { "shell" }, found);
        Assert.Equal(new[] { "ghost" }, missing);
        var library = ParticleLibrary.Load(records, new[] { "shell", "ghost" });
        Assert.Null(library.Find("ghost"));
        Assert.Null(library.Find("shell")!.EmitterClasses[0]);
        var warning = Assert.Single(library.Warnings);
        Assert.Contains("ghost", warning);
        Assert.Equal(library.Warnings, new CombatWorld(BoxCollisionWorld.Flat(), null, library).Particles.Warnings);
    }

    [Fact]
    public void Cap_drops_and_counts_creations_but_never_slots()
    {
        var world = World(null, new CombatSettings { MaxParticles = 3 }, New("dot").Build());
        var cls = world.Particles.Library.Find("dot")!;
        Particle? Make(bool slot = false) => world.Particles.Create(cls, Vector3.Zero, Quaternion.Identity, Vector3.Zero, null, slot: slot);

        var made = Enumerable.Range(0, 5).Select(_ => Make()).ToList();
        Assert.Equal(3, made.Count(p => p is not null));
        Assert.Equal((3, 2), (world.Particles.Created, world.Particles.Dropped));
        Assert.NotNull(Make(slot: true));
        Assert.Equal((4, 2, 4), (world.Particles.Created, world.Particles.Dropped, world.Particles.Particles.Count));
        world.Particles.Kill(made[0]!, raiseDie: false);
        world.Particles.Kill(made[1]!, raiseDie: false);
        Assert.NotNull(Make());   // room again
    }
}
