using System.Buffers.Binary;
using OniNextgen.Formats.Container;

namespace OniNextgen.Formats.Templates;

/// <summary>Binary data wrapper: size at 0x08, .raw offset at 0x0C.</summary>
public sealed record BinaRecord(int DataSize, uint DataOffset);

public static class Bina
{
    public static readonly Tag Id = Tag.Parse("BINA");

    public static BinaRecord Read(InstanceRef instance)
    {
        var r = new InstanceReader(instance, Id);
        return new BinaRecord(r.ReadInt32(0x08), r.ReadUInt32(0x0C));
    }

    /// <summary>The wrapped bytes from the .raw. Their first four bytes are a tag (OBJC, ONIE, PAR3, SABD, TMBD).</summary>
    public static byte[] ReadData(InstanceRef instance)
    {
        var record = Read(instance);
        var file = instance.File.FileName;
        if (record.DataSize < 4)
            throw new OniFormatException(file, $"data size {record.DataSize} is too small", instance.Index, instance.Tag, 0x08);
        var raw = instance.File.Raw ?? throw new OniFormatException(file,
            $"binary data needs {Path.ChangeExtension(file, ".raw")}, which is missing", instance.Index, instance.Tag);
        try
        {
            return raw.Read(record.DataOffset, record.DataSize);
        }
        catch (OniFormatException ex)
        {
            throw new OniFormatException(file, $"binary data: {ex.Message}", instance.Index, instance.Tag, 0x0C, ex);
        }
    }

    /// <summary>The tag in the first four bytes of the data (a little-endian uint32, like instance tags).</summary>
    public static Tag DataTag(ReadOnlySpan<byte> data) => new(BinaryPrimitives.ReadUInt32LittleEndian(data));
}
