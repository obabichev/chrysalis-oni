using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using S = OniNextgen.Formats.Templates.AnimationState;
using T = OniNextgen.Formats.Templates.AnimationType;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>R-Console (level-objects.md §3.4, test oracles) and R-Alarm (scripted-characters.md §16).</summary>
public class ConsoleTests
{
    /// <summary>Konoko's test set with Console (40 frames, action 20), Console_Punch (30, action 12) and ActTalk (50).</summary>
    internal static readonly FighterSetup Konoko = CombatDriver.Konoko with
    {
        Moves = new MovementSet(MoveAnimations.KonokoAnimations().Concat(CombatAnimations.KonokoCombat()).Concat(new[]
        {
            CombatAnimations.Anim("KONOKOconsole", T.Console, S.Standing, S.Standing, 40, varient: AnimationVarient.None, actionFrame: 20),
            CombatAnimations.Anim("KONOKOconsole_punch", T.ConsolePunch, S.Standing, S.Standing, 30, varient: AnimationVarient.None, actionFrame: 12),
            CombatAnimations.Anim("KONOKOact_talk", T.ActTalk, S.Standing, S.Standing, 50, varient: AnimationVarient.None),
        })),
    };

    /// <summary>
    /// A console of class <c>console0</c> (or <c>console_alarm</c>) with the classes' action position and vector
    /// (level-objects.md §3.3), its marker computed as the loader does.
    /// </summary>
    internal static LevelConsole Console(uint objectId, int id, Vector3 position, float rotationY, ConsoleFlags flags,
        bool alarm = false, params ObjectEvent[] events)
    {
        var cls = new ConsoleClass(alarm ? "console_alarm" : "console0", new Vector3(alarm ? 0.0084f : 0.0545f, 11.7259f, 3.2277f),
            new Vector3(0, 0, 1), alarm, null, new[] { "NONE", "NONE", "NONE" });
        var obj = new ConsoleObject(objectId, position, new Vector3(0, rotationY, 0), cls.Name, id, flags, "_con_INACTIVE",
            "_con_WH1", "_con_USED", events);
        var transform = LevelObjects.Transform(position, obj.Rotation);
        var (marker, facing) = LevelObjects.ActionMarker(transform, cls.ActionPosition, cls.ActionVector);
        return new LevelConsole(obj, cls, transform, marker, facing);
    }

    /// <summary>A console at (x, 0, z) whose user faces +Z (turned 180°), its marker about 3.2 units in front of it.</summary>
    internal static LevelConsole Facing(uint objectId, int id, float x, float z, ConsoleFlags flags = ConsoleFlags.InitialActive,
        bool alarm = false, params ObjectEvent[] events) => Console(objectId, id, new Vector3(x, 0, z), 180, flags, alarm, events);

    internal static ObjectEvent Script(string function) => new(ObjectEventType.Script, function, 0);

    /// <summary>The console impulses, the door-fail impulse and the lines <c>hello</c> (100 ticks), <c>bye</c> (40), <c>thanks</c> (50).</summary>
    internal static SoundLibrary Sounds() => SoundLibraries.Of(
        new[] { "console_locked", "console_already_used", "console_activate", "door_fail" }
            .SelectMany(n => new SoundRecord[] { SoundLibraries.Impulse(n), SoundLibraries.Group(n, n + ".aif") })
            .Concat(new[] { "hello", "bye", "thanks" }.SelectMany(SoundLibraries.Line)),
        ("hello.aif", 100), ("bye.aif", 40), ("thanks.aif", 50));

    /// <summary>Game settings whose door-fail slot names the <c>door_fail</c> impulse.</summary>
    internal static GameSoundSources GameSounds() => new()
    {
        Placed = Array.Empty<PlacedSound>(),
        Variants = new Dictionary<string, SoundAnimationTable>(),
        VariantParents = new Dictionary<string, string?>(),
        Classes = new Dictionary<string, OnccSounds>(),
        Events = new GameEventSounds(new[] { "", "door_fail" }.Concat(Enumerable.Repeat("", 16)).ToArray(), Enumerable.Repeat("", 5).ToArray()),
        Ambients = Array.Empty<string>(),
        Impulses = Array.Empty<string>(),
        Issues = Array.Empty<LoadIssue>(),
    };

    /// <summary>
    /// A started level with the consoles, doors, extra placements and neutral behaviours; <c>main</c> runs
    /// <paramref name="main"/>, <paramref name="functions"/> are more script text; <c>dprint</c> lines with their tick.
    /// </summary>
    internal static (LevelWorld World, List<string> Log) World(string main, string functions = "", IReadOnlyList<LevelConsole>? consoles = null,
        IReadOnlyList<LevelDoor>? doors = null, IReadOnlyList<CharacterPlacement>? placements = null,
        IReadOnlyList<NeutralBehavior>? neutrals = null, BoxCollisionWorld? collision = null)
    {
        var characters = LevelCharacterData.Empty;
        if (neutrals is not null) characters = new LevelCharacterData
        {
            PathsById = characters.PathsById, PathsByName = characters.PathsByName, LegacySetups = characters.LegacySetups,
            Corpses = characters.Corpses, Issues = characters.Issues, Neutrals = neutrals.ToDictionary(n => n.NeutralId),
        };
        var data = LevelWorlds.Data(new[] { $"func void main(void)\n{{\n{main}\n}}\n{functions}" },
            placements: new[] { LevelWorlds.Player() }.Concat(placements ?? Array.Empty<CharacterPlacement>()).ToList(),
            objects: LevelWorlds.Objects(consoles: consoles, doors: doors), characters: characters, sounds: Sounds(),
            gameSounds: GameSounds(), setups: new Dictionary<string, FighterSetup> { [LevelWorlds.PlayerClass] = Konoko });
        var world = LevelWorlds.World(data, collision: collision);
        var log = new List<string>();
        world.DebugPrinted += line => log.Add($"{line} {world.Tick}");
        world.Start();
        return (world, log);
    }

    /// <summary>Puts <paramref name="f"/> at <paramref name="at"/> (feet on the floor) facing <paramref name="facing"/>.</summary>
    internal static void Place(Fighter f, Vector3 at, float facing) => f.Controller.Place(at, facing);

    /// <summary>One tick with the player's controls (the use key held when <paramref name="use"/>).</summary>
    internal static void Step(LevelWorld world, bool use = false, float forward = 0)
    {
        world.PlayerBrain.Input = new PlayerInput(forward, 0, 0, Use: use);
        world.Step();
    }

    internal static void Steps(LevelWorld world, int n)
    {
        for (int i = 0; i < n; i++) Step(world);
    }

    /// <summary>The impulses cued since the last step, then those of the next <paramref name="ticks"/> ticks.</summary>
    internal static List<string> Impulses(LevelWorld world, Action<int> tick, int ticks)
    {
        var heard = new List<string>();
        for (int i = 0; i < ticks; i++)
        {
            tick(i);
            heard.AddRange(world.Sound.Cues.Where(c => c.Kind == SoundCueKind.Impulse).Select(c => $"{c.Name} {c.Tick}"));
        }
        return heard;
    }

    [Fact]
    public void Console_7380s_geometry_accepts_her_on_its_marker_facing_it_and_refuses_11_units_back_or_75_degrees_off()
    {
        // level-objects.md test oracle: L1 CONS 7380 (id 2, console0) and its action marker.
        var console = Console(7380, 2, new Vector3(-464.946f, 50, -459.373f), 182.776f, ConsoleFlags.InitialActive, false, Script("unlock1"));
        Assert.Equal(-465.157f, console.Marker.X, 2);
        Assert.Equal(61.726f, console.Marker.Y, 2);
        Assert.Equal(-462.594f, console.Marker.Z, 2);
        Assert.InRange(console.MarkerFacing, 0.0484f, 0.0486f);

        // The same console with its floor at y 0 (the test floor): only the geometry relative to the floor matters.
        console = Console(7380, 2, new Vector3(-464.946f, 0, -459.373f), 182.776f, ConsoleFlags.InitialActive, false, Script("unlock1"));
        var (world, _) = World("", consoles: new[] { console });
        var konoko = world.Player!;
        var marker = new Vector3(console.Marker.X, 0, console.Marker.Z);
        var forward = new Vector3(MathF.Sin(console.MarkerFacing), 0, MathF.Cos(console.MarkerFacing));
        Place(konoko, marker, console.MarkerFacing);
        Step(world);
        var state = world.Consoles.All.Single();
        Assert.Same(state, world.Consoles.Usable(konoko));
        Place(konoko, marker - forward * 9, console.MarkerFacing);
        Assert.Same(state, world.Consoles.Usable(konoko));
        Place(konoko, marker - forward * 11, console.MarkerFacing);
        Assert.Null(world.Consoles.Usable(konoko));
        Place(konoko, marker + forward * 3, console.MarkerFacing);
        Assert.Null(world.Consoles.Usable(konoko));   // past the marker, at the console
        Place(konoko, marker, console.MarkerFacing + 75 * MathF.PI / 180);
        Assert.Null(world.Consoles.Usable(konoko));
        Place(konoko, marker, console.MarkerFacing - 65 * MathF.PI / 180);
        Assert.Same(state, world.Consoles.Usable(konoko));
        Place(konoko, marker + new Vector3(forward.Z, 0, -forward.X) * 9, console.MarkerFacing);
        Assert.Null(world.Consoles.Usable(konoko));   // 9 units sideways
        Assert.Equal(("_con_WH1", true, false), (state.Screen, state.Active, state.Used));
    }

    [Fact]
    public void A_wall_between_her_and_the_marker_blocks_the_use_from_afar_but_not_close_up()
    {
        var box = BoxCollisionWorld.Flat();
        box.Add(new Vector3(-10, 0, 31), new Vector3(10, 30, 32));   // a wall 5 units in front of the marker (z 36.77)
        var (world, _) = World("", consoles: new[] { Facing(7000, 1, 0, 40) }, collision: box);
        var konoko = world.Player!;
        var marker = world.Consoles.All[0].Console.Marker;
        Place(konoko, new Vector3(marker.X, 0, marker.Z - 8), 0);
        Step(world);
        Assert.Null(world.Consoles.Usable(konoko));
        Place(konoko, new Vector3(marker.X, 0, marker.Z - 2), 0);
        Assert.NotNull(world.Consoles.Usable(konoko));
    }

    [Fact]
    public void Using_a_console_slides_her_to_the_marker_and_runs_its_script_with_her_name_at_the_action_frame()
    {
        var (world, log) = World("", "func void unlock1(string ai_name)\n{\ndprint(ai_name)\n}",
            consoles: new[] { Facing(7000, 2, 0, 40, events: Script("unlock1")) });
        var konoko = world.Player!;
        var state = world.Consoles.All[0];
        var marker = state.Console.Marker;
        Place(konoko, new Vector3(marker.X + 1, 0, marker.Z - 6), 0.3f);
        Step(world);
        Assert.Equal(new UsePrompt(UseKind.Console, "autoprompt_useconsole"), world.Use.Prompt);
        int pressed = world.Tick;
        var heard = Impulses(world, i => Step(world, use: i < 5, forward: 1), 60);   // the key held 5 ticks, W held throughout
        Assert.True(world.Consoles.Using(konoko) == false);
        Assert.Equal(new[] { $"console_activate {pressed + 13 + 20}" }, heard);   // 13 slide ticks (6.1 units), then the action frame 20
        Assert.Equal(new[] { $"konoko {pressed + 33}" }, log);
        Assert.True(Vector2.Distance(new Vector2(marker.X, marker.Z), konoko.Ground) < 0.5f);
        Assert.True(state.Used);
        Assert.Equal("_con_USED", state.Screen);
        Assert.Equal(UsePrompt.None, world.Use.Prompt);   // used: no prompt
        Assert.Null(konoko.Driver);
    }

    [Fact]
    public void An_inactive_console_only_answers_with_its_sound_and_shows_no_prompt_and_a_used_one_says_so()
    {
        var (world, log) = World("", "func void f(string ai_name)\n{\ndprint(\"ran\")\n}",
            consoles: new[] { Facing(7000, 4, 0, 40, ConsoleFlags.None, events: Script("f")) });
        var konoko = world.Player!;
        var state = world.Consoles.All[0];
        Place(konoko, new Vector3(state.Console.Marker.X, 0, state.Console.Marker.Z), 0);
        Step(world);
        Assert.NotNull(world.Consoles.Usable(konoko));
        Assert.Equal(UsePrompt.None, world.Use.Prompt);
        world.Consoles.Activate(state, konoko);
        world.Scripts.Execute("console_activate 4");
        Step(world);
        Assert.Equal(UseKind.Console, world.Use.Prompt.Kind);
        world.Consoles.Activate(state, konoko);
        world.Consoles.Activate(state, konoko);
        Assert.Equal(new[] { "console_locked", "console_activate", "console_already_used" },
            world.Sound.Cues.Where(c => c.Kind == SoundCueKind.Impulse).Select(c => c.Name));
        Assert.Equal(new[] { $"ran {world.Tick}" }, log);
    }

    [Fact]
    public void Console_commands_act_on_every_console_with_the_id_and_events_switch_other_consoles()
    {
        var (world, log) = World("console_deactivate 7\nconsole_activate 99", "func void unlock5(string ai_name)\n{\ndprint(ai_name)\n}",
            consoles: new[]
            {
                Facing(7800, 7, 0, 40, events: Script("unlock5")), Facing(10704, 7, 100, 40, events: Script("unlock5")),
                Facing(7900, 3, 200, 40, events: new ObjectEvent(ObjectEventType.ActivateConsole, null, 5)),
                Facing(7901, 5, 300, 40, ConsoleFlags.None),
            });
        var all = world.Consoles.All;
        Assert.Equal(new[] { false, false, true, false }, all.Select(c => c.Active));
        Assert.Equal(1, world.Log.MissingObjects["console 99"]);
        world.Scripts.Execute("console_activate 7");
        Assert.True(all[0].Active && all[1].Active);
        world.Consoles.Activate(all[0], world.Player);
        Assert.Equal(new[] { "konoko 0" }, log);
        Assert.Equal((true, false), (all[0].Used, all[1].Used));
        world.Consoles.Activate(all[2], world.Player);
        Assert.True(all[3].Active);
        world.Scripts.Execute("console_reset 65535");
        Assert.Equal(new[] { true, true, true, false }, all.Select(c => c.Active));
        Assert.All(all, c => Assert.False(c.Used));
    }

    [Fact]
    public void Console_punch_plays_the_punch_animation()
    {
        var (world, _) = World("", consoles: new[] { Facing(7000, 2, 0, 40, ConsoleFlags.InitialActive | ConsoleFlags.Punch) });
        var konoko = world.Player!;
        var marker = world.Consoles.All[0].Console.Marker;
        Place(konoko, new Vector3(marker.X, 0, marker.Z - 1), 0);
        Step(world);
        Step(world, use: true);
        Steps(world, 3);
        Assert.Equal(T.ConsolePunch, konoko.Controller.Animation.Type);
        Steps(world, 12);
        Assert.True(world.Consoles.All[0].Used);
    }

    /// <summary>The runner: an AI placement on team Konoko at (0, 0, 0) − facing +Z, not initially present.</summary>
    private static CharacterPlacement Runner(string name = "runner") => SpawnTests.Placement(2, name, team: CharacterTeam.Konoko) with
    {
        Position = new Vector3(0, 0, -5), FacingDegrees = 0,
    };

    [Fact]
    public void An_alarm_run_reaches_a_console_77_units_away_and_runs_its_script_with_the_runners_name()
    {
        var (world, log) = World("ai2_spawn runner\nai2_doalarm runner 4", "func void alarm(string ai_name)\n{\ndprint(ai_name)\n}",
            consoles: new[] { Facing(7000, 4, 0, 72 + 3.2277f, ConsoleFlags.InitialActive | ConsoleFlags.IsAlarm, true, Script("alarm")) },
            placements: new[] { Runner() });
        var runner = world.Characters.Find(OniNextgen.Scripting.BslValue.Of("runner"))!;
        var brain = (ScriptedBrain)runner.Brain;
        Assert.Equal(77f, Vector2.Distance(runner.Fighter.Ground, new Vector2(0, 72)), 0);
        Assert.Equal("alarm 4", brain.Current!.Path.Name);
        for (int i = 0; i < 600 && log.Count == 0; i++) Step(world);
        Assert.Equal(new[] { "runner 164" }, log);   // 77 units at a run, the slide, the action frame 20
        Assert.Null(brain.Alarm);
        Assert.True(world.Consoles.All[0].Used);
        var m = world.Consoles.All[0].Console.Marker;
        Assert.True(Vector2.Distance(runner.Fighter.Ground, new Vector2(m.X, m.Z)) < 0.01f);
        Assert.Empty(world.Brains.Unsticks);
    }

    [Fact]
    public void Ai2_doalarm_0_takes_the_nearest_ready_alarm_console_and_an_unready_console_is_no_alarm()
    {
        var (world, _) = World("ai2_spawn runner\nai2_doalarm runner 0", consoles: new[]
        {
            Facing(7000, 4, 0, 40, ConsoleFlags.InitialActive | ConsoleFlags.IsAlarm, true),
            Facing(7001, 5, 0, 20, ConsoleFlags.IsAlarm, true),   // nearer, inactive
            Facing(7002, 6, 0, 10, ConsoleFlags.InitialActive),   // nearest, not an alarm console
        }, placements: new[] { Runner() });
        var brain = (ScriptedBrain)world.Characters.Find(OniNextgen.Scripting.BslValue.Of("runner"))!.Brain;
        Assert.Equal(4, brain.Alarm!.Id);
        world.Scripts.Execute("ai2_doalarm runner 5");
        Assert.Equal(4, brain.Alarm!.Id);   // console 5 is inactive: nothing changes
        world.Scripts.Execute("ai2_passive runner 1");
        world.Scripts.Execute("ai2_doalarm runner 6");
        Assert.Equal(4, brain.Alarm!.Id);   // passive characters refuse
        Assert.Contains(world.Log.Diagnostics, d => d.Message.Contains("cannot use ai2_doalarm"));
        world.Scripts.Execute("ai2_passive runner 0");
        world.Scripts.Execute("ai2_dopath runner nothing");
        Assert.Equal(1, world.Log.MissingObjects["path nothing"]);
        Assert.Equal(0, world.Log.Errors);
    }
}
