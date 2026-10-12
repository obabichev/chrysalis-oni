using OniNextgen.Formats.Container;
using OniNextgen.Formats.Textures;

namespace OniNextgen.Formats.Templates;

/// <summary>Texture header. Pixels live in the .raw file at RawOffset (top mip level first).</summary>
public sealed record TxmpRecord(
    TextureFlags Flags, int Width, int Height, TexturePixelFormat Format,
    int Animation, int EnvironmentMap, uint RawOffset);

public static class Txmp
{
    public static readonly Tag Id = Tag.Parse("TXMP");
    public const int FormatOffset = 0x90;

    public static TxmpRecord Read(InstanceRef instance)
    {
        var r = new InstanceReader(instance, Id);
        return new TxmpRecord(
            Flags: (TextureFlags)r.ReadUInt32(0x88),
            Width: r.ReadUInt16(0x8C),
            Height: r.ReadUInt16(0x8E),
            Format: (TexturePixelFormat)r.ReadUInt32(FormatOffset),
            Animation: r.ReadInt32(0x94),
            EnvironmentMap: r.ReadInt32(0x98),
            RawOffset: r.ReadUInt32(0x9C));
    }
}
