using System.Buffers.Binary;
using System.Numerics;
using System.Text;
using OniNextgen.Formats.Container;

namespace OniNextgen.Formats.Templates;

/// <summary>First/farthest attack extent summary in the TRAM header (32 bytes at 0xF4 and 0x114).</summary>
public sealed record TramExtentInfo(ushort Frame, byte AttackIndex, byte FrameOffset,
    float PelvisX, float PelvisZ, float PelvisY, float Length, float MinY, float MaxY, float Angle);

/// <summary>Absolute .raw offsets (0 = absent) and element counts of the variable-length TRAM parts.</summary>
public sealed record TramParts(
    uint Heights, uint Velocities, uint Attacks, uint SelfDamage, uint MotionBlur, uint Shortcuts, uint Throw,
    uint Footsteps, uint Particles, uint Positions, uint Rotations, uint Sounds, uint Extents,
    int AttackCount, int SelfDamageCount, int MotionBlurCount, int ShortcutCount, int FootstepCount,
    int ParticleCount, int SoundCount, int ExtentCount);

/// <summary>Everything in the TRAM's .dat part (docs/formats/animations.md, "TRAM header"). Link fields hold raw links.</summary>
public sealed record TramHeader(
    AnimationFlags Flags, int[] DirectAnimations, BoneMask UsedBones, BoneMask ReplacedBones,
    float FinalRotation, AnimationDirection Direction, ushort Vocalization,
    float AttackMaxReach, float AttackMinY, float AttackMaxY, float[] AttackRing,
    TramExtentInfo FirstExtent, TramExtentInfo FarthestExtent, string ImpactParticle,
    ushort HardPause, ushort SoftPause, ushort FrameRate, ushort KeySize,
    AnimationType Type, AnimationType AimingType, AnimationState FromState, AnimationState ToState,
    ushort BoneCount, ushort FrameCount, ushort Duration, AnimationVarient Varient,
    ushort AtomicStart, ushort AtomicEnd, ushort EndInterpolation, ushort MaxInterpolation, ushort ActionFrame,
    ushort FirstLevel, byte InvulnerableStart, byte InvulnerableEnd, TramParts Parts)
{
    public bool IsOverlay => (Flags & AnimationFlags.Overlay) != 0;
}

/// <summary>
/// One rotation key as stored. Key size 6: X, Y, Z are Euler angles in degrees (int16 × 360 / 65535), W = 0.
/// Key size 16: the four stored quaternion floats x, y, z, w (conjugated relative to the Euler convention).
/// </summary>
public readonly record struct TramKey(int Frame, float X, float Y, float Z, float W);

/// <summary>Precomputed per-frame position (÷100 applied): root x/z, toe-to-head height, floor-to-toe offset.</summary>
public readonly record struct TramPosition(float X, float Z, float Height, float YOffset);

public sealed record TramAttack(BoneMask Bones, float Knockback, AttackFlags Flags, ushort Damage, ushort Start,
    ushort End, AnimationType HitType, ushort HitLength, ushort StunLength, ushort StaggerLength, ushort Precedence,
    ushort ExtentIndex);

public readonly record struct TramSelfDamage(ushort Damage, ushort Frame);

public readonly record struct TramMotionBlur(BoneMask Bones, ushort Start, ushort End, byte Lifetime, byte Alpha, byte Interval);

public readonly record struct TramShortcut(AnimationState FromState, ushort Length, bool ReplaceAtomic);

/// <summary>Throw pairing: target offset and turn (character frame, radians), maximum distance, target animation type.</summary>
public sealed record TramThrow(Vector3 Position, float Angle, float Distance, AnimationType TargetType);

public readonly record struct TramFootstep(ushort Frame, FootstepType Type);

public sealed record TramParticle(ushort Start, ushort End, Bone Bone, string Name);

public sealed record TramSound(string Name, ushort Frame);

/// <summary>Attack extent of one frame: angle in degrees, length/min Y/max Y in units (÷100 applied).</summary>
public readonly record struct TramExtent(ushort Frame, float Angle, float Length, float MinY, float MaxY);

/// <summary>A fully decoded TRAM. <see cref="Heights"/> is null for RealWorld animations. Tracks has one key list per bone.</summary>
public sealed record TramRecord(
    TramHeader Header, float[]? Heights, Vector2[] Velocities, TramPosition[] Positions, TramKey[][] Tracks,
    TramAttack[] Attacks, TramSelfDamage[] SelfDamage, TramMotionBlur[] MotionBlur, TramShortcut[] Shortcuts,
    TramThrow? Throw, TramFootstep[] Footsteps, TramParticle[] Particles, TramSound[] Sounds, TramExtent[] Extents);

/// <summary>Animation (docs/formats/animations.md). The header is in the .dat; every other part is in the .raw.</summary>
public static class Tram
{
    public static readonly Tag Id = Tag.Parse("TRAM");
    public const int FrameRate = 60;
    public const int EulerKeySize = 6;
    public const int QuaternionKeySize = 16;
    private const int RotationsHeaderSize = Bones.Count * 2;
    private const float AngleScale = 360f / 65535f;

    public static TramHeader ReadHeader(InstanceRef instance)
    {
        var r = new InstanceReader(instance, Id);
        var ring = new float[36];
        for (int i = 0; i < ring.Length; i++) ring[i] = r.ReadSingle(0x64 + i * 4);
        var parts = new TramParts(
            Heights: r.ReadUInt32(0x0C), Velocities: r.ReadUInt32(0x10), Attacks: r.ReadUInt32(0x14),
            SelfDamage: r.ReadUInt32(0x18), MotionBlur: r.ReadUInt32(0x1C), Shortcuts: r.ReadUInt32(0x20),
            Throw: r.ReadUInt32(0x24), Footsteps: r.ReadUInt32(0x28), Particles: r.ReadUInt32(0x2C),
            Positions: r.ReadUInt32(0x30), Rotations: r.ReadUInt32(0x34), Sounds: r.ReadUInt32(0x38),
            Extents: r.ReadUInt32(0x13C),
            AttackCount: r.ReadByte(0x182), SelfDamageCount: r.ReadByte(0x183), MotionBlurCount: r.ReadByte(0x184),
            ShortcutCount: r.ReadByte(0x185), FootstepCount: r.ReadByte(0x186), ParticleCount: r.ReadByte(0x187),
            SoundCount: (int)Math.Min(r.ReadUInt32(0x154), int.MaxValue), ExtentCount: (int)Math.Min(r.ReadUInt32(0x138), int.MaxValue));

        var header = new TramHeader(
            Flags: (AnimationFlags)r.ReadUInt32(0x3C),
            DirectAnimations: new[] { r.ReadInt32(0x40), r.ReadInt32(0x44) },
            UsedBones: (BoneMask)r.ReadUInt32(0x48), ReplacedBones: (BoneMask)r.ReadUInt32(0x4C),
            FinalRotation: r.ReadSingle(0x50), Direction: (AnimationDirection)r.ReadUInt16(0x54),
            Vocalization: r.ReadUInt16(0x56),
            AttackMaxReach: r.ReadSingle(0x58), AttackMinY: r.ReadSingle(0x5C), AttackMaxY: r.ReadSingle(0x60),
            AttackRing: ring, FirstExtent: ReadExtentInfo(r, 0xF4), FarthestExtent: ReadExtentInfo(r, 0x114),
            ImpactParticle: r.ReadFixedString(0x140, 16),
            HardPause: r.ReadUInt16(0x150), SoftPause: r.ReadUInt16(0x152),
            FrameRate: r.ReadUInt16(0x15E), KeySize: r.ReadUInt16(0x160),
            Type: (AnimationType)r.ReadUInt16(0x162), AimingType: (AnimationType)r.ReadUInt16(0x164),
            FromState: (AnimationState)r.ReadUInt16(0x166), ToState: (AnimationState)r.ReadUInt16(0x168),
            BoneCount: r.ReadUInt16(0x16A), FrameCount: r.ReadUInt16(0x16C), Duration: r.ReadUInt16(0x16E),
            Varient: (AnimationVarient)r.ReadUInt16(0x170),
            AtomicStart: r.ReadUInt16(0x174), AtomicEnd: r.ReadUInt16(0x176),
            EndInterpolation: r.ReadUInt16(0x178), MaxInterpolation: r.ReadUInt16(0x17A),
            ActionFrame: r.ReadUInt16(0x17C), FirstLevel: r.ReadUInt16(0x17E),
            InvulnerableStart: r.ReadByte(0x180), InvulnerableEnd: r.ReadByte(0x181),
            Parts: parts);

        if (header.FrameRate != FrameRate) throw r.Error(0x15E, $"frame rate {header.FrameRate}, expected {FrameRate}");
        if (header.KeySize is not (EulerKeySize or QuaternionKeySize)) throw r.Error(0x160, $"unknown key size {header.KeySize}");
        if (header.BoneCount != Bones.Count) throw r.Error(0x16A, $"{header.BoneCount} bones, expected {Bones.Count}");
        if (header.FrameCount < 2) throw r.Error(0x16C, $"{header.FrameCount} frames, expected at least 2");
        return header;
    }

    public static TramRecord Read(InstanceRef instance)
    {
        var h = ReadHeader(instance);
        var p = h.Parts;
        var raw = instance.File.Raw ?? throw new OniFormatException(instance.File.FileName,
            $"animation data needs {Path.ChangeExtension(instance.File.FileName, ".raw")}, which is missing",
            instance.Index, instance.Tag);
        var parts = new PartReader(instance, raw);
        int frames = h.FrameCount;

        float[]? heights = p.Heights == 0 ? null : parts.Read(p.Heights, 0x0C, "heights", frames, 4, s => Float(s, 0));
        var velocities = parts.Read(Required(parts, p.Velocities, 0x10, "velocities"), 0x10, "velocities", frames, 8,
            s => new Vector2(Float(s, 0), Float(s, 4)));
        var positions = parts.Read(Required(parts, p.Positions, 0x30, "positions"), 0x30, "positions", frames, 8,
            s => new TramPosition(I16(s, 0) / 100f, I16(s, 2) / 100f, U16(s, 4) / 100f, I16(s, 6) / 100f));
        var tracks = ReadRotations(parts, Required(parts, p.Rotations, 0x34, "rotations"), h.KeySize, frames);

        var attacks = parts.Read(p.Attacks, 0x14, "attacks", p.AttackCount, 32, s => new TramAttack(
            (BoneMask)U32(s, 0), Float(s, 4), (AttackFlags)U32(s, 8), U16(s, 12), U16(s, 14), U16(s, 16),
            (AnimationType)U16(s, 18), U16(s, 20), U16(s, 22), U16(s, 24), U16(s, 26), U16(s, 28)));
        var selfDamage = parts.Read(p.SelfDamage, 0x18, "self-damage", p.SelfDamageCount, 4,
            s => new TramSelfDamage(U16(s, 0), U16(s, 2)));
        var blur = parts.Read(p.MotionBlur, 0x1C, "motion blur", p.MotionBlurCount, 12,
            s => new TramMotionBlur((BoneMask)U32(s, 0), U16(s, 4), U16(s, 6), s[8], s[9], s[10]));
        var shortcuts = parts.Read(p.Shortcuts, 0x20, "shortcuts", p.ShortcutCount, 8,
            s => new TramShortcut((AnimationState)U16(s, 0), U16(s, 2), U32(s, 4) != 0));
        var throwInfo = p.Throw == 0 ? null : parts.Read(p.Throw, 0x24, "throw", 1, 24, ParseThrow)[0];
        var footsteps = parts.Read(p.Footsteps, 0x28, "footsteps", p.FootstepCount, 4,
            s => new TramFootstep(U16(s, 0), (FootstepType)U16(s, 2)));
        var particles = parts.Read(p.Particles, 0x2C, "particles", p.ParticleCount, 24,
            s => new TramParticle(U16(s, 0), U16(s, 2), (Bone)U16(s, 4), Text(s.Slice(8, 16))));
        var sounds = parts.Read(p.Sounds, 0x38, "sounds", p.SoundCount, 34, s => new TramSound(Text(s[..32]), U16(s, 32)));
        var extents = parts.Read(p.Extents, 0x13C, "extents", p.ExtentCount, 12, s => new TramExtent(
            U16(s, 0), U16(s, 2) * AngleScale, U16(s, 4) / 100f, I16(s, 8) / 100f, I16(s, 10) / 100f));

        return new TramRecord(h, heights, velocities, positions, tracks, attacks, selfDamage, blur, shortcuts,
            throwInfo, footsteps, particles, sounds, extents);
    }

    /// <summary>
    /// Only the throw part of a TRAM whose header is already read (null when it has none), without decoding the rest:
    /// the animation-set loader keys throw entries by their target type (R-ThrowMerge).
    /// </summary>
    public static TramThrow? ReadThrow(InstanceRef instance, TramHeader header)
    {
        if (header.Parts.Throw == 0) return null;
        var raw = instance.File.Raw ?? throw new OniFormatException(instance.File.FileName,
            $"animation data needs {Path.ChangeExtension(instance.File.FileName, ".raw")}, which is missing",
            instance.Index, instance.Tag);
        return new PartReader(instance, raw).Read(header.Parts.Throw, 0x24, "throw", 1, 24, ParseThrow)[0];
    }

    private static TramThrow ParseThrow(ReadOnlySpan<byte> s) => new(
        new Vector3(Float(s, 0), Float(s, 4), Float(s, 8)), Float(s, 12), Float(s, 16), (AnimationType)U16(s, 20));

    /// <summary>
    /// The rotation part: uint16 track offsets (relative to the part) for the 19 bones, then per bone
    /// key, interval, key, …, key with intervals summing to frames − 1.
    /// </summary>
    private static TramKey[][] ReadRotations(PartReader parts, uint offset, int keySize, int frames)
    {
        long longest = RotationsHeaderSize + (long)Bones.Count * frames * (keySize + 1);
        var data = parts.ReadUpTo(offset, longest, 0x34, "rotations");
        if (data.Length < RotationsHeaderSize)
            throw parts.Error(0x34, $"rotations at .raw 0x{offset:X}: {data.Length} bytes, too short for the track table");

        var tracks = new TramKey[Bones.Count][];
        for (int bone = 0; bone < Bones.Count; bone++)
        {
            int at = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(bone * 2));
            var keys = new List<TramKey>();
            int frame = 0;
            while (true)
            {
                if (at + keySize > data.Length)
                    throw parts.Error(0x34, $"rotations at .raw 0x{offset:X}: bone {bone} track runs past the data");
                var k = data.AsSpan(at, keySize);
                keys.Add(keySize == EulerKeySize
                    ? new TramKey(frame, I16(k, 0) * AngleScale, I16(k, 2) * AngleScale, I16(k, 4) * AngleScale, 0)
                    : new TramKey(frame, Float(k, 0), Float(k, 4), Float(k, 8), Float(k, 12)));
                at += keySize;
                if (frame >= frames - 1) break;
                if (at >= data.Length)
                    throw parts.Error(0x34, $"rotations at .raw 0x{offset:X}: bone {bone} track runs past the data");
                int interval = data[at++];
                if (interval == 0)
                    throw parts.Error(0x34, $"rotations at .raw 0x{offset:X}: bone {bone} has a zero key interval at frame {frame}");
                frame += interval;
                if (frame > frames - 1)
                    throw parts.Error(0x34, $"rotations at .raw 0x{offset:X}: bone {bone} keys run past frame {frames - 1}");
            }
            tracks[bone] = keys.ToArray();
        }
        return tracks;
    }

    private static TramExtentInfo ReadExtentInfo(InstanceReader r, int at) => new(
        r.ReadUInt16(at), r.ReadByte(at + 2), r.ReadByte(at + 3), r.ReadSingle(at + 4), r.ReadSingle(at + 8),
        r.ReadSingle(at + 12), r.ReadSingle(at + 16), r.ReadSingle(at + 20), r.ReadSingle(at + 24), r.ReadSingle(at + 28));

    private static uint Required(PartReader parts, uint offset, int headerOffset, string what) =>
        offset != 0 ? offset : throw parts.Error(headerOffset, $"{what}: no .raw offset");

    private static float Float(ReadOnlySpan<byte> s, int at) => BinaryPrimitives.ReadSingleLittleEndian(s[at..]);
    private static uint U32(ReadOnlySpan<byte> s, int at) => BinaryPrimitives.ReadUInt32LittleEndian(s[at..]);
    private static ushort U16(ReadOnlySpan<byte> s, int at) => BinaryPrimitives.ReadUInt16LittleEndian(s[at..]);
    private static short I16(ReadOnlySpan<byte> s, int at) => BinaryPrimitives.ReadInt16LittleEndian(s[at..]);

    private static string Text(ReadOnlySpan<byte> bytes)
    {
        int end = bytes.IndexOf((byte)0);
        return Encoding.Latin1.GetString(end < 0 ? bytes : bytes[..end]);
    }

    private delegate T ElementParser<out T>(ReadOnlySpan<byte> element);

    /// <summary>Reads TRAM parts from the .raw; errors name the TRAM instance, the header field and the .raw offset.</summary>
    private sealed class PartReader(InstanceRef instance, RawFile raw)
    {
        public T[] Read<T>(uint offset, int headerOffset, string what, int count, int size, ElementParser<T> parse)
        {
            if (count == 0) return Array.Empty<T>();
            if (offset == 0) throw Error(headerOffset, $"{what}: {count} elements but no .raw offset");
            long total = (long)count * size;
            if (count < 0 || offset > raw.Length || total > raw.Length - offset)
                throw Error(headerOffset, $"{what} at .raw 0x{offset:X}: {count} elements of {size} bytes run past the end of {raw.FileName} (0x{raw.Length:X})");
            byte[] bytes;
            try
            {
                bytes = raw.Read(offset, (int)total);
            }
            catch (OniFormatException ex)
            {
                throw Error(headerOffset, $"{what} at .raw 0x{offset:X}: {ex.Message}", ex);
            }
            var result = new T[count];
            for (int i = 0; i < count; i++) result[i] = parse(bytes.AsSpan(i * size, size));
            return result;
        }

        /// <summary>Reads up to <paramref name="length"/> bytes, fewer when the .raw ends first.</summary>
        public byte[] ReadUpTo(uint offset, long length, int headerOffset, string what)
        {
            if (offset >= raw.Length)
                throw Error(headerOffset, $"{what} at .raw 0x{offset:X}: beyond the end of {raw.FileName} (0x{raw.Length:X})");
            return raw.Read(offset, (int)Math.Min(length, raw.Length - offset));
        }

        public OniFormatException Error(int headerOffset, string message, Exception? inner = null) =>
            new(instance.File.FileName, message, instance.Index, instance.Tag, headerOffset, inner);
    }
}
