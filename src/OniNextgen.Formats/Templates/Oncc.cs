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

/// <summary>
/// One of the ONCC's 13 AI weapon-skill blocks (24 bytes from 0x15C; docs/formats/weapons.md §6.2), indexed by a firing
/// mode's SkillIndex (1 = w1 … 12 = w12). Angles in radians, delays in ticks.
/// </summary>
public sealed record OnccWeaponSkill(float RecoilCompensation, float BestAimingAngle, float ShotGroupError,
    float ShotGroupDecay, float ShootingInaccuracyMultiplier, ushort MinShotDelay, ushort MaxShotDelay);

/// <summary>
/// The ONCC's AI aim-prediction block (0x140–0x15B, OniSplit's AITargeting): the wild first shot (angle × distance,
/// at most StartleMissDistance) and target prediction in ticks. PredictPositionDelayFrames is 0 in every class.
/// </summary>
public sealed record OnccTargeting(float StartleMissAngle, float StartleMissDistance, int PredictDelayFrames,
    int PredictVelocityFrames, int PredictTrendFrames, float PredictAmount, int PredictPositionDelayFrames = 0);

/// <summary>
/// The ONCC fields firearms use (docs/formats/characters.md, weapons.md §2.1, particles.md §6.1): weapon hand (0xC94,
/// 1 = left), the 7 damage-type factors (0xC68, resistance to stun and knockback by particle damage type), the boss
/// shield amount (0xC84), the 13 AI weapon skills (0x15C), aim prediction (0x140) and the raw CBPM link (0xC44).
/// </summary>
public sealed record OnccArmed(bool LeftHanded, IReadOnlyList<float> DamageFactors, float BossShieldProtectAmount,
    IReadOnlyList<OnccWeaponSkill> WeaponSkills, OnccTargeting Targeting, int BodyMaterials);

/// <summary>
/// The ONCC sound fields (docs/formats/sound.md §7): the hurt and death impulses (0x098, 0x0B8, 0x0D8, 0x0F8, char[32]),
/// the minimum hurt volume (0x094), the impact modifier (0x444, char[16]) with the 15 animation-impact names (0x454,
/// 130 bytes each) that footsteps and landings look up in the impact-effect table, and the character variant (0x434,
/// the ONCV name without its prefix, "" = none) whose sound-animation table applies.
/// </summary>
public sealed record OnccSounds(string HurtLight, string HurtMedium, string HurtHeavy, string Death, float MinHurtVolume,
    IReadOnlyList<string> AnimationImpacts, string ImpactModifier = "", string Variant = "");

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

    public const int WeaponSkillCount = 13, DamageTypeCount = 7;

    public static OnccArmed ReadArmed(InstanceRef instance)
    {
        var r = new InstanceReader(instance, Id);
        if (r.Size < MinSize) throw r.Error(0, $"instance is {r.Size} bytes, expected at least 0x{MinSize:X}");
        var factors = new float[DamageTypeCount];
        for (int i = 0; i < DamageTypeCount; i++) factors[i] = r.ReadSingle(0xC68 + 4 * i);
        var skills = new OnccWeaponSkill[WeaponSkillCount];
        for (int i = 0; i < WeaponSkillCount; i++)
        {
            int at = 0x15C + 24 * i;
            skills[i] = new OnccWeaponSkill(r.ReadSingle(at), r.ReadSingle(at + 4), r.ReadSingle(at + 8),
                r.ReadSingle(at + 12), r.ReadSingle(at + 16), r.ReadUInt16(at + 20), r.ReadUInt16(at + 22));
        }
        // AITargeting: StartleMissAngle, StartleMissDistance, PredictAmount, PredictPositionDelayFrames,
        // PredictDelayFrames, PredictVelocityFrames, PredictTrendFrames.
        var targeting = new OnccTargeting(r.ReadSingle(0x140), r.ReadSingle(0x144), r.ReadInt32(0x150),
            r.ReadInt32(0x154), r.ReadInt32(0x158), r.ReadSingle(0x148), r.ReadInt32(0x14C));
        return new OnccArmed(r.ReadByte(0xC94) != 0, factors, r.ReadSingle(0xC84), skills, targeting, r.ReadInt32(0xC44));
    }

    /// <summary>Animation-impact entries per class (footsteps, landings, knockdowns).</summary>
    public const int AnimationImpactCount = 15;

    public static OnccSounds ReadSounds(InstanceRef instance)
    {
        var r = new InstanceReader(instance, Id);
        if (r.Size < MinSize) throw r.Error(0, $"instance is {r.Size} bytes, expected at least 0x{MinSize:X}");
        var impacts = new string[AnimationImpactCount];
        for (int i = 0; i < AnimationImpactCount; i++) impacts[i] = r.ReadFixedString(0x454 + i * 130, 128);
        // The link is file-local; a placeholder still carries the variant's name.
        var variant = new LevelFiles(instance.File, instance.File).LinkedDescriptor(instance, r.ReadInt32(0x434))?.Name;
        return new OnccSounds(r.ReadFixedString(0x098, 32), r.ReadFixedString(0x0B8, 32), r.ReadFixedString(0x0D8, 32),
            r.ReadFixedString(0x0F8, 32), r.ReadSingle(0x094), impacts, r.ReadFixedString(0x444, 16),
            variant is { Length: > 4 } ? variant[4..] : "");
    }

    public static OnccCombat ReadCombat(InstanceRef instance)
    {
        var r = new InstanceReader(instance, Id);
        if (r.Size < MinSize) throw r.Error(0, $"instance is {r.Size} bytes, expected at least 0x{MinSize:X}");
        return new OnccCombat((int)Math.Min(r.ReadUInt32(0xC58), int.MaxValue), (int)Math.Min(r.ReadUInt32(0xC4C), int.MaxValue),
            r.ReadUInt16(0x130), r.ReadUInt16(0x132), r.ReadByte(0xC97) != 0);
    }
}
