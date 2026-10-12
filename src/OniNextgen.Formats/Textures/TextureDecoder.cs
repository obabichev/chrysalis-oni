using System.Buffers.Binary;

namespace OniNextgen.Formats.Textures;

/// <summary>Decodes the top mip level of an Oni texture to RGBA8 (row 0 = top). Channels expand by bit replication.</summary>
public static class TextureDecoder
{
    public static int DataSize(TexturePixelFormat format, int width, int height) => format switch
    {
        TexturePixelFormat.Bgra4444 or TexturePixelFormat.Bgr555 or TexturePixelFormat.Bgra5551 => width * height * 2,
        TexturePixelFormat.Bgrx8888 => width * height * 4,
        TexturePixelFormat.Dxt1 => Math.Max(1, (width + 3) / 4) * Math.Max(1, (height + 3) / 4) * 8,
        _ => throw new NotSupportedException($"unsupported pixel format {(uint)format}"),
    };

    public static byte[] Decode(TexturePixelFormat format, ReadOnlySpan<byte> source, int width, int height)
    {
        int needed = DataSize(format, width, height);
        if (source.Length < needed)
            throw new ArgumentException($"{format} {width}x{height} needs {needed} bytes, got {source.Length}", nameof(source));

        var rgba = new byte[width * height * 4];
        if (format == TexturePixelFormat.Dxt1)
            DecodeDxt1(source, width, height, rgba);
        else
            for (int i = 0; i < width * height; i++)
                DecodePixel(format, source, i, rgba.AsSpan(i * 4, 4));
        return rgba;
    }

    public static bool HasTransparency(ReadOnlySpan<byte> rgba)
    {
        for (int i = 3; i < rgba.Length; i += 4)
            if (rgba[i] != 255) return true;
        return false;
    }

    private static void DecodePixel(TexturePixelFormat format, ReadOnlySpan<byte> src, int i, Span<byte> px)
    {
        if (format == TexturePixelFormat.Bgrx8888)
        {
            px[0] = src[i * 4 + 2];
            px[1] = src[i * 4 + 1];
            px[2] = src[i * 4];
            px[3] = 255;
            return;
        }

        int v = BinaryPrimitives.ReadUInt16LittleEndian(src[(i * 2)..]);
        switch (format)
        {
            case TexturePixelFormat.Bgra4444:
                px[0] = Expand4(v >> 8); px[1] = Expand4(v >> 4); px[2] = Expand4(v); px[3] = Expand4(v >> 12);
                break;
            case TexturePixelFormat.Bgr555:
                px[0] = Expand5(v >> 10); px[1] = Expand5(v >> 5); px[2] = Expand5(v); px[3] = 255;
                break;
            case TexturePixelFormat.Bgra5551:
                px[0] = Expand5(v >> 10); px[1] = Expand5(v >> 5); px[2] = Expand5(v);
                px[3] = (v & 0x8000) != 0 ? (byte)255 : (byte)0;
                break;
        }
    }

    private static void DecodeDxt1(ReadOnlySpan<byte> src, int width, int height, byte[] rgba)
    {
        Span<byte> palette = stackalloc byte[16];
        int blocksX = Math.Max(1, (width + 3) / 4);
        int blocksY = Math.Max(1, (height + 3) / 4);
        for (int by = 0; by < blocksY; by++)
        for (int bx = 0; bx < blocksX; bx++)
        {
            var block = src.Slice((by * blocksX + bx) * 8, 8);
            int c0 = BinaryPrimitives.ReadUInt16LittleEndian(block);
            int c1 = BinaryPrimitives.ReadUInt16LittleEndian(block[2..]);
            uint bits = BinaryPrimitives.ReadUInt32LittleEndian(block[4..]);

            Rgb565(c0, palette[..4]);
            Rgb565(c1, palette.Slice(4, 4));
            for (int ch = 0; ch < 3; ch++)
            {
                int a = palette[ch], b = palette[4 + ch];
                if (c0 > c1)
                {
                    palette[8 + ch] = (byte)((2 * a + b) / 3);
                    palette[12 + ch] = (byte)((a + 2 * b) / 3);
                }
                else
                {
                    palette[8 + ch] = (byte)((a + b) / 2);
                    palette[12 + ch] = 0;
                }
            }
            palette[11] = 255;
            palette[15] = c0 > c1 ? (byte)255 : (byte)0;

            for (int p = 0; p < 16; p++)
            {
                int x = bx * 4 + p % 4, y = by * 4 + p / 4;
                if (x >= width || y >= height) continue;
                int entry = (int)(bits >> (2 * p)) & 3;
                palette.Slice(entry * 4, 4).CopyTo(rgba.AsSpan((y * width + x) * 4, 4));
            }
        }
    }

    private static void Rgb565(int c, Span<byte> px)
    {
        px[0] = Expand5(c >> 11);
        px[1] = Expand6(c >> 5);
        px[2] = Expand5(c);
        px[3] = 255;
    }

    private static byte Expand4(int v) { v &= 0xF; return (byte)(v << 4 | v); }
    private static byte Expand5(int v) { v &= 0x1F; return (byte)(v << 3 | v >> 2); }
    private static byte Expand6(int v) { v &= 0x3F; return (byte)(v << 2 | v >> 4); }
}
