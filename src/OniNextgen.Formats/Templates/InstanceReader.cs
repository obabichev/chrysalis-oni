using System.Buffers.Binary;
using System.Numerics;
using System.Text;
using OniNextgen.Formats.Container;

namespace OniNextgen.Formats.Templates;

/// <summary>Bounds-checked reads from one instance. Offsets count from the instance start (8-byte header included).</summary>
public readonly ref struct InstanceReader
{
    private readonly ReadOnlySpan<byte> _data;
    private readonly InstanceRef _instance;

    public InstanceReader(InstanceRef instance, Tag expected)
    {
        if (instance.Tag != expected)
            throw new OniFormatException(instance.File.FileName, $"expected {expected}, found {instance.Tag}",
                instance.Index, instance.Tag);
        if (instance.Descriptor.IsPlaceholder)
            throw new OniFormatException(instance.File.FileName, "placeholder has no data; resolve it first",
                instance.Index, instance.Tag);
        _instance = instance;
        _data = instance.Data;
    }

    public int Size => _data.Length;

    public int ReadInt32(int offset) => BinaryPrimitives.ReadInt32LittleEndian(Slice(offset, 4));
    public uint ReadUInt32(int offset) => BinaryPrimitives.ReadUInt32LittleEndian(Slice(offset, 4));
    public ushort ReadUInt16(int offset) => BinaryPrimitives.ReadUInt16LittleEndian(Slice(offset, 2));
    public byte ReadByte(int offset) => Slice(offset, 1)[0];
    public float ReadSingle(int offset) => BinaryPrimitives.ReadSingleLittleEndian(Slice(offset, 4));
    public Vector2 ReadVector2(int offset) => new(ReadSingle(offset), ReadSingle(offset + 4));
    public Vector3 ReadVector3(int offset) => new(ReadSingle(offset), ReadSingle(offset + 4), ReadSingle(offset + 8));

    public string ReadFixedString(int offset, int length)
    {
        var bytes = Slice(offset, length);
        int end = bytes.IndexOf((byte)0);
        return Encoding.Latin1.GetString(end < 0 ? bytes : bytes[..end]);
    }

    /// <summary>Reads an int32 element count and checks that count × elementSize fits after dataOffset.</summary>
    public int ReadArrayCount(int countOffset, int dataOffset, int elementSize)
    {
        int count = ReadInt32(countOffset);
        if (count < 0 || dataOffset + (long)count * elementSize > _data.Length)
            throw Error(countOffset,
                $"array of {count} x {elementSize} bytes at 0x{dataOffset:X} exceeds instance size {_data.Length}");
        return count;
    }

    /// <summary>Like <see cref="ReadArrayCount"/>, for arrays whose count is a uint16 (TRGA, TRTA, TRIA, TRMA, TRSC).</summary>
    public int ReadArrayCount16(int countOffset, int dataOffset, int elementSize)
    {
        int count = ReadUInt16(countOffset);
        if (dataOffset + (long)count * elementSize > _data.Length)
            throw Error(countOffset,
                $"array of {count} x {elementSize} bytes at 0x{dataOffset:X} exceeds instance size {_data.Length}");
        return count;
    }

    public OniFormatException Error(int offset, string message) =>
        new(_instance.File.FileName, message, _instance.Index, _instance.Tag, offset);

    private ReadOnlySpan<byte> Slice(int offset, int length)
    {
        if (offset < 0 || offset + length > _data.Length)
            throw Error(offset, $"read of {length} bytes beyond instance size {_data.Length}");
        return _data.Slice(offset, length);
    }
}
