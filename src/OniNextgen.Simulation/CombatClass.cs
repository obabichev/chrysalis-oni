using OniNextgen.Formats;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Simulation;

/// <summary>
/// A class's combat numbers from its ONCC (docs/formats/combat.md §4.2, §7), in hit points and ticks: base health, the
/// fight-mode timer, the AI's random wait before getting up and knockdown resistance. Defaults are Konoko's.
/// </summary>
public sealed record CombatStats(int Health, int FightModeTicks, int DazedMin, int DazedMax, bool KnockdownResistant,
    bool Daodan = false, bool SuperShield = false)
{
    public static readonly CombatStats Konoko = new(200, 300, 6, 24, false);

    public static CombatStats From(OnccCombat c) => new(c.Health, c.FightModeTicks, c.DazedMin, c.DazedMax, c.KnockdownResistant, c.Daodan, c.SuperShield);
}

/// <summary>
/// A class's firearm numbers from its ONCC (docs/formats/weapons.md §2.1, §6.2; particles.md §4, §6.1): weapon hand,
/// the 7 damage-type factors (resistance to a shot's stun and knockback), the 13 AI weapon skills, aim prediction, the
/// 19 body-part materials (CBPM, bone order, names without the Mtrl prefix) and the boss shield's protection (R-BossShield).
/// </summary>
public sealed record ShooterStats(bool LeftHanded, IReadOnlyList<float> DamageFactors,
    IReadOnlyList<OnccWeaponSkill> WeaponSkills, OnccTargeting Targeting, IReadOnlyList<string> BodyMaterials,
    float BossShieldProtect = 0.5f)
{
    /// <summary>A skill that neither helps nor hurts: no recoil compensation or error, multiplier 1, no extra delay.</summary>
    public static readonly OnccWeaponSkill NeutralSkill = new(0, 0, 0, 1, 1, 0, 0);

    /// <summary>Right-handed, no resistances, neutral skills, Konoko's aim prediction, every bone Default.</summary>
    public static readonly ShooterStats Default = new(false, new float[Oncc.DamageTypeCount],
        Enumerable.Repeat(NeutralSkill, Oncc.WeaponSkillCount).ToArray(), new OnccTargeting(0.5f, 25, 5, 15, 60, 1),
        Enumerable.Repeat(ImpactData.DefaultMaterial, Bones.Count).ToArray());

    public static ShooterStats From(OnccArmed armed, IReadOnlyList<string> materials) =>
        new(armed.LeftHanded, armed.DamageFactors, armed.WeaponSkills, armed.Targeting, materials, armed.BossShieldProtectAmount);

    /// <summary>The bone that holds the weapon (R-Grip): the left fist for left-handed classes (ninjas), else the right.</summary>
    public int WeaponHandBone => (int)(LeftHanded ? Bone.LeftFist : Bone.RightFist);

    /// <summary>The skill block a firing mode uses: its SkillIndex is an index (1 = w1 … 12 = w12); out of range → neutral.</summary>
    public OnccWeaponSkill SkillFor(OnwcFiringMode mode) =>
        mode.SkillIndex < WeaponSkills.Count ? WeaponSkills[mode.SkillIndex] : NeutralSkill;
}

/// <summary>Everything the combat world needs about a character class: body and textures, animations, air and combat numbers.</summary>
public sealed class CombatClass
{
    public required Character Character { get; init; }
    public required MovementSet Moves { get; init; }
    public required AirPhysics Air { get; init; }
    public required CombatStats Stats { get; init; }

    /// <summary>Weapon hand, damage factors, AI weapon skills and body materials.</summary>
    public ShooterStats Shooter { get; init; } = ShooterStats.Default;

    /// <summary>The class's aiming screens (TRSC, weapons.md §3.2).</summary>
    public AimingScreens Screens { get; init; } = AimingScreens.None;

    /// <summary>The class's AI block: vision cone, memory and alert timers, hearing, vocalisations (ai.md §1.2).</summary>
    public OnccAi Ai { get; init; } = OnccAi.Default;

    /// <summary>The class's melee impacts and particles (CBPI, ONIA, ONCP; R-MeleeImpact, R-AnimParticles).</summary>
    public CharacterEffects Effects { get; init; } = CharacterEffects.None;

    /// <summary>The class's death particle and body delete delay (R-DeathParticle).</summary>
    public OnccDeath Death { get; init; } = OnccDeath.None;

    /// <summary>The class name without the ONCC prefix.</summary>
    public string Name => Character.ClassName;

    public ControllerSettings Settings => new() { Air = Air, BodyScale = Character.BodyScale };

    public override string ToString() => Name;
}

public static class CombatClassLoader
{
    /// <summary>
    /// Loads one class while the level's files are open. <paramref name="cache"/> shares decoded animations between the
    /// classes of one load (most classes share their parent collections).
    /// </summary>
    public static CombatClass Load(LevelFiles files, InstanceRef oncc, LoadOptions? options = null,
        IDictionary<InstanceRef, Animation>? animationCache = null, CharacterLoadCache? characterCache = null)
    {
        var character = CharacterLoader.Load(files, oncc, options, characterCache);
        return new CombatClass
        {
            Character = character,
            Moves = MovementSet.Load(character.Animations, animationCache),
            Air = AirPhysics.From(Oncc.ReadAir(oncc)),
            Stats = CombatStats.From(Oncc.ReadCombat(oncc)),
            Shooter = LoadShooter(files, oncc),
            Screens = new AimingScreens(AimingScreenLoader.Load(files, oncc)),
            Ai = Oncc.ReadAi(oncc),
            Effects = CharacterEffects.Load(files, oncc),
            Death = Oncc.ReadDeath(oncc),
        };
    }

    /// <summary>The ONCC firearm fields; a class without a CBPM gets Default on every bone.</summary>
    public static ShooterStats LoadShooter(LevelFiles files, InstanceRef oncc)
    {
        var armed = Oncc.ReadArmed(oncc);
        var materials = files.Resolve(oncc, armed.BodyMaterials) is { } cbpm
            ? Cbpm.ReadMaterials(files, cbpm)
            : ShooterStats.Default.BodyMaterials;
        return ShooterStats.From(armed, materials);
    }

    /// <summary>
    /// Every class the level places, once each, in placement order (spec §3.2 "a class list"). Classes that resolve
    /// nowhere (vanilla level 18's two striker_easy_1) are skipped; format errors propagate.
    /// </summary>
    public static IReadOnlyList<CombatClass> LoadPlaced(GameData data, int level, LoadOptions? options = null)
    {
        using var files = data.OpenLevel(level);
        var animations = new Dictionary<InstanceRef, Animation>();
        var characters = new CharacterLoadCache();
        var result = new List<CombatClass>();
        foreach (string name in PlacementLoader.Read(files.Level).Select(p => p.ClassName).Distinct(StringComparer.Ordinal))
        {
            if (CharacterLoader.Find(files, name) is not { } oncc) continue;
            result.Add(Load(files, oncc, options, animations, characters));
        }
        return result;
    }
}
