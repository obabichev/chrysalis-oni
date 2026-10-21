using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Scripting;

namespace OniNextgen.Simulation;

/// <summary>
/// Everything a <see cref="LevelWorld"/> reads from a level (milestone 5a): the geometry and its pieces, the level
/// objects, the script-character data, the character placements with their classes (as <see cref="CombatClass"/> for
/// the views and as <see cref="FighterSetup"/> for the world), the placed weapons and power-ups, the data set's armory,
/// text, sounds and game-sound sources, and the level's BSL files (null with scripts off or no folder). Owns the sound
/// library, which keeps the level file open for lazy decoding: dispose the data when the level is left.
/// </summary>
public sealed class LevelData : IDisposable
{
    public required int Number { get; init; }

    /// <summary>The ONLV name (e.g. <c>EnvWarehouse</c>), which names the script folder.</summary>
    public required string Name { get; init; }

    public required Level Level { get; init; }
    public LevelObjects Objects { get; init; } = LevelObjects.Empty;
    public LevelCharacterData Characters { get; init; } = LevelCharacterData.Empty;
    public IReadOnlyList<CharacterPlacement> Placements { get; init; } = Array.Empty<CharacterPlacement>();

    /// <summary>The classes of the placements and of the legacy setups, by class name, loaded with their animations.</summary>
    public IReadOnlyDictionary<string, CombatClass> Classes { get; init; } = new Dictionary<string, CombatClass>();

    /// <summary>What the world spawns for each class name (<see cref="FighterSetup.From(CombatClass)"/> of <see cref="Classes"/>).</summary>
    public IReadOnlyDictionary<string, FighterSetup> Setups { get; init; } = new Dictionary<string, FighterSetup>();

    /// <summary>The level's placed weapons (WEAP) and power-ups (PWRU).</summary>
    public IReadOnlyList<WeaponPlacement> Weapons { get; init; } = Array.Empty<WeaponPlacement>();
    public IReadOnlyList<PowerUpPlacement> PowerUps { get; init; } = Array.Empty<PowerUpPlacement>();

    public Armory Armory { get; init; } = Armory.Empty;

    /// <summary>
    /// The level's particle classes: the armory's plus every environment particle class of the level and
    /// <c>glass_shard</c> (ruling "Environment particle classes"); null: the armory's library.
    /// </summary>
    public ParticleLibrary? Particles { get; init; }

    /// <summary>The player start with its class (the views draw it); null when the level has none or its class is missing.</summary>
    public PlayerSetup? Player { get; init; }

    public GameText Text { get; init; } = GameText.Empty;
    public SoundLibrary Sounds { get; init; } = SoundLibrary.Empty;
    public GameSoundSources GameSounds { get; init; } = GameSoundSources.Empty;

    /// <summary>The level's script folder, parsed (R-BslFolder); null with scripts off or when the level has no folder.</summary>
    public ScriptLoad? Scripts { get; init; }

    public string GameDataFolder { get; init; } = "";
    public DataEdition Edition { get; init; }

    public void Dispose() => Sounds.Dispose();
}

/// <summary>How <see cref="LevelDataLoader"/> loads: with or without the scripts, a text encoding override, the load options.</summary>
public sealed record LevelDataOptions(bool Scripts = true, string? TextEncoding = null, LoadOptions? Load = null);

public static class LevelDataLoader
{
    /// <summary>
    /// Loads level <paramref name="level"/> for Play: the level (progress 0–0.7), its objects, script-character data,
    /// placements and their classes (0.9), text, sounds, game-sound sources and the script folder (1). Level data that
    /// fails to decode is a load issue of its part (lenient unless <see cref="LoadOptions.Strict"/>); a class that
    /// resolves nowhere is left out; format errors in a class propagate, as in Play before.
    /// </summary>
    public static LevelData Load(GameData data, int level, Armory armory, LevelDataOptions? options = null)
    {
        options ??= new LevelDataOptions();
        var load = options.Load ?? new LoadOptions();
        var progress = load.Progress;
        var geometry = LevelLoader.Load(data, level, new LoadOptions { Strict = load.Strict, Progress = p => progress?.Invoke(0.7f * p) });

        LevelObjects objects;
        LevelCharacterData characters;
        IReadOnlyList<CharacterPlacement> placements;
        IReadOnlyList<WeaponPlacement> weapons;
        IReadOnlyList<PowerUpPlacement> powerUps;
        var classes = new Dictionary<string, CombatClass>(StringComparer.Ordinal);
        GameSoundSources gameSounds;
        using (var files = data.OpenLevel(level))
        {
            objects = LevelObjectsLoader.Load(files, load);
            characters = LevelCharacterDataLoader.Load(files, load);
            placements = PlacementLoader.Read(files.Level);
            weapons = PlacementLoader.ReadWeapons(files.Level);
            powerUps = PlacementLoader.ReadPowerUps(files.Level);
            var animations = new Dictionary<InstanceRef, Animation>();
            var bodies = new CharacterLoadCache();
            var names = placements.Select(p => p.ClassName).Concat(characters.LegacySetups.Values.Select(s => s.ClassName));
            foreach (string name in names.Distinct(StringComparer.Ordinal))
                if (CharacterLoader.Find(files, name) is { } oncc)
                    classes[name] = CombatClassLoader.Load(files, oncc, load, animations, bodies);
            progress?.Invoke(0.9f);
            gameSounds = GameSoundSourcesLoader.Load(data, files, classes.Keys);
        }

        var text = GameTextLoader.Load(data, level, options.TextEncoding, load);
        var scripts = options.Scripts && ScriptFolder.Find(data.Folder, geometry.Name) is { } folder ? ScriptFolder.Load(folder) : null;
        var sounds = SoundLibraryLoader.Load(data, level, load);
        progress?.Invoke(1f);
        var start = placements.FirstOrDefault(p => p.IsPlayer);
        return new LevelData
        {
            Number = level, Name = geometry.Name, Level = geometry, Objects = objects, Characters = characters,
            Placements = placements, Classes = classes,
            Setups = classes.ToDictionary(c => c.Key, c => FighterSetup.From(c.Value), StringComparer.Ordinal),
            Weapons = weapons, PowerUps = powerUps, Armory = armory,
            Particles = ParticleLibrary.Load(armory.Particles.Records, armory.Particles.Roots, armory.Impacts,
                EnvironmentParticles.ClassNames(objects)),
            Player = start is not null && classes.TryGetValue(start.ClassName, out var playerClass)
                ? new PlayerSetup { Placement = start, Class = playerClass, Weapons = weapons, PowerUps = powerUps }
                : null,
            Text = text, Sounds = sounds, GameSounds = gameSounds, Scripts = scripts, GameDataFolder = data.Folder,
            Edition = data.Edition,
        };
    }
}
