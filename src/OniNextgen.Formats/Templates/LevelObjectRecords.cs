using System.Buffers.Binary;
using System.Numerics;
using System.Text;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;

namespace OniNextgen.Formats.Templates;

// The level objects scripts drive (docs/formats/level-objects.md, R-ObjRead). OBJC data is packed: fields after a
// char[63] name sit at odd offsets. Offsets count from the object's type tag, as in ObjcObject.Data.

/// <summary>DOOR flags (level-objects.md §2.1). Only the authored bits; the runtime bits are not read.</summary>
[Flags]
public enum DoorFlags : ushort
{
    None = 0,
    InitialLocked = 0x1, InDoorFrame = 0x4, Manual = 0x10, DoubleDoor = 0x80, Mirror = 0x100, OneWay = 0x200,
    Reverse = 0x400, Jammed = 0x800, InitialOpen = 0x1000,
}

/// <summary>Event types of DOOR, CONS and TRIG event lists (level-objects.md §3.2).</summary>
public enum ObjectEventType : ushort
{
    None, Script, ActivateTurret, DeactivateTurret, ActivateConsole, DeactivateConsole, ActivateAlarm, DeactivateAlarm,
    ActivateTrigger, DeactivateTrigger, LockDoor, UnlockDoor,
}

/// <summary>One event: a script function (type Script) or a target id (the other types).</summary>
public readonly record struct ObjectEvent(ObjectEventType Type, string? Function, int TargetId);

/// <summary>A DOOR object (level-objects.md §2.1): position is the floor point in the middle of the doorway.</summary>
public sealed record DoorObject(uint ObjectId, Vector3 Position, Vector3 Rotation, string ClassName, int DoorId, int KeyId,
    DoorFlags Flags, Vector3 Center, float SquaredActivationRadius, string Texture1, string Texture2,
    IReadOnlyList<ObjectEvent> Events);

/// <summary>CONS flags (level-objects.md §3.1); 0x1/0x2/0x4/0x10 are runtime bits and not read.</summary>
[Flags]
public enum ConsoleFlags : ushort
{
    None = 0,
    InitialActive = 0x8, Punch = 0x20, IsAlarm = 0x40,
}

/// <summary>A CONS object (level-objects.md §3.1): screen textures per state, empty = the class default.</summary>
public sealed record ConsoleObject(uint ObjectId, Vector3 Position, Vector3 Rotation, string ClassName, int ConsoleId,
    ConsoleFlags Flags, string InactiveScreen, string ActiveScreen, string UsedScreen, IReadOnlyList<ObjectEvent> Events);

/// <summary>TRGV flags (level-objects.md §4).</summary>
[Flags]
public enum TriggerVolumeFlags : uint
{
    None = 0,
    EntryOnce = 0x1, InsideOnce = 0x2, ExitOnce = 0x4, EntryDisabled = 0x8, InsideDisabled = 0x10, ExitDisabled = 0x20,
    Disabled = 0x40, PlayerOnly = 0x80,
}

/// <summary>
/// A TRGV object (level-objects.md §4): the box spans <see cref="Corner"/> + [0, Size] along the axes turned by
/// <see cref="Rotation"/> (degrees). Bit t of <see cref="TeamMask"/> admits CHAR team t.
/// </summary>
public sealed record TriggerVolumeObject(uint ObjectId, Vector3 Corner, Vector3 Rotation, string Name, string Entry,
    string Inside, string Exit, uint TeamMask, Vector3 Size, int VolumeId, int ParentId, TriggerVolumeFlags Flags);

/// <summary>A FLAG object (level-objects.md §5.4): a named point; <see cref="Color"/> is B, G, R, A in memory order.</summary>
public sealed record FlagObject(uint ObjectId, Vector3 Position, Vector3 Rotation, uint Color, int FlagId, string Notes)
{
    /// <summary>The facing in radians (rotation about +Y, the CHAR convention).</summary>
    public float Facing => Rotation.Y * MathF.PI / 180f;
}

/// <summary>A FURN object (level-objects.md §5.4): static environment furniture with an optional particle tag prefix.</summary>
public sealed record FurnitureObject(uint ObjectId, Vector3 Position, Vector3 Rotation, string ClassName, string ParticleTag);

/// <summary>A PART object (level-objects.md §5.2): an environment particle; only flag 0x2 (not created at start) persists.</summary>
public sealed record ParticleObject(uint ObjectId, Vector3 Position, Vector3 Rotation, string ClassName, string Tag,
    ushort Flags, Vector2 DecalScale)
{
    public const ushort NotCreatedAtStart = 0x2;

    public bool CreatedAtStart => (Flags & NotCreatedAtStart) == 0;
}

/// <summary>TRIG flags (level-objects.md §7); 0x40 hidden and the other bits are runtime state.</summary>
[Flags]
public enum LaserTriggerFlags : ushort
{
    None = 0,
    InitiallyActive = 0x8, Reverse = 0x10, PingPong = 0x20,
}

/// <summary>A TRIG object (level-objects.md §7): a moving laser beam; <see cref="LaserColor"/> as FLAG colours.</summary>
public sealed record LaserTriggerObject(uint ObjectId, Vector3 Position, Vector3 Rotation, string ClassName, int TriggerId,
    LaserTriggerFlags Flags, uint LaserColor, float StartPosition, float Speed, int EmitterCount, int TimeOn, int TimeOff,
    IReadOnlyList<ObjectEvent> Events);

/// <summary>The flag bits of a TURR object.</summary>
public static class TurretFlags
{
    public const ushort InitialActive = 0x2;
}

/// <summary>A TURR object (level-objects.md §7.2): id, flags (<see cref="TurretFlags"/>) and the targeted team mask (bit = team number).</summary>
public sealed record TurretObject(uint ObjectId, Vector3 Position, Vector3 Rotation, string ClassName, int TurretId,
    ushort Flags, uint TeamMask);

/// <summary>Readers for one OBJC object each; they throw <see cref="OniFormatException"/> on a short or malformed record.</summary>
public static class LevelObjectReaders
{
    public static readonly Tag Door = Tag.Parse("DOOR"), Console = Tag.Parse("CONS"), TriggerVolume = Tag.Parse("TRGV"),
        Flag = Tag.Parse("FLAG"), Furniture = Tag.Parse("FURN"), Particle = Tag.Parse("PART"),
        LaserTrigger = Tag.Parse("TRIG"), Turret = Tag.Parse("TURR");

    /// <summary>Bytes from the type tag to the end of the fixed fields (event lists follow DOOR, CONS and TRIG).</summary>
    public const int DoorSize = 0xF9, ConsoleSize = 0x126, TriggerVolumeSize = 0x15F, FlagSize = 0xAC, FurnitureSize = 0x74,
        ParticleSize = 0x9E, LaserTriggerSize = 0x7B, TurretSize = 0x8F;

    public static DoorObject ReadDoor(ObjcObject o, string context)
    {
        var d = Check(o, Door, DoorSize, context);
        return new DoorObject(o.Id, o.Position, o.Rotation, Text(d, 0x24, 63), U16(d, 0x63), U16(d, 0x65),
            (DoorFlags)U16(d, 0x67), Objc.ReadVector3(d, 0x69), F32(d, 0x75), Text(d, 0x79, 63), Text(d, 0xB8, 63),
            ReadEvents(d, 0xF7, $"{context} DOOR {o.Id}"));
    }

    public static ConsoleObject ReadConsole(ObjcObject o, string context)
    {
        var d = Check(o, Console, ConsoleSize, context);
        return new ConsoleObject(o.Id, o.Position, o.Rotation, Text(d, 0x24, 63), U16(d, 0x63), (ConsoleFlags)U16(d, 0x65),
            Text(d, 0x67, 63), Text(d, 0xA6, 63), Text(d, 0xE5, 63), ReadEvents(d, 0x124, $"{context} CONS {o.Id}"));
    }

    public static TriggerVolumeObject ReadTriggerVolume(ObjcObject o, string context)
    {
        var d = Check(o, TriggerVolume, TriggerVolumeSize, context);
        return new TriggerVolumeObject(o.Id, o.Position, o.Rotation, Text(d, 0x24, 63), Text(d, 0x63, 32),
            Text(d, 0x83, 32), Text(d, 0xA3, 32), U32(d, 0xC3), Objc.ReadVector3(d, 0xC7), I32(d, 0xD3), I32(d, 0xD7),
            (TriggerVolumeFlags)U32(d, 0x15B));
    }

    public static FlagObject ReadFlag(ObjcObject o, string context)
    {
        var d = Check(o, Flag, FlagSize, context);
        return new FlagObject(o.Id, o.Position, o.Rotation, U32(d, 0x24), BinaryPrimitives.ReadInt16LittleEndian(d[0x2A..]),
            Text(d, 0x2C, 128));
    }

    public static FurnitureObject ReadFurniture(ObjcObject o, string context)
    {
        var d = Check(o, Furniture, FurnitureSize, context);
        return new FurnitureObject(o.Id, o.Position, o.Rotation, Text(d, 0x24, 32), Text(d, 0x44, 48));
    }

    public static ParticleObject ReadParticle(ObjcObject o, string context)
    {
        var d = Check(o, Particle, ParticleSize, context);
        return new ParticleObject(o.Id, o.Position, o.Rotation, Text(d, 0x24, 64), Text(d, 0x64, 48), (ushort)U16(d, 0x94),
            new Vector2(F32(d, 0x96), F32(d, 0x9A)));
    }

    public static LaserTriggerObject ReadLaserTrigger(ObjcObject o, string context)
    {
        var d = Check(o, LaserTrigger, LaserTriggerSize, context);
        return new LaserTriggerObject(o.Id, o.Position, o.Rotation, Text(d, 0x24, 63), U16(d, 0x63),
            (LaserTriggerFlags)U16(d, 0x65), U32(d, 0x67), F32(d, 0x6B), F32(d, 0x6F), U16(d, 0x73), U16(d, 0x75),
            U16(d, 0x77), ReadEvents(d, 0x79, $"{context} TRIG {o.Id}"));
    }

    public static TurretObject ReadTurret(ObjcObject o, string context)
    {
        var d = Check(o, Turret, TurretSize, context);
        return new TurretObject(o.Id, o.Position, o.Rotation, Text(d, 0x24, 63), U16(d, 0x63), (ushort)U16(d, 0x65),
            U32(d, 0x8B));
    }

    /// <summary>
    /// An event list (level-objects.md §3.2): uint16 count, then per event a uint16 type and a <c>char[32]</c> function
    /// (Script) or a uint16 target id (types 2–11); None has no payload. Throws when it overruns the data or a type is unknown.
    /// </summary>
    public static IReadOnlyList<ObjectEvent> ReadEvents(ReadOnlySpan<byte> data, int offset, string context)
    {
        Need(data, offset, 2, context);
        int count = U16(data, offset);
        int at = offset + 2;
        var events = new ObjectEvent[count];
        for (int i = 0; i < count; i++)
        {
            Need(data, at, 2, context);
            var type = (ObjectEventType)U16(data, at);
            at += 2;
            if (type == ObjectEventType.Script)
            {
                Need(data, at, 32, context);
                events[i] = new ObjectEvent(type, Text(data, at, 32), 0);
                at += 32;
            }
            else if (type == ObjectEventType.None)
                events[i] = new ObjectEvent(type, null, 0);
            else if (type <= ObjectEventType.UnlockDoor)
            {
                Need(data, at, 2, context);
                events[i] = new ObjectEvent(type, null, U16(data, at));
                at += 2;
            }
            else
                throw new OniFormatException(context, $"event {i} has unknown type {(ushort)type}");
        }
        return events;
    }

    private static ReadOnlySpan<byte> Check(ObjcObject o, Tag type, int size, string context)
    {
        if (o.Type != type) throw new OniFormatException(context, $"object {o.Id} is a {o.Type}, expected {type}");
        if (o.Data.Length < size)
            throw new OniFormatException(context, $"{type} object {o.Id} has {o.Data.Length} bytes, expected at least {size}");
        return o.Data;
    }

    private static void Need(ReadOnlySpan<byte> data, int at, int length, string context)
    {
        if (at < 0 || at + length > data.Length)
            throw new OniFormatException(context, $"event list runs past the record ({data.Length} bytes) at 0x{at:X}");
    }

    private static int U16(ReadOnlySpan<byte> d, int at) => BinaryPrimitives.ReadUInt16LittleEndian(d[at..]);
    private static uint U32(ReadOnlySpan<byte> d, int at) => BinaryPrimitives.ReadUInt32LittleEndian(d[at..]);
    private static int I32(ReadOnlySpan<byte> d, int at) => BinaryPrimitives.ReadInt32LittleEndian(d[at..]);
    private static float F32(ReadOnlySpan<byte> d, int at) => BinaryPrimitives.ReadSingleLittleEndian(d[at..]);

    private static string Text(ReadOnlySpan<byte> d, int at, int length)
    {
        var bytes = d.Slice(at, length);
        int end = bytes.IndexOf((byte)0);
        return Encoding.Latin1.GetString(end < 0 ? bytes : bytes[..end]);
    }
}

/// <summary>The level objects of one level file; <see cref="Issues"/> lists the records that could not be read.</summary>
public sealed record LevelObjectRecords(IReadOnlyList<DoorObject> Doors, IReadOnlyList<ConsoleObject> Consoles,
    IReadOnlyList<TriggerVolumeObject> TriggerVolumes, IReadOnlyList<FlagObject> Flags,
    IReadOnlyList<FurnitureObject> Furniture, IReadOnlyList<ParticleObject> Particles,
    IReadOnlyList<LaserTriggerObject> LaserTriggers, IReadOnlyList<TurretObject> Turrets, IReadOnlyList<LoadIssue> Issues)
{
    public static readonly LevelObjectRecords Empty = new(Array.Empty<DoorObject>(), Array.Empty<ConsoleObject>(),
        Array.Empty<TriggerVolumeObject>(), Array.Empty<FlagObject>(), Array.Empty<FurnitureObject>(),
        Array.Empty<ParticleObject>(), Array.Empty<LaserTriggerObject>(), Array.Empty<TurretObject>(),
        Array.Empty<LoadIssue>());
}

public static class LevelObjectLists
{
    /// <summary>The level BINAs holding each object list (their names repeat the reversed OBJC tag).</summary>
    public const string DoorBinaryName = "BINACJBODoor", ConsoleBinaryName = "BINACJBOConsole",
        TriggerVolumeBinaryName = "BINACJBOTrigger Volume", FlagBinaryName = "BINACJBOFlag",
        FurnitureBinaryName = "BINACJBOFurniture", ParticleBinaryName = "BINACJBOParticle",
        LaserTriggerBinaryName = "BINACJBOTrigger", TurretBinaryName = "BINACJBOTurret";

    /// <summary>
    /// Reads every list in file order (lenient, R-ObjRead): a list that fails to parse is one issue and yields nothing; a
    /// record that fails to read is an issue and is skipped. A missing list is empty.
    /// </summary>
    public static LevelObjectRecords Read(InstanceFile level)
    {
        var issues = new List<LoadIssue>();
        return new LevelObjectRecords(
            ReadList(level, DoorBinaryName, LevelObjectReaders.Door, LevelObjectReaders.ReadDoor, issues),
            ReadList(level, ConsoleBinaryName, LevelObjectReaders.Console, LevelObjectReaders.ReadConsole, issues),
            ReadList(level, TriggerVolumeBinaryName, LevelObjectReaders.TriggerVolume, LevelObjectReaders.ReadTriggerVolume, issues),
            ReadList(level, FlagBinaryName, LevelObjectReaders.Flag, LevelObjectReaders.ReadFlag, issues),
            ReadList(level, FurnitureBinaryName, LevelObjectReaders.Furniture, LevelObjectReaders.ReadFurniture, issues),
            ReadList(level, ParticleBinaryName, LevelObjectReaders.Particle, LevelObjectReaders.ReadParticle, issues),
            ReadList(level, LaserTriggerBinaryName, LevelObjectReaders.LaserTrigger, LevelObjectReaders.ReadLaserTrigger, issues),
            ReadList(level, TurretBinaryName, LevelObjectReaders.Turret, LevelObjectReaders.ReadTurret, issues),
            issues);
    }

    private static IReadOnlyList<T> ReadList<T>(InstanceFile level, string binaryName, Tag type,
        Func<ObjcObject, string, T> read, List<LoadIssue> issues)
    {
        if (!level.TryFind(binaryName, out int index)) return Array.Empty<T>();
        var bina = new InstanceRef(level, index);
        string context = $"{level.FileName} #{index} {bina.Tag} {binaryName}";
        ObjcList list;
        try
        {
            list = Objc.Parse(Bina.ReadData(bina), context);
        }
        catch (OniFormatException ex)
        {
            issues.Add(new LoadIssue(ex.Message));
            return Array.Empty<T>();
        }
        var result = new List<T>();
        foreach (var o in list.Objects)
        {
            try
            {
                result.Add(read(o, context));
            }
            catch (OniFormatException ex)
            {
                issues.Add(new LoadIssue(ex.Message));
            }
        }
        return result;
    }
}
