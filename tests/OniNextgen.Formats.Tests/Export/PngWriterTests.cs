using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using OniNextgen.Formats.Export;

namespace OniNextgen.Formats.Tests.Export;

public class PngWriterTests
{
    [Fact]
    public void Writes_signature_header_pixels_and_end_chunk()
    {
        var rgba = new byte[] { 255, 0, 0, 255, 0, 255, 0, 128, 0, 0, 255, 255, 1, 2, 3, 4 };
        using var stream = new MemoryStream();

        PngWriter.Write(stream, 2, 2, rgba);
        var png = stream.ToArray();

        Assert.Equal(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }, png[..8]);
        Assert.Equal("IHDR", Encoding.ASCII.GetString(png, 12, 4));
        Assert.Equal(2, BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16)));
        Assert.Equal(2, BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20)));
        Assert.Equal(8, png[24]);   // bit depth
        Assert.Equal(6, png[25]);   // RGBA
        Assert.Equal(new byte[] { 0, 0, 0, 0, 0x49, 0x45, 0x4E, 0x44, 0xAE, 0x42, 0x60, 0x82 }, png[^12..]);

        int idatLength = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(33));
        Assert.Equal("IDAT", Encoding.ASCII.GetString(png, 37, 4));
        using var inflater = new ZLibStream(new MemoryStream(png, 41, idatLength), CompressionMode.Decompress);
        using var pixels = new MemoryStream();
        inflater.CopyTo(pixels);
        Assert.Equal(new byte[] { 0, 255, 0, 0, 255, 0, 255, 0, 128, 0, 0, 0, 255, 255, 1, 2, 3, 4 }, pixels.ToArray());
    }

    [Fact]
    public void Rejects_a_pixel_buffer_of_the_wrong_size() =>
        Assert.Throws<ArgumentException>(() => PngWriter.Write(new MemoryStream(), 2, 2, new byte[8]));
}
