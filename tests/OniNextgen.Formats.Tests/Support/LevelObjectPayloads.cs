using System.Buffers.Binary;
using System.Numerics;
using System.Text;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Formats.Tests.Support;

/// <summary>
/// Synthetic OBJC level objects (docs/formats/level-objects.md), as stored after their size field and padded to 4 bytes;
/// add them to a level with <see cref="PlacementPayloads.AddObjects"/> under the <see cref="LevelObjectLists"/> names.
/// </summary>
public static class LevelObjectPayloads
{
    public static byte[] Door(uint id, int doorId, string className, Vector3 position, DoorFlags flags, Vector3 center,
        float squaredRadius = 900, string texture1 = "", string texture2 = "", params ObjectEvent[] events)
    {
        var d = Object(LevelObjectReaders.Door, id, position, new Vector3(0, 90, 0), LevelObjectReaders.DoorSize - 2);
        Text(d, 0x24, className);
        U16(d, 0x63, doorId);
        U16(d, 0x65, 0);
        U16(d, 0x67, (int)flags);
        Vec(d, 0x69, center);
        BinaryPrimitives.WriteSingleLittleEndian(d.AsSpan(0x75), squaredRadius);
        Text(d, 0x79, texture1);
        Text(d, 0xB8, texture2);
        return Pad(d.Concat(Events(events)));
    }

    public static byte[] Console(uint id, int consoleId, string className, Vector3 position, float rotationY,
        ConsoleFlags flags, string inactive, string active, string used, params ObjectEvent[] events)
    {
        var d = Object(LevelObjectReaders.Console, id, position, new Vector3(0, rotationY, 0), LevelObjectReaders.ConsoleSize - 2);
        Text(d, 0x24, className);
        U16(d, 0x63, consoleId);
        U16(d, 0x65, (int)flags);
        Text(d, 0x67, inactive);
        Text(d, 0xA6, active);
        Text(d, 0xE5, used);
        return Pad(d.Concat(Events(events)));
    }

    public static byte[] TriggerVolume(uint id, int volumeId, string name, Vector3 corner, Vector3 size,
        TriggerVolumeFlags flags, string entry = "", string inside = "", string exit = "", uint teamMask = 0xFFFFFFFF,
        int parentId = 0)
    {
        var d = Object(LevelObjectReaders.TriggerVolume, id, corner, Vector3.Zero, LevelObjectReaders.TriggerVolumeSize);
        Text(d, 0x24, name);
        Text(d, 0x63, entry);
        Text(d, 0x83, inside);
        Text(d, 0xA3, exit);
        BinaryPrimitives.WriteUInt32LittleEndian(d.AsSpan(0xC3), teamMask);
        Vec(d, 0xC7, size);
        BinaryPrimitives.WriteInt32LittleEndian(d.AsSpan(0xD3), volumeId);
        BinaryPrimitives.WriteInt32LittleEndian(d.AsSpan(0xD7), parentId);
        BinaryPrimitives.WriteUInt32LittleEndian(d.AsSpan(0x15B), (uint)flags);
        return Pad(d);
    }

    public static byte[] Flag(uint id, int flagId, Vector3 position, float rotationY, uint color = 0xFF00FF00, string notes = "")
    {
        var d = Object(LevelObjectReaders.Flag, id, position, new Vector3(0, rotationY, 0), LevelObjectReaders.FlagSize);
        BinaryPrimitives.WriteUInt32LittleEndian(d.AsSpan(0x24), color);
        d[0x28] = (byte)'0';
        d[0x29] = (byte)'2';
        BinaryPrimitives.WriteInt16LittleEndian(d.AsSpan(0x2A), (short)flagId);
        Text(d, 0x2C, notes);
        return Pad(d);
    }

    public static byte[] Particle(uint id, string className, string tag, Vector3 position, ushort flags,
        Vector2? decalScale = null)
    {
        var d = Object(LevelObjectReaders.Particle, id, position, new Vector3(90, 0, 0), LevelObjectReaders.ParticleSize);
        Text(d, 0x24, className);
        Text(d, 0x64, tag);
        U16(d, 0x94, flags);
        var scale = decalScale ?? Vector2.One;
        BinaryPrimitives.WriteSingleLittleEndian(d.AsSpan(0x96), scale.X);
        BinaryPrimitives.WriteSingleLittleEndian(d.AsSpan(0x9A), scale.Y);
        return Pad(d);
    }

    /// <summary>An event list: uint16 count, then type and a char[32] function (Script) or a uint16 target.</summary>
    public static byte[] Events(params ObjectEvent[] events)
    {
        var s = new MemoryStream();
        s.Write(BitConverter.GetBytes((ushort)events.Length));
        foreach (var e in events)
        {
            s.Write(BitConverter.GetBytes((ushort)e.Type));
            if (e.Type == ObjectEventType.Script)
            {
                var name = new byte[32];
                Encoding.Latin1.GetBytes(e.Function ?? "").CopyTo(name, 0);
                s.Write(name);
            }
            else if (e.Type != ObjectEventType.None)
                s.Write(BitConverter.GetBytes((ushort)e.TargetId));
        }
        return s.ToArray();
    }

    /// <summary>The 0x24-byte object header followed by zeros up to <paramref name="size"/> bytes.</summary>
    public static byte[] Object(Tag type, uint id, Vector3 position, Vector3 rotation, int size)
    {
        var d = new byte[size];
        BinaryPrimitives.WriteUInt32LittleEndian(d, type.Value);
        BinaryPrimitives.WriteUInt32LittleEndian(d.AsSpan(0x04), id);
        BinaryPrimitives.WriteUInt32LittleEndian(d.AsSpan(0x08), 0x8);
        Vec(d, 0x0C, position);
        Vec(d, 0x18, rotation);
        return d;
    }

    private static byte[] Pad(IEnumerable<byte> bytes)
    {
        var list = bytes.ToList();
        while (list.Count % 4 != 0) list.Add(0);
        return list.ToArray();
    }

    private static void Text(byte[] d, int at, string text) => Encoding.Latin1.GetBytes(text).CopyTo(d, at);
    private static void U16(byte[] d, int at, int value) => BinaryPrimitives.WriteUInt16LittleEndian(d.AsSpan(at), (ushort)value);

    private static void Vec(byte[] d, int at, Vector3 v)
    {
        BinaryPrimitives.WriteSingleLittleEndian(d.AsSpan(at), v.X);
        BinaryPrimitives.WriteSingleLittleEndian(d.AsSpan(at + 4), v.Y);
        BinaryPrimitives.WriteSingleLittleEndian(d.AsSpan(at + 8), v.Z);
    }
}
