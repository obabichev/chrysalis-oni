using System.Buffers.Binary;
using System.Numerics;
using System.Text;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Formats.Tests.Support;

/// <summary>
/// One synthetic CHAR object. Without <see cref="Alert"/>, <see cref="AlarmGroups"/>, <see cref="Pursuit"/> and
/// <see cref="LostContact"/> the AI fields get recognisable values (alert Lull/Low/Lull/Lull, groups 0x5, pursuit
/// Look/None/None/None, KeepLooking).
/// </summary>
public sealed record CharSpec(uint Id, string ClassName, string Name, Vector3 Position, float FacingDegrees,
    CharacterFlags Flags = CharacterFlags.None, CharacterTeam Team = CharacterTeam.Syndicate, string Weapon = "w1_tap",
    ushort SpareClips = 3, ushort SpareCells = 0, uint AmmoPercentage = 100, CharacterAlert[]? Alert = null,
    uint? AlarmGroups = null, CharacterPursuit[]? Pursuit = null, CharacterLostBehavior? LostContact = null);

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
        Encoding.Latin1.GetBytes(c.Weapon).CopyTo(d, 0x88);
        Encoding.Latin1.GetBytes("you_lose").CopyTo(d, 0xC8 + 32);          // die script
        BinaryPrimitives.WriteInt32LittleEndian(s[0x1C8..], 50);
        BinaryPrimitives.WriteUInt32LittleEndian(s[0x1CC..], (uint)CharacterJob.Patrol);
        BinaryPrimitives.WriteInt16LittleEndian(s[0x1D0..], 4);
        BinaryPrimitives.WriteInt16LittleEndian(s[0x1D2..], -1);
        BinaryPrimitives.WriteInt16LittleEndian(s[0x1D4..], 2);
        BinaryPrimitives.WriteInt16LittleEndian(s[0x1D6..], -1);
        BinaryPrimitives.WriteUInt16LittleEndian(s[0x1D8..], c.SpareClips);    // ammo use
        BinaryPrimitives.WriteUInt16LittleEndian(s[0x1DC..], c.SpareCells);    // energy cell use
        BinaryPrimitives.WriteUInt32LittleEndian(s[0x1F0..], (uint)c.Team);
        BinaryPrimitives.WriteUInt32LittleEndian(s[0x1F4..], c.AmmoPercentage);
        var alert = c.Alert ?? new[] { CharacterAlert.Lull, CharacterAlert.Low, CharacterAlert.Lull, CharacterAlert.Lull };
        for (int i = 0; i < 4; i++) BinaryPrimitives.WriteInt32LittleEndian(s[(0x1F8 + 4 * i)..], (int)alert[i]);
        BinaryPrimitives.WriteUInt32LittleEndian(s[0x208..], c.AlarmGroups ?? 0x5);
        var pursuit = c.Pursuit ?? new[] { CharacterPursuit.Look, CharacterPursuit.None, CharacterPursuit.None, CharacterPursuit.None };
        for (int i = 0; i < 4; i++) BinaryPrimitives.WriteInt32LittleEndian(s[(0x20C + 4 * i)..], (int)pursuit[i]);
        BinaryPrimitives.WriteInt32LittleEndian(s[0x21C..], (int)(c.LostContact ?? CharacterLostBehavior.KeepLooking));
        return d;
    }

    /// <summary>A WEAP object (68 bytes from the type tag): header and the weapon class name.</summary>
    public static byte[] WeaponObject(uint id, string weaponClass, Vector3 position, uint editorFlags = 0)
    {
        var d = new byte[WeaponObjects.Size];
        var s = d.AsSpan();
        BinaryPrimitives.WriteUInt32LittleEndian(s, WeaponObjects.Id.Value);
        BinaryPrimitives.WriteUInt32LittleEndian(s[0x04..], id);
        BinaryPrimitives.WriteUInt32LittleEndian(s[0x08..], editorFlags);
        WriteVector(s, 0x0C, position);
        WriteVector(s, 0x18, new Vector3(0, 90, 0));
        Encoding.Latin1.GetBytes(weaponClass).CopyTo(d, 0x24);
        return d;
    }

    /// <summary>A PWRU object (40 bytes from the type tag): header and the four-letter kind (AMMB, AMME, HYPO, …).</summary>
    public static byte[] PowerUpObject(uint id, string kind, Vector3 position)
    {
        var d = new byte[PowerUpObjects.Size];
        var s = d.AsSpan();
        BinaryPrimitives.WriteUInt32LittleEndian(s, PowerUpObjects.Id.Value);
        BinaryPrimitives.WriteUInt32LittleEndian(s[0x04..], id);
        WriteVector(s, 0x0C, position);
        Encoding.ASCII.GetBytes(kind).CopyTo(d, 0x24);
        return d;
    }

    /// <summary>Adds a BINA named <paramref name="name"/> wrapping an OBJC list of the given objects (data in <paramref name="raw"/>).</summary>
    public static int AddObjects(DatFileBuilder b, RawBlob raw, string name, params byte[][] objects)
    {
        var block = ObjectList(objects);
        return b.Add("BINA", name, new PayloadWriter().At(0x08).Int32(block.Length).UInt32(raw.Add(block)).At(0x20).ToArray());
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
        return AddObjects(b, raw, "BINACJBOCharacter", characters.Select(CharObject).ToArray());
    }

    private static void WriteVector(Span<byte> s, int at, Vector3 v)
    {
        BinaryPrimitives.WriteSingleLittleEndian(s[at..], v.X);
        BinaryPrimitives.WriteSingleLittleEndian(s[(at + 4)..], v.Y);
        BinaryPrimitives.WriteSingleLittleEndian(s[(at + 8)..], v.Z);
    }
}
