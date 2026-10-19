using System.Numerics;
using OniNextgen.Formats.Container;

namespace OniNextgen.Formats.Templates;

/// <summary>ONWC flags at 0x0D4 (docs/formats/weapons.md §1; names as OniSplit's ONWCFlags).</summary>
[Flags]
public enum WeaponFlags : uint
{
    None = 0,
    NoHolster = 0x2, UsesCells = 0x4, TwoHanded = 0x8, RecoilAffectsAiming = 0x10, Automatic = 0x20,
    StunSwitcher = 0x80, KnockdownSwitcher = 0x100, Explosive = 0x200, SecondaryFire = 0x400, BarabbasWeapon = 0x800,
    Heavy = 0x1000, AutoRelease = 0x2000, HasReleaseDelay = 0x4000, HasLaserSight = 0x8000, ScaleCrosshair = 0x20000,
    NoFade = 0x80000, DrainAmmo = 0x100000,
}

/// <summary>A crosshair: raw TXMP link, tint (uint32 0xAARRGGBB, bytes B G R A) and scale.</summary>
public sealed record OnwcCrosshair(int Texture, uint Color, float Scale);

/// <summary>
/// An AI firing mode (0x80 bytes, weapons.md §1). Direction and Origin are in weapon space; MaxInaccuracyAngle is in
/// degrees; MinShootingDistance is a diameter; SkillIndex indexes the ONCC's 13 AIWeaponSkill blocks.
/// </summary>
public sealed record OnwcFiringMode(uint Flags, Vector3 Direction, Vector3 Origin, float PredictionSpeed,
    float MaxInaccuracyAngle, float AimRadius, float AISoundRadius, float MinShootingDistance, float MaxShootingDistance,
    ushort SkillIndex, uint FightTimer, float ProjectileSpeed, float ProjectileGravity, float SpreadLength,
    float SpreadWidth, float SpreadSkew)
{
    /// <summary>Flag 0x1: the AI never fires a deliberately wide first shot.</summary>
    public bool NoWildShots => (Flags & 1) != 0;
}

/// <summary>
/// A particle slot (0x50 bytes). <see cref="Transform"/> is row-vector: <c>Vector3.Transform(p, Transform)</c> maps
/// particle space to weapon space (rows = images of the particle's X, Y, Z axes, then the translation). Times in ticks;
/// TriggeredBy 0 = fire1, 1 = fire2, −1 = both.
/// </summary>
public sealed record OnwcParticleSlot(Matrix4x4 Transform, string ClassName, ushort UsedAmmo, ushort ShotDelay,
    ushort RoughJusticeShotDelay, ushort ActiveFrames, short TriggeredBy, ushort DelayBeforeFiring)
{
    /// <summary>A slot that spends ammo is a shot emitter; the others (flash, shells, smoke) fire alongside it.</summary>
    public bool IsShot => UsedAmmo > 0;
}

/// <summary>
/// A weapon class (docs/formats/weapons.md §1). Links are raw. The laser direction is the vector OniSplit calls
/// Stiffness/AdditionalAzimuth/AdditionalElevation (it equals firing mode 0's Direction). FiringModes and Slots hold
/// only the used entries (FiringModeCount, ParticleCount). Times are ticks, angles radians.
/// </summary>
public sealed record OnwcRecord(string Name, Vector3 LaserOrigin, Vector3 LaserDirection, float LaserMaxLength,
    uint LaserColor, OnwcCrosshair Normal, OnwcCrosshair Locked, OnwcCrosshair Tunnel, int AmmoIcon, int AmmoEmpty,
    int AmmoFill, int Geometry, float MouseSensitivity, float RecoilBase, float RecoilMax, float RecoilFactor,
    float RecoilReturnSpeed, float RecoilFiringReturnSpeed, AnimationType RecoilAnimation,
    AnimationType ReloadAnimation, ushort PauseAfterReload, ushort MaxShots, ushort PauseBeforeReload,
    ushort ReleaseDelay, WeaponFlags Flags, IReadOnlyList<OnwcFiringMode> FiringModes,
    IReadOnlyList<OnwcParticleSlot> Slots, string EmptyWeaponSound, int Glow, int GlowAmmo, Vector2 GlowTextureScale,
    Vector3 PickupHandleOffset, float HoveringHeight);

public static class Onwc
{
    public static readonly Tag Id = Tag.Parse("ONWC");

    /// <summary>Instance size including the 8-byte header.</summary>
    public const int Size = 0x720;

    private const int FiringModeOffset = 0x0D8, FiringModeSize = 0x80, MaxFiringModes = 2;
    private const int SlotOffset = 0x1D8, SlotSize = 0x50, MaxSlots = 16;

    public static OnwcRecord Read(InstanceRef instance)
    {
        var r = new InstanceReader(instance, Id);
        if (r.Size < Size) throw r.Error(0, $"instance is {r.Size} bytes, expected 0x{Size:X}");
        int slotCount = r.ReadUInt16(0x0CA), modeCount = r.ReadUInt16(0x0CC);
        if (slotCount > MaxSlots) throw r.Error(0x0CA, $"{slotCount} particle slots, at most {MaxSlots}");
        if (modeCount > MaxFiringModes) throw r.Error(0x0CC, $"{modeCount} firing modes, at most {MaxFiringModes}");

        var modes = new OnwcFiringMode[modeCount];
        for (int i = 0; i < modeCount; i++) modes[i] = ReadMode(r, FiringModeOffset + i * FiringModeSize);
        var slots = new OnwcParticleSlot[slotCount];
        for (int i = 0; i < slotCount; i++) slots[i] = ReadSlot(r, SlotOffset + i * SlotSize);

        return new OnwcRecord(
            Name: r.ReadFixedString(0x064, 32),
            LaserOrigin: r.ReadVector3(0x008), LaserDirection: r.ReadVector3(0x014), LaserMaxLength: r.ReadSingle(0x020),
            LaserColor: r.ReadUInt32(0x024),
            Normal: Crosshair(r, 0x028), Locked: Crosshair(r, 0x034), Tunnel: Crosshair(r, 0x040),
            AmmoIcon: r.ReadInt32(0x054), AmmoEmpty: r.ReadInt32(0x058), AmmoFill: r.ReadInt32(0x05C),
            Geometry: r.ReadInt32(0x060), MouseSensitivity: r.ReadSingle(0x084),
            RecoilBase: r.ReadSingle(0x088), RecoilMax: r.ReadSingle(0x08C), RecoilFactor: r.ReadSingle(0x090),
            RecoilReturnSpeed: r.ReadSingle(0x094), RecoilFiringReturnSpeed: r.ReadSingle(0x098),
            RecoilAnimation: (AnimationType)r.ReadUInt16(0x0C2), ReloadAnimation: (AnimationType)r.ReadUInt16(0x0C4),
            PauseAfterReload: r.ReadUInt16(0x0C6), MaxShots: r.ReadUInt16(0x0C8),
            PauseBeforeReload: r.ReadUInt16(0x0CE), ReleaseDelay: r.ReadUInt16(0x0D0),
            Flags: (WeaponFlags)r.ReadUInt32(0x0D4), FiringModes: modes, Slots: slots,
            EmptyWeaponSound: r.ReadFixedString(0x6D8, 32),
            Glow: r.ReadInt32(0x6FC), GlowAmmo: r.ReadInt32(0x700), GlowTextureScale: r.ReadVector2(0x704),
            PickupHandleOffset: r.ReadVector3(0x70C), HoveringHeight: r.ReadSingle(0x718));
    }

    private static OnwcCrosshair Crosshair(InstanceReader r, int at) =>
        new(r.ReadInt32(at), r.ReadUInt32(at + 4), r.ReadSingle(at + 8));

    // +0x04 holds the inverse targeting matrix (4×3, unused); +0x64 MaxStartleMisses (unused).
    private static OnwcFiringMode ReadMode(InstanceReader r, int at) => new(
        Flags: r.ReadUInt32(at), Direction: r.ReadVector3(at + 0x34), Origin: r.ReadVector3(at + 0x40),
        PredictionSpeed: r.ReadSingle(at + 0x4C), MaxInaccuracyAngle: r.ReadSingle(at + 0x50),
        AimRadius: r.ReadSingle(at + 0x54), AISoundRadius: r.ReadSingle(at + 0x58),
        MinShootingDistance: r.ReadSingle(at + 0x5C), MaxShootingDistance: r.ReadSingle(at + 0x60),
        SkillIndex: r.ReadUInt16(at + 0x66), FightTimer: r.ReadUInt32(at + 0x68),
        ProjectileSpeed: r.ReadSingle(at + 0x6C), ProjectileGravity: r.ReadSingle(at + 0x70),
        SpreadLength: r.ReadSingle(at + 0x74), SpreadWidth: r.ReadSingle(at + 0x78), SpreadSkew: r.ReadSingle(at + 0x7C));

    // +0x00 3×3 rotation (M11..M33) and +0x24 translation (M41..M43), in OniSplit's Matrix4x3 order; +0x40 runtime.
    private static OnwcParticleSlot ReadSlot(InstanceReader r, int at)
    {
        var f = new float[12];
        for (int i = 0; i < 12; i++) f[i] = r.ReadSingle(at + 4 * i);
        var transform = new Matrix4x4(
            f[0], f[1], f[2], 0,
            f[3], f[4], f[5], 0,
            f[6], f[7], f[8], 0,
            f[9], f[10], f[11], 1);
        return new OnwcParticleSlot(transform, r.ReadFixedString(at + 0x30, 16), r.ReadUInt16(at + 0x44),
            r.ReadUInt16(at + 0x46), r.ReadUInt16(at + 0x48), r.ReadUInt16(at + 0x4A),
            (short)r.ReadUInt16(at + 0x4C), r.ReadUInt16(at + 0x4E));
    }
}
