using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using static OniNextgen.Formats.Tests.Support.ParticleClasses;
using A = OniNextgen.Formats.Templates.ParticleActionType;
using E = OniNextgen.Formats.Templates.ParticleEvent;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>R-Particles (level-objects.md §5.2): environment particles by tag, the <c>particle</c> command, object particles, lenient classes.</summary>
public class EnvironmentParticleTests
{
    /// <summary>An immortal lamp: start hides it, stop shows it again (so the events can be seen).</summary>
    private static readonly ParticleClassRecord Lamp = New("lamp").Life(0).On(E.Start, A.Hide).On(E.Stop, A.Show).Build();

    private static ParticleObject Part(uint id, string tag, Vector3 position, ushort flags = 0, string className = "lamp") =>
        new(id, position, Vector3.Zero, className, tag, flags, Vector2.Zero);

    private static LevelWorld World(LevelObjects objects)
    {
        var world = LevelWorlds.World(LevelWorlds.Data(new[] { "func void main(void) { }" }, objects: objects, particles: Library(Lamp)));
        world.Start();
        return world;
    }

    /// <summary>Three <c>ff</c> PARTs (the last not created at the start), an <c>other</c> PART, a missing class and an ENVP lamp.</summary>
    private static LevelWorld Forcefields() => World(LevelWorlds.Objects(null, new[]
    {
        Part(1, "ff", new Vector3(0, 0, 10)), Part(2, "ff", new Vector3(0, 0, 20)),
        Part(3, "ff", new Vector3(0, 0, 30), ParticleObject.NotCreatedAtStart), Part(4, "other", new Vector3(5, 0, 0)),
        Part(5, "decal", Vector3.Zero, className: "nothing"),
    }, new[] { new EnvParticle("lamp", "lock1_light", Matrix4x4.CreateTranslation(7, 8, 9), Vector2.Zero, 0) }));

    [Fact]
    public void Parts_are_created_at_the_start_unless_flagged_and_level_envp_particles_too()
    {
        var world = Forcefields();
        var all = world.EnvironmentParticles.All;
        Assert.Equal(new[] { "ff", "ff", "ff", "other", "decal", "lock1_light" }, all.Select(p => p.Tag));
        Assert.Equal(new[] { true, true, false, true, true, true }, all.Select(p => p.Created));
        Assert.Equal(new[] { true, true, false, true, false, true }, all.Select(p => p.Live is { Alive: true }));   // "nothing" is missing
        Assert.Equal(new Vector3(0, 0, 20), all[1].Live!.Position);
        Assert.Equal(new Vector3(7, 8, 9), all[5].Live!.Position);
    }

    [Fact]
    public void Particle_do_event_reaches_every_live_particle_of_the_tag()
    {
        var world = Forcefields();
        world.Scripts.Execute("particle ff do start");
        var ff = world.EnvironmentParticles.All.Take(2).Select(p => p.Live!).ToList();
        Assert.All(ff, p => Assert.True(p.Hidden));
        Assert.False(world.EnvironmentParticles.All[3].Live!.Hidden);   // another tag

        world.Scripts.Execute("particle(ff, stop)");   // a bare event name
        Assert.All(ff, p => Assert.False(p.Hidden));
        Assert.Equal(3, world.EnvironmentParticles.Send("ff", "do", "pulse"));   // reached, live or not
        Assert.Equal(0, world.Log.Errors);
    }

    [Fact]
    public void Kill_create_and_reset()
    {
        var world = Forcefields();
        var ff = world.EnvironmentParticles.All.Take(3).ToList();
        var first = ff[0].Live!;
        world.Scripts.Execute("particle ff kill");
        Assert.All(ff, p => Assert.Equal((false, (Particle?)null), (p.Created, p.Live)));
        Assert.False(first.Alive);

        world.Scripts.Execute("particle ff create");
        Assert.All(ff, p => Assert.True(p.Live is { Alive: true }));   // the not-at-start one too
        world.Scripts.Execute("particle ff reset");
        Assert.Equal(new[] { true, true, false }, ff.Select(p => p.Live is { Alive: true }));
    }

    [Fact]
    public void Unknown_tags_are_silent_and_unknown_commands_warn_without_an_error()
    {
        var world = Forcefields();
        int before = world.Log.Diagnostics.Count;
        world.Scripts.Execute("particle bug6 kill");
        world.Scripts.Execute("particle bug7 do start");
        Assert.Equal(before, world.Log.Diagnostics.Count);

        world.Scripts.Execute("particle ff is");
        world.Scripts.Execute("particle ff do dance");
        Assert.Equal(0, world.Log.Errors);
        Assert.Equal(before + 2, world.Log.Diagnostics.Count);
    }

    [Fact]
    public void An_objects_particles_come_with_obj_create_follow_it_and_go_with_obj_kill()
    {
        var headlight = new EnvParticle("lamp", "headlight", Matrix4x4.CreateTranslation(0, 10, 0), Vector2.Zero, 0);
        var objects = LevelWorlds.Objects(new[] { SceneryTests.Object(0, 207, SceneryTests.Slide("truck", 30), headlight) });
        var world = World(objects);
        Assert.Empty(world.EnvironmentParticles.All);

        world.Scripts.Execute("obj_create 207");
        var p = Assert.Single(world.EnvironmentParticles.All);
        Assert.Equal(new Vector3(100, 10, 0), p.Live!.Position);
        world.Scripts.Execute("env_anim 207");
        for (int i = 0; i < 3; i++) world.Step();
        Assert.Equal(new Vector3(103, 10, 0), p.Live!.Position);

        var live = p.Live;
        world.Scripts.Execute("obj_kill 207");
        Assert.Empty(world.EnvironmentParticles.All);
        Assert.False(live.Alive);
    }

    [Fact]
    public void An_environment_only_class_with_an_unimplemented_action_loads_with_the_action_skipped()
    {
        var spinner = New("spinner").Life(0).On(E.Update, A.FloatAbovePlayer).On(E.Update, A.MoveLine).Build();
        var other = New("spinner2").Life(0).On(E.Update, A.FloatAbovePlayer).Build();
        var gun = New("gun_shot").Life(1).On(E.Update, A.MoveLine).Build();
        var records = new[] { spinner, other, gun }.ToDictionary(r => r.Name);
        var library = ParticleLibrary.Load(records, new[] { "gun_shot" }, null, new[] { "spinner", "spinner2" });
        Assert.NotNull(library.Find("spinner"));
        // One line per action, however many classes use it.
        Assert.Contains("particle action FloatAbovePlayer is not implemented; skipped in spinner, spinner2", library.Warnings);
        Assert.Same(records, library.Records);
        Assert.Equal(new[] { "gun_shot" }, library.Roots);

        var world = new CombatWorld(BoxCollisionWorld.Flat(), null, library);
        var p = world.Spawn("spinner", velocity: new Vector3(1, 0, 0));
        world.Step();
        Assert.Equal(new Vector3(1, 0, 0), p.Position);   // the skipped action did nothing, the next one ran

        var error = Assert.Throws<NotSupportedException>(() => ParticleLibrary.Load(records, new[] { "gun_shot", "spinner" }));
        Assert.Contains("spinner", error.Message);
    }
}
