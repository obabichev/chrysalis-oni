using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Simulation;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Scripting;
using OniNextgen.Simulation;
using static OniNextgen.Formats.Tests.Support.ParticleClasses;
using A = OniNextgen.Formats.Templates.ParticleActionType;
using E = OniNextgen.Formats.Templates.ParticleEvent;
using L = OniNextgen.Formats.Templates.LaserTriggerFlags;

namespace OniNextgen.Formats.Tests.Saves.State;

/// <summary>
/// Task 8 of the mid-level saves plan: the level systems (lifecycle, overrides, volumes, lasers, turrets, consoles, neutrals,
/// scenery, environment particles, text, cutscene, camera, flow, sound) survive a save at the tick they matter, and the
/// restored world steps as the original does (spec §8.4). Each test brings its state about through script commands, as the
/// system's own tests do, and asserts the state is live at the save.
/// </summary>
public class SystemStateTests
{
    private const string Quiet = "func void main(void) { }";

    private static readonly IBrain Idle = new DelegateBrain((_, _) => CombatIntent.None);

    /// <summary>A second world over the same data on a fresh collision; its prints go to <paramref name="log"/> with their tick, as the systems' own tests write them.</summary>
    private static Func<LevelWorld> Fresh(LevelWorld world, List<string>? log = null, Func<BoxCollisionWorld>? collision = null) => () =>
    {
        var twin = LevelWorlds.World(world.Data, world.Options, collision?.Invoke() ?? BoxCollisionWorld.Flat());
        twin.DebugPrinted += line => log?.Add($"{line} {twin.Tick}");   // every world here has a print handler, so the deep compare sees none missing
        return twin;
    };

    private static LevelWorld Restored(LevelWorld world, Func<LevelWorld>? fresh = null)
    {
        var twin = (fresh ?? Fresh(world))();
        twin.Restore(Snapshot.Parse(world.Capture("test").ToBytes()));
        return twin;
    }

    private static void Run(LevelWorld world, int ticks)
    {
        for (int i = 0; i < ticks; i++) world.Step();
    }

    private static void StepUntil(LevelWorld world, Func<bool> done, int limit = 900)
    {
        for (int i = 0; i < limit && !done(); i++) world.Step();
        Assert.True(done(), $"condition not reached in {limit} ticks");
    }

    /// <summary>Both worlds step together and <paramref name="same"/> must hold after each tick.</summary>
    private static void LockStep(LevelWorld a, LevelWorld b, int ticks, Func<LevelWorld, object> read, string what)
    {
        for (int i = 0; i < ticks; i++)
        {
            a.Step();
            b.Step();
            Assert.True(Equals(read(a), read(b)), $"{what} parted {i + 1} ticks after the restore: {read(a)} / {read(b)}");
        }
    }

    // ---- Lifecycle ----

    private static FighterSetup Bomber => CombatDriver.Konoko with { Name = "bomber", Death = new OnccDeath("", 120) };

    private static LevelCharacterData Corpses(int slots, int placed) => new()
    {
        PathsByName = new Dictionary<string, PatrolPath>(), PathsById = new Dictionary<int, PatrolPath>(),
        Neutrals = new Dictionary<int, NeutralBehavior>(), LegacySetups = new Dictionary<int, LegacySetup>(),
        Corpses = new CorpseArray(slots, Enumerable.Range(0, placed).Select(i => new CorpseSlot("dead", $"c{i}", Vector3.Zero, null)).ToList()),
        Issues = Array.Empty<LoadIssue>(),
    };

    private static LevelWorld Started(LevelData data, BoxCollisionWorld? collision = null)
    {
        var world = LevelWorlds.World(data, null, collision ?? BoxCollisionWorld.Flat());
        world.DebugPrinted += _ => { };
        world.Start();
        return world;
    }

    [Fact]
    public void A_body_counting_down_to_its_delete_is_deleted_on_the_same_tick()
    {
        var data = LevelWorlds.Data(new[] { Quiet }, setups: new Dictionary<string, FighterSetup>
        {
            [LevelWorlds.PlayerClass] = CombatDriver.Konoko, ["bomber"] = Bomber,
        });
        var world = Started(data);
        var body = world.Combat.Spawn(data.Setups["bomber"], new Vector3(0, 0, 40), MathF.PI, IdleBrain.Instance, team: Teams.Syndicate);
        Run(world, 3);
        body.SetHealth(0);
        Run(world, 10);
        Assert.False(body.Alive);
        Assert.Contains(body, world.Combat.Fighters);   // counting down: 110 ticks to go
        TwinRun.CheckNow(world, Fresh(world), ticks: 300);
        Assert.DoesNotContain(body, world.Combat.Fighters);
    }

    [Fact]
    public void The_corpse_ring_and_the_body_it_last_recycled_are_there_after_a_load()
    {
        var data = LevelWorlds.Data(new[] { Quiet }, characters: Corpses(slots: 2, placed: 1));   // room for one fresh body
        var world = Started(data);
        var first = world.Combat.Spawn(data.Setups[LevelWorlds.PlayerClass], new Vector3(0, 0, 40), MathF.PI, IdleBrain.Instance, team: Teams.Syndicate);
        var second = world.Combat.Spawn(data.Setups[LevelWorlds.PlayerClass], new Vector3(30, 0, 40), MathF.PI, IdleBrain.Instance, team: Teams.Syndicate);
        first.SetHealth(0);
        Run(world, 3);
        Assert.Equal(new[] { first }, world.Lifecycle.Ring.Bodies);
        second.SetHealth(0);
        Run(world, 3);
        Assert.Same(first, world.Lifecycle.Ring.LastRecycled);   // a body that has left the world: a ghost in the snapshot
        Assert.DoesNotContain(first, world.Combat.Fighters);
        TwinRun.CheckNow(world, Fresh(world), ticks: 120);
        var twin = Restored(world);
        Assert.Equal(first.Id, twin.Lifecycle.Ring.LastRecycled!.Id);
        Assert.Equal(new[] { second.Id }, twin.Lifecycle.Ring.Bodies.Select(b => b.Id));
        Assert.Contains(twin.Combat.Fighters, f => f.Id == second.Id);
        Assert.DoesNotContain(twin.Combat.Fighters, f => f.Id == first.Id);
    }

    // ---- Consoles and the use prompt ----

    [Fact]
    public void A_console_use_finishes_on_the_same_tick()
    {
        var (world, log) = ConsoleTests.World("", "func void unlock1(string ai_name)\n{\ndprint(ai_name)\n}",
            consoles: new[] { ConsoleTests.Facing(7000, 2, 0, 40, events: ConsoleTests.Script("unlock1")) });
        var konoko = world.Player!;
        var state = world.Consoles.All[0];
        var marker = state.Console.Marker;
        ConsoleTests.Place(konoko, new Vector3(marker.X + 1, 0, marker.Z - 6), 0.3f);
        ConsoleTests.Step(world);
        TwinRun.InputAt press = w => new PlayerInput(0, 0, 0, Use: w.Tick < 4);   // RestoreTests.A_console_hold_comes_back has the keys down across the save
        TwinRun.Steps(world, 1, press);
        StepUntil(world, () => world.Consoles.Using(konoko));
        TwinRun.Steps(world, 3, press);
        Assert.True(world.Consoles.Using(konoko));   // sliding: SlideLeft > 0
        Assert.False(state.Used);
        var twinLog = new List<string>();
        int before = log.Count;
        TwinRun.CheckNow(world, Fresh(world, twinLog), press, ticks: 120);
        Assert.True(state.Used);
        Assert.Equal(log.Skip(before), twinLog);
        Assert.Single(twinLog);   // her name once: the script of the console ran in both worlds on the same tick
    }

    [Fact]
    public void The_use_prompt_the_hud_reads_is_there_right_after_a_load()
    {
        var (world, _) = ConsoleTests.World("", consoles: new[] { ConsoleTests.Facing(7000, 2, 0, 40) });
        var marker = world.Consoles.All[0].Console.Marker;
        ConsoleTests.Place(world.Player!, new Vector3(marker.X, 0, marker.Z - 2), 0);
        ConsoleTests.Step(world);
        Assert.Equal(new UsePrompt(UseKind.Console, "autoprompt_useconsole"), world.Use.Prompt);
        var twin = Restored(world);
        Assert.Equal(world.Use.Prompt, twin.Use.Prompt);   // read by the HUD before the next tick
        TwinRun.CheckNow(world, Fresh(world), ticks: 30);
    }

    // ---- Films and environment animations ----

    private static LevelWorld WithMain(string main, LevelObjects? objects = null, string functions = "", FighterSetup? setup = null)
    {
        var world = LevelWorlds.World(LevelWorlds.Data(new[] { $"func void main(void)\n{{\n{main}\n}}\n{functions}" }, objects: objects,
            sounds: TextStateTests.Sounds(), gameSounds: TextStateTests.GameSounds(), text: TextStateTests.Text(),
            setups: setup is null ? null : new Dictionary<string, FighterSetup> { [LevelWorlds.PlayerClass] = setup }));
        world.DebugPrinted += _ => { };
        world.Start();
        return world;
    }

    [Fact]
    public void A_film_keeps_playing_from_its_frame()
    {
        var film = FilmPlayerTests.Walk("walk", 120);
        var world = WithMain("playback 0 walk", LevelWorlds.Objects(films: new[] { film }));
        var konoko = world.Player!;
        Run(world, 40);
        Assert.True(world.Overrides.FilmPlaying(konoko));
        Assert.InRange(world.Overrides.For(konoko).Film!.Frame, 30, 90);
        int frame = world.Overrides.For(konoko).Film!.Frame;
        var twin = Restored(world);
        Assert.Equal(frame, twin.Overrides.For(twin.Player!).Film!.Frame);   // the same frame the original had at the save
        Assert.NotNull(twin.Player!.Driver);   // driven by the film again: the character's own brain does not take over
        float z = konoko.Position.Z;
        TwinRun.CheckNow(world, Fresh(world), ticks: 120);
        Assert.False(world.Overrides.FilmPlaying(konoko));
        Assert.True(konoko.Position.Z > z + 5);   // she went on walking by the film's input, and the restored one with her
    }

    [Fact]
    public void An_env_animation_runs_on_and_gives_her_facing_back()
    {
        var world = WithMain("", LevelWorlds.Objects(animations: new[] { EnvAnimTests.Box }));
        var konoko = world.Player!;
        konoko.Controller.SetFacing(1);
        world.Scripts.Execute("chr_envanim 0 box");
        Run(world, 4);
        var o = world.Overrides.For(konoko);
        Assert.True(o.EnvAnim is { Playing: true, Frame: > 2 and < 9 });
        Assert.True(konoko.Controller.Driven);
        var twin = Restored(world);
        Assert.Equal(o.EnvAnim!.Frame, twin.Overrides.For(twin.Player!).EnvAnim!.Frame);
        Assert.Equal(o.EnvAnimFacing, twin.Overrides.For(twin.Player!).EnvAnimFacing);
        TwinRun.CheckNow(world, Fresh(world), ticks: 30);
        Assert.False(konoko.Controller.Driven);
        Assert.Equal(1, konoko.Facing, 3);   // her own facing is back at the end
    }

    [Fact]
    public void A_character_animation_the_script_started_comes_back()
    {
        var world = WithMain("", setup: ConsoleTests.Konoko);
        Assert.True(world.Scripts.Execute("chr_animate 0 KONOKOact_talk").Ok);
        world.Step();
        Assert.NotNull(world.Overrides.For(world.Player!).Animation);
        var twin = Restored(world);
        Assert.Equal(world.Overrides.For(world.Player!).Animation!.Name, twin.Overrides.For(twin.Player!).Animation!.Name);
    }

    // ---- Trigger volumes, lasers, turrets ----

    [Fact]
    public void A_trigger_volume_she_stands_in_does_not_fire_its_entry_again()
    {
        // A box round the origin, where she stands: entry on the first tick, inside every tick after.
        var volume = TriggerVolumeTests.Volume(1, "room", corner: new Vector3(-10, 0, -10), size: new Vector3(20, 30, 20));
        var world = LevelWorlds.World(LevelWorlds.Data(new[]
        {
            "func void enter(string who) { dprint(\"enter\"); }",
            "func void stay(string who) { dprint(\"stay\"); }",
            "func void out(string who) { dprint(\"out\"); }",
        }, objects: LevelWorlds.Objects(volumes: new[] { volume })));
        var log = new List<string>();
        world.DebugPrinted += log.Add;
        world.Start();
        Run(world, 12);
        Assert.Equal("enter", log[0]);
        Assert.Equal(12, log.Count(l => l == "stay"));
        Assert.Single(world.System<TriggerVolumes>().VolumesOf(world.Player!));   // remembered
        var twinLog = new List<string>();
        TwinRun.CheckNow(world, () =>
        {
            var twin = Fresh(world)();
            twin.DebugPrinted += twinLog.Add;   // (a second handler: the log is the test's)
            return twin;
        }, ticks: 60);
        Assert.DoesNotContain("enter", twinLog);   // no second entry after the load
        Assert.Equal(60, twinLog.Count(l => l == "stay"));
    }

    private static readonly ObjectAnimation Sweep = new(new ObanRecord("sweep", ObanFlags.None, Matrix4x4.Identity, Matrix4x4.Identity, 1, 41, 0,
        new[] { new ObanKey(Quaternion.Identity, Vector3.Zero, 0), new ObanKey(Quaternion.Identity, new Vector3(0, 0, -40), 40) }));

    /// <summary>Trigger <paramref name="id"/> at (−50, 0, 60): one emitter at height 10 shooting along +X, swept and back (ping-pong), humming <paramref name="hum"/>.</summary>
    private static LevelLaserTrigger Laser(int id, string hum = "", L flags = L.InitiallyActive | L.PingPong, float speed = 0.5f, int timeOn = 0, int timeOff = 0) =>
        new(new LaserTriggerObject((uint)(7000 + id), new Vector3(-50, 0, 60), Vector3.Zero, "trigger_test", id, flags, 0xFFFF0000,
                0, speed, 1, timeOn, timeOff, new[] { new ObjectEvent(ObjectEventType.Script, "tripped", 0) }),
            new LaserTriggerClass("trigger_test", hum, "", null, null, null, new Vector3(0, 10, 0), Vector3.UnitX, Sweep));

    private static readonly ParticleClassRecord TurretGun = New("tgun").Emit(Emitter("tbolt", speed: 300)).On(E.Pulse, A.EmitParticles, I(0), I(1)).Build();
    private static readonly ParticleClassRecord TurretBolt = New("tbolt").Life(1).On(E.Update, A.MoveLine).Build();

    /// <summary>Turret <paramref name="id"/> at (0, 10, 80) turned to face the origin, with one shot slot (30 ticks between shots) and a hum.</summary>
    private static LevelTurret Turret(int id, string hum = "")
    {
        var cls = new TurretClass("turret_test", null, null, Vector3.Zero, Vector3.Zero, new[] { new TurretSlot("tgun", 30, 0, Matrix4x4.Identity) },
            false, 600, 3, 10, 0.05f, 5, 1, 2, 3, 0.02f, 600, -1, 1, -3.1f, 3.1f, 0.05f, 0.05f, hum);
        var obj = new TurretObject((uint)(8000 + id), new Vector3(0, 10, 80), new Vector3(0, 180, 0), "turret_test", id, 0, 0xFFFFFFFF);
        return new LevelTurret(obj, cls, LevelObjects.Transform(obj.Position, obj.Rotation));
    }

    private static LevelObjects WithTurrets(LevelObjects o, params LevelTurret[] turrets) => new()
    {
        Records = o.Records, Doors = o.Doors, Consoles = o.Consoles, LaserTriggers = o.LaserTriggers, Turrets = turrets, Scenery = o.Scenery,
        ObjectSlots = o.ObjectSlots, EnvParticles = o.EnvParticles, ObjectQuads = o.ObjectQuads, Flags = o.Flags, Animations = o.Animations,
        Films = o.Films, Issues = o.Issues,
    };

    internal static LevelWorld Hazards(string main, string hum = "", GameSoundSources? gameSounds = null)
    {
        var objects = WithTurrets(LevelWorlds.Objects(lasers: new[] { Laser(1, hum, timeOn: 40, timeOff: 25) }), Turret(1, hum));
        var data = LevelWorlds.Data(new[] { $"func void main(void)\n{{\n{main}\n}}\nfunc void tripped(string who) {{ dprint(who); }}" },
            objects: objects, particles: Library(TurretGun, TurretBolt), gameSounds: gameSounds);
        return Started(data);
    }

    /// <summary>A humming laser and turret, and the two text consoles; nothing started.</summary>
    internal static LevelData HumsAndConsoles(string main) => LevelWorlds.Data(new[] { $"func void main(void)\n{{\n{main}\n}}\nfunc void tripped(string who) {{ dprint(who); }}" },
        objects: WithTurrets(LevelWorlds.Objects(lasers: new[] { Laser(1, "hum") }), Turret(1, "hum")), particles: Library(TurretGun, TurretBolt),
        sounds: TextStateTests.Sounds(), gameSounds: CheckpointTests.GameSounds(), text: TextStateTests.Text());

    [Fact]
    public void A_laser_cycle_and_a_turrets_aim_and_shots_are_the_same()
    {
        var world = Hazards("trig_activate 1\nturret_activate 1");
        var laser = world.System<LaserTriggers>().All[0];
        var turret = world.Turrets.All[0];
        StepUntil(world, () => turret.ShotsFired >= 2 && turret.Cooldown > 5 && laser.ChangeIn > 0 && laser.EmitterFrames[0] > 3);
        Assert.NotNull(turret.Target);
        Assert.Contains(turret.Slots, p => p is { Alive: true });
        Assert.True(laser.Active);
        TwinRun.CheckNow(world, Fresh(world), ticks: 300);
        Assert.True(turret.ShotsFired > 4);   // it went on firing, and the restored one with it (the hashes agreed every tick)
        var twin = Restored(world);
        Assert.Equal(turret.Target?.Id, twin.Turrets.All[0].Target?.Id);
        Assert.Equal(turret.Slots.Select(p => p?.Id), twin.Turrets.All[0].Slots.Select(p => p?.Id));
        Assert.Equal(world.System<LaserTriggers>().All[0].Beams, twin.System<LaserTriggers>().All[0].Beams);   // what the host draws right after the load
    }

    // ---- Neutrals ----

    [Fact]
    public void A_neutral_conversation_goes_on_from_its_line()
    {
        const string after = "func void after(string ai_name)\n{\ndprint(ai_name)\nconsole_activate 3\n}";
        var lines = new[] { new NeutralLine(0, 202, 0, "hello"), new NeutralLine(0, 202, 0, "thanks") };
        var (world, log) = ConsoleTests.World("ai2_spawn guide", after, consoles: new[] { ConsoleTests.Facing(7000, 3, 500, 40, ConsoleFlags.None) },
            placements: new[] { NeutralTalkTests.Guide() }, neutrals: new[] { NeutralTalkTests.Behavior(lines: lines) });
        ConsoleTests.Step(world);
        ConsoleTests.Step(world, use: true);
        ConsoleTests.Steps(world, 3);
        Assert.True(world.Neutrals.Talking);
        // Between its two lines: the first has been said and the second not yet started.
        int steps = 0;
        while (world.Sound.DialoguePlaying && steps++ < 400) ConsoleTests.Step(world);
        Assert.True(world.Neutrals.Talking);
        Assert.Empty(log);
        var twin = Restored(world);
        Assert.Equal(world.Neutrals.Partner?.Index, twin.Neutrals.Partner?.Index);
        Assert.Equal(world.Neutrals.Talking, twin.Neutrals.Talking);
        Assert.Equal(SectionOf(world, world.Neutrals), SectionOf(twin, twin.Neutrals));   // everything the neutral system keeps, line and memory included
        var twinLog = new List<string>();
        int before = log.Count;
        TwinRun.CheckNow(world, Fresh(world, twinLog), ticks: 400);
        Assert.Equal(log.Skip(before), twinLog);
        Assert.Single(twinLog);   // the end of the talk: its function ran once, in both worlds
    }

    /// <summary>The strict hash of the section one system saves: equal in two worlds when everything it keeps is.</summary>
    private static ulong SectionOf(LevelWorld world, ILevelSystem system) =>
        world.SectionHashes().Single(h => h.Section == SectionName(world, system)).Hash;

    // ---- Text ----

    [Fact]
    public void Messages_subtitles_and_the_objective_are_there_after_a_load()
    {
        var flags = new[] { new FlagObject(1, new Vector3(100, 0, 50), Vector3.Zero, 0, 7, "") };
        var (world, _) = TextStateTests.World("message xwelcome 500\nmessage goto_door1\nobjective_set 3\ntarget_set(7, 30.0)\n" +
                                              "ui_show_element left 0\nui_flash_element health 1\nsound_dialog_play c00_01_10griffin", objects: LevelWorlds.Objects(flags: flags));
        world.Start();
        Run(world, 20);
        Assert.NotNull(world.Text.Subtitle);
        Assert.Equal(3, world.Text.Objective);
        Assert.NotNull(world.Text.Target);
        Assert.Contains(world.Text.Messages, m => m.Key == "xwelcome" && m.EndTick == 500);
        Assert.Contains(world.Text.Messages, m => m.Key == "goto_door1" && m.EndTick == ShownText.Forever);
        var twin = Restored(world);
        var (a, b) = (world.Text, twin.Text);
        Assert.Equal(a.Messages.Select(m => (m.Key, m.Text, m.StartTick, m.EndTick, m.FadeFrom, m.Area)), b.Messages.Select(m => (m.Key, m.Text, m.StartTick, m.EndTick, m.FadeFrom, m.Area)));
        Assert.Equal(a.Messages.SelectMany(m => m.Spans), b.Messages.SelectMany(m => m.Spans));   // the colour spans the HUD draws
        Assert.Equal(a.Subtitle, b.Subtitle, ShownComparer.Instance);
        Assert.Equal((a.Objective, a.ObjectiveChangedAt, a.ObjectivePromptVisible, a.Target, a.TargetMinDistance), (b.Objective, b.ObjectiveChangedAt, b.ObjectivePromptVisible, b.Target, b.TargetMinDistance));
        Assert.Equal(a.UiShown.OrderBy(e => e.Key), b.UiShown.OrderBy(e => e.Key));
        Assert.Equal(a.UiFlashing.OrderBy(e => e.Key), b.UiFlashing.OrderBy(e => e.Key));
        TwinRun.CheckNow(world, Fresh(world), ticks: 400);
    }

    private sealed class ShownComparer : IEqualityComparer<ShownText?>
    {
        public static readonly ShownComparer Instance = new();

        public bool Equals(ShownText? x, ShownText? y) => x is null || y is null
            ? x is null && y is null
            : (x.Key, x.Text, x.StartTick, x.EndTick, x.FadeFrom, x.Area) == (y.Key, y.Text, y.StartTick, y.EndTick, y.FadeFrom, y.Area) && x.Spans.SequenceEqual(y.Spans);

        public int GetHashCode(ShownText? obj) => obj?.Key.GetHashCode() ?? 0;
    }

    [Fact]
    public void A_modal_screen_stays_and_its_task_goes_on_when_it_is_dismissed()
    {
        var (world, log) = TextStateTests.World("text_console level_1a\ndprint after\nsleep 1\ndprint later");
        world.Start();
        Run(world, 3);
        Assert.NotNull(world.Modal);   // open, its task stalled on it
        Assert.Empty(log);
        var twinLog = new List<string>();
        var twin = Restored(world, Fresh(world, twinLog));
        Assert.Equal(ModalKind.TextConsole, twin.Modal!.Kind);
        Assert.Equal("level_1a", twin.Modal.Name);
        Assert.Equal(2, twin.Modal.Console!.Pages.Count);
        Assert.Same(twin.Data.Text.Console("level_1a"), twin.Modal.Console);
        Assert.True(twin.Modal.Task!.Alive);
        world.DismissModal();
        twin.DismissModal();
        Run(world, 3);
        Run(twin, 3);
        Assert.Equal(log, twinLog);   // "after" on the dismissing tick in both; it did not open the screen again
        Assert.Equal(2, twinLog.Count);
        Assert.Null(twin.Modal);
        Assert.Equal(world.StateHash(), twin.StateHash());
    }

    // ---- Cutscene and camera ----

    [Fact]
    public void A_fade_a_letterbox_and_a_portrait_insert_continue()
    {
        var world = WithMain("begin_cutscene\nfade_out 0.2 0.4 0.6 300\ncinematic_start(KONnametag, 180, 180, 19, 7, 5, false)\n" +
                             "cinematic_start(GRIFnametag, -1, -1, 3, 3, 0, true)\nsleep 100000");
        Run(world, 25);
        Assert.True(world.Cutscene.Fading);
        Assert.InRange(world.Cutscene.Letterbox, 0.1f, 0.9f);
        Assert.Equal(2, world.Cutscene.Inserts.Count);
        Assert.NotEqual(Vector2.Zero, world.Cutscene.Inserts[0].Position);   // flying in
        var twin = Restored(world);
        Assert.Equal(world.Cutscene.Fade, twin.Cutscene.Fade);
        Assert.Equal(world.Cutscene.Inserts, twin.Cutscene.Inserts);
        Assert.Equal(world.Cutscene.Letterbox, twin.Cutscene.Letterbox);
        TwinRun.CheckNow(world, Fresh(world), ticks: 300);
    }

    [Fact]
    public void A_camera_blend_and_an_orbit_continue()
    {
        var (blend, _) = CameraWorld("cm_interpolate B 60");
        Run(blend, 20);
        Assert.Equal(CameraMode.Interpolate, blend.Camera.Mode);
        Assert.True(blend.Camera.Busy);
        var twin = Restored(blend);
        Assert.Equal(blend.Camera.Pose, twin.Camera.Pose);
        LockStep(blend, twin, 60, w => w.Camera.Pose, "the blend's pose");
        TwinRun.CheckNow(CameraWorld("cm_interpolate B 60").World.Also(w => Run(w, 20)), Fresh(blend), ticks: 60);

        var (orbit, _) = CameraWorld("cm_orbit 2");
        Run(orbit, 45);
        Assert.Equal(CameraMode.Orbit, orbit.Camera.Mode);
        var twinOrbit = Restored(orbit);
        Assert.Equal(orbit.Camera.Pose, twinOrbit.Camera.Pose);
        LockStep(orbit, twinOrbit, 200, w => w.Camera.Pose, "the orbit's pose");
        TwinRun.CheckNow(orbit, Fresh(orbit), ticks: 200);

        var (anim, _) = CameraWorld("cm_anim both M");
        Run(anim, 5);
        Assert.True(anim.Camera.Busy);
        TwinRun.CheckNow(anim, Fresh(anim), ticks: 40);

        // A cut a script made between two ticks (cm_reset) is for the host to see in the next one, restored or not.
        var (reset, _) = CameraWorld("cm_orbit 2");
        Run(reset, 10);
        Assert.True(reset.Scripts.Execute("cm_reset").Ok);
        var twinReset = Restored(reset);
        Run(reset, 1);
        Run(twinReset, 1);
        Assert.True(reset.Camera.CutThisTick);
        Assert.True(twinReset.Camera.CutThisTick);
    }

    [Fact]
    public void A_negative_objective_page_a_script_set_is_a_legal_state()
    {
        var (world, _) = TextStateTests.World("objective_set -1 silent");
        world.Start();
        Run(world, 3);
        Assert.Null(world.Text.Objective);   // (the page is -1: none)
        var twin = Restored(world);
        Assert.Equal(world.StateHash(), twin.StateHash());
        TwinRun.CheckNow(world, Fresh(world), ticks: 20);
    }

    [Fact]
    public void A_lesson_wait_keeps_the_controls_the_lessons_use()
    {
        var world = WithMain("chr_wait_animation 0 nosuchanimation");
        Run(world, 5);
        Assert.True(world.Overrides.PlayerLesson);   // a script waits on her animation: the next tick's controls are Oni's
        var twin = Restored(world);
        Assert.True(twin.Overrides.PlayerLesson);   // right after the load, before the stalled wait asks again
        TwinRun.CheckNow(world, Fresh(world), ticks: 20);   // the stalled wildcard command's matched values compare too
    }

    private static (LevelWorld World, List<string> Log) CameraWorld(string main)
    {
        var animations = new[] { CameraDirectorTests.Spot("A", new Vector3(0, 20, 0)), CameraDirectorTests.Spot("B", new Vector3(100, 20, 40), Quaternion.CreateFromAxisAngle(Vector3.UnitY, -MathF.PI / 2)), CameraDirectorTests.Move("M", 20) };
        var world = LevelWorlds.World(LevelWorlds.Data(new[] { $"func void main(void)\n{{\n{main}\n}}" }, objects: LevelWorlds.Objects(animations: animations)));
        var log = new List<string>();
        world.DebugPrinted += line => log.Add($"{line} {world.Tick}");
        world.Start();
        return (world, log);
    }

    // ---- Flow ----

    [Fact]
    public void A_countdown_ends_on_the_same_tick_and_runs_its_function_once()
    {
        var world = LevelWorlds.World(LevelWorlds.Data(new[]
        {
            "func void main(void)\n{\ntimer_start 3.0 boom\nsave_game 2\n}\nfunc void boom(void) { dprint(\"boom\"); }",
        }, sounds: CheckpointTests.Sounds(), gameSounds: CheckpointTests.GameSounds()), new LevelWorldOptions { ScriptSavePoints = true });   // a continue: --from-save's runs
        var log = new List<string>();
        world.DebugPrinted += line => log.Add($"{line} {world.Tick}");
        world.Start();
        Run(world, 60);
        Assert.NotNull(world.Flow.TimerTicksLeft);
        Assert.NotNull(world.Flow.Continue);   // the continue save_game made
        Assert.Equal(1, world.Flow.SavesMade);
        var twinLog = new List<string>();
        var twin = Restored(world, Fresh(world, twinLog));
        Assert.Equal(world.Flow.TimerTicksLeft, twin.Flow.TimerTicksLeft);
        Assert.Equal(world.Flow.TimerFunction, twin.Flow.TimerFunction);
        Assert.Equal(world.Flow.Continue, twin.Flow.Continue);
        Assert.Equal(world.Flow.Continue!.Weapons, twin.Flow.Continue!.Weapons);
        Assert.Equal(1, twin.Flow.SavesMade);   // saved: a menu run's "until saved" counts on after a restore
        Run(world, 200);
        Run(twin, 200);
        Assert.Equal(new[] { "boom 179" }, log);
        Assert.Equal(log, twinLog);   // one count, on the same tick, in both worlds
        Assert.Equal(world.StateHash(), twin.StateHash());
    }

    // ---- Sound ----

    [Fact]
    public void An_ambient_and_a_line_of_dialogue_in_progress_are_kept_and_the_cue_list_starts_clean()
    {
        var world = LevelWorlds.World(LevelWorlds.Data(new[]
        {
            "func void main(void)\n{\nsound_ambient_start mus_x 0.5\nsound_ambient_volume mus_x 0.2 5.0\nsound_dialog_play a\n}",
        }, placements: new[] { LevelWorlds.Player(), SpawnTests.Placement(2, "thug", team: CharacterTeam.TCTF) }, sounds: DialogueTests.Library()));
        world.DebugPrinted += _ => { };
        world.Start();
        Run(world, 30);
        Assert.NotEmpty(world.Sound.Ambients);
        Assert.True(world.Sound.DialoguePlaying);
        Assert.True(world.Sound.Ambients[0].RampEndsAt > world.Tick);   // a ramp in progress
        var twin = Restored(world);
        Assert.Empty(twin.Sound.Cues);
        Assert.Equal(world.Sound.DialogueEndsAt, twin.Sound.DialogueEndsAt);
        Assert.Equal(world.Sound.DialogueLine, twin.Sound.DialogueLine);
        Assert.Equal(world.Sound.Ambients, twin.Sound.Ambients);
        Assert.Equal(world.Sound.Silent, twin.Sound.Silent);
        TwinRun.CheckNow(world, Fresh(world), ticks: 200);
    }

    [Fact]
    public void A_hum_edge_does_not_fire_twice_after_a_load()
    {
        var world = Hazards("trig_activate 1\nturret_activate 1", hum: "hum");
        var starts = new List<int>();
        for (int i = 0; i < 20; i++)
        {
            world.Step();
            starts.AddRange(world.Sound.Cues.Where(c => c.Kind == SoundCueKind.AmbientStart).Select(c => c.Slot));
        }
        Assert.Equal(new[] { SoundCue.LaserSlotBase, SoundCue.TurretSlotBase }, starts.OrderBy(s => s).ToArray());   // each hum started once
        var twin = Restored(world);
        for (int i = 0; i < 200; i++)
        {
            twin.Step();
            Assert.DoesNotContain(twin.Sound.Cues, c => c.Kind == SoundCueKind.AmbientStart);   // the edge is not seen a second time
        }
    }

    [Fact]
    public void Resync_cues_every_hum_that_is_on_exactly_once()
    {
        var sounds = new GameSoundSources
        {
            Placed = Array.Empty<PlacedSound>(), Variants = new Dictionary<string, SoundAnimationTable>(), VariantParents = new Dictionary<string, string?>(),
            Classes = new Dictionary<string, OnccSounds>(), Events = new GameEventSounds(Enumerable.Repeat("", 18).ToArray(), new[] { "low_health", "", "", "", "" }),
            Ambients = Array.Empty<string>(), Impulses = Array.Empty<string>(), Issues = Array.Empty<LoadIssue>(),
        };
        var world = Hazards("trig_activate 1\nturret_activate 1\nchr_set_health 0 10", hum: "hum", gameSounds: sounds);
        Run(world, 5);
        var twin = Restored(world);
        Assert.Empty(twin.Sound.Cues);
        twin.GameSounds.Resync();
        twin.Combat.Particles.ResyncSounds();
        var starts = twin.Sound.Cues.Where(c => c.Kind == SoundCueKind.AmbientStart).Select(c => (c.Name, c.Slot)).OrderBy(c => c.Slot).ToList();
        Assert.Equal(new[] { ("low_health", GameSounds.ConditionSlotBase), ("hum", SoundCue.LaserSlotBase), ("hum", SoundCue.TurretSlotBase) }, starts);
        twin.GameSounds.Resync();   // asked again: each cue is the one the call makes, no memory of its own
        Assert.Equal(6, twin.Sound.Cues.Count(c => c.Kind == SoundCueKind.AmbientStart));
    }

    // ---- Scenery, environment particles ----

    private static readonly ParticleClassRecord Ambience = New("amb").On(E.Create, A.AmbientSound, N("hum_amb")).Build();

    [Fact]
    public void Environment_particles_point_at_the_restored_particles_and_loading_fires_no_cue_or_event()
    {
        var parts = new[]
        {
            new ParticleObject(1, new Vector3(10, 5, 10), Vector3.Zero, "amb", "tagA", 0, Vector2.Zero),
            new ParticleObject(2, new Vector3(-10, 5, 10), Vector3.Zero, "amb", "tagB", 0, Vector2.Zero),
        };
        var data = LevelWorlds.Data(new[] { Quiet }, objects: LevelWorlds.Objects(particles: parts), particles: Library(Ambience));
        var world = Started(data);
        Assert.NotEmpty(world.Sound.Cues);   // the constructor's ambient cues
        world.Scripts.Execute("particle tagA kill");
        world.Scripts.Execute("particle tagA create");   // a live one replaced: a new id
        Run(world, 10);
        var all = world.EnvironmentParticles.All;
        Assert.True(all[0].Live is { Alive: true } && all[1].Live is { Alive: true });

        var twin = Fresh(world)();
        Assert.NotEmpty(twin.Sound.Cues);   // made while it was built: the ambient cues of the particles the rows replace
        var sink = new RecordingSink();
        var seen = new List<string>();
        twin.Combat.Sounds = sink;
        twin.DebugPrinted += line => seen.Add(line);
        twin.Lifecycle.Recycled += f => seen.Add("recycled");
        twin.System<LaserTriggers>().Tripped += _ => seen.Add("tripped");
        twin.Consoles.Activated += (_, _) => seen.Add("activated");
        twin.Restore(Snapshot.Parse(world.Capture("test").ToBytes()));
        Assert.Empty(sink.Cues);   // loading cues nothing
        Assert.Empty(seen);
        Assert.Empty(twin.Sound.Cues);   // and the cues the constructor made are gone
        Assert.Equal(world.Sound.Events, twin.Sound.Events);
        twin.Combat.Sounds = twin.Sound;
        for (int i = 0; i < all.Count; i++)
        {
            var live = twin.EnvironmentParticles.All[i].Live;
            Assert.Equal(all[i].Live!.Id, live!.Id);
            Assert.Contains(live, twin.Combat.Particles.Particles);   // the restored world's own particle, not one the constructor made
            Assert.Equal(all[i].Live!.Ambient, live.Ambient);
        }
        TwinRun.CheckNow(world, Fresh(world), ticks: 60);
    }

    private sealed class RecordingSink : ISoundSink
    {
        public List<SoundCue> Cues { get; } = new();

        public void Cue(SoundCue cue) => Cues.Add(cue);
    }

    [Fact]
    public void An_object_the_script_created_keeps_its_animation_its_shade_and_its_particles()
    {
        var other = SceneryTests.Slide("other", 40);
        var particle = new EnvParticle("amb", "tagO", Matrix4x4.CreateTranslation(0, 4, 0), Vector2.Zero, 0);
        var objects = LevelWorlds.Objects(scenery: new[] { SceneryTests.Object(0, 5, SceneryTests.Slide("slide", 60, ObanFlags.Loop), particle), SceneryTests.Object(1, 6) },
            animations: new[] { other });
        var data = LevelWorlds.Data(new[] { "func void main(void)\n{\nobj_create 5 6\nenv_anim 5\nobj_shade 5 5 0.5 0.25 0.125\nobj_hide 6\nenv_shade 3 4 1 0 0\n}" },
            objects: objects, particles: Library(Ambience));
        var world = Started(data);
        Run(world, 20);
        world.Scripts.Execute("env_setanim 6 other");
        Run(world, 5);
        var scenery = world.Scenery;
        Assert.Equal(2, scenery.Objects.Count);
        Assert.True(scenery.Objects[0].Player is { Playing: true, Frame: > 15 });
        Assert.Equal("other", scenery.Objects[1].Player!.Animation.Name);   // replaced at run time
        Assert.False(scenery.Objects[1].Visible);
        Assert.NotEqual(0, scenery.ShadeVersion);
        var twin = Restored(world);
        var (a, b) = (scenery, twin.Scenery);
        Assert.Equal(a.Objects.Select(o => (o.Player?.Animation.Name, o.Player?.Frame, o.Visible, o.Shade)), b.Objects.Select(o => (o.Player?.Animation.Name, o.Player?.Frame, o.Visible, o.Shade)));
        Assert.Equal(a.GroupShades.OrderBy(e => e.Key), b.GroupShades.OrderBy(e => e.Key));
        Assert.NotEqual(0, b.ShadeVersion);   // a new world's count is 0: the reader moved it, so the host applies every shade again
        Assert.Equal(world.EnvironmentParticles.All.Count, twin.EnvironmentParticles.All.Count);   // the created object's particle is there once
        var owned = twin.EnvironmentParticles.All.Single(p => p.Owner is not null);
        Assert.Same(b.Objects[0], owned.Owner);
        Assert.Equal(world.EnvironmentParticles.All.Single(p => p.Owner is not null).Transform, owned.Transform);
        TwinRun.CheckNow(world, Fresh(world), ticks: 120);
    }

    [Fact]
    public void Glass_a_shot_broke_stays_broken_and_its_piece_is_told_to_the_collision()
    {
        var glass = new PieceKey(PieceKind.Glass, 1);
        var pieces = new LevelPieces(new[] { new LevelPiece(glass, new[] { 1 }, null, true) });
        var shard = New(Scenery.GlassShardClass).Life(2).On(E.Update, A.MoveLine).Build();
        var faces = new[]
        {
            new Vector3(-5, 0, 50), new Vector3(5, 0, 50), new Vector3(5, 10, 50), new Vector3(-5, 0, 50), new Vector3(5, 10, 50), new Vector3(-5, 10, 50),
        };
        var shots = new ShotCollision(Array.Empty<Vector3>(), Array.Empty<string?>())
        {
            Pieces = new Dictionary<PieceKey, PieceFaces> { [glass] = new PieceFaces(faces.Select(OniSpace.ToEngine).ToArray(), new string?[2]) },
        };
        var data = LevelWorlds.Data(new[] { Quiet }, pieces: pieces, shots: shots, particles: Library(shard));
        BoxCollisionWorld Collision() => BoxCollisionWorld.Flat().AddPiece(glass, new Box(new Vector3(-5, 0, 49.9f), new Vector3(5, 10, 50.1f)));
        var level = Collision();
        var world = Started(data, level);
        Run(world, 3);
        world.Scenery.Damage(glass, new Vector3(0, 5, 50), Vector3.UnitZ);   // a shot: the pane breaks, shards fly
        Assert.True(world.Scenery.IsBroken(glass));
        Assert.Single(world.Scenery.BrokenThisTick);   // the host and the glass sounds read it this tick
        var fresh = Collision();
        Assert.True(fresh.IsSolid(glass));
        var twin = Fresh(world, collision: () => fresh)();
        twin.Restore(Snapshot.Parse(world.Capture("test").ToBytes()));
        Assert.True(twin.Scenery.IsBroken(glass));
        Assert.Equal(world.Scenery.BrokenThisTick, twin.Scenery.BrokenThisTick);
        foreach (var changed in twin.Pieces.DrainChanged()) _ = changed;   // the host's drain: every piece goes to its collision
        Assert.False(fresh.IsSolid(glass));
        Assert.False(level.IsSolid(glass));
        Assert.Equal(world.Scenery.IsShown(glass), twin.Scenery.IsShown(glass));
        TwinRun.CheckNow(world, Fresh(world, collision: Collision), ticks: 100);
    }

    // ---- A corrupt file ----

    /// <summary>A world with something alive in every system: scenery with a particle, a laser, a turret, text, a cutscene, a camera orbit, a countdown, sound.</summary>
    internal static LevelWorld Everything()
    {
        var particle = new EnvParticle("amb", "tagO", Matrix4x4.CreateTranslation(0, 4, 0), Vector2.Zero, 0);
        var objects = WithTurrets(LevelWorlds.Objects(scenery: new[] { SceneryTests.Object(0, 5, SceneryTests.Slide("slide", 60, ObanFlags.Loop), particle), SceneryTests.Object(1, 6) },
            animations: new[] { SceneryTests.Slide("other", 40), EnvAnimTests.Box }, lasers: new[] { Laser(1, "hum") },
            particles: new[] { new ParticleObject(1, new Vector3(10, 5, 10), Vector3.Zero, "amb", "tagA", 0, Vector2.Zero) }), Turret(1, "hum"));
        var data = LevelWorlds.Data(new[]
        {
            "func void main(void)\n{\nobj_create 5 6\nenv_anim 5\nobj_shade 5 5 0.5 0.25 0.125\nenv_shade 3 4 1 0 0\nmessage xwelcome 500\nobjective_set 3\n" +
            "ui_flash_element health 1\nbegin_cutscene\nfade_out 0.2 0.4 0.6 300\ncinematic_start(KONnametag, 180, 180, 19, 7, 5, false)\ncm_orbit 2\n" +
            "timer_start 3.0 boom\nsave_game 2\nsound_ambient_start c00_01_10griffin 0.5\nsound_dialog_play nosub\ntrig_activate 1\nturret_activate 1\n" +
            "chr_envanim 0 box\n}\nfunc void boom(void) { }\nfunc void tripped(string who) { }",
        }, objects: objects, particles: Library(Ambience, TurretGun, TurretBolt), sounds: TextStateTests.Sounds(), gameSounds: CheckpointTests.GameSounds(), text: TextStateTests.Text());
        var world = Started(data);
        Run(world, 30);
        return world;
    }

    [Fact]
    public void A_system_section_with_a_changed_byte_loads_or_ends_in_a_snapshot_exception_and_what_loads_steps_on()
    {
        var world = Everything();
        Assert.NotEmpty(world.Scenery.Objects);
        var s = world.Capture("test");
        var random = new Random(8);
        int refused = 0, loaded = 0;
        // The sections of the systems this task saves, and the characters' (a set of placements by place).
        var mine = new ILevelSystem[]
        {
            world.Lifecycle, world.Sound, world.EnvironmentParticles, world.Scenery, world.Overrides, world.System<TriggerVolumes>(), world.System<LaserTriggers>(),
            world.Characters, world.Turrets, world.Consoles, world.Neutrals, world.Use, world.Camera, world.GameSounds, world.Text, world.Flow, world.Cutscene,
        }.Select(system => SectionName(world, system)).ToHashSet();
        foreach (var section in s.Sections.Where(x => mine.Contains(x.Tag)))
        {
            for (int i = 0; i < 80; i++)
            {
                var bytes = section.Bytes.ToArray();
                if (bytes.Length == 0) break;
                int at = random.Next(bytes.Length);
                bytes[at] = random.Next(4) switch { 0 => 0xFF, 1 => 0x7F, 2 => 0, _ => (byte)random.Next(256) };
                var sections = s.Sections.Select(x => x.Tag == section.Tag ? (x.Tag, bytes) : (x.Tag, x.Bytes)).ToList();
                var bad = new Snapshot { GameVersion = "test", Level = s.Level, Edition = s.Edition, Tick = s.Tick, Sections = sections };
                var twin = Fresh(world)();
                try
                {
                    twin.Restore(Snapshot.Parse(bad.ToBytes()));
                }
                catch (SnapshotException)
                {
                    refused++;
                    continue;
                }
                loaded++;
                for (int t = 0; t < 4; t++) twin.Step();   // whatever loads must not blow up when stepped
            }
        }
        Assert.True(refused > 0 && loaded > 0, $"{refused} refused, {loaded} loaded");
    }

    [Fact]
    public void Values_a_file_could_loop_or_index_by_are_refused_with_a_snapshot_exception()
    {
        var world = Everything();
        var fresh = Fresh(world);
        // An insert's position code (Corner indexes the codes by it): after its texture come the size (two floats), the mirror flag, the position (two floats), the steps, then From.
        string message = Refuse(world, fresh, SectionName(world, world.Cutscene), bytes =>
        {
            var texture = System.Text.Encoding.UTF8.GetBytes("KONnametag");
            int at = bytes.AsSpan().IndexOf(texture) + texture.Length;
            BitConverter.TryWriteBytes(bytes.AsSpan(at + 21), 99);
        });
        Assert.Contains("an insert's start", message);
        // The same scenery object twice: the particles it brings would be made once for each.
        message = Refuse(world, fresh, SectionName(world, world.Scenery), bytes =>
        {
            // The second of the two objects is the section's last item before the empty list of broken panes (a count of 4 bytes): its place, an int, is its first word.
            var one = new StateWriter(new StateTables(world));
            SceneryInstance.Item(one, world.Scenery.Objects[1]);
            int second = bytes.Length - 4 - one.ToArray().Length;
            Assert.Equal(1, BitConverter.ToInt32(bytes, second));
            BitConverter.TryWriteBytes(bytes.AsSpan(second), 0);
        });
        Assert.Contains("twice", message);
    }

    private static string SectionName(LevelWorld world, ILevelSystem system) => $"S{world.Systems.ToList().IndexOf(system):000}";

    private static string Refuse(LevelWorld world, Func<LevelWorld> fresh, string section, Action<byte[]> corrupt)
    {
        var s = world.Capture("test");
        var sections = s.Sections.Select(x =>
        {
            if (x.Tag != section) return (x.Tag, x.Bytes);
            var bytes = x.Bytes.ToArray();
            corrupt(bytes);
            return (x.Tag, bytes);
        }).ToList();
        var bad = new Snapshot { GameVersion = "test", Level = s.Level, Edition = s.Edition, Tick = s.Tick, Sections = sections };
        return Assert.Throws<SnapshotException>(() => fresh().Restore(Snapshot.Parse(bad.ToBytes()))).Message;
    }

    [Fact]
    public void A_generator_state_that_would_index_out_of_its_array_is_refused()
    {
        var world = Started(LevelWorlds.Data(new[] { Quiet }));
        var tables = new StateTables(world);
        var good = new SimRandom(5);
        var writer = new StateWriter(tables);
        writer.Rng(good);
        new StateReader(writer.ToArray(), tables).Rng(new SimRandom(1));   // a good one reads
        foreach (var bad in new[] { new SimRandom(5) { Inext = 99 }, new SimRandom(5) { Inextp = -4 } })
        {
            writer = new StateWriter(tables);
            writer.Rng(bad);
            Assert.Throws<SnapshotException>(() => new StateReader(writer.ToArray(), tables).Rng(new SimRandom(1)));
        }
    }

    [Fact]
    public void The_cue_codec_reads_every_field_of_a_cue_and_round_trips_one()
    {
        Assert.Empty(FieldGuard.ProblemsOf(typeof(SoundCue), (typeof(StateCodecs), nameof(StateCodecs.Cue))));
        var world = Started(LevelWorlds.Data(new[] { Quiet }));
        var cue = new SoundCue(SoundCueKind.AmbientStart, "hum", new Vector3(1, 2, 3), 0.5f, 2f, SoundBus.Music, 1004, 77, true);
        var tables = new StateTables(world);
        var writer = new StateWriter(tables);
        StateCodecs.Cue(writer, cue);
        var reader = new StateReader(writer.ToArray(), tables);
        Assert.Equal(cue, StateCodecs.Cue(reader, default));
        Assert.True(reader.AtEnd);
    }
}

internal static class WorldExtensions
{
    public static LevelWorld Also(this LevelWorld world, Action<LevelWorld> act)
    {
        act(world);
        return world;
    }
}
