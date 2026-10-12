using System.Buffers.Binary;
using System.Numerics;
using System.Text;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Formats.Tests.Support;

/// <summary>One synthetic CHAR object.</summary>
public sealed record CharSpec(uint Id, string ClassName, string Name, Vector3 Position, float FacingDegrees,
    CharacterFlags Flags = CharacterFlags.None, CharacterTeam Team = CharacterTeam.Syndicate);

public static class PlacementPayloads
{
    /// <summary>A CHAR object as stored after its size field (544 bytes); unlisted fields get recognisable values.</summary>
    public static byte[] CharObject(CharSpec c)
    {
        var d = new byte[CharObjects.Size];
        var s = d.AsSpan();
        BinaryPrimitives.WriteUInt32LittleEndian(s, CharObjects.Id.Value);
        BinaryPrimitives.WriteUInt32LittleEndian(s[0x04..], c.Id);
        BinaryPrimitives.WriteUInt32LittleEndian(s[0x08..], 1);
        WriteVector(s, 0x0C, c.Position);
        WriteVector(s, 0x18, new Vector3(180, c.FacingDegrees, 180));   // X and Z are editor noise
        BinaryPrimitives.WriteUInt32LittleEndian(s[0x24..], (uint)c.Flags);
        Encoding.Latin1.GetBytes(c.ClassName).CopyTo(d, 0x28);
        Encoding.Latin1.GetBytes(c.Name).CopyTo(d, 0x68);
        Encoding.Latin1.GetBytes("w1_tap").CopyTo(d, 0x88);
        Encoding.Latin1.GetBytes("you_lose").CopyTo(d, 0xC8 + 32);          // die script
        BinaryPrimitives.WriteInt32LittleEndian(s[0x1C8..], 50);
        BinaryPrimitives.WriteUInt32LittleEndian(s[0x1CC..], (uint)CharacterJob.Patrol);
        BinaryPrimitives.WriteInt16LittleEndian(s[0x1D0..], 4);
        BinaryPrimitives.WriteInt16LittleEndian(s[0x1D2..], -1);
        BinaryPrimitives.WriteInt16LittleEndian(s[0x1D4..], 2);
        BinaryPrimitives.WriteInt16LittleEndian(s[0x1D6..], -1);
        BinaryPrimitives.WriteUInt16LittleEndian(s[0x1D8..], 3);             // ammo use
        BinaryPrimitives.WriteUInt32LittleEndian(s[0x1F0..], (uint)c.Team);
        BinaryPrimitives.WriteUInt32LittleEndian(s[0x1F4..], 100);
        BinaryPrimitives.WriteInt32LittleEndian(s[0x1FC..], (int)CharacterAlert.Low);
        BinaryPrimitives.WriteUInt32LittleEndian(s[0x208..], 0x5);
        BinaryPrimitives.WriteInt32LittleEndian(s[0x20C..], (int)CharacterPursuit.Look);
        BinaryPrimitives.WriteInt32LittleEndian(s[0x21C..], (int)CharacterLostBehavior.KeepLooking);
        return d;
    }

    /// <summary>An OBJC block: tag, size, version 39, size-prefixed objects, terminator.</summary>
    public static byte[] ObjectList(params byte[][] objects)
    {
        var body = new MemoryStream();
        foreach (var o in objects)
        {
            body.Write(BitConverter.GetBytes(o.Length));
            body.Write(o);
        }
        body.Write(BitConverter.GetBytes(0));
        var block = new MemoryStream();
        block.Write(BitConverter.GetBytes(Objc.Id.Value));
        block.Write(BitConverter.GetBytes((uint)(4 + body.Length)));
        block.Write(BitConverter.GetBytes(39u));
        block.Write(body.ToArray());
        return block.ToArray();
    }

    /// <summary>Adds BINACJBOCharacter wrapping an OBJC list of the given characters (data in <paramref name="raw"/>).</summary>
    public static int AddCharacters(DatFileBuilder b, RawBlob raw, params CharSpec[] characters)
    {
        var block = ObjectList(characters.Select(CharObject).ToArray());
        return b.Add("BINA", "BINACJBOCharacter",
            new PayloadWriter().At(0x08).Int32(block.Length).UInt32(raw.Add(block)).At(0x20).ToArray());
    }

    private static void WriteVector(Span<byte> s, int at, Vector3 v)
    {
        BinaryPrimitives.WriteSingleLittleEndian(s[at..], v.X);
        BinaryPrimitives.WriteSingleLittleEndian(s[(at + 4)..], v.Y);
        BinaryPrimitives.WriteSingleLittleEndian(s[(at + 8)..], v.Z);
    }
}
