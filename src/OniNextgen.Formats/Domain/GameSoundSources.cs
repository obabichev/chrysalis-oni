using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Formats.Domain;

/// <summary>
/// Every game sound the level's data names outside the scripts (docs/formats/sound.md §4, §7): placed sound volumes,
/// the sound-animation tables by variant with the variants' parent chain, the placed classes' pain sounds, animation
/// impacts and variants, the game-settings event sounds, and (through <see cref="Ambients"/> and <see cref="Impulses"/>)
/// the door, laser-trigger and impact effect sounds. TRAM sound lists travel with the animations themselves.
/// </summary>
public sealed class GameSoundSources
{
    public required IReadOnlyList<PlacedSound> Placed { get; init; }
    /// <summary>Sound-animation tables by variant name, ignoring case (<c>Konoko</c> = ONCV <c>konoko</c>).</summary>
    public required IReadOnlyDictionary<string, SoundAnimationTable> Variants { get; init; }

    /// <summary>Character variants by name (ignoring case) with their parent, as level0's ONCV give them.</summary>
    public required IReadOnlyDictionary<string, string?> VariantParents { get; init; }

    /// <summary>Pain and impact names by class name (without the ONCC prefix).</summary>
    public required IReadOnlyDictionary<string, OnccSounds> Classes { get; init; }

    public required GameEventSounds Events { get; init; }

    /// <summary>Every ambient named: placed volumes, game-settings conditions, laser-trigger active loops (distinct).</summary>
    public required IReadOnlyList<string> Ambients { get; init; }

    /// <summary>Every impulse named: pain, sound-animation, events, doors, laser hits, impact effects (distinct).</summary>
    public required IReadOnlyList<string> Impulses { get; init; }

    public required IReadOnlyList<LoadIssue> Issues { get; init; }

    /// <summary>
    /// The tables a character of <paramref name="variant"/> consults, nearest first: its own, then its parents' up to
    /// the root (variants without a table are skipped; a cycle ends the walk).
    /// </summary>
    public IReadOnlyList<SoundAnimationTable> VariantChain(string variant)
    {
        var result = new List<SoundAnimationTable>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (string? v = variant; v is not null && seen.Add(v); v = VariantParents.GetValueOrDefault(v))
            if (Variants.TryGetValue(v, out var table)) result.Add(table);
        return result;
    }

    public static GameSoundSources Empty { get; } = new()
    {
        Placed = Array.Empty<PlacedSound>(),
        Variants = new Dictionary<string, SoundAnimationTable>(),
        VariantParents = new Dictionary<string, string?>(),
        Classes = new Dictionary<string, OnccSounds>(),
        Events = GameEventSounds.Empty,
        Ambients = Array.Empty<string>(),
        Impulses = Array.Empty<string>(),
        Issues = Array.Empty<LoadIssue>(),
    };
}

public static class GameSoundSourcesLoader
{
    /// <summary>
    /// Reads the level's placed sounds and door and laser-trigger classes, level0's sound-animation tables, game
    /// settings and impact effects, and the sounds of the given classes. Lenient: whatever fails to read is an issue
    /// and is left out.
    /// </summary>
    public static GameSoundSources Load(GameData data, LevelFiles files, IEnumerable<string> classNames)
    {
        var issues = new List<LoadIssue>();
        T Lenient<T>(Func<T> read, T fallback, string what)
        {
            try
            {
                return read();
            }
            catch (Exception ex) when (ex is OniFormatException or ArgumentException)
            {
                issues.Add(new LoadIssue($"{what}: {ex.Message}"));
                return fallback;
            }
        }

        var placed = Lenient(() => PlacedSounds.ReadAll(files.Level), Array.Empty<PlacedSound>(), "placed sounds (SNDG)");
        var variants = new Dictionary<string, SoundAnimationTable>(StringComparer.OrdinalIgnoreCase);
        foreach (var t in Lenient(() => Sabd.ReadAll(data.Globals), Array.Empty<SoundAnimationTable>(), "sound-animation tables (SABD)"))
            variants.TryAdd(t.Variant, t);
        var parents = Lenient(() => CharacterVariants.ReadParents(data.Globals), new Dictionary<string, string?>(),
            "character variants (ONCV)");
        var events = Lenient(() => GameSettingsSounds.Read(data.Globals), GameEventSounds.Empty, "game settings (ONGS)");

        var classes = new Dictionary<string, OnccSounds>(StringComparer.Ordinal);
        foreach (var name in classNames.Distinct())
            if (CharacterLoader.Find(files, name) is { } oncc && Lenient(() => Oncc.ReadSounds(oncc), null, $"class {name}") is { } sounds)
                classes[name] = sounds;

        var ambients = new List<string>();
        var impulses = new List<string>();
        ambients.AddRange(placed.Select(p => p.Ambient));
        ambients.AddRange(events.Conditions);
        impulses.AddRange(classes.Values.SelectMany(c => new[] { c.HurtLight, c.HurtMedium, c.HurtHeavy, c.Death }));
        impulses.AddRange(variants.Values.SelectMany(v => v.Entries).Select(e => e.Impulse));
        impulses.AddRange(events.Events);

        var objects = LevelObjectLists.Read(files.Level);
        foreach (var name in objects.Doors.Select(d => d.ClassName).Distinct())
            if (Lenient(() => ObjectClasses.Door(files, name), null, $"door class {name}") is { } door)
                impulses.AddRange(new[] { door.OpenSound, door.CloseSound });
        foreach (var name in objects.LaserTriggers.Select(t => t.ClassName).Distinct())
            if (Lenient(() => ObjectClasses.LaserTrigger(files, name), null, $"laser trigger class {name}") is { } trigger)
            {
                ambients.Add(trigger.ActiveSound);
                impulses.Add(trigger.HitSound);
            }
        foreach (var name in objects.Turrets.Select(t => t.ClassName).Distinct())
            if (Lenient(() => ObjectClasses.Turret(files, name), null, $"turret class {name}") is { } turret) ambients.Add(turret.ActiveSound);
        var impacts = Lenient(() => ImpactDataLoader.Load(data.Globals), ImpactData.Empty, "impact effects (EINO)");
        impulses.AddRange(impacts.Table.Effects.Select(e => e.Sound ?? ""));

        return new GameSoundSources
        {
            Placed = placed,
            Variants = variants,
            VariantParents = parents,
            Classes = classes,
            Events = events,
            Ambients = ambients.Where(n => n.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
            Impulses = impulses.Where(n => n.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
            Issues = issues,
        };
    }
}
