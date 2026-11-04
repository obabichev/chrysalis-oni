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
/// The class's blob shadow (0x28–0x43; OniSplit's ShadowConstants, characters.md "Shadow"): the raw TXMP link, the heights
/// in units (none from <see cref="MaxHeight"/> up, the second stage from <see cref="FadeHeight"/>), the sizes in units at
/// the floor, the fade height and the maximum height, and the alphas (0–255) at the floor and the fade height.
/// </summary>
public sealed record OnccShadow(int Texture, float MaxHeight, float FadeHeight, float SizeMax, float SizeFade, float SizeMin,
    int AlphaMax, int AlphaFade)
{
    public static readonly OnccShadow None = new(0, 0, 0, 0, 0, 0, 0, 0);
}

/// <summary>
/// The ONCC fields hand-to-hand combat uses (docs/formats/combat.md §4.2, §7): base health (0xC58), the fight-mode
/// timer (0xC4C), the AI's random wait before getting up (0x130/0x132), knockdown resistance ("can't touch this", 0xC97), and
/// the Daodan and super shield flags (0xC95, 0xC96).
/// </summary>
public sealed record OnccCombat(int Health, int FightModeTicks, ushort DazedMin, ushort DazedMax, bool KnockdownResistant,
    bool Daodan = false, bool SuperShield = false);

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

/// <summary>The ONCC AI flags (0x128; OniSplit's names, bit values measured against its XML of every class).</summary>
[Flags]
public enum OnccAiFlags : uint
{
    None = 0,
    NoStartleAnim = 0x1, EnableMeleeFireDodge = 0x2, ShootDodge = 0x4, RunAwayDodge = 0x8, NotUsed = 0x10,
}

/// <summary>
/// The ONCC vision cone (0x3FC–0x417; ai.md §1.2, R-Vision): full central and peripheral distances in units, and five
/// stored cosines: the vertical limit, the central range (full central distance within it) and maximum (0 beyond), the
/// peripheral range and maximum.
/// </summary>
public sealed record OnccVision(float CentralDistance, float PeripheralDistance, float VerticalRange, float CentralRange,
    float CentralMax, float PeripheralRange, float PeripheralMax);

/// <summary>The ten class vocalisations, in stored order (OniSplit calls <see cref="Cower"/> "Cover").</summary>
public enum AiVocalisation
{
    Taunt, Alert, Startle, CheckBody, Pursue, Cower, SuperPunch, SuperKick, Super3, Super4,
}

/// <summary>
/// The class's vocalisations (0x2B0 ten chance bytes in percent, 0x2BC ten char[32] ambient sound names; sound.md §7),
/// in <see cref="AiVocalisation"/> order; "" = no line.
/// </summary>
public sealed record OnccVocalisations(IReadOnlyList<int> Chances, IReadOnlyList<string> Lines)
{
    public static readonly OnccVocalisations None = new(new int[Oncc.VocalisationCount],
        Enumerable.Repeat("", Oncc.VocalisationCount).ToArray());

    public string Line(AiVocalisation v) => Lines[(int)v];
    public int Chance(AiVocalisation v) => Chances[(int)v];
}

/// <summary>
/// The ONCC AI block beyond aim prediction and weapon skills (docs/formats/characters.md "AI block", ai.md §1.2): flags,
/// rotation speed, dodge timing, the combat delays and chances, the class's default CMBT and MELE ids, the
/// vocalisations, the vision cone, the contact memory timers (OniSplit's HostileThreat Definite/Strong/Weak timers), the
/// alert decay timers (its FriendlyThreat timers: the names are misleading) and the hearing acuity (EarshotRadius).
/// Timers in ticks.
/// </summary>
public sealed record OnccAi(OnccAiFlags Flags, float RotationSpeed, int DodgeReactFrames, float DodgeTimeScale,
    float DodgeWeightScale, int DeadMakeSureDelay, int InvestigateBodyDelay, int LostContactDelay, int DeadTauntChance,
    int GoForGunChance, int RunPickupChance, int DefaultCombatId, int DefaultMeleeId, OnccVocalisations Vocalisations,
    OnccVision Vision, int ContactDefiniteTicks, int ContactStrongTicks, int ContactWeakTicks, int AlertHighTicks,
    int AlertMediumTicks, int AlertLowTicks, float EarshotRadius)
{
    /// <summary>striker_easy_1's values (shared by every class of levels 1–4 but the noted cones) without vocalisations.</summary>
    public static readonly OnccAi Default = new(OnccAiFlags.EnableMeleeFireDodge | OnccAiFlags.RunAwayDodge, 1, 20, 1,
        0.85f, 90, 240, 180, 40, 30, 40, 0, 2, OnccVocalisations.None,
        new OnccVision(475, 150, 0.766044438f, 0.819152057f, 0.57357645f, 0.1736482f, -0.42261824f),
        180, 900, 3600, 3600, 18000, 36000, 1);
}

/// <summary>
/// What a character of the class leaves behind (scripted-characters.md §10.1, R-DeathParticle): the particle class created
/// where it dies ("" none) and the ticks after which its body is deleted without a corpse (0: it stays). Only the Mad Bomber
/// has either (<c>mad_e01</c>, 190), in both data sets.
/// </summary>
public sealed record OnccDeath(string Particle, int DeleteDelay)
{
    public static readonly OnccDeath None = new("", 0);
}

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

    public static OnccShadow ReadShadow(InstanceRef instance)
    {
        var r = new InstanceReader(instance, Id);
        if (r.Size < MinSize) throw r.Error(0, $"instance is {r.Size} bytes, expected at least 0x{MinSize:X}");
        return new OnccShadow(r.ReadInt32(0x28), r.ReadSingle(0x2C), r.ReadSingle(0x30), r.ReadSingle(0x34), r.ReadSingle(0x38),
            r.ReadSingle(0x3C), (short)r.ReadUInt16(0x40), (short)r.ReadUInt16(0x42));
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

    /// <summary>
    /// The raw links of the class's melee effects (characters.md "Melee effects"): ONCP particles (0x438), ONIA named
    /// impacts (0x43C) and CBPI body-part impacts (0xC48); 0 = none.
    /// </summary>
    public static (int Particles, int NamedImpacts, int BodyImpacts) ReadEffectLinks(InstanceRef instance)
    {
        var r = new InstanceReader(instance, Id);
        if (r.Size < MinSize) throw r.Error(0, $"instance is {r.Size} bytes, expected at least 0x{MinSize:X}");
        return (r.ReadInt32(0x438), r.ReadInt32(0x43C), r.ReadInt32(0xC48));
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

    /// <summary>Vocalisations per class: 10 chance bytes at 0x2B0 (2 bytes padding) and 10 names of 32 bytes at 0x2BC.</summary>
    public const int VocalisationCount = 10, VocalisationNameLength = 32;

    public static OnccAi ReadAi(InstanceRef instance)
    {
        var r = new InstanceReader(instance, Id);
        if (r.Size < MinSize) throw r.Error(0, $"instance is {r.Size} bytes, expected at least 0x{MinSize:X}");
        var chances = new int[VocalisationCount];
        var lines = new string[VocalisationCount];
        for (int i = 0; i < VocalisationCount; i++)
        {
            chances[i] = r.ReadByte(0x2B0 + i);
            lines[i] = r.ReadFixedString(0x2BC + i * VocalisationNameLength, VocalisationNameLength);
        }
        var vision = new OnccVision(r.ReadSingle(0x3FC), r.ReadSingle(0x400), r.ReadSingle(0x404), r.ReadSingle(0x408),
            r.ReadSingle(0x40C), r.ReadSingle(0x410), r.ReadSingle(0x414));
        return new OnccAi((OnccAiFlags)r.ReadUInt32(0x128), r.ReadSingle(0x12C), r.ReadInt32(0x134), r.ReadSingle(0x138),
            r.ReadSingle(0x13C), r.ReadInt32(0x294), r.ReadInt32(0x298), r.ReadInt32(0x29C), r.ReadInt32(0x2A0),
            r.ReadInt32(0x2A4), r.ReadInt32(0x2A8), (short)r.ReadUInt16(0x2AC), (short)r.ReadUInt16(0x2AE),
            new OnccVocalisations(chances, lines), vision, r.ReadInt32(0x418), r.ReadInt32(0x41C), r.ReadInt32(0x420),
            r.ReadInt32(0x424), r.ReadInt32(0x428), r.ReadInt32(0x42C), r.ReadSingle(0x430));
    }

    /// <summary>The class's death particle (char[64] at 0xBF4) and body delete delay in ticks (uint16 at 0xC92), characters.md.</summary>
    public static OnccDeath ReadDeath(InstanceRef instance)
    {
        var r = new InstanceReader(instance, Id);
        if (r.Size < MinSize) throw r.Error(0, $"instance is {r.Size} bytes, expected at least 0x{MinSize:X}");
        return new OnccDeath(r.ReadFixedString(0xBF4, 64), r.ReadUInt16(0xC92));
    }

    public static OnccCombat ReadCombat(InstanceRef instance)
    {
        var r = new InstanceReader(instance, Id);
        if (r.Size < MinSize) throw r.Error(0, $"instance is {r.Size} bytes, expected at least 0x{MinSize:X}");
        return new OnccCombat((int)Math.Min(r.ReadUInt32(0xC58), int.MaxValue), (int)Math.Min(r.ReadUInt32(0xC4C), int.MaxValue),
            r.ReadUInt16(0x130), r.ReadUInt16(0x132), r.ReadByte(0xC97) != 0, r.ReadByte(0xC95) != 0, r.ReadByte(0xC96) != 0);
    }
}
