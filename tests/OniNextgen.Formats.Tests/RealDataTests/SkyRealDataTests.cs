using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using Xunit.Abstractions;

namespace OniNextgen.Formats.Tests.RealDataTests;

/// <summary>The sky each level names (ONLV 0x5C → ONSK, docs/formats/environment.md), both sets.</summary>
public class SkyRealDataTests(ITestOutputHelper output)
{
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Each_level_names_its_sky_and_the_faces_decode()
    {
        var expected = new Dictionary<int, string?>
        {
            [1] = "afternoon", [2] = "sunset", [3] = "sunset", [4] = "night", [6] = "night", [8] = "night", [9] = "night",
            [10] = null, [11] = "night", [12] = "night", [13] = null, [14] = "night", [18] = "night", [19] = "crapsky",
        };
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            foreach (var (number, name) in expected)
            {
                var sky = LevelLoader.Load(data, number).Sky;
                output.WriteLine($"{set} L{number}: {sky?.Name ?? "none"}, planets {sky?.Planets.Count ?? 0}");
                // AE level 4 names ONSKsky13, a placeholder found in no file: no sky.
                if (name is null || set == "ae" && number == 4)
                {
                    Assert.Null(sky);
                    continue;
                }
                Assert.NotNull(sky);
                Assert.Equal("ONSK" + name, sky.Name);
                foreach (int slot in new[] { Onsk.Top, Onsk.Left, Onsk.Right, Onsk.Front, Onsk.Back })
                    Assert.Equal((256, 256), (sky.Face(slot)!.Width, sky.Face(slot)!.Height));
                Assert.Null(sky.Face(Onsk.Bottom));
                Assert.Equal(name == "sunset" ? 1 : 0, sky.Planets.Count);
                if (name == "sunset")
                    Assert.Equal((1f, 1f, 0f, 0f), (sky.Planets[0].Width, sky.Planets[0].Height, sky.Planets[0].Elevation, sky.Planets[0].Azimuth));
            }
        }
    }
}
