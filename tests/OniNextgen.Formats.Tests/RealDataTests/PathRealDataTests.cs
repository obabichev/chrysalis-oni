using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Scripting;
using OniNextgen.Simulation;
using Xunit.Abstractions;

namespace OniNextgen.Formats.Tests.RealDataTests;

/// <summary>Every path levels 1 and 2 give a character runs on a box world (R-Path, R-Move; scripted-characters.md §5, §17).</summary>
public class PathRealDataTests(ITestOutputHelper output)
{
    /// <summary>The level without its scripts, on a flat floor that tests move to each character's height.</summary>
    private static IEnumerable<(string Set, LevelWorld World, BoxCollisionWorld Floor)> Worlds(int number)
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            using var level = LevelDataLoader.Load(data, number, Armory.Load(data));
            var floor = BoxCollisionWorld.Flat(level.Player!.Placement.Position.Y);
            var world = new LevelWorld(level, floor, floor, new LevelWorldOptions { Scripts = false });
            world.Start();
            yield return (set, world, floor);
        }
    }

    /// <summary>The distinct (character, path) pairs of the scripts' <c>ai2_dopath</c> calls.</summary>
    private static List<(string Character, string Path)> DoPaths(LevelWorld world) =>
        world.Data.Scripts!.Files.SelectMany(f => f.Functions).SelectMany(f => TriggerVolumeRealDataTests.Calls(f.Body))
            .Where(c => c.Name == "ai2_dopath" && c.Args.Count >= 2).Select(c => (Text(c.Args[0]), Text(c.Args[1]))).Distinct().ToList();

    private static string Text(Expr e) => e switch { Literal l => l.Value.Text, NameRef n => n.Name, _ => "" };

    /// <summary>
    /// <paramref name="name"/> is created (again) on a floor at its height, ignores the player, runs <paramref name="path"/>
    /// (null: its job) for <paramref name="ticks"/> ticks and is deleted. Returns the states it went through
    /// (<see cref="State"/>) and its last activity.
    /// </summary>
    private static (HashSet<(string?, int, bool)> States, string Activity) Run(LevelWorld world, BoxCollisionWorld floor, string name,
        PatrolPath? path, int ticks = 2400)
    {
        var placement = world.Data.Placements.First(p => p.Name == name);
        floor.Boxes.Clear();
        floor.Add(new System.Numerics.Vector3(-10000, placement.Position.Y - 10, -10000), new System.Numerics.Vector3(10000, placement.Position.Y, 10000));
        var c = world.Characters.Spawn(name, force: true)!;
        var brain = Assert.IsType<ScriptedBrain>(c.Brain);
        brain.IgnorePlayer = true;
        if (path is not null) brain.DoPath(path);
        var states = new HashSet<(string?, int, bool)> { State(brain) };
        for (int i = 0; i < ticks; i++)
        {
            world.Step();
            states.Add(State(brain));
        }
        string activity = brain.Activity;
        world.Characters.Delete(c);
        return (states, activity);
    }

    /// <summary>The path, the point and whether a face or guard point has been reached (a guard for ever never moves on).</summary>
    private static (string?, int, bool) State(ScriptedBrain brain) => (brain.Current?.Path.Name, brain.Current?.Index ?? -1, brain.Current?.Arrived == true);

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Level_1s_23_dopath_pairs_and_40_job_paths_start_and_advance() => PairsAndJobs(1, 23, 40);

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Level_2s_5_dopath_pairs_and_31_job_paths_start_and_advance() => PairsAndJobs(2, 5, 31);

    private void PairsAndJobs(int number, int pairs, int jobs)
    {
        foreach (var (set, world, floor) in Worlds(number))
        {
            var doPaths = DoPaths(world);
            var jobPaths = world.Data.Placements.Where(p => p.Job == CharacterJob.Patrol).ToList();
            Assert.Equal((pairs, jobs), (doPaths.Count, jobPaths.Count));
            Assert.All(doPaths, p => Assert.True(world.Data.Characters.PathsByName.ContainsKey(p.Path), p.Path));
            Assert.All(jobPaths, p => Assert.True(world.Data.Characters.PathsById.ContainsKey(p.PatrolId), p.Name));

            foreach (var (name, pathName) in doPaths)
            {
                var (states, activity) = Run(world, floor, name, world.Data.Characters.PathsByName[pathName]);
                Assert.True(states.Count >= 2, $"{name} {pathName}: {activity} {string.Join(" ", world.Data.Characters.PathsByName[pathName].Points)}");
                output.WriteLine($"{set} L{number} dopath {name} {pathName}: {states.Count} states, {activity}");
            }
            foreach (var placement in jobPaths.DistinctBy(p => p.Name))
            {
                var (states, activity) = Run(world, floor, placement.Name, null);
                Assert.True(states.Count >= 2, $"{placement.Name} job: {activity} {string.Join(" ", world.Data.Characters.PathsById[placement.PatrolId].Points)}");
                output.WriteLine($"{set} L{number} job {placement.Name} {world.Data.Characters.PathsById[placement.PatrolId].Name}: {states.Count} states, {activity}");
            }
            output.WriteLine($"{set} L{number}: unsticks {world.Brains.Unsticks.Count}: {string.Join("; ", world.Brains.Unsticks)}");
            output.WriteLine($"{set} L{number}: missing {string.Join(", ", world.Log.MissingObjects.Keys)}");
            Assert.Equal(0, world.Log.Errors);
        }
    }

    /// <summary>
    /// <paramref name="name"/> with Konoko standing 30 units in front of where it ends up, on a flat floor, and no order
    /// to ignore her (the training's first dummy before <c>train_hit_flash</c> reaches its <c>ai2_makeignoreplayer</c>).
    /// </summary>
    private static (ScriptedBrain Brain, Fighter Konoko) FacingKonoko(LevelWorld world, BoxCollisionWorld floor, string name, int flagId)
    {
        var placement = world.Data.Placements.First(p => p.Name == name);
        floor.Boxes.Clear();
        floor.Add(new System.Numerics.Vector3(-10000, placement.Position.Y - 10, -10000), new System.Numerics.Vector3(10000, placement.Position.Y, 10000));
        var flag = world.Data.Objects.Flags[flagId];
        var konoko = world.Characters.Find(BslValue.Of("char_0"))!.Fighter;
        konoko.Invincible = true;
        konoko.Controller.Teleport(new System.Numerics.Vector3(flag.Position.X + 30 * MathF.Sin(flag.Facing), placement.Position.Y, flag.Position.Z + 30 * MathF.Cos(flag.Facing)));
        return (Assert.IsType<ScriptedBrain>(world.Characters.Spawn(name)!.Brain), konoko);
    }

    /// <summary>
    /// Playtest 5: "the first dummy tried to attack me, then stopped". Its job ends locked in, long before the script's
    /// order to ignore her: it stays out of a fight all the same (scripted-characters.md §6.1 "Lock-in after the path").
    /// </summary>
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void The_first_training_dummy_never_turns_on_konoko_after_its_job_path()
    {
        foreach (var (set, world, floor) in Worlds(1))
        {
            var (brain, _) = FacingKonoko(world, floor, "dum_hit_flash", 7023);
            Assert.False(brain.IgnorePlayer);
            Assert.Equal("patrol_dum_hit_flash", brain.Job!.Name);
            int finished = -1;
            for (int i = 0; i < 1200; i++)
            {
                world.Step();
                if (finished < 0 && brain.Current is null) finished = i;
                Assert.Equal((AiState.Job, false), (brain.State, brain.Fighting));
            }
            Assert.True(finished >= 0, "its path never ended");
            output.WriteLine($"{set}: path ended after {finished} ticks, stood locked in for the rest of 1200");
        }
    }

    /// <summary>The block lesson's order (ignore 0, <c>patrol_56b</c>) makes the third dummy fight: its lock ends with its path.</summary>
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void The_blocking_dummy_attacks_konoko_once_the_lesson_frees_it()
    {
        foreach (var (set, world, floor) in Worlds(1))
        {
            var (brain, _) = FacingKonoko(world, floor, "dum_train_block", 7041);
            brain.IgnorePlayer = true;
            for (int i = 0; i < 300; i++) world.Step();
            Assert.Equal((AiState.Job, false, true), (brain.State, brain.Fighting, brain.LockedIn));
            brain.IgnorePlayer = false;
            brain.DoPath(world.Data.Characters.PathsByName["patrol_56b"]);
            brain.SetJobState();
            int tick = 0;
            for (; tick < 600 && !brain.Fighting; tick++) world.Step();
            Assert.True(brain.Fighting, $"{set}: {brain.State} '{brain.Activity}'");
            output.WriteLine($"{set}: fights after {tick} ticks");
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Patrol_train_throw2_guards_300_ticks_then_loops_back_to_the_guard()
    {
        foreach (var (set, world, floor) in Worlds(1))
        {
            var placement = world.Data.Placements.First(p => p.Name == "dum_train_throw");
            floor.Boxes.Clear();
            floor.Add(new System.Numerics.Vector3(-10000, placement.Position.Y - 10, -10000), new System.Numerics.Vector3(10000, placement.Position.Y, 10000));
            var brain = Assert.IsType<ScriptedBrain>(world.Characters.Spawn("dum_train_throw")!.Brain);
            Assert.Equal("patrol_train_throw2", brain.Job!.Name);
            Assert.Equal(new[] { PathPointType.Guard, PathPointType.MoveNearFlag, PathPointType.Loop }, brain.Job.Points.Select(p => p.Type));
            brain.IgnorePlayer = true;
            var guardStarts = new List<int>();
            for (int i = 0; i < 1000; i++)
            {
                world.Step();
                if (brain.Current!.WaitLeft == 299) guardStarts.Add(world.Tick);
            }
            Assert.False(brain.Current!.Finished);
            Assert.True(guardStarts.Count >= 3, string.Join(",", guardStarts));
            // Guard 300 frames, then MoveNear (within 20: instant) and Loop fall through to the guard again in the same tick.
            Assert.All(guardStarts.Zip(guardStarts.Skip(1)), p => Assert.Equal(300, p.Second - p.First));
            output.WriteLine($"{set}: guard rounds start at {string.Join(", ", guardStarts)}");
        }
    }
}
