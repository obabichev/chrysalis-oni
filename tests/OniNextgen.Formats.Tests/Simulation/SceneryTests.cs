using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>R-EnvShow and R-Scenery (level-objects.md §5.1): quad groups, created objects, their animations and the commands.</summary>
public class SceneryTests
{
    /// <summary>A level-space OBAN moving +X one unit per frame from (100, 0, 0) over <paramref name="frames"/> frames.</summary>
    internal static ObjectAnimation Slide(string name, int frames, ObanFlags flags = ObanFlags.None) =>
        new(new ObanRecord(name, flags, Matrix4x4.Identity, Matrix4x4.Identity, 1, frames, 0, new[]
        {
            new ObanKey(Quaternion.Identity, new Vector3(100, 0, 0), 0),
            new ObanKey(Quaternion.Identity, new Vector3(100 + frames - 1, 0, 0), frames - 1),
        }));

    /// <summary>An in-use animated OBOA object (physics 3) with a script id, at (100, 0, 0).</summary>
    internal static SceneryObject Object(int index, int scriptId, ObjectAnimation? animation = null, params EnvParticle[] particles) =>
        new(index, $"object_{scriptId}", SceneryFlags.InUse, 0, 0, SceneryObject.AnimatedPhysics, scriptId,
            Matrix4x4.CreateTranslation(100, 0, 0), Array.Empty<SceneryMesh>(), animation, particles);

    private static LevelWorld World(LevelObjects objects, params string[] scripts) =>
        LevelWorlds.World(LevelWorlds.Data(scripts, objects: objects));

    [Fact]
    public void Env_show_hides_a_group_from_drawing_moving_and_shots_and_showing_restores_it()
    {
        var group = new PieceKey(PieceKind.Group, 7);
        var pieces = new LevelPieces(new[] { new LevelPiece(group, new[] { 3 }, 7, true) });
        var collision = BoxCollisionWorld.Flat().AddPiece(group, new Box(new Vector3(-10, 0, 20), new Vector3(10, 30, 22)));
        var world = LevelWorlds.World(LevelWorlds.Data(new[] { "func void main(void) { }" }, pieces: pieces), collision: collision);
        world.Start();
        var from = new Vector3(0, 10, 0);
        var to = new Vector3(0, 10, 40);
        Assert.Equal(group, collision.Cast(from, to)?.Piece);

        world.Scripts.Execute("env_show 7 0");
        Assert.Equal((false, false, false), (world.Pieces.Visible(group), collision.IsSolid(group), world.Scenery.GroupVisible(7)));
        Assert.Null(collision.Cast(from, to));
        Assert.Equal(new[] { group }, world.Pieces.DrainChanged());

        world.Scripts.Execute("env_show(7, 1)");
        Assert.Equal((true, true, true), (world.Pieces.Visible(group), collision.IsSolid(group), world.Scenery.GroupVisible(7)));
        Assert.Equal(0, world.Log.Errors);
    }

    [Fact]
    public void Start_groups_are_hidden_by_the_start_rule_only_without_scripts()
    {
        // An undrawn blocker in group 2010, which the start rule hides (LevelStartScript reads main's first env_show lines).
        var blocker = new PieceKey(PieceKind.Group, 2010);
        var pieces = new LevelPieces(new[] { new LevelPiece(blocker, new[] { 1 }, 2010, false) });
        LevelData Data() => new()
        {
            Number = 1, Name = "Test",
            Level = new Level
            {
                Number = 1, Name = "Test", Geometry = new LevelGeometry(Array.Empty<SurfaceGroup>(), 0),
                Textures = Array.Empty<Texture?>(), TextureNames = Array.Empty<string?>(), Issues = Array.Empty<LoadIssue>(),
                UnresolvedPlaceholders = Array.Empty<string>(), Pieces = pieces,
                StartScript = LevelStartScript.Parse("func void main(void)\n{\nenv_show 2010 0\n}\n"),
            },
            Placements = new[] { LevelWorlds.Player() },
            Setups = new Dictionary<string, FighterSetup> { [LevelWorlds.PlayerClass] = CombatDriver.Konoko },
            Scripts = LevelWorlds.Data(new[] { "func void main(void) { }" }).Scripts,
        };
        var scriptsOff = LevelWorlds.World(Data(), new LevelWorldOptions { Scripts = false });
        Assert.False(scriptsOff.Pieces.Visible(blocker));
        var scripted = LevelWorlds.World(Data());
        scripted.Start();
        Assert.True(scripted.Pieces.Visible(blocker));   // this main does not hide it: nothing else does
    }

    [Fact]
    public void Objects_exist_only_after_obj_create_with_inclusive_ranges_in_either_order()
    {
        var objects = LevelWorlds.Objects(new[] { Object(0, 5), Object(1, 10), Object(2, 1200), Object(3, 11) with { Flags = SceneryFlags.None } });
        var world = World(objects, "func void main(void) { }");
        world.Start();
        Assert.Empty(world.Scenery.Objects);

        world.Scripts.Execute("obj_create 12 5");
        Assert.Equal(new[] { 5, 10 }, world.Scenery.Objects.Select(o => o.Object.ScriptId));   // 11 is not in use
        world.Scripts.Execute("obj_create 5");
        Assert.Equal(2, world.Scenery.Objects.Count);   // no second copy

        world.Scripts.Execute("obj_hide 10");
        Assert.Equal(new[] { true, false }, world.Scenery.Objects.Select(o => o.Visible));
        world.Scripts.Execute("obj_show 1 100");
        Assert.All(world.Scenery.Objects, o => Assert.True(o.Visible));

        world.Scripts.Execute("obj_kill 10 5");
        Assert.Empty(world.Scenery.Objects);
        world.Scripts.Execute("obj_create(1200)");
        Assert.Equal(1200, Assert.Single(world.Scenery.Objects).Object.ScriptId);
        Assert.Equal(0, world.Log.Errors);
    }

    [Fact]
    public void Env_shade_and_obj_shade_set_flat_shades_on_group_and_object_ranges()
    {
        var objects = LevelWorlds.Objects(new[] { Object(0, 201), Object(1, 205), Object(2, 300) });
        var world = World(objects, "func void main(void) { }");
        world.Start();
        Assert.Null(world.Scenery.GroupShade(321));

        world.Scripts.Execute("env_shade 325 321 .3 .3 .3");
        Assert.Equal(new[] { 321, 322, 323, 324, 325 }, world.Scenery.GroupShades.Keys.Order());
        Assert.Equal(new Vector3(0.3f), world.Scenery.GroupShade(323));
        Assert.Null(world.Scenery.GroupShade(326));
        Assert.Equal(1, world.Scenery.ShadeVersion);

        world.Scripts.Execute("obj_create 201 300");
        world.Scripts.Execute("obj_shade 201 209 .5 .4 .3");
        Assert.Equal(new Vector3?[] { new Vector3(0.5f, 0.4f, 0.3f), new Vector3(0.5f, 0.4f, 0.3f), null },
            world.Scenery.Objects.Select(o => o.Shade));
        Assert.Equal(2, world.Scenery.ShadeVersion);
        Assert.Equal(0, world.Log.Errors);
        Assert.Empty(world.Log.StubsUsed);
    }

    [Fact]
    public void Env_anim_starts_the_created_objects_of_its_range_and_1101_1_means_1_to_1101()
    {
        var objects = LevelWorlds.Objects(new[] { Object(0, 5, Slide("five", 30)), Object(1, 1200, Slide("blender", 30)) });
        var world = World(objects, "func void main(void)\n{\nobj_create 1 2000\nenv_anim 1101 1\n}");
        world.Start();
        Assert.Equal(new[] { true, false }, world.Scenery.Objects.Select(o => o.Player!.Playing));

        world.Step();
        world.Step();
        var five = world.Scenery.Objects[0];
        Assert.Equal(2, five.Player!.Frame);   // one frame per tick, in the Objects phase
        Assert.Equal(new Vector3(102, 0, 0), five.Transform.Translation);   // a level-space OBAN: its pose is the object's matrix
        Assert.Equal(new Vector3(100, 0, 0), world.Scenery.Objects[1].Transform.Translation);   // frame 0, not playing
    }

    [Fact]
    public void An_object_animation_plays_one_frame_per_step_and_stops_loops_or_turns_back()
    {
        var once = new ObjectAnimationPlayer(Slide("once", 4));
        once.Start();
        var frames = new List<(int, bool)>();
        for (int i = 0; i < 4; i++)
        {
            frames.Add((once.Frame, once.Busy));
            once.Step();
        }
        Assert.Equal(new[] { (0, true), (1, true), (2, true), (3, false) }, frames);   // the last frame is not busy
        Assert.Equal((false, true, 3), (once.Playing, once.Done, once.Frame));

        var loop = new ObjectAnimationPlayer(Slide("loop", 4, ObanFlags.Loop));
        var ping = new ObjectAnimationPlayer(Slide("ping", 4, ObanFlags.PingPong));
        loop.Start();
        ping.Start();
        var loops = new List<int>();
        var pings = new List<int>();
        for (int i = 0; i < 8; i++)
        {
            loop.Step();
            ping.Step();
            loops.Add(loop.Frame);
            pings.Add(ping.Frame);
        }
        Assert.Equal(new[] { 1, 2, 3, 0, 1, 2, 3, 0 }, loops);
        Assert.Equal(new[] { 1, 2, 3, 3, 2, 1, 0, 0 }, pings);

        var auto = new ObjectAnimationPlayer(Slide("auto", 4, ObanFlags.AutoStart));
        auto.Step();
        Assert.Equal((true, 1), (auto.Playing, auto.Frame));
    }

    [Fact]
    public void A_local_animation_is_posed_in_the_objects_frame()
    {
        var local = new ObjectAnimation(new ObanRecord("panel", ObanFlags.Local, Matrix4x4.Identity, Matrix4x4.Identity, 1, 2, 0,
            new[] { new ObanKey(Quaternion.Identity, Vector3.Zero, 0), new ObanKey(Quaternion.Identity, new Vector3(0, 0, 10), 1) }));
        var player = new ObjectAnimationPlayer(local);
        player.Start(1);
        var objectTransform = Matrix4x4.CreateTranslation(50, 0, 0);
        Assert.Equal(local.PoseIn(objectTransform, 1), player.Pose(objectTransform));
    }

    [Fact]
    public void Env_setanim_swaps_and_starts_and_the_block_form_waits_while_the_object_is_busy()
    {
        var objects = LevelWorlds.Objects(new[] { Object(0, 5, Slide("first", 30)) }, animations: new[] { Slide("other", 10), Slide("third", 20) });
        var world = World(objects,
            "func void main(void)\n{\nobj_create 5\nenv_setanim 5 other\nenv_setanim_block 5 third\ndprint(\"swapped\");\n}");
        int swappedAt = -1;
        world.DebugPrinted += _ => swappedAt = world.Tick;
        world.Start();
        var o = world.Scenery.Objects[0];
        Assert.Equal(("other", true), (o.Player!.Animation.Name, o.Player.Playing));
        for (int i = 0; i < 12; i++) world.Step();
        // "other" starts at game time 0 and reaches its last frame (9) in tick 8's Objects phase: tick 9's script phase goes on.
        Assert.Equal(9, swappedAt);
        Assert.Equal("third", o.Player.Animation.Name);

        world.Scripts.Execute("env_setanim 77 other");
        world.Scripts.Execute("env_setanim 5 nothing");
        Assert.Equal((0, 1, 1), (world.Log.Errors, world.Log.MissingObjects["object 77"], world.Log.MissingObjects["animation nothing"]));
    }
}
