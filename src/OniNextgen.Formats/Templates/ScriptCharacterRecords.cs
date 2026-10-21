using System.Buffers.Binary;
using System.Numerics;
using System.Text;
using OniNextgen.Formats.Container;

namespace OniNextgen.Formats.Templates;

// The objects script control reads about characters (docs/formats/scripted-characters.md §2–§4, §8.1, §9.3, §10.2):
// patrol paths (PATR), neutral behaviours (NEUT), legacy setups (AISA) and the corpse array (CRSA). OBJC offsets count
// from the object's type tag; instance offsets include the 8-byte instance header.

/// <summary>The eight CHAR (and AISA) script function names, in stored order; empty = none (scripted-characters.md §2).</summary>
public sealed record CharacterScripts(string Spawn, string Die, string Combat, string Alarm, string Hurt, string Defeated,
    string OutOfAmmo, string NoPath)
{
    public static readonly CharacterScripts None = new("", "", "", "", "", "", "", "");

    /// <summary>From the eight names in stored order.</summary>
    public static CharacterScripts From(IReadOnlyList<string> names) =>
        names.Count != 8
            ? throw new ArgumentException($"expected 8 script names, got {names.Count}", nameof(names))
            : new(names[0], names[1], names[2], names[3], names[4], names[5], names[6], names[7]);
}

/// <summary>
/// PATR point types (scripted-characters.md §4), named by behaviour: 19 walks to a flag, faces it and looks around (a
/// guard); 20 starts <c>patrolscriptNNNN</c> and moves on; 21 runs it and waits (OniSplit's names for 20/21 are swapped).
/// </summary>
public enum PathPointType
{
    MoveToFlag, Stop, Pause, LookAtFlag, LookAtPoint, MoveAndFaceFlag, Loop, MovementMode, MoveToPoint, LockFacing,
    MoveThroughFlag, MoveThroughPoint, StopLooking, FreeFacing, GlanceAtFlagFor, MoveNearFlag, LoopFrom, Scan,
    StopScanning, Guard, StartScript, WaitScript, IgnorePlayer, FaceToFlagAndFire,
}

/// <summary>Movement modes of PATR type 7 and <c>ai2_setmovementmode</c> (scripted-characters.md §4).</summary>
public enum PathMovementMode
{
    ByAlertLevel, Stop, Crouch, Creep, WalkNoAim, Walk, RunNoAim, Run,
}

/// <summary>
/// One path point. Which fields are set depends on <see cref="Type"/>: a flag id (−1 none), frames (Pause, Glance,
/// Scan, Guard, FaceToFlagAndFire), a distance (MoveThrough*, MoveNear), an angle in degrees (Scan, Guard, the fire
/// spread), a point (the *Point types) and a value (movement mode, facing, loop index, script number, ignore-player flag).
/// </summary>
public readonly record struct PathPoint(PathPointType Type, int Flag = -1, int Frames = 0, float Distance = 0, float Angle = 0,
    Vector3 Point = default, int Value = 0);

/// <summary>A patrol path (PATR): <see cref="PatrolId"/> is what CHAR jobs refer to; scripts use <see cref="Name"/>.</summary>
public sealed record PatrolPath(uint ObjectId, string Name, int PatrolId, bool ReturnToNearest, IReadOnlyList<PathPoint> Points);

/// <summary>NEUT flags (scripted-characters.md §8.1).</summary>
[Flags]
public enum NeutralFlags : uint
{
    None = 0,
    NoResume = 0x1, NoResumeAfterGive = 0x2, Uninterruptible = 0x4,
}

/// <summary>One NEUT dialogue line: flags (1 player speaks, 2 give items, 4/8 animations once), animation types, speech.</summary>
public readonly record struct NeutralLine(ushort Flags, short Animation, short OtherAnimation, string Speech)
{
    public bool PlayerSpeaks => (Flags & 0x1) != 0;
    public bool GivesItems => (Flags & 0x2) != 0;
}

/// <summary>
/// A neutral behaviour (NEUT, scripted-characters.md §8.1): ranges in units; <see cref="AfterTalk"/> is the BSL function
/// run when the talk ends; <see cref="RewardOther"/> bits 1 shield, 2 cloak, 4 LSI.
/// </summary>
public sealed record NeutralBehavior(uint ObjectId, string Name, int NeutralId, NeutralFlags Flags, float TriggerRange,
    float TalkRange, float FollowRange, float EnemyRange, string TriggerSpeech, string AbortSpeech, string EnemySpeech,
    string AfterTalk, string RewardWeapon, int RewardClips, int RewardCells, int RewardHypos, int RewardOther,
    IReadOnlyList<NeutralLine> Lines);

/// <summary>
/// A legacy character setup (AISA entry, scripted-characters.md §9.3) that <c>chr_create</c> creates at its flag.
/// Class and weapon names exclude the ONCC/ONWC prefixes; an absent weapon is empty.
/// </summary>
public sealed record LegacySetup(string Name, int ScriptId, int FlagId, ushort Flags, CharacterTeam Team, string ClassName,
    CharacterScripts Scripts, string Weapon, int Ammo);

/// <summary>
/// A pre-placed corpse (CRSA, scripted-characters.md §10.2): its class, the stored name (a file name in vanilla, empty in
/// AE), the pelvis position and the 19 body-part matrices in level space (rotation × the class's scale, then the
/// part's origin); <see cref="BonePose"/> is null when the record holds no pose.
/// </summary>
public sealed record CorpseSlot(string ClassName, string Name, Vector3 Position, Matrix4x4[]? BonePose);

/// <summary>The level's corpse ring: <see cref="Slots"/> in all, the first <see cref="Placed"/> pre-placed.</summary>
public sealed record CorpseArray(int Slots, IReadOnlyList<CorpseSlot> Placed)
{
    public static readonly CorpseArray Empty = new(0, Array.Empty<CorpseSlot>());

    /// <summary>Slots left for characters that die during play.</summary>
    public int Dynamic => Slots - Placed.Count;
}

public static class ScriptCharacterReaders
{
    public static readonly Tag Path = Tag.Parse("PATR"), Neutral = Tag.Parse("NEUT");
    public static readonly Tag LegacySetups = Tag.Parse("AISA"), Corpses = Tag.Parse("CRSA");

    /// <summary>Bytes from the type tag to the first path point / to the first dialogue line.</summary>
    public const int PathHeaderSize = 0x4C, NeutralHeaderSize = 0x100;

    /// <summary>Bytes per NEUT dialogue line, AISA entry and CRSA slot.</summary>
    public const int NeutralLineSize = 40, LegacySetupSize = 352, CorpseSize = 1100;

    /// <summary>Body parts per corpse pose.</summary>
    public const int CorpseBones = 19;

    /// <summary>
    /// Reads a PATR object: points in stored order with their payloads (unaligned). The object must end with its last
    /// point plus at most 3 zero bytes of padding; anything else is a format error.
    /// </summary>
    public static PatrolPath ReadPath(ObjcObject o, string context)
    {
        var d = Check(o, Path, PathHeaderSize, context);
        int count = I32(d, 0x44);
        if (count < 0) throw new OniFormatException(context, $"PATR object {o.Id} has {count} points");
        var points = new List<PathPoint>(count);
        int at = PathHeaderSize;
        for (int i = 0; i < count; i++)
        {
            Need(d, at, 4, o, context);
            var type = (PathPointType)I32(d, at);
            at += 4;
            int size = PointSize(type)
                ?? throw new OniFormatException(context, $"PATR object {o.Id} point {i} has unknown type {(int)type}");
            Need(d, at, size, o, context);
            points.Add(ReadPoint(type, d.Slice(at, size)));
            at += size;
        }
        int left = d.Length - at;
        if (left > 3 || d[at..].IndexOfAnyExcept((byte)0) >= 0)
            throw new OniFormatException(context, $"PATR object {o.Id} has {left} unread bytes after its {count} points");
        return new PatrolPath(o.Id, Text(d, 0x24, 32), I16(d, 0x48), I16(d, 0x4A) != 0, points);
    }

    /// <summary>Payload bytes of each point type (scripted-characters.md §4); null for an unknown type.</summary>
    public static int? PointSize(PathPointType type) => type switch
    {
        PathPointType.Stop or PathPointType.Loop or PathPointType.StopLooking or PathPointType.FreeFacing
            or PathPointType.StopScanning => 0,
        PathPointType.IgnorePlayer => 1,
        PathPointType.MoveToFlag or PathPointType.LookAtFlag or PathPointType.MoveAndFaceFlag or PathPointType.StartScript
            or PathPointType.WaitScript => 2,
        PathPointType.Pause or PathPointType.MovementMode or PathPointType.LockFacing or PathPointType.LoopFrom => 4,
        PathPointType.MoveThroughFlag or PathPointType.MoveNearFlag or PathPointType.GlanceAtFlagFor or PathPointType.Scan => 6,
        PathPointType.Guard or PathPointType.FaceToFlagAndFire => 8,
        PathPointType.LookAtPoint or PathPointType.MoveToPoint => 12,
        PathPointType.MoveThroughPoint => 16,
        _ => null,
    };

    private static PathPoint ReadPoint(PathPointType type, ReadOnlySpan<byte> p) => type switch
    {
        PathPointType.MoveToFlag or PathPointType.LookAtFlag or PathPointType.MoveAndFaceFlag => new(type, Flag: I16(p, 0)),
        PathPointType.Pause => new(type, Frames: I32(p, 0)),
        PathPointType.MovementMode or PathPointType.LockFacing or PathPointType.LoopFrom => new(type, Value: I32(p, 0)),
        PathPointType.StartScript or PathPointType.WaitScript => new(type, Value: I16(p, 0)),
        PathPointType.IgnorePlayer => new(type, Value: p[0]),
        PathPointType.MoveThroughFlag or PathPointType.MoveNearFlag => new(type, Flag: I16(p, 0), Distance: F32(p, 2)),
        PathPointType.GlanceAtFlagFor => new(type, Flag: I16(p, 0), Frames: I32(p, 2)),
        PathPointType.Scan => new(type, Frames: I16(p, 0), Angle: F32(p, 2)),
        // A guard stores its frames first, then the flag (§4 "payload byte order").
        PathPointType.Guard => new(type, Flag: I16(p, 2), Frames: I16(p, 0), Angle: F32(p, 4)),
        PathPointType.FaceToFlagAndFire => new(type, Flag: I16(p, 0), Frames: I16(p, 2), Angle: F32(p, 4)),
        PathPointType.LookAtPoint or PathPointType.MoveToPoint => new(type, Point: Objc.ReadVector3(p, 0)),
        PathPointType.MoveThroughPoint => new(type, Point: Objc.ReadVector3(p, 0), Distance: F32(p, 12)),
        _ => new(type),
    };

    /// <summary>Reads a NEUT object: 0x100 bytes of parameters, then 40 bytes per dialogue line.</summary>
    public static NeutralBehavior ReadNeutral(ObjcObject o, string context)
    {
        var d = Check(o, Neutral, NeutralHeaderSize, context);
        int count = I16(d, 0x46);
        if (count < 0 || NeutralHeaderSize + count * NeutralLineSize > d.Length)
            throw new OniFormatException(context, $"NEUT object {o.Id}: {count} lines do not fit in {d.Length} bytes");
        var lines = new NeutralLine[count];
        for (int i = 0; i < count; i++)
        {
            int at = NeutralHeaderSize + i * NeutralLineSize;
            lines[i] = new NeutralLine(U16(d, at), I16(d, at + 4), I16(d, at + 6), Text(d, at + 8, 32));
        }
        return new NeutralBehavior(o.Id, Text(d, 0x24, 32), I16(d, 0x44), (NeutralFlags)U32(d, 0x48),
            F32(d, 0x4C), F32(d, 0x50), F32(d, 0x54), F32(d, 0x58), Text(d, 0x5C, 32), Text(d, 0x7C, 32),
            Text(d, 0x9C, 32), Text(d, 0xBC, 32), Text(d, 0xDC, 32), d[0xFC], d[0xFD], d[0xFE], d[0xFF], lines);
    }

    /// <summary>
    /// Reads an AISA instance: a uint16 count at 0x1E, then 352-byte entries from 0x20 (name, script id, flag id, flags,
    /// team, ONCC link, 36 bytes, 8 script names, ONWC link, ammo, 10 bytes). Links are named, not followed.
    /// </summary>
    public static IReadOnlyList<LegacySetup> ReadLegacySetups(InstanceRef aisa, LevelFiles files)
    {
        var r = new InstanceReader(aisa, LegacySetups);
        int count = r.ReadArrayCount16(0x1E, 0x20, LegacySetupSize);
        var result = new List<LegacySetup>(count);
        for (int i = 0; i < count; i++)
        {
            int at = 0x20 + i * LegacySetupSize;
            var scripts = new string[8];
            for (int s = 0; s < 8; s++) scripts[s] = r.ReadFixedString(at + 0x50 + s * 32, 32);
            result.Add(new LegacySetup(r.ReadFixedString(at, 32), (short)r.ReadUInt16(at + 0x20), (short)r.ReadUInt16(at + 0x22),
                r.ReadUInt16(at + 0x24), (CharacterTeam)r.ReadUInt16(at + 0x26), LinkName(aisa, files, r.ReadInt32(at + 0x28)),
                CharacterScripts.From(scripts), LinkName(aisa, files, r.ReadInt32(at + 0x150)), (short)r.ReadUInt16(at + 0x154)));
        }
        return result;
    }

    /// <summary>
    /// Reads a CRSA instance: fixed (pre-placed) count at 0x14, used count at 0x18, the slot count at 0x1C, then
    /// 1,100-byte slots from 0x20 (160-byte name, ONCC link, 19 × 4×3 matrices, a bounding box). The first fixed-count
    /// slots are the pre-placed corpses.
    /// </summary>
    public static CorpseArray ReadCorpses(InstanceRef crsa, LevelFiles files)
    {
        var r = new InstanceReader(crsa, Corpses);
        int fixedCount = r.ReadInt32(0x14);
        int slots = r.ReadArrayCount(0x1C, 0x20, CorpseSize);
        if (fixedCount < 0 || fixedCount > slots) throw r.Error(0x14, $"{fixedCount} pre-placed corpses in {slots} slots");
        var placed = new List<CorpseSlot>(fixedCount);
        for (int i = 0; i < fixedCount; i++)
        {
            int at = 0x20 + i * CorpseSize;
            int classLink = r.ReadInt32(at + 0xA0);
            Matrix4x4[]? pose = null;
            if (classLink != 0)
            {
                pose = new Matrix4x4[CorpseBones];
                for (int b = 0; b < CorpseBones; b++) pose[b] = Oban.ReadMatrix4x3(r, at + 0xA4 + b * 48);
            }
            placed.Add(new CorpseSlot(LinkName(crsa, files, classLink), r.ReadFixedString(at, 160),
                pose is null ? Vector3.Zero : pose[0].Translation, pose));
        }
        return new CorpseArray(slots, placed);
    }

    /// <summary>The linked instance's name without its 4-letter tag prefix; empty for no link.</summary>
    private static string LinkName(InstanceRef from, LevelFiles files, int link)
    {
        var name = files.LinkedDescriptor(from, link)?.Name;
        return name is null ? "" : name.Length > 4 ? name[4..] : "";
    }

    private static ReadOnlySpan<byte> Check(ObjcObject o, Tag type, int size, string context)
    {
        if (o.Type != type) throw new OniFormatException(context, $"object {o.Id} is a {o.Type}, expected {type}");
        if (o.Data.Length < size)
            throw new OniFormatException(context, $"{type} object {o.Id} has {o.Data.Length} bytes, expected at least {size}");
        return o.Data;
    }

    private static void Need(ReadOnlySpan<byte> d, int at, int length, ObjcObject o, string context)
    {
        if (at + length > d.Length)
            throw new OniFormatException(context, $"{o.Type} object {o.Id} runs past its {d.Length} bytes at 0x{at:X}");
    }

    private static short I16(ReadOnlySpan<byte> d, int at) => BinaryPrimitives.ReadInt16LittleEndian(d[at..]);
    private static ushort U16(ReadOnlySpan<byte> d, int at) => BinaryPrimitives.ReadUInt16LittleEndian(d[at..]);
    private static int I32(ReadOnlySpan<byte> d, int at) => BinaryPrimitives.ReadInt32LittleEndian(d[at..]);
    private static uint U32(ReadOnlySpan<byte> d, int at) => BinaryPrimitives.ReadUInt32LittleEndian(d[at..]);
    private static float F32(ReadOnlySpan<byte> d, int at) => BinaryPrimitives.ReadSingleLittleEndian(d[at..]);

    private static string Text(ReadOnlySpan<byte> d, int at, int length)
    {
        var bytes = d.Slice(at, length);
        int end = bytes.IndexOf((byte)0);
        return Encoding.Latin1.GetString(end < 0 ? bytes : bytes[..end]);
    }
}
