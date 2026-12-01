using System.Numerics;
using System.Text.RegularExpressions;
using OniNextgen.Formats;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Simulation;

/// <summary>
/// What a challenge's <see cref="LevelData"/> carries besides its room: the classes (loaded from wherever the data keeps
/// them), their setups (null: made from <see cref="Classes"/>; the unit tests give them directly), the armory and
/// particles, the host level's text, sounds and HUD, and level0's profiles and difficulty columns.
/// </summary>
public sealed record ChallengeAssets
{
    public IReadOnlyDictionary<string, CombatClass> Classes { get; init; } = new Dictionary<string, CombatClass>();
    public IReadOnlyDictionary<string, FighterSetup>? Setups { get; init; }
    public Armory Armory { get; init; } = Armory.Empty;
    public ParticleLibrary? Particles { get; init; }
    public GameText Text { get; init; } = GameText.Empty;
    public SoundLibrary Sounds { get; init; } = SoundLibrary.Empty;
    public GameSoundSources GameSounds { get; init; } = GameSoundSources.Empty;
    public InterfaceData Interface { get; init; } = InterfaceData.Empty;
    public IReadOnlyDictionary<int, CombatProfile> CombatProfiles { get; init; } = new Dictionary<int, CombatProfile>();
    public IReadOnlyDictionary<int, MeleeProfile> MeleeProfiles { get; init; } = new Dictionary<int, MeleeProfile>();
    public IReadOnlyDictionary<Difficulty, DifficultyFactors> DifficultyColumns { get; init; } =
        new Dictionary<Difficulty, DifficultyFactors> { [Difficulty.Normal] = DifficultyFactors.Normal };
    public string GameDataFolder { get; init; } = "";
    public DataEdition Edition { get; init; }
}

/// <summary>A challenge as a level (challenge spec §1, §2): her placement at the start, the file's items as placed weapons and power-ups, no scripts.</summary>
public static class ChallengeData
{
    public static LevelData Create(ChallengeLevel level, Level geometry, ChallengeAssets assets)
    {
        var start = PlayerPlacement(level);
        var weapons = Weapons(level);
        var powerUps = PowerUps(level);
        return new LevelData
        {
            Number = level.Number,
            Name = level.Name,
            Level = geometry,
            Placements = new[] { start },
            Classes = assets.Classes,
            Setups = assets.Setups ?? assets.Classes.ToDictionary(c => c.Key, c => FighterSetup.From(c.Value), StringComparer.Ordinal),
            Weapons = weapons,
            PowerUps = powerUps,
            Armory = assets.Armory,
            Particles = assets.Particles,
            Player = assets.Classes.TryGetValue(ChallengeLevel.PlayerClass, out var konoko)
                ? new PlayerSetup { Placement = start, Class = konoko, Weapons = weapons, PowerUps = powerUps }
                : null,
            Text = assets.Text,
            Sounds = assets.Sounds,
            GameSounds = assets.GameSounds,
            Interface = assets.Interface,
            GameDataFolder = assets.GameDataFolder,
            Edition = assets.Edition,
            CombatProfiles = assets.CombatProfiles,
            MeleeProfiles = assets.MeleeProfiles,
            Difficulty = assets.DifficultyColumns.GetValueOrDefault(Difficulty.Normal, DifficultyFactors.Normal),
            DifficultyColumns = assets.DifficultyColumns,
            Challenge = level,
        };
    }

    /// <summary>Konoko at the file's start: unarmed, on her own team (LevelWorld.SpawnPlayer spawns her from it).</summary>
    public static CharacterPlacement PlayerPlacement(ChallengeLevel level) =>
        new(1, ChallengeLevel.PlayerClass, "konoko", "", level.PlayerStart.At, level.PlayerStart.FacingDegrees, CharacterFlags.IsPlayer, CharacterTeam.Konoko);

    public static IReadOnlyList<WeaponPlacement> Weapons(ChallengeLevel level) => level.Items.Where(i => i.Kind == ChallengeItemKind.Weapon)
        .Select((i, n) => new WeaponPlacement((uint)(n + 1), i.Weapon!, i.At, new Vector3(0, i.FacingDegrees, 0), 0)).ToList();

    public static IReadOnlyList<PowerUpPlacement> PowerUps(ChallengeLevel level) => level.Items.Where(i => i.Kind != ChallengeItemKind.Weapon)
        .Select((i, n) => new PowerUpPlacement((uint)(n + 1), Kind(i.Kind), i.At, new Vector3(0, i.FacingDegrees, 0))).ToList();

    public static PowerUpKind Kind(ChallengeItemKind kind) => kind switch
    {
        ChallengeItemKind.Ammo => PowerUpKind.Ammo,
        ChallengeItemKind.Cell => PowerUpKind.EnergyCell,
        ChallengeItemKind.Hypo => PowerUpKind.Hypo,
        ChallengeItemKind.Shield => PowerUpKind.Shield,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "a weapon is not a power-up"),
    };
}

/// <summary>A challenge's classes (challenge spec §2): found in the data's catalogue, stood in for when missing, loaded from their own files.</summary>
public static partial class ChallengeClasses
{
    [GeneratedRegex("_[0-9]+$", RegexOptions.CultureInvariant)]
    private static partial Regex Number();

    /// <summary>
    /// The nearest class of the same kind as <paramref name="wanted"/> (spec §2): one with the same name but its last number
    /// (<c>striker_med_9</c> → <c>striker_med_1</c>), else one of the same family, the first word, case ignored
    /// (<c>striker_super_1</c> → <c>striker_easy_1</c>); ordinal order decides. Null: none.
    /// </summary>
    public static string? Substitute(string wanted, IEnumerable<string> available)
    {
        var sorted = available.Where(n => n != wanted).Order(StringComparer.Ordinal).ToList();
        string stem = Number().Replace(wanted, "");
        string family = wanted.Split('_')[0];
        return sorted.FirstOrDefault(n => Number().Replace(n, "") == stem)
            ?? sorted.FirstOrDefault(n => string.Equals(n.Split('_')[0], family, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>The level with every enemy class the data lacks replaced by its <see cref="Substitute"/> (one log line each); none: the file's line fails.</summary>
    public static ChallengeLevel Resolve(ChallengeLevel level, IReadOnlyCollection<string> available, Action<string> log)
    {
        if (!available.Contains(ChallengeLevel.PlayerClass)) throw new InvalidOperationException($"the data has no {ChallengeLevel.PlayerClass}");
        var waves = level.Waves.Select(w => w with
        {
            Enemies = w.Enemies.Select(e =>
            {
                if (available.Contains(e.ClassName)) return e;
                string sub = Substitute(e.ClassName, available)
                             ?? throw new ChallengeFormatException(level.Name + ".level", e.Line, $"class {e.ClassName} is not in the data and has no stand-in of its kind");
                log($"challenge {level.Name}: class {e.ClassName} is not in the data; {sub} stands in (line {e.Line})");
                return e with { ClassName = sub };
            }).ToList(),
        }).ToList();
        return level with { Waves = waves };
    }

    /// <summary>
    /// The classes by name and their pain sounds, each from the file that has it (<paramref name="levelOf"/>: level0 = 0),
    /// every file opened once. A class whose sounds fail to read plays none; the failure is an issue (as
    /// <see cref="GameSoundSourcesLoader"/> treats it).
    /// </summary>
    public static (IReadOnlyDictionary<string, CombatClass> Classes, IReadOnlyDictionary<string, OnccSounds> Sounds, IReadOnlyList<LoadIssue> Issues) Load(
        GameData data, IReadOnlyDictionary<string, int> levelOf, IEnumerable<string> names, LoadOptions load)
    {
        var classes = new Dictionary<string, CombatClass>(StringComparer.Ordinal);
        var sounds = new Dictionary<string, OnccSounds>(StringComparer.Ordinal);
        var issues = new List<LoadIssue>();
        foreach (var group in names.Distinct(StringComparer.Ordinal).GroupBy(n => levelOf[n]).OrderBy(g => g.Key))
        {
            using var files = data.OpenFiles(group.Key);
            var animations = new Dictionary<InstanceRef, Animation>();
            var bodies = new CharacterLoadCache();
            foreach (string name in group.Order(StringComparer.Ordinal))
            {
                var oncc = CharacterLoader.Find(files, name)!.Value;
                classes[name] = CombatClassLoader.Load(files, oncc, load, animations, bodies);
                try
                {
                    sounds[name] = Oncc.ReadSounds(oncc);
                }
                catch (Exception ex) when (ex is OniFormatException or ArgumentException)
                {
                    issues.Add(new LoadIssue($"class {name}: {ex.Message}"));
                }
            }
        }
        return (classes, sounds, issues);
    }

    /// <summary>
    /// The game sounds a challenge needs: level0's tables and events through the host's files, and the classes' pain
    /// sounds (<see cref="Load"/> read them from the files that hold the classes; vanilla spreads them). Nothing is
    /// placed: the host level's sound volumes stand in its own rooms, not ours.
    /// </summary>
    public static GameSoundSources Sounds(GameData data, LevelFiles host, IReadOnlyDictionary<string, OnccSounds> classes, IEnumerable<LoadIssue> classIssues)
    {
        var shared = GameSoundSourcesLoader.Load(data, host, Array.Empty<string>());
        return new GameSoundSources
        {
            Placed = Array.Empty<PlacedSound>(),
            Variants = shared.Variants,
            VariantParents = shared.VariantParents,
            Classes = classes,
            Events = shared.Events,
            Ambients = shared.Events.Conditions.Where(n => n.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
            Impulses = shared.Impulses.Concat(classes.Values.SelectMany(c => new[] { c.HurtLight, c.HurtMedium, c.HurtHeavy, c.Death }))
                .Where(n => n.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
            Issues = shared.Issues.Concat(classIssues).ToList(),
        };
    }
}

/// <summary>Loads a challenge for Play (challenge spec §1, §2): its classes, textures, sounds, HUD and profiles from the player's data, and its room.</summary>
public static class ChallengeDataLoader
{
    public static LevelData Load(GameData data, ChallengeLevel level, Armory armory, Action<string> log, string? textEncoding = null, LoadOptions? load = null)
    {
        load ??= new LoadOptions();
        var catalogue = CharacterCatalog.List(data);
        var levelOf = catalogue.ToDictionary(e => e.Name, e => e.Level, StringComparer.Ordinal);
        var resolved = ChallengeClasses.Resolve(level, levelOf.Keys, log);
        var names = resolved.Waves.SelectMany(w => w.Enemies).Select(e => e.ClassName).Append(ChallengeLevel.PlayerClass).Distinct(StringComparer.Ordinal).ToList();
        load.Progress?.Invoke(0.1f);
        var (classes, classSounds, soundIssues) = ChallengeClasses.Load(data, levelOf, names, load);
        load.Progress?.Invoke(0.6f);
        IReadOnlyDictionary<string, Texture> textures;
        InterfaceData ui;
        GameSoundSources gameSounds;
        using (var host = data.OpenFiles(resolved.HostLevel))
        {
            textures = NamedTextures.Load(host, ChallengeRoomBuilder.TextureOrder(resolved).Select(n => "TXMP" + n));
            ui = InterfaceLoader.Load(host, load);
            gameSounds = ChallengeClasses.Sounds(data, host, classSounds, soundIssues);
        }
        var (combat, melee, difficulty) = LevelDataLoader.LoadAiSettings(data.Globals, load);
        var particles = ParticleLibrary.Load(armory.Particles.Records, armory.Particles.Roots, armory.Impacts,
            classes.Values.SelectMany(c => c.Effects.ClassNames(armory.Impacts))
                .Concat(classes.Values.Select(c => c.Death.Particle).Where(n => n.Length > 0)));
        load.Progress?.Invoke(0.8f);
        var assets = new ChallengeAssets
        {
            Classes = classes, Armory = armory, Particles = particles,
            Text = GameTextLoader.Load(data, resolved.HostLevel, textEncoding, load),
            Sounds = SoundLibraryLoader.Load(data, resolved.HostLevel, load),
            GameSounds = gameSounds, Interface = ui, CombatProfiles = combat, MeleeProfiles = melee, DifficultyColumns = difficulty,
            GameDataFolder = data.Folder, Edition = data.Edition,
        };
        var built = ChallengeData.Create(resolved, ChallengeRoomBuilder.Build(resolved, textures, log), assets);
        load.Progress?.Invoke(1f);
        return built;
    }
}
