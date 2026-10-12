using OniNextgen.Formats.Container;

namespace OniNextgen.Formats.Tests.Support;

/// <summary>An in-memory .raw file. Offset 0 means "absent" in TRAM headers, so data starts at 16.</summary>
public sealed class RawBlob
{
    private readonly MemoryStream _bytes = new();

    public RawBlob() => _bytes.Write(new byte[16]);

    public long Length => _bytes.Length;

    /// <summary>Appends bytes and returns their absolute offset.</summary>
    public uint Add(byte[] bytes)
    {
        uint at = (uint)_bytes.Length;
        _bytes.Write(bytes);
        return at;
    }

    public byte[] ToArray() => _bytes.ToArray();

    public RawFile ToRawFile(string fileName = "t.raw") => RawFile.FromBytes(fileName, ToArray());
}
