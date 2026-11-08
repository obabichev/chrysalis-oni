using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Scripting;
using OniNextgen.Simulation;
using static OniNextgen.Formats.Tests.Simulation.TriggerVolumeTests;
using F = OniNextgen.Formats.Templates.TriggerVolumeFlags;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>The level completion harness (demo roadmap D2): the script map and the objective driver (<c>drive</c>).</summary>
public class ObjectiveDriverTests
{
    private static ScriptGraph Graph(string text)
    {
        var parsed = BslParser.Parse(text, "test/g.bsl");
        Assert.True(parsed.File is not null, string.Join("; ", parsed.Diagnostics));
        return ScriptGraph.Of(new[] { parsed.File! });
    }

    [Fact]
    public void The_map_follows_calls_and_names_to_win_and_finds_the_save_points()
    {
        var graph = Graph(
            "func void main(void)\n{\ntrigvolume_setscript exit you_win entry\nfork waiter\n}\n" +
            "func void waiter(void)\n{\nsleep 10\nsave_game 2 autosave\n}\n" +
            "func void you_win(string who)\n{\nsave_game 5\noutro\n}\n" +
            "func void outro(void)\n{\nwin\n}\n" +
            "func void pit(string who)\n{\nchr_set_health(who, 0)\n}\n" +
            "func void spawner(string who)\n{\nai2_spawn boss\ntrigvolume_enable exit 1\ntrigvolume_enable other 0\n}");
        Assert.Equal(new[] { "outro", "you_win" }, graph.Reaching("win", named: false));
        Assert.Equal(new[] { "main", "outro", "you_win" }, graph.Reaching("win", named: true));   // main hands you_win to a volume
        Assert.Equal(new[] { "pit" }, graph.Reaching(ScriptGraph.KillsCaller, named: false));
        Assert.Equal(5, graph.LastSavePoint);
        Assert.Equal(new[] { (2, "waiter"), (5, "you_win") }, graph.SaveCalls.Select(s => (s.Point, s.Function)));
        Assert.Equal(new[] { "main", "waiter" }, graph.Callers("waiter"));
        Assert.Equal(new[] { "spawner" }, graph.Using("ai2_spawn", "boss"));
        Assert.Equal(new[] { "spawner" }, graph.Using("trigvolume_enable", "exit"));
        Assert.Empty(graph.Using("trigvolume_enable", "other"));   // only enabling counts
        Assert.Contains("win", graph.CommandsReached("you_win"));
    }

    /// <summary>
    /// Volume <c>hall</c> (x 0…20, z 30…50) activates console 7 (at z −60, inactive at first); the console's use wins
    /// after 30 ticks. Volume <c>pit</c> (x 100…120) kills whoever enters; volume <c>exit</c> (x −100…−80) is disabled and
    /// would win, but nothing enables it.
    /// </summary>
    internal static LevelWorld World(string extra = "", params CharacterPlacement[] others) => World(extra, null, others);

    /// <summary>As <see cref="World(string, CharacterPlacement[])"/>, on <paramref name="collision"/> (null: the flat floor).</summary>
    internal static LevelWorld World(string extra, BoxCollisionWorld? collision, params CharacterPlacement[] others)
    {
        var hall = Volume(1, "hall", entry: "hall_in", inside: "", exit: "");
        var pit = Volume(2, "pit", corner: new Vector3(100, 0, 30), entry: "fall", inside: "", exit: "");
        var exitVolume = Volume(3, "exit", F.Disabled, corner: new Vector3(-100, 0, 30), entry: "you_win", inside: "", exit: "");
        var console = ConsoleTests.Facing(9100, 7, 0, -60, ConsoleFlags.None, false, ConsoleTests.Script("console_used"));
        var objects = LevelWorlds.Objects(volumes: new[] { hall, pit, exitVolume }, consoles: new[] { console });
        var setups = new Dictionary<string, FighterSetup> { [LevelWorlds.PlayerClass] = ConsoleTests.Konoko, ["thug"] = CombatDriver.Konoko with { Name = "thug" } };
        var data = LevelWorlds.Data(new[]
        {
            "func void main(void)\n{\ndprint(\"main\")\n}\n" +
            "func void hall_in(string who)\n{\nconsole_activate 7\n}\n" +
            "func void fall(string who)\n{\nchr_set_health(who, 0)\n}\n" +
            "func void you_win(string who)\n{\nwin\n}\n" +
            "func void console_used(string who)\n{\nsleep 30\nwin\n}\n" + extra,
        }, placements: new[] { LevelWorlds.Player() }.Concat(others).ToArray(), objects: objects, sounds: ConsoleTests.Sounds(),
            gameSounds: ConsoleTests.GameSounds(), text: TextStateTests.Text(), setups: setups);
        var world = LevelWorlds.World(data, collision: collision);
        world.Start();
        return world;
    }

    /// <summary>Runs the drive as Play does (its input, then a step) until it is done or has won, at most <paramref name="limit"/> ticks.</summary>
    internal static Playthrough Drive(LevelWorld world, int limit = 20000, string step = "drive within 15000")
    {
        var run = Playthrough.Parse(step);
        for (int i = 0; i < limit && !run.Finished && world.Outcome == LevelOutcome.Playing; i++)
        {
            var input = run.Next(world, 0);
            world.PlayerBrain.Input = input ?? new PlayerInput(0, 0, 0);
            world.Step();
        }
        run.Next(world, 0);   // she sees the outcome
        return run;
    }

    [Fact]
    public void The_driver_enters_the_volume_uses_the_console_it_activates_and_ends_the_level()
    {
        var world = World();
        var run = Drive(world);
        var driver = run.Driver!;
        Assert.Equal(LevelOutcome.Won, world.Outcome);
        Assert.True(driver.EndReached);
        Assert.Equal((1, 1, 0), (driver.Volumes, driver.ConsolesUsed, driver.Kills));
        Assert.False(driver.Done);   // it waits for the next level (the host loads it)
        run.GameEnded();
        Assert.True(driver.Done);
        Assert.Equal("menu", driver.NextLoaded);
        Assert.StartsWith("levels level 1 ? start=0: end=yes ", driver.Line);
        Assert.Contains(" next=menu errors=0 known=0 ", driver.Line);
        Assert.EndsWith(" stall=-", driver.Line);
        // The pit kills whoever enters it: she never went there.
        Assert.True(world.Player!.Alive);
    }

    [Fact]
    public void A_killed_character_whose_death_wins_ends_the_level()
    {
        var thug = new CharacterPlacement(2, "thug", "boss", "", new Vector3(0, 0, -200), 180, CharacterFlags.None, CharacterTeam.Syndicate)
        {
            Scripts = new CharacterScripts("", "boss_down", "", "", "", "", "", ""),
        };
        var world = World("func void boss_down(string who)\n{\nwin\n}", thug);
        var driver = Drive(world).Driver!;
        Assert.True(driver.EndReached);
        Assert.Equal(1, driver.Kills);
        Assert.False(world.Characters.Find(BslValue.Of("boss"), includeDead: true)!.Fighter.Alive);
    }

    internal static CharacterPlacement Boss() => new(2, "thug", "boss", "", new Vector3(0, 0, -200), 180, CharacterFlags.None, CharacterTeam.Syndicate)
    {
        Scripts = new CharacterScripts("", "boss_down", "", "", "", "", "", ""),
    };

    /// <summary>Runs a sweep as Play does, until it is done, at most <paramref name="limit"/> ticks.</summary>
    private static Playthrough Sweep(LevelWorld world, string step = "fights 20000", int limit = 20000)
    {
        var run = Playthrough.Parse(step);
        for (int i = 0; i < limit && !run.Finished; i++)
        {
            var input = run.Next(world, 0);
            if (run.Finished) break;
            world.PlayerBrain.Input = input ?? new PlayerInput(0, 0, 0);
            world.Step();
        }
        return run;
    }

    [Fact]
    public void A_sweep_stands_before_it_kills_and_reports_the_stop()
    {
        var world = World("func void boss_down(string who)\n{\nwin\n}", Boss());
        var run = Sweep(world);
        var driver = run.Driver!;
        Assert.True(driver.EndReached);
        Assert.True(driver.Done);   // a sweep ends with the level: no next level
        Assert.Equal(1, driver.Kills);
        var lines = driver.Sweep!.Lines(world, driver);
        var stop = Assert.Single(lines, l => l.StartsWith("fights stop ", StringComparison.Ordinal));
        Assert.Contains(" focus=boss ", stop);
        Assert.Contains($" ticks={FightSweep.StopTicks} ", stop);
        Assert.Contains(lines, l => l.StartsWith("fights run ? 1 save=0: end=yes ", StringComparison.Ordinal));
        Assert.True(driver.Ticks >= FightSweep.StopTicks);
    }

    [Fact]
    public void The_same_sweep_gives_the_same_hash()
    {
        var one = Sweep(World("func void boss_down(string who)\n{\nwin\n}", Boss())).Driver!;
        var two = Sweep(World("func void boss_down(string who)\n{\nwin\n}", Boss())).Driver!;
        Assert.Equal(one.Hash, two.Hash);
        Assert.Equal(one.Ticks, two.Ticks);
    }

    [Fact]
    public void A_sweep_leaves_what_ends_the_level_for_last()
    {
        // Only the volume that wins is open: the plain drive goes at once, the sweep waits for anything else to turn up first.
        LevelWorld Open()
        {
            var world = World();
            world.System<TriggerVolumes>().Find("hall")!.Flags |= F.Disabled;
            world.Scripts.Execute("trigvolume_enable exit 1");
            return world;
        }
        Assert.True(Drive(Open()).Driver!.Ticks < ObjectiveDriver.RevisitAfter);
        var swept = Sweep(Open()).Driver!;
        Assert.True(swept.EndReached);
        Assert.True(swept.Ticks >= ObjectiveDriver.RevisitAfter, $"{swept.Ticks} ticks");
    }

    [Fact]
    public void A_stand_ends_when_she_dies_and_says_how_long_it_took()
    {
        var world = World("func void boss_down(string who)\n{\n}\nfunc void bite(void)\n{\nsleep 90\nchr_set_health konoko 0\n}", Boss());
        var run = Playthrough.Parse("fights 20000 0");
        bool forked = false;
        for (int i = 0; i < 2000 && !run.Finished; i++)
        {
            var input = run.Next(world, 0);
            if (run.Finished) break;
            if (!forked && run.Driver?.Sweep?.Standing == true)
            {
                world.Scripts.Execute("fork bite");
                forked = true;
            }
            world.PlayerBrain.Input = input ?? new PlayerInput(0, 0, 0);
            world.Step();
        }
        Assert.True(forked);
        var stand = Assert.Single(run.Driver!.Sweep!.Lines(world, run.Driver), l => l.StartsWith("fights stand ", StringComparison.Ordinal));
        Assert.Contains(" died=yes ", stand);
        Assert.Contains(" seconds=1.", stand);
    }

    [Fact]
    public void A_stall_names_what_the_end_chain_waits_for()
    {
        // Console 7 is never activated (no hall): the only way to win is the disabled exit, which nothing enables.
        var world = World("func void watcher(void)\n{\nchr_wait_health konoko 0\n}");
        world.System<TriggerVolumes>().Find("hall")!.Flags |= F.Disabled;
        world.Scripts.Execute("fork watcher");
        var driver = Drive(world).Driver!;
        Assert.True(driver.Done);
        Assert.False(driver.EndReached);
        Assert.Equal("no", driver.NextLoaded ?? "no");
        Assert.Contains("waiting: watcher waits in chr_wait_health konoko", driver.Stall);
        Assert.Contains("end chain: volume exit (you_win) disabled; nothing enabled it", driver.Stall);
        Assert.Contains(driver.Details, d => d.StartsWith("avoided volume pit (its fall leads to lose)", StringComparison.Ordinal)
                                             || d.StartsWith("avoided volume pit", StringComparison.Ordinal));
        Assert.True(world.Player!.Alive);
    }

    [Fact]
    public void The_drive_is_deterministic()
    {
        var a = World();
        var b = World();
        Drive(a);
        Drive(b);
        Assert.Equal(a.Tick, b.Tick);
        Assert.Equal(a.StateHash(), b.StateHash());
    }
}
