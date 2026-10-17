using OniNextgen.Formats.Container;

namespace OniNextgen.Formats.Templates;

/// <summary>
/// Character class: only the fields milestone 2 needs (docs/formats/characters.md, "Fields"). Link fields hold raw
/// links. <see cref="Raw"/> keeps the whole instance (8-byte header included) for the fields not decoded yet.
/// </summary>
public sealed record OnccRecord(int BodySet, int BodyTextures, float MinBodySize, float MaxBodySize, int Animations,
    int AimingScreens, byte[] Raw);

/// <summary>
/// The ONCC air block at 0x08–0x27 (docs/formats/movement.md §5.1): gravity and jump in units per tick (squared), fall
/// heights in units. FallGravity and FramesFallGravity are read for completeness; the engine barely uses them.
/// </summary>
public sealed record OnccAir(float FallGravity, float JumpGravity, float JumpStartVelocity, float MaxVelocity,
    float JetpackAcceleration, ushort FramesFallGravity, ushort JetpackTimer, float MaxNoDamageFallingHeight,
    float MaxDamageFallingHeight);

/// <summary>
/// The ONCC fields hand-to-hand combat uses (docs/formats/combat.md §4.2, §7): base health (0xC58), the fight-mode
/// timer (0xC4C), the AI's random wait before getting up (0x130/0x132) and knockdown resistance ("can't touch this", 0xC97).
/// </summary>
public sealed record OnccCombat(int Health, int FightModeTicks, ushort DazedMin, ushort DazedMax, bool KnockdownResistant);

public static class Oncc
{
    public static readonly Tag Id = Tag.Parse("ONCC");

    /// <summary>The last real field ends here; most instances are 0xCA0 bytes with padding.</summary>
    public const int MinSize = 0xC98;

    public static OnccRecord Read(InstanceRef instance)
    {
        var r = new InstanceReader(instance, Id);
        if (r.Size < MinSize) throw r.Error(0, $"instance is {r.Size} bytes, expected at least 0x{MinSize:X}");
        return new OnccRecord(
            BodySet: r.ReadInt32(0xC3C),
            BodyTextures: r.ReadInt32(0xC40),
            MinBodySize: r.ReadSingle(0xC60),
            MaxBodySize: r.ReadSingle(0xC64),
            Animations: r.ReadInt32(0xC88),
            AimingScreens: r.ReadInt32(0xC8C),
            Raw: instance.Data.ToArray());
    }

    public static OnccAir ReadAir(InstanceRef instance)
    {
        var r = new InstanceReader(instance, Id);
        if (r.Size < MinSize) throw r.Error(0, $"instance is {r.Size} bytes, expected at least 0x{MinSize:X}");
        return new OnccAir(r.ReadSingle(0x08), r.ReadSingle(0x0C), r.ReadSingle(0x10), r.ReadSingle(0x14),
            r.ReadSingle(0x18), r.ReadUInt16(0x1C), r.ReadUInt16(0x1E), r.ReadSingle(0x20), r.ReadSingle(0x24));
    }

    public static OnccCombat ReadCombat(InstanceRef instance)
    {
        var r = new InstanceReader(instance, Id);
        if (r.Size < MinSize) throw r.Error(0, $"instance is {r.Size} bytes, expected at least 0x{MinSize:X}");
        return new OnccCombat((int)Math.Min(r.ReadUInt32(0xC58), int.MaxValue), (int)Math.Min(r.ReadUInt32(0xC4C), int.MaxValue),
            r.ReadUInt16(0x130), r.ReadUInt16(0x132), r.ReadByte(0xC97) != 0);
    }
}
