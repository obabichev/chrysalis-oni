using OniNextgen.Formats;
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

    /// <summary>The level's classes by variant and the variants' Hard upgrades: what a placement may become (R-Class).</summary>
    public ClassVariants Variants { get; init; } = ClassVariants.Empty;

    /// <summary>
    /// The classes of the placements and of the legacy setups, by class name, loaded with their animations; also every
    /// class a RandomCostume or UpgradeDifficulty placement can become (R-Class, <see cref="Variants"/>) on any difficulty.
    /// </summary>
    public IReadOnlyDictionary<string, CombatClass> Classes { get; init; } = new Dictionary<string, CombatClass>();

    /// <summary>
    /// The characters of the pre-placed corpses (CRSA, scripted-characters.md §10.2), by class name: the placed class's
    /// when it is one, else loaded for the corpse alone. A class found nowhere is absent (its corpse is not drawn).
    /// </summary>
    public IReadOnlyDictionary<string, Character> CorpseClasses { get; init; } = new Dictionary<string, Character>();

    /// <summary>
    /// What the world spawns for each class name (<see cref="FighterSetup.From(CombatClass)"/> of <see cref="Classes"/>), and
    /// for each Easy/Normal costume a RandomCostume placement can wear (<see cref="CostumeKey"/>, <see cref="Costume"/>).
    /// </summary>
    public IReadOnlyDictionary<string, FighterSetup> Setups { get; init; } = new Dictionary<string, FighterSetup>();

    /// <summary>The <see cref="Setups"/> key of class <paramref name="placed"/> wearing the costume of class <paramref name="drawn"/>.</summary>
    public static string CostumeKey(string placed, string drawn) => $"{placed}~{drawn}";

    /// <summary>
    /// R-Class on Easy and Normal (ours, ai.md §1.3): the drawn class's looks on the placed class. The body, its hit spheres
    /// and size, the animations and aiming screens, and the effects (impacts, particles) are the costume's; health, combat
    /// numbers, movement, weapon skills and body materials, the AI block and the death rules stay the placed class's. The name
    /// is the costume's, so the views draw its body.
    /// </summary>
    public static FighterSetup Costume(FighterSetup placed, FighterSetup drawn) => drawn with
    {
        Stats = placed.Stats, Settings = placed.Settings with { BodyScale = drawn.Settings.BodyScale }, Shooter = placed.Shooter,
        Ai = placed.Ai, Death = placed.Death,
    };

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

    /// <summary>
    /// The AE installer mod that replaced this level's scripts in <c>IGMD</c> (its story scripts were loaded from the
    /// installer's core packages instead, <see cref="LevelScriptFiles"/>); null when the installed folder is the story's.
    /// </summary>
    public string? ScriptsReplacedMod { get; init; }

    /// <summary>
    /// The TRAMs the scripts' <c>chr_animate</c> calls name, from any loaded class or stored alone in the level or level0
    /// (cutscene animations such as <c>KONOKOcycle_ride</c>), by name without the TRAM tag, case ignored (R-Animate: the
    /// engine finds any loaded TRAM by name, whatever the character's class).
    /// </summary>
    public IReadOnlyDictionary<string, MoveAnimation> ScriptAnimations { get; init; } =
        new Dictionary<string, MoveAnimation>(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Textures the presentation finds by name (<see cref="Formats.Domain.NamedTextures"/>): the console screens
    /// (<see cref="Consoles.ScreenNames"/>) and the splash screens, portraits and text pictures
    /// (<see cref="LevelDataLoader.PresentationTextures"/>), keyed by full instance name, case ignored; names found
    /// nowhere are absent.
    /// </summary>
    public IReadOnlyDictionary<string, Texture> NamedTextures { get; init; } = new Dictionary<string, Texture>();

    /// <summary>The HUD art, UI font, dialog layouts, help labels, UI skin and health ramp of level0 (docs/formats/hud.md).</summary>
    public InterfaceData Interface { get; init; } = InterfaceData.Empty;

    public string GameDataFolder { get; init; } = "";
    public DataEdition Edition { get; init; }

    /// <summary>
    /// The challenge this level is (challenge spec): its room, spawn points and waves, run by the
    /// <see cref="ChallengeDirector"/> that <see cref="LevelWorld"/> adds for it; null for a story level.
    /// </summary>
    public ChallengeLevel? Challenge { get; init; }

    /// <summary>The CMBT combat profiles of level0 by id (ai.md §1); empty without data.</summary>
    public IReadOnlyDictionary<int, CombatProfile> CombatProfiles { get; init; } = new Dictionary<int, CombatProfile>();

    /// <summary>The difficulty factors in force: the ONGS Normal column (all 1) until a menu exists (R-Difficulty).</summary>
    public DifficultyFactors Difficulty { get; init; } = DifficultyFactors.Normal;

    /// <summary>
    /// The three ONGS difficulty columns (milestone 6, R-Difficulty): what <see cref="LevelWorldOptions.Difficulty"/>
    /// chooses from (<see cref="LevelWorld.Difficulty"/>); Normal only when level0 has no readable settings.
    /// </summary>
    public IReadOnlyDictionary<Formats.Templates.Difficulty, DifficultyFactors> DifficultyColumns { get; init; } =
        new Dictionary<Formats.Templates.Difficulty, DifficultyFactors> { [Formats.Templates.Difficulty.Normal] = DifficultyFactors.Normal };

    private readonly HashSet<int> _unknownCombatIds = new();

    /// <summary>
    /// The profile a CHAR combat id names (R-Profiles): −1 and ids that name no profile get
    /// <see cref="Formats.Templates.CombatProfile.BuiltIn"/>, an unknown id with one warning per id.
    /// </summary>
    public CombatProfile CombatProfile(int id, Action<string>? warn = null)
    {
        if (CombatProfiles.TryGetValue(id, out var profile)) return profile;
        if (id != -1 && _unknownCombatIds.Add(id)) warn?.Invoke($"combat profile {id} does not exist; using the built-in settings");
        return Formats.Templates.CombatProfile.BuiltIn;
    }

    /// <summary>The MELE melee profiles of level0 by id (ai.md §4.2); empty without data.</summary>
    public IReadOnlyDictionary<int, MeleeProfile> MeleeProfiles { get; init; } = new Dictionary<int, MeleeProfile>();

    /// <summary>
    /// The profile a CHAR melee id names (R-Profiles): −1 is no profile (null, silently); an id that names no profile
    /// warns through <paramref name="warn"/> (the caller asks once per placement) and is no profile either.
    /// </summary>
    public MeleeProfile? MeleeProfile(int id, Action<string> warn)
    {
        if (MeleeProfiles.TryGetValue(id, out var profile)) return profile;
        if (id != -1) warn($"melee profile {id} does not exist; no melee profile");
        return null;
    }

    private AnimationTable? _animationTable;

    /// <summary>Every animation of this data by place, for the snapshots; built on first use (<see cref="LevelWorld.Start"/> touches it).</summary>
    public AnimationTable AnimationTable => LazyInitializer.EnsureInitialized(ref _animationTable, () => new AnimationTable(this));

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
        ClassVariants variants;
        IReadOnlyList<WeaponPlacement> weapons;
        IReadOnlyList<PowerUpPlacement> powerUps;
        var classes = new Dictionary<string, CombatClass>(StringComparer.Ordinal);
        var corpseClasses = new Dictionary<string, Character>(StringComparer.Ordinal);
        GameSoundSources gameSounds;
        var text = GameTextLoader.Load(data, level, options.TextEncoding, load);
        var scriptFiles = options.Scripts ? LevelScriptFiles.Find(data.Folder, geometry.Name) : null;
        var scripts = scriptFiles is null ? null : ScriptFolder.Load(Path.Combine(data.Folder, "IGMD", scriptFiles.Label), scriptFiles.Label, scriptFiles.Files);
        Dictionary<string, MoveAnimation> scriptAnimations;
        IReadOnlyDictionary<string, Texture> namedTextures;
        InterfaceData ui;
        IReadOnlyDictionary<int, CombatProfile> combatProfiles;
        IReadOnlyDictionary<int, MeleeProfile> meleeProfiles;
        IReadOnlyDictionary<Difficulty, DifficultyFactors> difficulty;
        using (var files = data.OpenLevel(level))
        {
            objects = LevelObjectsLoader.Load(files, load);
            characters = LevelCharacterDataLoader.Load(files, load);
            placements = PlacementLoader.Read(files.Level);
            variants = ClassVariants.Load(files);
            weapons = PlacementLoader.ReadWeapons(files.Level);
            powerUps = PlacementLoader.ReadPowerUps(files.Level);
            var animations = new Dictionary<InstanceRef, Animation>();
            var bodies = new CharacterLoadCache();
            var names = placements.Select(p => p.ClassName).Concat(characters.LegacySetups.Values.Select(s => s.ClassName))
                .Concat(placements.SelectMany(variants.Candidates));
            foreach (string name in names.Distinct(StringComparer.Ordinal))
                if (CharacterLoader.Find(files, name) is { } oncc)
                    classes[name] = CombatClassLoader.Load(files, oncc, load, animations, bodies);
            foreach (var corpse in characters.Corpses.Placed)
            {
                string name = corpse.ClassName;
                if (corpse.BonePose is null || corpseClasses.ContainsKey(name)) continue;
                if (classes.TryGetValue(name, out var placed)) corpseClasses[name] = placed.Character;
                else if (CharacterLoader.Find(files, name) is { } oncc) corpseClasses[name] = CharacterLoader.Load(files, oncc, load, bodies);
            }
            progress?.Invoke(0.9f);
            gameSounds = GameSoundSourcesLoader.Load(data, files, classes.Keys);
            scriptAnimations = LoadScriptAnimations(files, scripts, classes.Values);
            namedTextures = Formats.Domain.NamedTextures.Load(files,
                Consoles.ScreenNames(objects).Concat(PresentationTextures(scripts, text)));
            ui = InterfaceLoader.Load(files, load);
            (combatProfiles, meleeProfiles, difficulty) = LoadAiSettings(files.Globals, load);
        }

        var sounds = SoundLibraryLoader.Load(data, level, load);
        progress?.Invoke(1f);
        var start = placements.FirstOrDefault(p => p.IsPlayer);
        return new LevelData
        {
            Number = level, Name = geometry.Name, Level = geometry, Objects = objects, Characters = characters,
            Placements = placements, Variants = variants, Classes = classes, CorpseClasses = corpseClasses,
            Setups = Setups(classes, placements, variants),
            Weapons = weapons, PowerUps = powerUps, Armory = armory,
            // The classes' melee effects load leniently like the environment's (R-AnimParticles, R-MeleeImpact).
            Particles = ParticleLibrary.Load(armory.Particles.Records, armory.Particles.Roots, armory.Impacts,
                EnvironmentParticles.ClassNames(objects).Concat(objects.Turrets.SelectMany(t => t.Class?.Slots.Select(c => c.ClassName) ?? Array.Empty<string>()))
                    .Concat(classes.Values.SelectMany(c => c.Effects.ClassNames(armory.Impacts)))
                    .Concat(classes.Values.Select(c => c.Death.Particle).Where(n => n.Length > 0))),
            Player = start is not null && classes.TryGetValue(start.ClassName, out var playerClass)
                ? new PlayerSetup { Placement = start, Class = playerClass, Weapons = weapons, PowerUps = powerUps }
                : null,
            Text = text, Sounds = sounds, GameSounds = gameSounds, Scripts = scripts, ScriptsReplacedMod = scriptFiles?.ReplacedMod, ScriptAnimations = scriptAnimations,
            NamedTextures = namedTextures,
            Interface = ui,
            GameDataFolder = data.Folder,
            Edition = data.Edition,
            CombatProfiles = combatProfiles,
            MeleeProfiles = meleeProfiles,
            Difficulty = difficulty[Difficulty.Normal],
            DifficultyColumns = difficulty,
        };
    }

    /// <summary>Every class's setup, then every Easy/Normal costume a RandomCostume placement can wear (<see cref="LevelData.Costume"/>).</summary>
    private static Dictionary<string, FighterSetup> Setups(Dictionary<string, CombatClass> classes, IReadOnlyList<CharacterPlacement> placements,
        ClassVariants variants)
    {
        var setups = classes.ToDictionary(c => c.Key, c => FighterSetup.From(c.Value), StringComparer.Ordinal);
        foreach (var p in placements)
        {
            if (!setups.TryGetValue(p.ClassName, out var placed) || variants.DrawFrom(p, hard: false) is not { } variant) continue;
            foreach (var c in variants.ClassesOf(variant))
                if (c != p.ClassName && setups.TryGetValue(c, out var drawn))
                    setups.TryAdd(LevelData.CostumeKey(p.ClassName, c), LevelData.Costume(placed, drawn));
        }
        return setups;
    }

    /// <summary>
    /// The CMBT and MELE profiles and the three difficulty columns of level0. Lenient unless strict: a list or settings
    /// block that fails to decode leaves no profiles (every combat id then gets the built-in settings, every melee id no
    /// profile) or the Normal factors of 1 alone.
    /// </summary>
    internal static (IReadOnlyDictionary<int, CombatProfile>, IReadOnlyDictionary<int, MeleeProfile>, IReadOnlyDictionary<Difficulty, DifficultyFactors>) LoadAiSettings(
        InstanceFile level0, LoadOptions load)
    {
        IReadOnlyDictionary<int, CombatProfile> profiles;
        try
        {
            profiles = Formats.Templates.CombatProfiles.Read(level0);
        }
        catch (OniFormatException) when (!load.Strict)
        {
            profiles = new Dictionary<int, CombatProfile>();
        }
        IReadOnlyDictionary<int, MeleeProfile> melee;
        try
        {
            melee = Formats.Templates.MeleeProfiles.Read(level0);
        }
        catch (OniFormatException) when (!load.Strict)
        {
            melee = new Dictionary<int, MeleeProfile>();
        }
        IReadOnlyDictionary<Difficulty, DifficultyFactors> difficulty =
            new Dictionary<Difficulty, DifficultyFactors> { [Difficulty.Normal] = DifficultyFactors.Normal };
        if (level0.TryFind(GameSettingsSounds.InstanceName, out _))
        {
            try
            {
                difficulty = DifficultySettings.Read(level0);
            }
            catch (OniFormatException) when (!load.Strict)
            {
            }
        }
        return (profiles, melee, difficulty);
    }
    /// <summary>
    /// The TRAMs the scripts' <c>chr_animate</c>/<c>chr_animate_block</c> calls name (a literal second argument): a
    /// loaded class's, else found by name in the level file, then level0 (exact name first, then ignoring case); names
    /// found nowhere are left out (the command reports them).
    /// </summary>
    private static Dictionary<string, MoveAnimation> LoadScriptAnimations(LevelFiles files, ScriptLoad? scripts,
        IEnumerable<CombatClass> classes)
    {
        var found = new Dictionary<string, MoveAnimation>(StringComparer.OrdinalIgnoreCase);
        if (scripts is null) return found;
        var loaded = new Dictionary<string, MoveAnimation>(StringComparer.OrdinalIgnoreCase);
        foreach (var a in classes.SelectMany(c => c.Moves.Animations)) loaded.TryAdd(a.Name, a);
        var names = scripts.Files.SelectMany(f => f.Functions).SelectMany(f => Calls(f.Body))
            .Where(c => c.Name is "chr_animate" or "chr_animate_block" && c.Args.Count >= 2)
            .Select(c => c.Args[1] switch { Literal l => l.Value.Text, NameRef n => n.Name, _ => "" })
            .Where(n => n.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase);
        foreach (string name in names)
        {
            if (loaded.TryGetValue("TRAM" + name, out var known)) found[name] = known;
            else if (FindTram(files, "TRAM" + name) is { } tram) found[name] = MoveAnimation.FromAnimation(AnimationLoader.Load(tram), 100);
        }
        return found;
    }

    private static InstanceRef? FindTram(LevelFiles files, string fullName)
    {
        foreach (var file in new[] { files.Level, files.Globals })
        {
            if (file.TryFind(fullName, out int i)) return new InstanceRef(file, i);
            if (file.Instances.FirstOrDefault(d => !d.IsPlaceholder && string.Equals(d.Name, fullName, StringComparison.OrdinalIgnoreCase)) is { } d)
                return new InstanceRef(file, d.Index);
        }
        return null;
    }

    /// <summary>
    /// The full names of the textures the scripts and the text show by name: every <c>splash_screen</c> picture
    /// (<c>TXMB</c> + its literal argument), every <c>cinematic_start</c> portrait (<c>TXMP</c> + its first argument) and
    /// every text console and objective page picture (<c>TXMP</c> and <c>PSpc</c> + its name: the page records only the
    /// name), distinct ignoring case.
    /// </summary>
    public static IEnumerable<string> PresentationTextures(ScriptLoad? scripts, GameText text)
    {
        var names = new List<string>();
        foreach (var call in (scripts?.Files ?? Array.Empty<ScriptFile>()).SelectMany(f => f.Functions).SelectMany(f => Calls(f.Body)))
        {
            string? tag = call.Name switch { "splash_screen" => "TXMB", "cinematic_start" => "TXMP", _ => null };
            if (tag is null || call.Args.Count == 0) continue;
            string name = call.Args[0] switch { Literal l => l.Value.Text, NameRef n => n.Name, _ => "" };
            if (name.Length > 0) names.Add(tag + name);
        }
        var pages = text.Consoles.SelectMany(c => c.Pages).Concat(text.Objectives?.Pages ?? Array.Empty<TextPage>());
        foreach (var picture in pages.Select(p => p.Picture).OfType<string>())
        {
            names.Add("TXMP" + picture);
            names.Add("PSpc" + picture);
        }
        return names.Distinct(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Every call in a statement, nested calls included (the loader's and the sound closure's scan of the scripts).</summary>
    internal static IEnumerable<Call> Calls(Stmt statement) => statement switch
    {
        BlockStmt b => b.Body.SelectMany(Calls),
        VarDecl { Init: { } init } => Calls(init),
        ExprStmt e => Calls(e.Expr),
        SleepStmt s => Calls(s.Ticks),
        ForkStmt f => Calls(f.Call),
        ReturnStmt { Value: { } value } => Calls(value),
        IfStmt i => Calls(i.Condition).Concat(Calls(i.Then)).Concat(i.Else is { } e ? Calls(e) : Array.Empty<Call>()),
        ScheduleStmt s => Calls(s.Call),
        IterateStmt i => Calls(i.Body),
        _ => Array.Empty<Call>(),
    };

    private static IEnumerable<Call> Calls(Expr expression) => expression switch
    {
        Call c => new[] { c }.Concat(c.Args.SelectMany(Calls)),
        Unary u => Calls(u.Operand),
        Binary b => Calls(b.Left).Concat(Calls(b.Right)),
        Assign a => Calls(a.Value),
        _ => Array.Empty<Call>(),
    };
}
