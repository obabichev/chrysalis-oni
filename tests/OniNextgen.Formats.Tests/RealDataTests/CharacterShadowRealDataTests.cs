using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation.Presentation;

namespace OniNextgen.Formats.Tests.RealDataTests;

/// <summary>The blob shadow of the data (characters.md "Shadow"): the same in every class, its texture resolving through vanilla's placeholder.</summary>
public class CharacterShadowRealDataTests
{
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Konoko_has_the_blob_of_the_data_and_its_texture_decodes()
    {
        foreach (var (_, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            using var files = data.OpenLevel(1);
            var konoko = CharacterLoader.Load(files, CharacterLoader.Find(files, "konoko_generic")!.Value);

            Assert.Equal((12f, 8f, 6f, 4.5f, 3f, 48, 48), (konoko.Shadow.MaxHeight, konoko.Shadow.FadeHeight, konoko.Shadow.SizeMax,
                konoko.Shadow.SizeFade, konoko.Shadow.SizeMin, konoko.Shadow.AlphaMax, konoko.Shadow.AlphaFade));
            Assert.NotNull(konoko.ShadowTexture);
            Assert.Equal((32, 32), (konoko.ShadowTexture!.Width, konoko.ShadowTexture.Height));
            int centre = (16 * 32 + 16) * 4;
            Assert.Equal(0, konoko.ShadowTexture.Rgba[centre]);      // black
            Assert.InRange(konoko.ShadowTexture.Rgba[centre + 3], 200, 255);   // opaque in the middle, the corner clear
            Assert.Equal(0, konoko.ShadowTexture.Rgba[3]);
            Assert.NotNull(CharacterShadow.At(konoko.Shadow, 0));
        }
    }
}
