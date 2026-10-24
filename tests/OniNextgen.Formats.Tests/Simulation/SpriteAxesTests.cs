using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using OniNextgen.Simulation.Presentation;
using Xunit.Abstractions;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>
/// How a sprite drawn in its particle's own frame lays its texture (particles.md R-SpriteTexture): a Flat sprite's
/// texture U runs along the particle's +X and V (from the image's top row to its bottom row) along its +Z, so the
/// image's top edge lies toward the particle's −Z. Playtest 3: the training's floor arrows pointed backwards.
/// </summary>
public class SpriteAxesTests(ITestOutputHelper output)
{
    private static void Near(Vector3 expected, Vector3 actual) =>
        Assert.True(Vector3.Distance(expected, actual) < 1e-4f, $"expected {expected}, got {actual}");

    [Fact]
    public void A_flat_sprite_puts_the_image_top_toward_its_minus_z()
    {
        var (u, v) = SpriteAxes.Flat(Quaternion.Identity);
        Near(Vector3.UnitX, u);
        Near(Vector3.UnitZ, v);
        Near(-Vector3.UnitZ, SpriteAxes.FlatTop(Quaternion.Identity));

        // Header rotation (180, 270, 180) of a PART (level 1's arrow t6): the image top points along +X.
        var m = LevelObjects.Transform(Vector3.Zero, new Vector3(180, 270, 180));
        var q = Quaternion.CreateFromRotationMatrix(m);
        Near(Vector3.UnitX, SpriteAxes.FlatTop(q));
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Level_1_training_arrows_point_along_the_run()
    {
        // The dash track: the run starts at obj_start next to t17 and ends at obj_end past t1 (warehouse training
        // scripts: move4, track_end); each arrow tN should point toward t(N−1), and t1 toward obj_end.
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            using var level = LevelDataLoader.Load(data, 1, Armory.Load(data));
            var collision = BoxCollisionWorld.Flat(level.Player!.Placement.Position.Y);
            var world = new LevelWorld(level, collision, collision, new LevelWorldOptions { Scripts = false });
            var env = world.System<EnvironmentParticles>();
            var arrows = env.All.Where(p => p.ClassName == "arrow").ToList();
            Assert.Equal(16, arrows.Count);
            Vector3 At(string tag, string cls) => env.All.Single(p => p.Tag == tag && p.ClassName == cls).Transform.Translation;
            foreach (var arrow in arrows)
            {
                int n = int.Parse(arrow.Tag[1..]);
                env.Send(arrow.Tag, "create", null);
                var live = Assert.IsType<Particle>(arrow.Live);
                var next = n == 1 ? At("obj_end", "objective_e01") : At("t" + (n - 1), "arrow");
                var toward = next - live.Position;
                toward.Y = 0;
                float dot = Vector3.Dot(Vector3.Normalize(toward), SpriteAxes.FlatTop(live.Orientation));
                output.WriteLine($"{set} {arrow.Tag}: {dot:F2}");
                Assert.True(dot > 0.7f, $"{set} arrow {arrow.Tag} points away from the run ({dot:F2})");
            }
        }
    }
}
