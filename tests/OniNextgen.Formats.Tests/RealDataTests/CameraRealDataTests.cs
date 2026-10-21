using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Scripting;
using OniNextgen.Simulation;
using Xunit.Abstractions;

namespace OniNextgen.Formats.Tests.RealDataTests;

/// <summary>The camera director on the levels' camera OBANs (R-CAM-DIRECTOR, R-CAM-CMDS; cutscenes.md §2.3, §8).</summary>
public class CameraRealDataTests(ITestOutputHelper output)
{
    private static string Text(Expr e) => e switch { Literal l => l.Value.Text, NameRef n => n.Name, _ => "" };

    /// <summary>The OBAN names the scripts' <c>cm_interpolate</c> and <c>cm_anim</c> calls (any form) give.</summary>
    private static List<string> CameraNames(LevelData level) =>
        level.Scripts!.Files.SelectMany(f => f.Functions).SelectMany(f => TriggerVolumeRealDataTests.Calls(f.Body))
            .Where(c => c.Name.StartsWith("cm_interpolate", StringComparison.Ordinal) && c.Args.Count >= 1
                        || c.Name.StartsWith("cm_anim", StringComparison.Ordinal) && c.Args.Count >= 2)
            .Select(c => Text(c.Args[c.Name.StartsWith("cm_anim", StringComparison.Ordinal) ? 1 : 0]))
            .Distinct().Order(StringComparer.Ordinal).ToList();

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Every_camera_animation_levels_1_and_2_name_exists()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            foreach (int number in new[] { 1, 2 })
            {
                using var level = LevelDataLoader.Load(data, number, Armory.Load(data));
                var names = CameraNames(level);
                Assert.NotEmpty(names);
                Assert.DoesNotContain(names, n => !level.Objects.Animations.ContainsKey(n));
                output.WriteLine($"{set} L{number}: {names.Count} camera OBANs named");
            }
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Cm_anim_Cam4_is_busy_for_344_ticks_and_shows_frame_k_after_k_ticks()
    {
        foreach (var (_, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            using var level = LevelDataLoader.Load(data, 1, Armory.Load(data));
            var cam4 = level.Objects.Animations["Cam4"];
            Assert.Equal(345, cam4.FrameCount);
            var first = cam4.Camera(0);
            Assert.True(Vector3.Distance(new Vector3(-548.857f, 104.287f, -653.832f), first.Location) < 1e-3f);
            Assert.True(Vector3.Distance(new Vector3(0.5519f, 0.5592f, -0.6187f), first.View) < 1e-3f);
            var floor = BoxCollisionWorld.Flat(level.Player!.Placement.Position.Y);
            var world = new LevelWorld(level, floor, floor, new LevelWorldOptions { Scripts = false });
            world.Start();
            Assert.True(world.Scripts.Execute("cm_anim both Cam4").Ok);
            for (int k = 1; k <= 344; k++)
            {
                Assert.True(world.Camera.Busy, $"not busy before tick {k}");
                world.Step();
                var expected = cam4.Camera(k);
                Assert.True(Vector3.Distance(expected.Location, world.Camera.Pose.Location) < 1e-3f, $"frame {k}");
                Assert.True(Vector3.Distance(expected.View, world.Camera.Pose.View) < 1e-3f, $"frame {k}");
            }
            Assert.False(world.Camera.Busy);
            var last = world.Camera.Pose;
            Assert.True(Vector3.Distance(new Vector3(-552.214f, 102.919f, -650.444f), last.Location) < 1e-3f);
            Assert.True(Vector3.Distance(new Vector3(0.6917f, 0.2588f, -0.6742f), last.View) < 1e-3f);
        }
    }
}
