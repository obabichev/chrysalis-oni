using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Formats.Tests.Support;

/// <summary>
/// A complete tiny data folder.
/// level1: #0 ONLV "EnvTest" → #1 AKEV → #2 PNTA, #3 TXCA, #4 AGQG (a quad + a transparent triangle), #5 AGQR, #6 TXMA
///         → [#7 TXMPwall (2x2 BGR555 red, in level1_Final.raw), #8 placeholder TXMPshared, #9 placeholder TXMPmissing]
/// level0: #0 TXMPshared (1x1 BGRA4444 opaque blue, in level0_Final.raw)
/// </summary>
public static class SyntheticLevel
{
    public static void Write(string folder, ushort[]? quadTextures = null, uint wallFormat = 1, int firstQuadPoint2 = 2)
    {
        quadTextures ??= new ushort[] { 0, 1 };

        var level = new DatFileBuilder();
        level.Add("ONLV", "ONLVEnvTest",
            new PayloadWriter().At(0x08).FixedString("EnvTest", 64).Int32(Link.Encode(1)).ToArray());
        level.Add("AKEV", "AKEVEnvTest", new PayloadWriter().At(0x08)
            .Int32(Link.Encode(2)).Int32(0).Int32(Link.Encode(3)).Int32(Link.Encode(4))
            .Int32(Link.Encode(5)).Int32(0).Int32(0).Int32(Link.Encode(6))
            .At(0x4C).Vector3(0, 0, 0).Vector3(10, 10, 0).At(0x80).ToArray());
        level.Add("PNTA", null, new PayloadWriter().At(0x3C).Int32(4)
            .Vector3(0, 0, 0).Vector3(10, 0, 0).Vector3(10, 10, 0).Vector3(0, 10, 0).ToArray());
        level.Add("TXCA", null, new PayloadWriter().At(0x1C).Int32(4)
            .Vector2(0, 0).Vector2(1, 0).Vector2(1, 1).Vector2(0, 1).ToArray());
        level.Add("AGQG", null, new PayloadWriter().At(0x1C).Int32(2)
            .Int32(0).Int32(1).Int32(firstQuadPoint2).Int32(3).Int32(0).Int32(1).Int32(2).Int32(3)
            .UInt32(0x00FF0000).UInt32(0x00FF0000).UInt32(0x00FF0000).UInt32(0x00FF0000)
            .UInt32((uint)GunkFlags.Vertical).Int32(-1)
            .Int32(0).Int32(1).Int32(2).Int32(2).Int32(0).Int32(1).Int32(2).Int32(2)
            .UInt32(0x0000FF00).UInt32(0x0000FF00).UInt32(0x0000FF00).UInt32(0x0000FF00)
            .UInt32((uint)(GunkFlags.Triangle | GunkFlags.Transparent)).Int32(-1)
            .ToArray());
        var agqr = new PayloadWriter().At(0x1C).Int32(quadTextures.Length);
        foreach (var t in quadTextures) agqr.UInt32(t);
        level.Add("AGQR", null, agqr.ToArray());
        level.Add("TXMA", null, new PayloadWriter().At(0x1C).Int32(3)
            .Int32(Link.Encode(7)).Int32(Link.Encode(8)).Int32(Link.Encode(9)).ToArray());
        level.Add("TXMP", "TXMPwall", TxmpPayload(2, 2, wallFormat, rawOffset: 0));
        level.AddPlaceholder("TXMP", "TXMPshared");
        level.AddPlaceholder("TXMP", "TXMPmissing");

        var globals = new DatFileBuilder();
        globals.Add("TXMP", "TXMPshared", TxmpPayload(1, 1, 0, rawOffset: 0));

        File.WriteAllBytes(Path.Combine(folder, "level1_Final.dat"), level.Build());
        File.WriteAllBytes(Path.Combine(folder, "level1_Final.raw"),
            Enumerable.Repeat(BitConverter.GetBytes((ushort)0x7C00), 4).SelectMany(b => b).ToArray());
        File.WriteAllBytes(Path.Combine(folder, "level0_Final.dat"), globals.Build());
        File.WriteAllBytes(Path.Combine(folder, "level0_Final.raw"), BitConverter.GetBytes((ushort)0xF00F));
    }

    public static byte[] TxmpPayload(int width, int height, uint format, uint rawOffset) =>
        new PayloadWriter().At(0x88).UInt32(0x1001).UInt16((ushort)width).UInt16((ushort)height).UInt32(format)
            .Int32(0).Int32(0).UInt32(rawOffset).UInt32(0).At(0xC0).ToArray();
}
