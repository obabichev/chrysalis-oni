namespace OniNextgen.Formats.Tests.Support;

/// <summary>Reads the 24/32-bit, raw or RLE TGA files OniSplit writes (including its row-order quirk for raw files). Returns RGBA8 with row 0 = top.</summary>
public static class TgaReader
{
    public static (int Width, int Height, byte[] Rgba) Read(string path)
    {
        var t = File.ReadAllBytes(path);
        int idLength = t[0], colorMapType = t[1], imageType = t[2];
        if (colorMapType != 0 || (imageType != 2 && imageType != 10))
            throw new NotSupportedException($"{path}: TGA image type {imageType}");
        int width = BitConverter.ToUInt16(t, 12), height = BitConverter.ToUInt16(t, 14);
        int bpp = t[16], descriptor = t[17];
        if (bpp is not (24 or 32)) throw new NotSupportedException($"{path}: {bpp} bits per pixel");
        int bytesPerPixel = bpp / 8;

        var pixels = new byte[width * height * bytesPerPixel];
        int src = 18 + idLength;
        if (imageType == 2)
        {
            Array.Copy(t, src, pixels, 0, pixels.Length);
        }
        else
        {
            int dst = 0;
            while (dst < pixels.Length)
            {
                int packet = t[src++];
                int count = (packet & 0x7F) + 1;
                if ((packet & 0x80) != 0)
                {
                    for (int i = 0; i < count; i++, dst += bytesPerPixel) Array.Copy(t, src, pixels, dst, bytesPerPixel);
                    src += bytesPerPixel;
                }
                else
                {
                    Array.Copy(t, src, pixels, dst, count * bytesPerPixel);
                    src += count * bytesPerPixel;
                    dst += count * bytesPerPixel;
                }
            }
        }

        var rgba = new byte[width * height * 4];
        // OniSplit quirk (see docs/formats/textures.md): its uncompressed (type 2) files store the rows top-down
        // although the descriptor says bottom-up. Its RLE files honour the descriptor.
        bool topDown = (descriptor & 0x20) != 0 || imageType == 2;
        for (int y = 0; y < height; y++)
        {
            int row = topDown ? y : height - 1 - y;
            for (int x = 0; x < width; x++)
            {
                int s = (row * width + x) * bytesPerPixel, d = (y * width + x) * 4;
                rgba[d] = pixels[s + 2];
                rgba[d + 1] = pixels[s + 1];
                rgba[d + 2] = pixels[s];
                rgba[d + 3] = bytesPerPixel == 4 ? pixels[s + 3] : (byte)255;
            }
        }
        return (width, height, rgba);
    }
}
