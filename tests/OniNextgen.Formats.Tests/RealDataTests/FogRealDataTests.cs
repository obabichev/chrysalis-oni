using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using Xunit.Abstractions;

namespace OniNextgen.Formats.Tests.RealDataTests;

/// <summary>
/// The fog and far plane every level's <c>main</c> leaves at save point 0, both sets, read through our loaders and script
/// engine (docs/formats/environment.md "Fog and draw distance": the per-level table).
/// </summary>
public class FogRealDataTests(ITestOutputHelper output)
{
    /// <summary>Colour (grey or per channel), start, end, far plane after <c>main</c>; the same in both sets.</summary>
    private static readonly Dictionary<int, FogState> Expected = new()
    {
        [1] = Fog(0.15f, 0.99f, 5000), [2] = Fog(0.15f, 0.98f, 5000),
        [3] = new(new Vector3(0.30f, 0.17f, 0.15f), 0.99f, 1, 5000), [4] = Fog(0, 0.995f, 4000),
        [6] = Fog(0, 0.99f, 5000), [8] = Fog(0, 0.995f, 5000), [9] = Fog(0, 0.99f, 3000), [10] = Fog(0.15f, 0.99f, 2500),
        [11] = Fog(0, 0.99f, 3000), [12] = Fog(0, 0.975f, 900), [13] = Fog(0, 0.995f, 2000), [14] = Fog(0.15f, 0.985f, 4000),
        [18] = Fog(0, 0.995f, 5000),
        // Compound's main plays its intro first (far plane 10000 inside it) and sets 1000 after it (checked below).
        [19] = Fog(0, 0.985f, 10000),
    };

    /// <summary>The longest compound's intro may take (ticks) before main goes on to set the far plane to 1000.</summary>
    private const int CompoundIntroTicks = 60 * 60 * 3;

    private static FogState Fog(float grey, float start, float far) => new(new Vector3(grey), start, 1, far);

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Every_levels_main_sets_its_fog_and_far_plane()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var armory = Armory.Load(data);
            foreach (int number in data.LevelNumbers.Where(n => n > 0))
            {
                using var level = LevelDataLoader.Load(data, number, armory);
                if (level.Player is null) continue;
                var collision = BoxCollisionWorld.Flat(level.Player.Placement.Position.Y);
                var world = new LevelWorld(level, collision, collision, new LevelWorldOptions { AutoDismissModals = true });
                world.Start();
                for (int i = 0; i < 30; i++) world.Step();
                var fog = world.Fog;
                output.WriteLine($"{set} L{number} {level.Name}: colour {fog.Color.X:0.###} {fog.Color.Y:0.###} {fog.Color.Z:0.###} " +
                                 $"start {fog.Start:0.###} end {fog.End:0.###} far {fog.FarClip:0}");
                Assert.True(Expected.TryGetValue(number, out var want), $"{set} level {number}: no expected fog");
                Assert.Equal(want.Color.X, fog.Color.X, 3);
                Assert.Equal(want.Color.Y, fog.Color.Y, 3);
                Assert.Equal(want.Color.Z, fog.Color.Z, 3);
                Assert.Equal(want.Start, fog.Start, 4);
                Assert.Equal(want.End, fog.End, 4);
                Assert.Equal(want.FarClip, fog.FarClip);
                if (number != 19) continue;
                // The table's value: after the intro, main sets far 1000 (fog unchanged).
                int ticks = 0;
                while (world.Fog.FarClip != 1000 && ticks++ < CompoundIntroTicks) world.Step();
                output.WriteLine($"{set} L19: far {world.Fog.FarClip:0} after the intro, {ticks + 30} ticks in");
                Assert.Equal(new FogState(Vector3.Zero, 0.985f, 1, 1000), world.Fog);
                Assert.True(world.Cutscene.InCutscene is false, "the intro is over when the far plane is 1000");
            }
        }
    }
}
