using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Scripting;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Support;

/// <summary>
/// Synthetic levels for the level-world tests: a <see cref="LevelData"/> with no geometry, Konoko (the stick-bodied
/// <see cref="CombatDriver.Konoko"/> setup, class <c>konoko_generic</c>) placed as the player at the origin facing +Z,
/// optional extra placements, level objects and pieces, and the given BSL texts as the level's script files
/// (<c>f0.bsl</c>, <c>f1.bsl</c>, …), run on a flat <see cref="BoxCollisionWorld"/>.
/// </summary>
public static class LevelWorlds
{
    public const string PlayerClass = "konoko_generic";

    /// <summary>The player placement: <c>konoko</c> at the origin facing +Z, with <paramref name="scripts"/>.</summary>
    public static CharacterPlacement Player(CharacterScripts? scripts = null) =>
        new(1, PlayerClass, "konoko", "", Vector3.Zero, 0, CharacterFlags.IsPlayer, CharacterTeam.Konoko)
        {
            Scripts = scripts ?? CharacterScripts.None,
        };

    /// <summary>
    /// A level's data; any BSL text that does not parse fails the test. <paramref name="shots"/> is the level's shot
    /// collision (its pieces' triangles in engine metres, as the loader builds them); <paramref name="particles"/> the
    /// level's particle library; <paramref name="collision"/> the level's character collision (its pieces' triangles in
    /// engine metres: what the doors measure their doorways by); <paramref name="armory"/> the weapons scripts can make;
    /// <paramref name="sounds"/> and <paramref name="gameSounds"/> the level's sound records and game-sound sources;
    /// <paramref name="text"/> its messages, subtitles, text consoles and objectives; <paramref name="setups"/> replaces the
    /// fighter setups by class (default: <see cref="CombatDriver.Konoko"/> as <see cref="PlayerClass"/>);
    /// <paramref name="combatProfiles"/> the CMBT profiles by id (default none); <paramref name="navigation"/> the level's
    /// rooms and grids (default none); <paramref name="difficultyColumns"/> the ONGS difficulty columns (default: Normal
    /// only, as <see cref="LevelData.DifficultyColumns"/>); <paramref name="meleeProfiles"/> the MELE profiles by id
    /// (default none).
    /// </summary>
    public static LevelData Data(string[]? scripts = null, IReadOnlyList<CharacterPlacement>? placements = null,
        LevelObjects? objects = null, LevelPieces? pieces = null, int number = 1, LevelCharacterData? characters = null,
        ShotCollision? shots = null, ParticleLibrary? particles = null, LevelCollision? collision = null, Armory? armory = null,
        SoundLibrary? sounds = null, GameSoundSources? gameSounds = null, GameText? text = null,
        IReadOnlyDictionary<string, FighterSetup>? setups = null, IReadOnlyDictionary<int, CombatProfile>? combatProfiles = null,
        LevelNavigation? navigation = null, IReadOnlyDictionary<Difficulty, DifficultyFactors>? difficultyColumns = null,
        IReadOnlyDictionary<int, MeleeProfile>? meleeProfiles = null)
    {
        ScriptLoad? load = null;
        if (scripts is not null)
        {
            var files = scripts.Select((text, i) =>
            {
                var parsed = BslParser.Parse(text, $"test/f{i}.bsl");
                Assert.True(parsed.File is not null, string.Join("; ", parsed.Diagnostics));
                return parsed.File!;
            }).ToArray();
            load = new ScriptLoad("test", files, Array.Empty<BslDiagnostic>());
        }
        return new LevelData
        {
            Number = number,
            Name = "Test",
            Level = new Level
            {
                Number = number, Name = "Test", Geometry = new LevelGeometry(Array.Empty<SurfaceGroup>(), 0),
                Textures = Array.Empty<Texture?>(), TextureNames = Array.Empty<string?>(), Issues = Array.Empty<LoadIssue>(),
                UnresolvedPlaceholders = Array.Empty<string>(), Pieces = pieces ?? LevelPieces.Empty,
                ShotCollision = shots ?? ShotCollision.Empty, Collision = collision ?? LevelCollision.Empty,
                Navigation = navigation ?? LevelNavigation.Empty,
            },
            Objects = objects ?? LevelObjects.Empty,
            Characters = characters ?? LevelCharacterData.Empty,
            Placements = placements ?? new[] { Player() },
            Setups = setups ?? new Dictionary<string, FighterSetup> { [PlayerClass] = CombatDriver.Konoko },
            Scripts = load,
            Particles = particles,
            Armory = armory ?? Armory.Empty,
            Sounds = sounds ?? SoundLibrary.Empty,
            GameSounds = gameSounds ?? GameSoundSources.Empty,
            Text = text ?? GameText.Empty,
            CombatProfiles = combatProfiles ?? new Dictionary<int, CombatProfile>(),
            DifficultyColumns = difficultyColumns ?? new Dictionary<Difficulty, DifficultyFactors> { [Difficulty.Normal] = DifficultyFactors.Normal },
            MeleeProfiles = meleeProfiles ?? new Dictionary<int, MeleeProfile>(),
        };
    }

    /// <summary>
    /// Level objects with the given scenery objects (their OBANs also by name), PART objects, ENVP particles, OBANs,
    /// trigger volumes, laser triggers, doors and consoles (their records too), flags by id and films by name.
    /// </summary>
    public static LevelObjects Objects(IReadOnlyList<SceneryObject>? scenery = null, IReadOnlyList<ParticleObject>? particles = null,
        IReadOnlyList<EnvParticle>? envParticles = null, IReadOnlyList<ObjectAnimation>? animations = null,
        IReadOnlyList<TriggerVolumeObject>? volumes = null, IReadOnlyList<LevelLaserTrigger>? lasers = null,
        IReadOnlyList<LevelDoor>? doors = null, IReadOnlyList<FlagObject>? flags = null, IReadOnlyList<FilmRecord>? films = null,
        IReadOnlyList<LevelConsole>? consoles = null) => new()
    {
        Records = LevelObjectRecords.Empty with
        {
            Doors = (doors ?? Array.Empty<LevelDoor>()).Select(d => d.Object).ToList(),
            Consoles = (consoles ?? Array.Empty<LevelConsole>()).Select(c => c.Object).ToList(),
            Flags = flags ?? Array.Empty<FlagObject>(),
            Particles = particles ?? Array.Empty<ParticleObject>(),
            TriggerVolumes = volumes ?? Array.Empty<TriggerVolumeObject>(),
            LaserTriggers = (lasers ?? Array.Empty<LevelLaserTrigger>()).Select(l => l.Object).ToList(),
        },
        Doors = doors ?? Array.Empty<LevelDoor>(), Consoles = consoles ?? Array.Empty<LevelConsole>(), LaserTriggers = lasers ?? Array.Empty<LevelLaserTrigger>(),
        Scenery = scenery ?? Array.Empty<SceneryObject>(), ObjectSlots = scenery ?? Array.Empty<SceneryObject>(),
        EnvParticles = envParticles ?? Array.Empty<EnvParticle>(), ObjectQuads = Array.Empty<ObjectQuads>(),
        Flags = (flags ?? Array.Empty<FlagObject>()).ToDictionary(f => f.FlagId),
        Animations = (animations ?? Array.Empty<ObjectAnimation>()).Concat((scenery ?? Array.Empty<SceneryObject>()).Select(o => o.Animation).OfType<ObjectAnimation>())
            .GroupBy(a => a.Name).ToDictionary(g => g.Key, g => g.First()),
        Films = (films ?? Array.Empty<FilmRecord>()).ToDictionary(f => f.Name), Issues = Array.Empty<LoadIssue>(),
    };

    /// <summary>A level world on a flat floor at y 0 over <paramref name="data"/> (not started).</summary>
    public static LevelWorld World(LevelData data, LevelWorldOptions? options = null, BoxCollisionWorld? collision = null)
    {
        var level = collision ?? BoxCollisionWorld.Flat();
        return new LevelWorld(data, level, level, options ?? new LevelWorldOptions());
    }

    /// <summary>A level world running the given BSL texts (not started: add systems and commands, then <c>Start</c>).</summary>
    public static LevelWorld Box(params string[] scripts) => World(Data(scripts));
}

/// <summary>A level system that writes its phases (and the calls of its <c>note</c> command) to a shared log.</summary>
public sealed class RecordingSystem(List<string> log, string prefix = "") : ILevelSystem
{
    public void Register(CommandRegistry commands)
    {
        if (!commands.Contains("note"))
            commands.Register("note", "text:string", c =>
            {
                log.Add("note " + c.Str(0));
                return CommandResult.Done();
            });
    }

    public void Step(LevelPhase phase) => log.Add(prefix + phase);

    public void Hash(StateHasher hasher) => hasher.Add(log.Count);
}
