using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Formats.Domain;

/// <summary>The items a character leaves when it dies (CHAR inventory "drop" counts; scripted-characters.md §10.1).</summary>
public readonly record struct CharacterDrops(int Clips, int Cells, int Hypos, int Shields, int Cloaks);

/// <summary>
/// A character placed by a level (spec §8.10). Position is the floor point under the feet (raw Oni units); only the Y
/// rotation is used. The script fields (scripts, job, path and profile ids, drops) are what script control reads
/// (scripted-characters.md §2); the stored Spawned flag (0x20) is run-time state and ignored (R-Spawn).
/// </summary>
public sealed record CharacterPlacement(uint Id, string ClassName, string Name, string Weapon, Vector3 Position,
    float FacingDegrees, CharacterFlags Flags, CharacterTeam Team)
{
    /// <summary>Health added to the class's base health (CHAR 0x1C8; docs/formats/combat.md §7).</summary>
    public int AdditionalHealth { get; init; }

    /// <summary>"Fullness of the current ammo clip" in percent (CHAR 0x1F4; R-Magazine).</summary>
    public uint AmmoPercentage { get; init; }

    /// <summary>Spare ballistic clips the character can use (CHAR 0x1D8, the first inventory "use" count).</summary>
    public int SpareClips { get; init; }

    /// <summary>Spare energy cells the character can use (CHAR 0x1DC).</summary>
    public int SpareCells { get; init; }

    /// <summary>Spare hypos the character can use (CHAR 0x1E0).</summary>
    public int SpareHypos { get; init; }

    /// <summary>Shield "use" count (CHAR 0x1E4); 1 means a full shield.</summary>
    public int Shield { get; init; }

    /// <summary>Invisibility "use" count (CHAR 0x1E8).</summary>
    public int Cloak { get; init; }

    /// <summary>What the character drops at death (the "drop" half of each inventory pair).</summary>
    public CharacterDrops Drops { get; init; }

    /// <summary>The eight script functions (spawn, die, combat, alarm, hurt, defeated, out of ammo, no path).</summary>
    public CharacterScripts Scripts { get; init; } = CharacterScripts.None;

    /// <summary>The AI's job when it has nothing else to do (CHAR 0x1CC; 1 idle, 3 patrol).</summary>
    public CharacterJob Job { get; init; }

    /// <summary>The PATR <c>PatrolId</c> of the job's path (CHAR 0x1D0; not an object id).</summary>
    public int PatrolId { get; init; }

    /// <summary>Combat (CMBT), melee (MELE) and neutral (NEUT) profile ids; −1 none.</summary>
    public int CombatId { get; init; } = -1;

    public int MeleeId { get; init; } = -1;
    public int NeutralId { get; init; } = -1;

    /// <summary>
    /// The four alert levels (CHAR 0x1F8; ai.md §1.1): initial, minimum, job start, investigate. The default is the
    /// original's for a placement-less character: Low, Low, Low, Medium.
    /// </summary>
    public IReadOnlyList<CharacterAlert> Alert { get; init; } = DefaultAlert;

    public CharacterAlert InitialAlert => Alert[0];
    public CharacterAlert MinimumAlert => Alert[1];
    public CharacterAlert JobStartAlert => Alert[2];
    public CharacterAlert InvestigateAlert => Alert[3];

    /// <summary>The alarm groups the character answers (CHAR 0x208): bit <c>1 &lt;&lt; group</c> per group 0–31.</summary>
    public uint AlarmGroups { get; init; }

    /// <summary>
    /// The pursuit modes (CHAR 0x20C) for a strong unseen, weak unseen, strong seen and weak seen contact. Default Look,
    /// Forget, Look, Look.
    /// </summary>
    public IReadOnlyList<CharacterPursuit> Pursuit { get; init; } = DefaultPursuit;

    /// <summary>What the AI does when its contact is forgotten (CHAR 0x21C).</summary>
    public CharacterLostBehavior LostContact { get; init; }

    /// <summary>Never fights; panics instead (CHAR flag 0x8, R-Panic).</summary>
    public bool NonCombatant => (Flags & CharacterFlags.NonCombatant) != 0;

    /// <summary>Its contacts never decay (CHAR flag 0x100).</summary>
    public bool Omniscient => (Flags & CharacterFlags.Omniscient) != 0;

    /// <summary>Whether the character answers alarm group <paramref name="group"/> (0–31; others never).</summary>
    public bool InAlarmGroup(int group) => group is >= 0 and < 32 && (AlarmGroups & (1u << group)) != 0;

    public static readonly IReadOnlyList<CharacterAlert> DefaultAlert =
        new[] { CharacterAlert.Low, CharacterAlert.Low, CharacterAlert.Low, CharacterAlert.Medium };

    public static readonly IReadOnlyList<CharacterPursuit> DefaultPursuit =
        new[] { CharacterPursuit.Look, CharacterPursuit.Forget, CharacterPursuit.Look, CharacterPursuit.Look };

    /// <summary>The character carries the LSI (CHAR flag 0x200).</summary>
    public bool HasLsi => (Flags & CharacterFlags.HasLSI) != 0;

    /// <summary><c>ai2_spawn</c> may create it again while a copy exists or after it died (CHAR flag 0x10).</summary>
    public bool CanSpawnMultiple => (Flags & CharacterFlags.CanSpawnMultiple) != 0;

    /// <summary>Damage that would kill leaves 1 health (CHAR flag 0x40).</summary>
    public bool Unkillable => (Flags & CharacterFlags.Unkillable) != 0;

    /// <summary>The magazine never empties (CHAR flag 0x80).</summary>
    public bool InfiniteAmmo => (Flags & CharacterFlags.InfiniteAmmo) != 0;

    /// <summary>The character starts with a weapon: its weapon name is neither empty nor the literal <c>none</c>.</summary>
    public bool HasWeapon => Weapon.Length > 0 && Weapon != "none";

    public bool IsPlayer => (Flags & CharacterFlags.IsPlayer) != 0;
    public bool InitiallyPresent => (Flags & CharacterFlags.NotInitiallyPresent) == 0;

    /// <summary>Rotation of the character frame in Oni space: about +Y by the facing, so +Z (forward) turns to <see cref="Forward"/>.</summary>
    public Quaternion Facing => Quaternion.CreateFromAxisAngle(Vector3.UnitY, FacingDegrees * MathF.PI / 180f);

    /// <summary>(sin Y, 0, cos Y) in Oni coordinates.</summary>
    public Vector3 Forward => Vector3.Transform(Vector3.UnitZ, Facing);

    public static CharacterPlacement From(CharObject c) =>
        new(c.Id, c.ClassName, c.Name, c.Weapon, c.Position, c.Rotation.Y, c.Flags, c.Team)
        {
            AdditionalHealth = c.AdditionalHealth, AmmoPercentage = c.AmmoPercentage, SpareClips = c.Inventory[0],
            SpareCells = c.Inventory[2], SpareHypos = c.Inventory[4], Shield = c.Inventory[6], Cloak = c.Inventory[8],
            Drops = new CharacterDrops(c.Inventory[1], c.Inventory[3], c.Inventory[5], c.Inventory[7], c.Inventory[9]),
            Scripts = CharacterScripts.From(c.Scripts), Job = c.Job, PatrolId = c.PatrolPath, CombatId = c.CombatId,
            MeleeId = c.MeleeId, NeutralId = c.NeutralId, Alert = c.Alert, AlarmGroups = c.AlarmGroups,
            Pursuit = c.Pursuit, LostContact = c.LostContact,
        };
}

public static class PlacementLoader
{
    /// <summary>The level BINA holding the CHAR object list (its name repeats the reversed OBJC tag).</summary>
    public const string CharacterBinaryName = "BINACJBOCharacter";

    /// <summary>The level BINAs holding the WEAP and PWRU object lists.</summary>
    public const string WeaponBinaryName = "BINACJBOWeapon", PowerUpBinaryName = "BINACJBOPowerUp";

    /// <summary>The CHAR objects of a level file, in file order; empty when the level has none.</summary>
    public static IReadOnlyList<CharacterPlacement> Read(InstanceFile level) =>
        ReadObjects(level, CharacterBinaryName, CharObjects.Id, (o, context) => CharacterPlacement.From(CharObjects.Read(o, context)));

    /// <summary>The WEAP objects of a level file (weapons lying in the level), in file order.</summary>
    public static IReadOnlyList<WeaponPlacement> ReadWeapons(InstanceFile level) =>
        ReadObjects(level, WeaponBinaryName, WeaponObjects.Id, WeaponObjects.Read);

    /// <summary>The PWRU objects of a level file (clips, cells, hypos, shields, cloaks, LSI), in file order.</summary>
    public static IReadOnlyList<PowerUpPlacement> ReadPowerUps(InstanceFile level) =>
        ReadObjects(level, PowerUpBinaryName, PowerUpObjects.Id, PowerUpObjects.Read);

    private static IReadOnlyList<T> ReadObjects<T>(InstanceFile level, string binaryName, Tag type, Func<ObjcObject, string, T> read)
    {
        if (!level.TryFind(binaryName, out int index)) return Array.Empty<T>();
        var bina = new InstanceRef(level, index);
        string context = $"{level.FileName} #{index} {bina.Tag}";
        var list = Objc.Parse(Bina.ReadData(bina), context);
        return list.Objects.Where(o => o.Type == type).Select(o => read(o, context)).ToList();
    }
}

/// <summary>A level's placed characters with their classes loaded (idle pose ready), spec §3.4 "Characters in levels".</summary>
public sealed class LevelCharacters
{
    public required IReadOnlyList<CharacterPlacement> Placements { get; init; }

    /// <summary>Loaded classes by class name (without the ONCC prefix).</summary>
    public required IReadOnlyDictionary<string, Character> Classes { get; init; }

    /// <summary>Placements whose class resolves nowhere (vanilla level 18: two striker_easy_1) or failed to load.</summary>
    public required IReadOnlyList<CharacterPlacement> Unresolved { get; init; }

    public required IReadOnlyList<LoadIssue> Issues { get; init; }
    public required IReadOnlyList<string> UnresolvedPlaceholders { get; init; }

    public Character? ClassOf(CharacterPlacement placement) => Classes.GetValueOrDefault(placement.ClassName);
}

public static class LevelCharactersLoader
{
    /// <summary>
    /// Reads the level's CHAR placements and loads each distinct class once (level file first, then level0).
    /// Strict mode throws on format errors; in lenient mode a bad placement list is an issue and yields no placements,
    /// and a class that fails to load is an issue. Unresolved classes are always counted, never errors.
    /// </summary>
    public static LevelCharacters Load(GameData data, int level, LoadOptions? options = null)
    {
        options ??= new LoadOptions();
        using var files = data.OpenLevel(level);
        var issues = new List<LoadIssue>();
        IReadOnlyList<CharacterPlacement> placements;
        try
        {
            placements = PlacementLoader.Read(files.Level);
        }
        catch (OniFormatException ex) when (!options.Strict)
        {
            // A bad placement list loses the level's characters, never the level (lenient policy).
            issues.Add(new LoadIssue(ex.Message));
            placements = Array.Empty<CharacterPlacement>();
        }
        var classes = new Dictionary<string, Character>(StringComparer.Ordinal);
        var failed = new HashSet<string>(StringComparer.Ordinal);
        var unresolved = new List<string>();
        var cache = new CharacterLoadCache();
        var names = placements.Select(p => p.ClassName).Distinct().ToList();
        for (int i = 0; i < names.Count; i++)
        {
            string name = names[i];
            if (CharacterLoader.Find(files, name) is not { } oncc)
            {
                failed.Add(name);
                unresolved.Add(CharacterLoader.ClassPrefix + name);
            }
            else
            {
                try
                {
                    var character = CharacterLoader.Load(files, oncc, options, cache);
                    classes[name] = character;
                    issues.AddRange(character.Issues);
                    unresolved.AddRange(character.UnresolvedPlaceholders);
                }
                catch (OniFormatException ex) when (!options.Strict)
                {
                    failed.Add(name);
                    issues.Add(new LoadIssue(ex.Message));
                }
            }
            options.Progress?.Invoke((i + 1f) / names.Count);
        }

        return new LevelCharacters
        {
            Placements = placements,
            Classes = classes,
            Unresolved = placements.Where(p => failed.Contains(p.ClassName)).ToList(),
            Issues = issues,
            UnresolvedPlaceholders = unresolved.Distinct().ToList(),
        };
    }
}
