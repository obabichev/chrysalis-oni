using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Scripting;
using OniNextgen.Simulation;
using Xunit.Abstractions;

namespace OniNextgen.Formats.Tests.RealDataTests;

/// <summary>Consoles, the use key and level 1's neutral → console 9 chain on the real data, both sets (level-objects.md §3; R-Neutral, R-Alarm).</summary>
public class ConsoleRealDataTests(ITestOutputHelper output)
{
    private static readonly string[] ConsoleCommands = { "console_activate", "console_deactivate", "console_reset" };

    /// <summary>The literal console ids of the console commands in the level's scripts.</summary>
    private static IReadOnlySet<int> UsedIds(LevelWorld world) =>
        world.Data.Scripts!.Files.SelectMany(f => f.Functions).SelectMany(f => TriggerVolumeRealDataTests.Calls(f.Body))
            .Where(c => ConsoleCommands.Contains(c.Name) && c.Args.Count > 0 && c.Args[0] is Literal)
            .Select(c => CommandContext.ReadInt(((Literal)c.Args[0]).Value.Text)).ToHashSet();

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Level_consoles_their_states_and_the_ids_the_scripts_use()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var armory = Armory.Load(data);
            foreach (int number in new[] { 1, 2 })
            {
                using var level = LevelDataLoader.Load(data, number, armory);
                var floor = BoxCollisionWorld.Flat(level.Player!.Placement.Position.Y);
                var world = new LevelWorld(level, floor, floor, new LevelWorldOptions());
                var all = world.Consoles.All;
                var missing = UsedIds(world).Where(id => !world.Consoles.WithId(id).Any()).Order().ToList();
                output.WriteLine($"{set} L{number}: {all.Count} consoles, inactive {string.Join(" ", all.Where(c => !c.Active).Select(c => c.Id))}, " +
                                 $"alarm {string.Join(" ", all.Where(c => c.IsAlarm).Select(c => c.Id))}, script ids missing {string.Join(" ", missing)}");
                if (number == 1)
                {
                    Assert.Equal(21, all.Count);
                    Assert.Equal(new[] { 9, 10 }, all.Where(c => !c.Active).Select(c => c.Id).Order());
                    Assert.Equal(new[] { 9 }, all.Where(c => c.IsAlarm).Select(c => c.Id));
                    Assert.Equal(2, world.Consoles.WithId(7).Count());
                    var c7380 = all.Single(c => c.Console.Object.ObjectId == 7380);
                    Assert.Equal(2, c7380.Id);
                    Assert.True(Vector3.Distance(new Vector3(-465.157f, 61.726f, -462.594f), c7380.Console.Marker) < 1e-2f);
                    Assert.InRange(c7380.Console.MarkerFacing, 0.0484f, 0.0486f);
                    Assert.Equal(("_con_WH7", "_con_WH1"), (all.Single(c => c.Id == 9).Screen, c7380.Screen));   // console 9 inactive, 7380 active
                    Assert.Single(all, c => c.AlarmPrompt);   // console 6, the alarm console of bay 4
                    Assert.Empty(missing);
                }
                else Assert.Equal(new[] { 9, 10 }, missing);
            }
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Every_console_screen_texture_is_found_by_name()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var armory = Armory.Load(data);
            foreach (int number in new[] { 1, 2 })
            {
                using var level = LevelDataLoader.Load(data, number, armory);
                var names = Consoles.ScreenNames(level.Objects).ToList();
                var missing = names.Where(n => !level.NamedTextures.ContainsKey(n)).ToList();
                output.WriteLine($"{set} L{number}: {names.Count} screen textures ({string.Join(" ", names)}), missing {string.Join(" ", missing)}");
                Assert.NotEmpty(names);
                Assert.Empty(missing);
                foreach (var console in level.Objects.Consoles) Assert.NotNull(console.Class?.Screen);
            }
            using var level1 = LevelDataLoader.Load(data, 1, armory);
            var screen = level1.NamedTextures["TXMP_con_WH7"];   // console 9's inactive screen (TXMP_CON_WH7 in the file)
            Assert.True(screen.Width > 0 && screen.Height > 0);
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Konoko_and_level_1s_neutral_have_console_animations()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            using var level = LevelDataLoader.Load(data, 1, Armory.Load(data));
            foreach (var name in new[] { level.Player!.Placement.ClassName, level.Placements.Single(p => p.Name == "Bay6_Neutral_2").ClassName })
            {
                var moves = level.Setups[name].Moves;
                var types = new[] { AnimationType.Console, AnimationType.ConsolePunch, AnimationType.ActTalk };
                var found = types.Select(t => moves.Candidates(AnimationState.Standing, t, AnimationVarient.None).FirstOrDefault()?.Animation).ToList();
                output.WriteLine($"{set} {name}: " + string.Join(", ", found.Select((a, i) => $"{types[i]} {a?.Name ?? "-"} ({a?.FrameCount}, action {a?.ActionFrame})")));
                Assert.NotNull(found[0]);
            }
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Level_1s_bay_6_neutral_talks_activates_console_9_and_runs_to_it_which_opens_the_warehouse()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            using var level = LevelDataLoader.Load(data, 1, Armory.Load(data));
            var placement = level.Placements.Single(p => p.Name == "Bay6_Neutral_2");
            Assert.Equal(18, placement.NeutralId);
            var floor = BoxCollisionWorld.Flat(placement.Position.Y);
            var world = new LevelWorld(level, floor, floor, new LevelWorldOptions { AutoDismissModals = true });
            world.Start();
            world.InputLock.Allowed = KeyGroups.All;   // the training's lock_keys
            world.InputLock.InputEnabled = true;
            Assert.True(world.Scripts.Execute("ai2_spawn Bay6_Neutral_2").Ok);
            var neutral = world.Characters.Find(BslValue.Of("Bay6_Neutral_2"))!;
            var konoko = world.Player!;
            var console9 = world.Consoles.WithId(9).Single();
            Assert.False(console9.Active);

            // Konoko 20 units in front of the neutral, facing it.
            var at = neutral.Fighter.Position + new Vector3(MathF.Sin(neutral.Fighter.Facing), 0, MathF.Cos(neutral.Fighter.Facing)) * 20;
            konoko.Controller.Place(at, MathF.Atan2(neutral.Fighter.Position.X - at.X, neutral.Fighter.Position.Z - at.Z));
            int tick = 0, talked = -1, activated = -1, alarm = -1, used = -1;
            var lines = new List<string>();
            for (; tick < 3000 && used < 0; tick++)
            {
                world.PlayerBrain.Input = new PlayerInput(0, 0, 0, Use: tick == 5);
                world.Step();
                lines.AddRange(world.Sound.Cues.Where(c => c.Kind == SoundCueKind.DialogueStart).Select(c => c.Name));
                if (talked < 0 && world.Neutrals.Talking) talked = world.Tick;
                if (activated < 0 && console9.Active) activated = world.Tick;
                if (alarm < 0 && neutral.Brain is ScriptedBrain { Alarm: not null }) alarm = world.Tick;
                if (used < 0 && console9.Used) used = world.Tick;
            }
            var distance = Vector2.Distance(neutral.Fighter.Ground, new Vector2(console9.Console.Marker.X, console9.Console.Marker.Z));
            for (int i = 0; i < 20; i++) world.Step();   // open_warehouse sleeps 10 ticks before it unlocks the doors
            output.WriteLine($"{set}: talk at {talked}, lines {string.Join(" ", lines)}, console 9 active at {activated}, alarm run from {alarm}, " +
                             $"used at {used}, neutral {distance:F2} from the marker, doors 84–86 locked " +
                             string.Join(" ", new[] { 84, 85, 86 }.Select(id => world.Doors.WithId(id).All(d => d.Locked))));
            Assert.True(talked > 0, "the talk started");
            Assert.Contains("c07_02_06civmale", lines);
            Assert.True(activated > talked, "gotoconsole activated console 9");
            Assert.True(alarm >= activated + 7, "ai2_doalarm 7 ticks later");
            Assert.True(used > alarm, "the neutral used console 9");
            Assert.True(distance < 0.01f);
            Assert.All(new[] { 84, 85, 86 }, id => Assert.All(world.Doors.WithId(id), d => Assert.False(d.Locked)));
            Assert.Equal(3, world.Text.Objective);
            Assert.Equal(0, world.Log.Errors);
        }
    }
}
