using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Scripting;
using OniNextgen.Simulation;
using OniNextgen.Simulation.Presentation;
using Xunit.Abstractions;

namespace OniNextgen.Formats.Tests.RealDataTests;

/// <summary>The doors of levels 1 and 2 in play, both sets (level-objects.md §2, the script cross-check, ruling "Door panels").</summary>
public class DoorRealDataTests(ITestOutputHelper output)
{
    private static readonly string[] DoorCommands = { "door_lock", "door_unlock", "door_open", "door_close", "door_jam", "door_unjam" };

    private static IEnumerable<(string Set, LevelWorld World)> Worlds(int number, bool scripts)
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            using var level = LevelDataLoader.Load(data, number, Armory.Load(data));
            var collision = BoxCollisionWorld.Flat(level.Player!.Placement.Position.Y);
            yield return (set, new LevelWorld(level, collision, collision, new LevelWorldOptions { Scripts = scripts, AutoDismissModals = true }));
        }
    }

    /// <summary>The literal door ids of the door commands in the level's scripts.</summary>
    private static IReadOnlySet<int> UsedIds(LevelWorld world) =>
        world.Data.Scripts!.Files.SelectMany(f => f.Functions).SelectMany(f => TriggerVolumeRealDataTests.Calls(f.Body))
            .Where(c => DoorCommands.Contains(c.Name) && c.Args.Count > 0 && c.Args[0] is Literal)
            .Select(c => CommandContext.ReadInt(((Literal)c.Args[0]).Value.Text)).ToHashSet();

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Every_door_id_the_scripts_use_exists()
    {
        var expected = new Dictionary<int, int[]>
        {
            [1] = new[] { 6, 11, 15, 16, 24, 26, 37, 48, 65, 73, 74, 81, 82, 84, 85, 86, 98, 99, 100, 101, 102, 108 },
            [2] = new[] { 1, 3, 4, 6, 10, 11, 12, 13, 14, 19, 21, 22, 23, 25, 26, 27 },
        };
        foreach (var (number, ids) in expected)
            foreach (var (set, world) in Worlds(number, scripts: true))
            {
                var used = UsedIds(world);
                Assert.Equal(ids, used.Order());
                Assert.All(used, id => Assert.Single(world.Doors.WithId(id)));
                output.WriteLine($"{set} level {number}: {world.Doors.All.Count} doors, scripts use {used.Count} ids");
            }
    }

    /// <summary>
    /// Playtest 1 ("a locked door shows green"): the lock lights start red through their class's action mask and turn
    /// green only when a script starts them (L1's unlock functions do so right after <c>door_unlock</c>).
    /// </summary>
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Level_1_lock_lights_start_red_and_turn_green_when_the_script_starts_them()
    {
        const uint Red = 0xFFFF0000, Green = 0xFF00FF00;
        foreach (var (set, world) in Worlds(1, scripts: false))
        {
            world.Start();
            for (int i = 0; i < 3; i++) world.Step();
            var lights = world.EnvironmentParticles.All.Where(p => p.ClassName.StartsWith("locklight")).ToList();
            Assert.Equal(41, lights.Count);
            Assert.All(lights, p => Assert.Equal(Red, p.Live!.Color("color") | 0xFF000000));
            Assert.Equal(4, world.EnvironmentParticles.Send("lock1_locklight01", "do", "start"));   // doors 15 and 16, both sides
            world.Step();
            world.Step();   // the interpolation runs before the setter: the new colour shows on the second tick
            var lock1 = lights.Where(p => p.Tag == "lock1_locklight01").ToList();
            Assert.All(lock1, p => Assert.Equal(Green, p.Live!.Color("color") | 0xFF000000));
            Assert.All(lights.Except(lock1), p => Assert.Equal(Red, p.Live!.Color("color") | 0xFF000000));
            world.EnvironmentParticles.Send("lock1_locklight01", "do", "stop");
            world.Step();
            world.Step();
            Assert.All(lock1, p => Assert.Equal(Red, p.Live!.Color("color") | 0xFF000000));
            output.WriteLine($"{set}: {lights.Count} lock lights red at the start");
        }
    }

    /// <summary>
    /// Playtest ("only one green light works above the door"): level 3's top door has three lights a side, one per floor's
    /// console. The lights are lens flares, so they show only once the sight test has seen them; every flare the eye can
    /// face must get its turn however many are in front of it (R-Flare).
    /// </summary>
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Every_lock_light_above_level_3s_top_door_gets_its_sight_test_from_either_side()
    {
        foreach (var (set, world) in Worlds(3, scripts: false))
        {
            world.Start();
            foreach (var tag in new[] { "lock4a", "lock4b", "lock4c" }) world.EnvironmentParticles.Send(tag + "_locklight01", "do", "start");
            world.Step();
            world.Step();
            var lights = world.EnvironmentParticles.All.Where(p => p.Tag.StartsWith("lock4")).Select(p => p.Live!).ToList();
            Assert.Equal(6, lights.Count);
            var flares = world.Combat.Particles.Particles.Where(p => p.Alive && !p.Hidden && p.Class.IsLensFlare).ToList();
            foreach (var eye in new[] { new Vector3(130, 170, -341), new Vector3(190, 170, -341), new Vector3(150, 170, -300), new Vector3(170, 170, -380) })
            {
                var side = lights.Where(l => (l.Position.X < 160) == (eye.X < 160)).ToList();
                var forward = Vector3.Normalize(new Vector3(160, 191, -341) - eye);
                var sight = new LensFlares(BoxCollisionWorld.Flat(-1000));
                foreach (var p in flares) (p.FlareTested, p.FlareNextTest) = (false, 0);
                foreach (var _ in Enumerable.Range(0, 300))
                {
                    sight.BeginFrame();
                    foreach (var p in flares) sight.Visibility(p, p.Position, eye, 1, forward);
                }
                output.WriteLine($"{set} eye {eye}: {flares.Count} flares, {flares.Count(p => Vector3.Dot(p.Position - eye, forward) >= 0)} in front, door lights seen {side.Count(l => l.FlareTested)} of {side.Count}");
                Assert.All(side, l => Assert.True(l.FlareTested));
            }
        }
    }

    /// <summary>
    /// R-DoorBlock on the real classes: every animated door with quads blocks at frame 0 and lets through at its open
    /// frame.
    /// </summary>
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Level_1_and_2_doors_block_until_their_panels_are_half_way_open()
    {
        foreach (int number in new[] { 1, 2 })
            foreach (var (set, world) in Worlds(number, scripts: false))
            {
                var passable = new SortedDictionary<int, int>();
                foreach (var d in world.Doors.All)
                {
                    if (d.Door.Class?.Animation is not { } animation || !d.BlocksAt(0)) continue;
                    Assert.False(d.BlocksAt(animation.HalfStopFrame), $"door {d.Id} blocks when open");
                    int first = Enumerable.Range(0, animation.HalfStopFrame + 1).First(f => !d.BlocksAt(f));
                    passable[first] = passable.GetValueOrDefault(first) + 1;
                    Assert.InRange(first, 25, 26);   // about half of the 50 opening frames
                    // Closing mirrors it: solid again from about the mirrored frame (75/76 of 100).
                    int shut = Enumerable.Range(animation.HalfStopFrame, animation.FrameCount - animation.HalfStopFrame)
                        .First(d.BlocksAt);
                    Assert.InRange(shut, 74, 77);
                }
                Assert.NotEmpty(passable);
                output.WriteLine($"{set} level {number}: first passable frame -> doors: {string.Join(", ", passable.Select(p => $"{p.Key}: {p.Value}"))}");
            }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Level_1_starts_with_its_locked_doors_shut_and_solid_and_without_scripts_all_unlocked()
    {
        foreach (var (set, world) in Worlds(1, scripts: true))
        {
            Assert.Equal(97, world.Doors.All.Count);
            Assert.Equal(45, world.Doors.All.Count(d => d.Locked));
            Assert.Equal(16, world.Doors.All.Count(d => d.Manual));
            Assert.All(world.Doors.All, d => Assert.Equal((DoorPhase.Closed, PieceHide.None), (d.Phase, world.Pieces.Reasons(d.Piece))));
            Assert.All(world.Doors.All, d => Assert.True(world.Pieces.Solid(d.Piece)));
            output.WriteLine($"{set}: {world.Doors.All.Count(d => d.Locked)} locked, {world.Doors.All.Count(d => d.Manual)} manual");
        }
        foreach (var (_, world) in Worlds(1, scripts: false))
            Assert.All(world.Doors.All, d => Assert.False(d.Locked));
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Level_1_door_1_is_a_double_door_whose_panels_part()
    {
        foreach (var (_, world) in Worlds(1, scripts: true))
        {
            world.Start();
            var door = world.Doors.WithId(1).Single();
            Assert.Equal(("wh_door1dbl", "object_door_1", "object_door_4097"),
                (door.Door.Object.ClassName, door.Door.Panel!.Name, door.Door.SecondPanel!.Name));
            Assert.Equal(new PieceKey(PieceKind.Door, 7233), door.Piece);
            Assert.True(door.Locked);
            var closed = (door.PanelPose.Translation, door.SecondPanelPose!.Value.Translation);
            world.Scripts.Execute("door_open 1");
            for (int i = 0; i < 50; i++) world.Step();
            Assert.Equal((DoorPhase.Open, 50), (door.Phase, door.Frame));
            var first = door.PanelPose.Translation - closed.Item1;
            var second = door.SecondPanelPose!.Value.Translation - closed.Item2;
            Assert.Equal(14.480f, first.Length(), 2);
            Assert.Equal(14.480f, second.Length(), 2);
            Assert.True(Vector3.Dot(first, second) < -200, $"{first} {second}");   // they move apart
            Assert.False(world.Pieces.Visible(door.Piece));
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Every_door_opens_for_a_character_at_its_position_and_its_panels_rise_or_slide()
    {
        // Without scripts every door is unlocked; the 16 manual ones wait for the use key. small_anim's panel is 14.741
        // units out at frame 25.
        var rising = new[] { "wh_door2up", "wh_door4", "no_2", "MP_sgl03", "MP_sgl01" };
        foreach (var number in new[] { 1, 2 })
            foreach (var (set, world) in Worlds(number, scripts: false))
            {
                world.Start();
                world.Combat.Remove(world.Player!);
                int opened = 0;
                foreach (var door in world.Doors.All)
                {
                    var walker = world.Combat.Spawn(world.Data.Setups[world.Data.Player!.Placement.ClassName], door.Door.Object.Position,
                        0, IdleBrain.Instance, Teams.Konoko, floorSearch: null);
                    var closed = door.PanelPose.Translation;
                    for (int i = 0; i < 26; i++) world.Step();
                    world.Combat.Remove(walker);
                    if (door.Manual)
                    {
                        Assert.Equal(DoorPhase.Closed, door.Phase);
                        continue;
                    }
                    Assert.Equal((DoorPhase.Opening, 25), (door.Phase, door.Frame));
                    var move = door.PanelPose.Translation - closed;
                    float travel = door.Door.Class!.Animation!.Pose(25).Translation.Length();
                    if (rising.Contains(door.Door.Object.ClassName)) Assert.Equal(travel, move.Y, 2);
                    else
                    {
                        Assert.Equal(0f, move.Y, 2);
                        Assert.Equal(travel, new Vector2(move.X, move.Z).Length(), 2);
                    }
                    if (door.Door.Class.Animation.Name == "small_anim") Assert.Equal(14.741f, travel, 3);
                    opened++;
                }
                Assert.Equal(world.Doors.All.Count(d => !d.Manual), opened);
                output.WriteLine($"{set} level {number}: {opened} doors opened, {world.Doors.All.Count(d => d.Manual)} manual");
            }
    }
}
