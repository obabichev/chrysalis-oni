using System.Buffers.Binary;
using System.Numerics;
using OniNextgen.Formats.Container;

namespace OniNextgen.Formats.Templates;

/// <summary>
/// One object of an OBJC list. <see cref="Data"/> holds the object's bytes starting at its type tag (offset 0 in the
/// tables of docs/formats/characters.md); position in raw Oni units, rotation in degrees about X, Y, Z.
/// </summary>
public sealed record ObjcObject(Tag Type, uint Id, uint EditorFlags, Vector3 Position, Vector3 Rotation, byte[] Data);

public sealed record ObjcList(uint Version, IReadOnlyList<ObjcObject> Objects);

/// <summary>Object list inside a BINA: tag, size, version, then size-prefixed objects ended by a size of 0.</summary>
public static class Objc
{
    public static readonly Tag Id = Tag.Parse("OBJC");
    public const int ObjectHeaderSize = 0x24;

    public static ObjcList Parse(byte[] block, string context)
    {
        var span = block.AsSpan();
        if (block.Length < 0x10 || Bina.DataTag(span) != Id)
            throw new OniFormatException(context, "binary data is not an OBJC object list");
        uint declared = BinaryPrimitives.ReadUInt32LittleEndian(span[4..]);
        if (declared + 8L > block.Length)
            throw new OniFormatException(context, $"OBJC size {declared} exceeds the data ({block.Length} bytes)");
        uint version = BinaryPrimitives.ReadUInt32LittleEndian(span[8..]);

        var objects = new List<ObjcObject>();
        int at = 0x0C;
        while (true)
        {
            if (at + 4 > block.Length) throw new OniFormatException(context, $"OBJC object list has no terminator (offset 0x{at:X})");
            int size = BinaryPrimitives.ReadInt32LittleEndian(span[at..]);
            if (size == 0) break;
            if (size < ObjectHeaderSize || at + 4L + size > block.Length)
                throw new OniFormatException(context, $"OBJC object at 0x{at:X}: size {size} does not fit");
            var o = span.Slice(at + 4, size);
            objects.Add(new ObjcObject(
                new Tag(BinaryPrimitives.ReadUInt32LittleEndian(o)),
                BinaryPrimitives.ReadUInt32LittleEndian(o[4..]),
                BinaryPrimitives.ReadUInt32LittleEndian(o[8..]),
                ReadVector3(o, 0x0C), ReadVector3(o, 0x18), o.ToArray()));
            at += 4 + size;
        }
        return new ObjcList(version, objects);
    }

    internal static Vector3 ReadVector3(ReadOnlySpan<byte> s, int at) => new(
        BinaryPrimitives.ReadSingleLittleEndian(s[at..]), BinaryPrimitives.ReadSingleLittleEndian(s[(at + 4)..]),
        BinaryPrimitives.ReadSingleLittleEndian(s[(at + 8)..]));
}
