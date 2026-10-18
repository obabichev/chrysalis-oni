using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Formats.Domain;

/// <summary>
/// A character placed by a level (spec §8.10). Position is the floor point under the feet (raw Oni units); only the Y
/// rotation is used. Flags such as NotInitiallyPresent are kept but not acted on (scripting is milestone 5).
/// </summary>
public sealed record CharacterPlacement(uint Id, string ClassName, string Name, string Weapon, Vector3 Position,
    float FacingDegrees, CharacterFlags Flags, CharacterTeam Team)
{
    /// <summary>Health added to the class's base health (CHAR 0x1C8; docs/formats/combat.md §7).</summary>
    public int AdditionalHealth { get; init; }

    public bool IsPlayer => (Flags & CharacterFlags.IsPlayer) != 0;
    public bool InitiallyPresent => (Flags & CharacterFlags.NotInitiallyPresent) == 0;

    /// <summary>Rotation of the character frame in Oni space: about +Y by the facing, so +Z (forward) turns to <see cref="Forward"/>.</summary>
    public Quaternion Facing => Quaternion.CreateFromAxisAngle(Vector3.UnitY, FacingDegrees * MathF.PI / 180f);

    /// <summary>(sin Y, 0, cos Y) in Oni coordinates.</summary>
    public Vector3 Forward => Vector3.Transform(Vector3.UnitZ, Facing);

    public static CharacterPlacement From(CharObject c) =>
        new(c.Id, c.ClassName, c.Name, c.Weapon, c.Position, c.Rotation.Y, c.Flags, c.Team) { AdditionalHealth = c.AdditionalHealth };
}

public static class PlacementLoader
{
    /// <summary>The level BINA holding the CHAR object list (its name repeats the reversed OBJC tag).</summary>
    public const string CharacterBinaryName = "BINACJBOCharacter";

    /// <summary>The CHAR objects of a level file, in file order; empty when the level has none.</summary>
    public static IReadOnlyList<CharacterPlacement> Read(InstanceFile level)
    {
        if (!level.TryFind(CharacterBinaryName, out int index)) return Array.Empty<CharacterPlacement>();
        var bina = new InstanceRef(level, index);
        string context = $"{level.FileName} #{index} {bina.Tag}";
        var list = Objc.Parse(Bina.ReadData(bina), context);
        return list.Objects.Where(o => o.Type == CharObjects.Id)
            .Select(o => CharacterPlacement.From(CharObjects.Read(o, context))).ToList();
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
