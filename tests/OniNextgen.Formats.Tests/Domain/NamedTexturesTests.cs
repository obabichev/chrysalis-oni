using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Tests.Support;

namespace OniNextgen.Formats.Tests.Domain;

/// <summary>
/// Textures looked up by name (console screens, splash screens, portraits, pictures): tag + name, case ignored, the level
/// file before level0; a TXMB is its tiles put together, a PSpc its texture.
/// </summary>
public class NamedTexturesTests
{
    /// <summary>A BGR555 TXMP payload whose pixels are at <paramref name="rawOffset"/> of the file's raw part.</summary>
    internal static byte[] Txmp(int rawOffset, ushort width = 1, ushort height = 1) =>
        new PayloadWriter().At(0x88).UInt32(0).UInt16(width).UInt16(height).UInt32(1).Int32(0).Int32(0).UInt32((uint)rawOffset).UInt32(0)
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

    /// <summary>
    /// A 3×2 TXMB of four tiles in rows (2×1 red, 1×1 green; 2×1 blue, 1×1 red; a third row's tile is cut off by the
    /// height) and a PSpc picture of the green pixel.
    /// </summary>
    private static LevelFiles Mosaic()
    {
        var level = new DatFileBuilder();
        int wide = level.Add("TXMP", "TXMPtile_red2", Txmp(0, 2));      // raw 0–3: red, red
        int green = level.Add("TXMP", "TXMPtile_green", Txmp(4));       // raw 4–5: green
        int blue = level.Add("TXMP", "TXMPtile_blue2", Txmp(6, 2));     // raw 6–9: blue, blue
        int red = level.Add("TXMP", "TXMPtile_red", Txmp(0));
        level.Add("TXMB", "TXMBsplash", new PayloadWriter().At(0x10).Int16(3).Int16(2).At(0x1C).Int32(5)
            .Int32(Link.Encode(wide)).Int32(Link.Encode(green)).Int32(Link.Encode(blue)).Int32(Link.Encode(red)).Int32(Link.Encode(wide))
            .ToArray());
        level.Add("PSpc", "PSpcpicture", new PayloadWriter().At(0x2C).Int16(1).Int16(1).At(0x50).Int32(Link.Encode(green)).ToArray());
        var raw = new[] { 0x7C00, 0x7C00, 0x03E0, 0x001F, 0x001F }.SelectMany(p => BitConverter.GetBytes((ushort)p)).ToArray();
        var file = InstanceFile.Parse("level1_Final.dat", level.Build(), RawFile.FromBytes("level1_Final.raw", raw));
        return new LevelFiles(file, file);
    }

    [Fact]
    public void A_big_texture_is_its_tiles_row_by_row_cut_to_its_size_and_a_part_is_its_texture()
    {
        var found = NamedTextures.Load(Mosaic(), new[] { "TXMBsplash", "PSpcpicture" });
        var splash = found["TXMBsplash"];
        Assert.Equal((3, 2), (splash.Width, splash.Height));
        (byte, byte, byte) At(int x, int y) => (splash.Rgba[(y * 3 + x) * 4], splash.Rgba[(y * 3 + x) * 4 + 1], splash.Rgba[(y * 3 + x) * 4 + 2]);
        Assert.Equal(new[] { (255, 0, 0), (255, 0, 0), (0, 255, 0) }.Select(c => ((byte)c.Item1, (byte)c.Item2, (byte)c.Item3)),
            new[] { At(0, 0), At(1, 0), At(2, 0) });
        Assert.Equal(new[] { (0, 0, 255), (0, 0, 255), (255, 0, 0) }.Select(c => ((byte)c.Item1, (byte)c.Item2, (byte)c.Item3)),
            new[] { At(0, 1), At(1, 1), At(2, 1) });
        Assert.Equal((0, 255, 0), Pixel(found["PSpcpicture"]));
    }

    [Fact]
    public void Names_found_nowhere_and_unknown_tags_are_left_out()
    {
        var found = NamedTextures.Load(Files(), new[] { "TXMPmissing", "TXMPNONE", "XXXX_CON_WH7", "", "TXMP" });
        Assert.Empty(found);
    }
}
