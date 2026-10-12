using Microsoft.Win32.SafeHandles;

namespace OniNextgen.Formats.Container;

/// <summary>Random read access to a .raw file without loading it (AE level0_Final.raw is ~170 MB). Thread-safe.</summary>
public sealed class RawFile : IDisposable
{
    private readonly SafeFileHandle? _handle;
    private readonly byte[]? _bytes;

    private RawFile(string fileName, SafeFileHandle? handle, byte[]? bytes, long length)
    {
        FileName = fileName;
        _handle = handle;
        _bytes = bytes;
        Length = length;
    }

    public string FileName { get; }
    public long Length { get; }

    public static RawFile Open(string path)
    {
        var handle = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        return new RawFile(Path.GetFileName(path), handle, null, RandomAccess.GetLength(handle));
    }

    public static RawFile FromBytes(string fileName, byte[] bytes) => new(fileName, null, bytes, bytes.Length);

    public byte[] Read(long offset, int count)
    {
        if (offset < 0 || count < 0 || offset + count > Length)
            throw new OniFormatException(FileName,
                $"read of {count} bytes exceeds file length 0x{Length:X}", offset: offset);

        var buffer = new byte[count];
        if (_bytes is not null)
        {
            _bytes.AsSpan((int)offset, count).CopyTo(buffer);
            return buffer;
        }

        int done = 0;
        while (done < count)
        {
            int n = RandomAccess.Read(_handle!, buffer.AsSpan(done), offset + done);
            if (n == 0) throw new OniFormatException(FileName, "unexpected end of file", offset: offset + done);
            done += n;
        }
        return buffer;
    }

    public void Dispose() => _handle?.Dispose();
}
