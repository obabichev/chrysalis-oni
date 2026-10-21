using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Tests.Support;

namespace OniNextgen.Formats.Tests.Domain;

/// <summary>Textures looked up by name (console screens): tag + name, case ignored, the level file before level0.</summary>
public class NamedTexturesTests
{
    /// <summary>A 1×1 BGR555 TXMP payload whose pixel is at <paramref name="rawOffset"/> of the file's raw part.</summary>
    internal static byte[] Txmp(int rawOffset) =>
        new PayloadWriter().At(0x88).UInt32(0).UInt16(1).UInt16(1).UInt32(1).Int32(0).Int32(0).UInt32((uint)rawOffset).UInt32(0)
            .At(0xC0).ToArray();

    /// <summary>
    /// level: TXMP_CON_WH7 (red), a placeholder TXMPshared; level0: TXMPshared (green), TXMP_CON_WH7 (blue, shadowed by
    /// the level's), TXMPglobal_only (blue).
    /// </summary>
    internal static LevelFiles Files()
    {
        var level = new DatFileBuilder();
        level.Add("TXMP", "TXMP_CON_WH7", Txmp(0));
        level.AddPlaceholder("TXMP", "TXMPshared");
        var globals = new DatFileBuilder();
        globals.Add("TXMP", "TXMPshared", Txmp(0));
        globals.Add("TXMP", "TXMP_CON_WH7", Txmp(2));
        globals.Add("TXMP", "TXMPglobal_only", Txmp(2));
        var red = BitConverter.GetBytes((ushort)0x7C00);
        var green = BitConverter.GetBytes((ushort)0x03E0);
        var blue = BitConverter.GetBytes((ushort)0x001F);
        return new LevelFiles(
            InstanceFile.Parse("level1_Final.dat", level.Build(), RawFile.FromBytes("level1_Final.raw", red)),
            InstanceFile.Parse("level0_Final.dat", globals.Build(), RawFile.FromBytes("level0_Final.raw", green.Concat(blue).ToArray())));
    }

    private static (byte R, byte G, byte B) Pixel(Texture texture) => (texture.Rgba[0], texture.Rgba[1], texture.Rgba[2]);

    [Fact]
    public void A_name_is_found_ignoring_case_in_the_level_before_level0()
    {
        var found = NamedTextures.Load(Files(), new[] { "TXMP_con_WH7" });
        var texture = Assert.Single(found).Value;
        Assert.Equal((255, 0, 0), Pixel(texture));
        Assert.True(found.ContainsKey("txmp_CON_wh7"));   // the dictionary ignores case too
    }

    [Fact]
    public void A_placeholder_in_the_level_resolves_to_level0_and_a_level0_name_is_found()
    {
        var found = NamedTextures.Load(Files(), new[] { "TXMPshared", "TXMPGLOBAL_ONLY" });
        Assert.Equal((0, 255, 0), Pixel(found["TXMPshared"]));
        Assert.Equal((0, 0, 255), Pixel(found["TXMPglobal_only"]));
    }

    [Fact]
    public void Names_found_nowhere_and_unknown_tags_are_left_out()
    {
        var found = NamedTextures.Load(Files(), new[] { "TXMPmissing", "TXMPNONE", "XXXX_CON_WH7", "", "TXMP" });
        Assert.Empty(found);
    }
}
