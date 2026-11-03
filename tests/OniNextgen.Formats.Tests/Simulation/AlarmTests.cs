using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Scripting;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>
/// R-Alarm's 5b-1 part (ai.md §4.4; ruling "Alarms"): a tripped alarm group gives its AIs a strong alarm contact on the
/// cause and runs their alarm scripts once; sources are <c>ai2_tripalarm</c> and a console's ActivateAlarm event. The
/// alarm runs on navigation (5b-2): the console chosen by path, a path error giving the run up.
/// Konoko stands at the origin; the guards are Syndicate AIs at (x, 0, 50) facing +X with the given alarm groups.
/// </summary>
public class AlarmTests
{
    private static CharacterPlacement Guard(uint id, string name, uint groups, float x = 0, CharacterTeam team = CharacterTeam.Syndicate) =>
        SpawnTests.Placement(id, name, x: x, team: team) with
        {
            AlarmGroups = groups, Scripts = CharacterScripts.None with { Alarm = "alarmed" },
        };

    /// <summary>A started level with Konoko and <paramref name="guards"/>; the alarm script logs <c>name tick</c>.</summary>
    private static (LevelWorld World, List<string> Log) Level(params CharacterPlacement[] guards)
    {
        var spawns = string.Concat(guards.Select(p => $"ai2_spawn {p.Name}\n"));
        var world = LevelWorlds.World(LevelWorlds.Data(new[]
        {
            $"func void main(void)\n{{\n{spawns}}}\nfunc void alarmed(string ai_name)\n{{\ndprint(ai_name)\n}}",
        }, placements: new[] { LevelWorlds.Player() }.Concat(guards).ToList()));
        var log = new List<string>();
        world.DebugPrinted += line => log.Add($"{line} {world.Tick}");
        world.Start();
        world.Scripts.Execute("chr_invincible 0 1");
        return (world, log);
    }

    private static ScriptedBrain Brain(LevelWorld world, string name) => (ScriptedBrain)world.Characters.Find(BslValue.Of(name))!.Brain;

    [Fact]
    public void Tripping_group_4_alerts_only_mask_16_ais_with_a_strong_contact_on_the_player()
    {
        var (world, _) = Level(Guard(2, "a", 16), Guard(3, "b", 16 | 2, x: 20), Guard(4, "c", 2, x: 40));
        world.Scripts.Execute("ai2_tripalarm 4");
        foreach (var name in new[] { "a", "b" })
        {
            var ai = Brain(world, name).Ai;
            var contact = ai.Knowledge.Top!;
            Assert.Equal((world.Player, ContactKind.Alarm, ContactStrength.Strong), (contact.Character, contact.Kind, contact.Strength));
            Assert.Equal(CharacterAlert.High, ai.Alert.Level);
            Assert.NotEqual(AiState.Job, ai.State);
        }
        var c = Brain(world, "c").Ai;
        Assert.Equal((AiState.Job, (AiContact?)null, CharacterAlert.Low), (c.State, c.Knowledge.Top, c.Alert.Level));
        world.Scripts.Execute("ai2_tripalarm 1 0");   // [L]: script id 0 is the player, the cause by default anyway
        Assert.Equal(world.Player, c.Knowledge.Top!.Character);
        world.Scripts.Execute("ai2_tripalarm 40");   // no such group: nothing
        Assert.Equal(0, world.Log.Errors);
    }

    [Fact]
    public void Tripalarm_with_a_character_names_the_cause()
    {
        // A TCTF intruder (hostile to the Syndicate guard) 300 units away is the named cause.
        var (world, _) = Level(Guard(2, "a", 16), Guard(3, "intruder", 0, x: 300, team: CharacterTeam.TCTF));
        var intruder = world.Characters.Find(BslValue.Of("intruder"))!.Fighter;
        world.Scripts.Execute("ai2_tripalarm 4 intruder");
        var contact = Brain(world, "a").Ai.Knowledge.Top!;
        Assert.Equal((intruder, ContactKind.Alarm, intruder.Position), (contact.Character, contact.Kind, contact.LastKnown));
        world.Scripts.Execute("ai2_tripalarm konoko 1");   // [D] level 2's mismatch: not executed (bsl.md)
        Assert.Equal(1, world.Log.Errors);
    }

    [Fact]
    public void A_console_activate_alarm_event_alerts_its_group_with_the_user_as_cause()
    {
        var events = new[] { new ObjectEvent(ObjectEventType.ActivateAlarm, null, 4) };
        var (world, _) = Level(Guard(2, "a", 16), Guard(3, "b", 16, x: 20), Guard(4, "intruder", 0, x: 300, team: CharacterTeam.TCTF));
        world.RunEvents(events, world.Player, "console 6");
        Assert.Equal(world.Player, Brain(world, "a").Ai.Knowledge.Top!.Character);

        // An AI uses the console (its alarm run): the cause is the enemy it knows of, not itself.
        var (world2, _) = Level(Guard(2, "a", 16), Guard(3, "b", 16, x: 20), Guard(4, "intruder", 0, x: 300, team: CharacterTeam.TCTF));
        var a = world2.Characters.Find(BslValue.Of("a"))!.Fighter;
        var intruder = world2.Characters.Find(BslValue.Of("intruder"))!.Fighter;
        Brain(world2, "a").Ai.Hurt(intruder, melee: false);
        world2.RunEvents(events, a, "console 9");
        Assert.Equal(intruder, Brain(world2, "b").Ai.Knowledge.Top!.Character);
        Assert.Equal(ContactKind.Alarm, Brain(world2, "b").Ai.Knowledge.Top!.Kind);
    }

    [Fact]
    public void The_alarm_script_runs_once_per_character()
    {
        // ai.md §1.1: queued when the alarm contact comes, run in the Scripts phase with the AI's name; once per life.
        var (world, log) = Level(Guard(2, "a", 16), Guard(3, "b", 16, x: 20));
        world.Step();
        world.Scripts.Execute("ai2_tripalarm 4");
        Assert.Empty(log);
        int tick = world.Tick;
        world.Step();
        Assert.Equal(new[] { $"a {tick}", $"b {tick}" }, log);
        world.Scripts.Execute("ai2_tripalarm 4");
        world.Step();
        Assert.Equal(2, log.Count);
    }

    [Fact]
    public void Passive_ais_ignore_alarms()
    {
        var (world, log) = Level(Guard(2, "a", 16), Guard(3, "b", 16, x: 20));
        world.Scripts.Execute("ai2_passive a 1");
        world.Scripts.Execute("ai2_tripalarm 4");
        Assert.Null(Brain(world, "a").Ai.Knowledge.Top);
        Assert.NotNull(Brain(world, "b").Ai.Knowledge.Top);

        var (world2, log2) = Level(Guard(2, "a", 16));
        world2.Scripts.Execute("ai2_allpassive 1");
        world2.Scripts.Execute("ai2_tripalarm 4");
        world2.Step();
        Assert.Null(Brain(world2, "a").Ai.Knowledge.Top);
        Assert.Empty(log2);
        world.Step();   // b's alarm script ran, a's did not
        Assert.Equal(new[] { $"b {world.Tick - 1}" }, log);
    }

    [Fact]
    public void An_alerted_ai_pursues_the_alarm_cause_by_the_usual_rules()
    {
        // The built-in combat profile pursues within 200 units: the near guard runs to Konoko 50 units away at once; the
        // far one, 600 units away, glances 300 ticks towards her and returns to its job at high alert.
        var (world, _) = Level(Guard(2, "near", 16), Guard(3, "far", 16, x: 600));
        world.Scripts.Execute("ai2_tripalarm 4");
        var near = Brain(world, "near");
        var far = Brain(world, "far");
        Assert.Equal((AiState.Pursuit, CharacterPursuit.GoTo), (near.State, near.Ai.Mode));
        Assert.Equal((AiState.Glance, AiBrain.GlanceTicks(ContactKind.Alarm)), (far.State, far.Ai.Delay));
        world.Step();
        Assert.Equal("pursuit GoTo", near.Activity);
        for (int i = 0; i < 300; i++) world.Step();
        Assert.Equal((AiState.Job, CharacterAlert.High), (far.State, far.Ai.Alert.Level));
        Assert.True(Vector3.Distance(near.Character.Fighter.Position, world.Player!.Position) < 40);
    }

    // R-Alarm on navigation (5b-2, ruling "Alarm runs" [L]): the console without an id is the nearest ready alarm console
    // by path distance within the CMBT's alarm search distance (300 for the built-in profile); a path error gives the
    // run up.

    /// <summary>
    /// Two rooms, 4-unit cells: room 0 (x 0..44), room 1 (x 52..96), a wall at x 48 (z −2..30, ringed by near-wall cells)
    /// and a ghost doorway below it at z 30..42 (<paramref name="gap"/>: else the seam is all wall, room 1 unreachable).
    /// </summary>
    internal static LevelNavigation Rooms(bool gap = true)
    {
        var rows = Enumerable.Repeat("...........,=,...........", 8).ToList();
        rows.AddRange(Enumerable.Repeat(gap ? "............|............" : "...........,=,...........", 3));
        return NavWorlds.FromMap(4, rows.ToArray());
    }

    /// <summary>
    /// The runner (team TCTF, the built-in combat profile) at <paramref name="at"/> in a world over <paramref name="nav"/>
    /// with <paramref name="consoles"/>; Konoko far away, outside every room.
    /// </summary>
    internal static (LevelWorld World, ScriptedBrain Runner) Runner(LevelNavigation nav, Vector3 at, IReadOnlyList<LevelConsole> consoles,
        IReadOnlyList<LevelDoor>? doors = null, CharacterTeam team = CharacterTeam.TCTF)
    {
        var runner = SpawnTests.Placement(2, "runner", team: team) with { Position = at, Scripts = CharacterScripts.None };
        var world = NavWorlds.World(nav, new Vector3(-400, 0, -400), new[] { runner }, doors, consoles: consoles, doorHalfWidth: 8);
        return (world, Brain(world, "runner"));
    }

    /// <summary>Alarm console 4 behind the wall (in room 1, near by line) and 5 in the runner's room (farther by line).</summary>
    internal static LevelConsole[] TwoConsoles() => new[]
    {
        ConsoleTests.Facing(7000, 4, 60, 12, ConsoleFlags.InitialActive | ConsoleFlags.IsAlarm, true),
        ConsoleTests.Facing(7001, 5, 8, 12, ConsoleFlags.InitialActive | ConsoleFlags.IsAlarm, true),
    };

    [Fact]
    public void Doalarm_without_an_id_runs_to_the_nearest_ready_console_by_path_not_by_line()
    {
        var at = new Vector3(36, 0, 8);
        var consoles = TwoConsoles();
        Assert.True(Vector3.Distance(at, consoles[0].Marker) < Vector3.Distance(at, consoles[1].Marker));   // 4 is nearer by line
        var (world, runner) = Runner(Rooms(), at, consoles);
        Assert.True(world.Scripts.Execute("ai2_doalarm runner").Ok);
        Assert.Equal((5, true), (runner.Alarm!.Id, runner.Ai.AlarmRunning));
        world.Step();
        Assert.Equal((AiState.Alarm, "path alarm 5 #1"), (runner.State, runner.Activity));
        Assert.Same(runner.Alarm, world.Brains.NearestAlarm(runner.Character.Fighter));
    }

    [Fact]
    public void An_unreachable_console_is_skipped()
    {
        // Room 1 without a way in: console 4 there is skipped though nearer by line; alone, no console is found.
        var at = new Vector3(36, 0, 8);
        var (world, runner) = Runner(Rooms(gap: false), at, TwoConsoles());
        world.Scripts.Execute("ai2_doalarm runner");
        Assert.Equal(5, runner.Alarm!.Id);
        var (alone, lone) = Runner(Rooms(gap: false), at, TwoConsoles()[..1]);
        alone.Scripts.Execute("ai2_doalarm runner");
        Assert.Null(lone.Alarm);
        Assert.Null(alone.Brains.NearestAlarm(lone.Character.Fighter));

        // Beyond the profile's alarm search distance (300) by path: not found either [L].
        var hall = NavWorlds.FromMap(4, Enumerable.Repeat(new string('.', 100), 4).ToArray());
        var far = new[] { ConsoleTests.Facing(7000, 4, 380, 12, ConsoleFlags.InitialActive | ConsoleFlags.IsAlarm, true) };
        var (distant, walker) = Runner(hall, new Vector3(8, 0, 6), far);
        Assert.Equal(300f, walker.Ai.Profile.Combat.Alarm.SearchDistance);
        Assert.Null(distant.Brains.NearestAlarm(walker.Character.Fighter));
        var (near, close) = Runner(hall, new Vector3(100, 0, 6), far);
        Assert.Equal(4, near.Brains.NearestAlarm(close.Character.Fighter)!.Id);
    }

    [Fact]
    public void A_path_error_gives_the_alarm_run_up()
    {
        // Console 6 behind door 1 (open way when ordered); the door locks as the run starts: no other way, so the plan
        // fails, the run is given up (logged), the console is not used and the runner is back on its job (idle here).
        var nav = NavWorlds.FromMap(4,
            "............D............",
            "............D............",
            "............D............",
            "............D............");
        var console = ConsoleTests.Facing(7000, 6, 88, 10, ConsoleFlags.InitialActive | ConsoleFlags.IsAlarm, true);
        var (world, runner) = Runner(nav, new Vector3(8, 0, 6), new[] { console },
            new[] { NavWorlds.Door(1, new Vector3(48, 0, 6), yaw: 90, radius: 5) });
        Assert.True(world.Scripts.Execute("ai2_doalarm runner 6").Ok);
        world.Step();
        Assert.Equal(AiState.Alarm, runner.State);
        world.Scripts.Execute("door_lock 1");
        for (int i = 0; i < 4 * ScriptedBrain.RouteRetryTicks + 30 && runner.Alarm is not null; i++) world.Step();   // four failed plans, a while apart
        Assert.Equal(new[] { "nopath runner alarm 6 #1" }, world.Brains.PathErrors);
        Assert.Equal((null, false), (runner.Alarm, runner.Ai.AlarmRunning));
        world.Step();
        Assert.Equal(AiState.Job, runner.State);   // its next think
        Assert.True(world.Consoles.WithId(6).Single().Ready);
        Assert.True(runner.Character.Fighter.Position.X < 48);
        Assert.Empty(world.Brains.Unsticks);
    }

    [Fact]
    public void Find_alarm_uses_the_same_choice()
    {
        var (world, runner) = Runner(Rooms(), new Vector3(36, 0, 8), TwoConsoles());
        Assert.True(runner.Ai.StartAlarm!());
        Assert.Equal((5, true), (runner.Alarm!.Id, runner.Ai.AlarmRunning));
        world.Step();
        Assert.Equal("path alarm 5 #1", runner.Activity);
    }
}
