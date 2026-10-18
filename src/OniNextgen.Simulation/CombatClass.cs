using OniNextgen.Formats;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Simulation;

/// <summary>
/// A class's combat numbers from its ONCC (docs/formats/combat.md §4.2, §7), in hit points and ticks: base health, the
/// fight-mode timer, the AI's random wait before getting up and knockdown resistance. Defaults are Konoko's.
/// </summary>
public sealed record CombatStats(int Health, int FightModeTicks, int DazedMin, int DazedMax, bool KnockdownResistant)
{
    public static readonly CombatStats Konoko = new(200, 300, 6, 24, false);

    public static CombatStats From(OnccCombat c) => new(c.Health, c.FightModeTicks, c.DazedMin, c.DazedMax, c.KnockdownResistant);
}

/// <summary>Everything the combat world needs about a character class: body and textures, animations, air and combat numbers.</summary>
public sealed class CombatClass
{
    public required Character Character { get; init; }
    public required MovementSet Moves { get; init; }
    public required AirPhysics Air { get; init; }
    public required CombatStats Stats { get; init; }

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
        };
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
