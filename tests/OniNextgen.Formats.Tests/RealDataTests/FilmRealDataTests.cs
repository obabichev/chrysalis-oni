using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Scripting;
using OniNextgen.Simulation;
using Xunit.Abstractions;

namespace OniNextgen.Formats.Tests.RealDataTests;

/// <summary>The films of levels 1 and 2 play through the controller on a box world (R-FILM-INPUT, R-FILM-PLAY; cutscenes.md §8).</summary>
public class FilmRealDataTests(ITestOutputHelper output)
{
    private const FilmButtons Moves = FilmButtons.Forward | FilmButtons.Backward | FilmButtons.StepLeft | FilmButtons.StepRight;

    private static string Text(Expr e) => e switch { Literal l => l.Value.Text, NameRef n => n.Name, _ => "" };

    /// <summary>The scripts' playback calls (any spelling) as their argument texts.</summary>
    private static List<(string Command, List<string> Args)> Playbacks(LevelData level) =>
        level.Scripts!.Files.SelectMany(f => f.Functions).SelectMany(f => TriggerVolumeRealDataTests.Calls(f.Body))
            .Where(c => c.Name is "playback" or "playback_block" or "chr_playback" or "chr_playback_block" && c.Args.Count >= 2)
            .Select(c => (c.Name, c.Args.Select(Text).ToList())).ToList();

    /// <summary>The level without scripts on a flat floor (moved per film), started.</summary>
    private static (LevelWorld World, BoxCollisionWorld Floor) World(LevelData level)
    {
        var floor = BoxCollisionWorld.Flat(level.Player!.Placement.Position.Y);
        var world = new LevelWorld(level, floor, floor, new LevelWorldOptions { Scripts = false });
        world.Start();
        return (world, floor);
    }

    /// <summary>Ticks during which the film holds a movement key.</summary>
    private static int MovingTicks(FilmRecord film)
    {
        int ticks = 0;
        for (int i = 0; i < film.Keys.Count; i++)
        {
            int end = i + 1 < film.Keys.Count ? film.Keys[i + 1].Frame : film.FrameCount;
            if ((film.Keys[i].Keys & Moves) != 0) ticks += end - film.Keys[i].Frame;
        }
        return ticks;
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Every_film_levels_1_and_2_play_exists_but_the_patrol_alarm_films()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            foreach (var (number, films, missing) in new[]
                     {
                         (1, 16, new[] { "alarm2", "pod2alarm1", "pod2alarm2" }),
                         (2, 25, new[] { "alarm1", "alarm2", "pod2alarm1", "pod2alarm2" }),
                     })
            {
                using var level = LevelDataLoader.Load(data, number, Armory.Load(data));
                Assert.Equal(films, level.Objects.Films.Count);
                var calls = Playbacks(level);
                var absent = calls.Select(c => c.Args[1]).Where(f => !level.Objects.Films.ContainsKey(f)).Distinct().Order(StringComparer.Ordinal);
                Assert.Equal(missing, absent);
                output.WriteLine($"{set} L{number}: {calls.Count} playback calls, {calls.Select(c => c.Args[1]).Distinct().Count()} films");
            }
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Every_film_of_levels_1_and_2_plays_to_its_end_and_walk_films_move_the_character()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            foreach (int number in new[] { 1, 2 })
            {
                using var level = LevelDataLoader.Load(data, number, Armory.Load(data));
                var (world, floor) = World(level);
                var konoko = world.Characters.Player;
                foreach (var film in level.Objects.Films.Values.OrderBy(f => f.Name, StringComparer.Ordinal))
                {
                    floor.Boxes.Clear();
                    floor.Add(new Vector3(-10000, film.Position.Y - 10, -10000), new Vector3(10000, film.Position.Y, 10000));
                    Assert.True(world.Overrides.Play(konoko, film, FilmMode.Snap, 0), film.Name);
                    var start = konoko.Fighter.Position;
                    for (int i = 0; i < film.FrameCount; i++)
                    {
                        Assert.True(world.Overrides.FilmPlaying(konoko.Fighter), $"{film.Name} {i}");
                        world.Step();
                    }
                    Assert.False(world.Overrides.FilmPlaying(konoko.Fighter), film.Name);
                    Assert.Null(konoko.Fighter.Driver);
                    float moved = Vector2.Distance(new Vector2(start.X, start.Z), konoko.Fighter.Ground);
                    int moving = MovingTicks(film);
                    if (moving >= 60) Assert.True(moved > 10, $"{film.Name}: {moved:0.0} units in {moving} moving ticks");
                    output.WriteLine($"{set} L{number} {film.Name}: {film.FrameCount} ticks, {film.Keys.Count} records, {moving} moving, moved {moved:0.0}");
                }
            }
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void OutroKonokoWalks_record_3_drives_forward_and_walk_and_turns_on_its_tick()
    {
        foreach (var (_, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            using var level = LevelDataLoader.Load(data, 1, Armory.Load(data));
            var (world, _) = World(level);
            var film = level.Objects.Films["OutroKonokoWalk"];
            Assert.Equal((83, FilmButtons.Forward | FilmButtons.Walk), (film.Keys[3].Frame, film.Keys[3].Keys));
            var player = new FilmPlayer(film, FilmMode.FromHere, 0);
            var konoko = world.Player!;
            Assert.True(player.Start(konoko));
            PlayerInput input = default;
            float before = 0;
            for (int frame = 0; frame <= 83; frame++)
            {
                before = player.Yaw;
                input = player.Next(konoko);
            }
            Assert.Equal((1f, true), (input.Forward, input.Walk));
            Assert.Equal(-0.25f / 64, player.Yaw - before, 6);
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void The_patrol_films_that_do_not_exist_warn_and_return_at_once()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            foreach (int number in new[] { 1, 2 })
            {
                using var level = LevelDataLoader.Load(data, number, Armory.Load(data));
                var (world, _) = World(level);
                foreach (var (command, args) in Playbacks(level).Where(c => !level.Objects.Films.ContainsKey(c.Args[1])))
                {
                    // On the player: the pod guards the scripts name are not all placed in level 1.
                    Assert.True(world.Scripts.Execute($"{command} 0 {string.Join(" ", args.Skip(1))}").Ok);
                    Assert.Equal(1, world.Log.MissingObjects[$"film {args[1]}"]);
                    Assert.False(world.Overrides.FilmPlaying(world.Player!));
                    output.WriteLine($"{set} L{number}: {command} {args[0]} {args[1]} {string.Join(" ", args.Skip(2))}: missing");
                }
                Assert.Empty(world.Scripts.Tasks);
                Assert.Equal(0, world.Log.Errors);
            }
        }
    }
}
