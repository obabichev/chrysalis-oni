using OniNextgen.Formats.Templates;
using OniNextgen.Scripting;

namespace OniNextgen.Simulation;

/// <summary>
/// Everything an AI's perception and state machine read about one character (R-Profiles, ai.md §1): its class's AI
/// block, its combat profile (CMBT), the CHAR placement's alert levels (initial, minimum, job start, investigate),
/// pursuit modes (strong-unseen, weak-unseen, strong-seen, weak-seen), lost behaviour, alarm groups and flags, and the
/// seed of its random numbers (ruling "Determinism").
/// </summary>
public sealed record AiProfile(OnccAi Class, CombatProfile Combat, CharacterAlert InitialAlert, CharacterAlert MinimumAlert,
    CharacterAlert JobStartAlert, CharacterAlert InvestigateAlert, IReadOnlyList<CharacterPursuit> Pursuit, CharacterLostBehavior Lost,
    uint AlarmGroups, bool NonCombatant, bool Omniscient, int Seed)
{
    /// <summary>The alert levels of a character without a CHAR placement [L]: lull, lull, low, medium.</summary>
    public static readonly IReadOnlyList<CharacterAlert> DefaultAlert =
        new[] { CharacterAlert.Lull, CharacterAlert.Lull, CharacterAlert.Low, CharacterAlert.Medium };

    /// <summary>The pursuit modes of a character without a CHAR placement [L]: Move, Forget, Hunt, Look.</summary>
    public static readonly IReadOnlyList<CharacterPursuit> DefaultPursuit =
        new[] { CharacterPursuit.Move, CharacterPursuit.Forget, CharacterPursuit.Hunt, CharacterPursuit.Look };

    /// <summary>R-Panic: the neutral enemy range of a character without a NEUT behaviour [L].</summary>
    public const float DefaultEnemyRange = 100;

    /// <summary>R-Panic: how near a hostile must be to frighten a non-combatant: its NEUT's enemy range, else <see cref="DefaultEnemyRange"/> [L].</summary>
    public float EnemyRange { get; init; } = DefaultEnemyRange;

    /// <summary>
    /// R-Profiles: the MELE melee profile (ai.md §4.2): the placement's melee id (−1: none; an id that names no profile
    /// warns and is none; a drawn class's default for the placed class's default, <see cref="MeleeId"/>), else, without a placement, the class's default melee id (ruling "Profiles of characters
    /// without a CHAR placement"; an id that names no profile is none).
    /// </summary>
    public MeleeProfile? Melee { get; init; }

    /// <summary>
    /// The profile of <paramref name="character"/>: its class's AI block (<see cref="FighterSetup.Ai"/>) and, from its
    /// CHAR placement, the combat profile (an unknown id warns once and uses <see cref="CombatProfile.BuiltIn"/>), the melee
    /// profile (<see cref="Melee"/>), alert,
    /// pursuit, lost behaviour, alarm groups and flags. Characters without a placement (<c>chr_create</c>'s AISA
    /// setups) get the original's defaults [L]: <see cref="DefaultAlert"/>, <see cref="DefaultPursuit"/>, ReturnToJob,
    /// no alarm groups and the built-in combat profile (AISA setups name none). The enemy range is the placement's NEUT
    /// behaviour's, else <see cref="DefaultEnemyRange"/>. The seed is <c>level × 1 000 003 + id</c>: the placement id,
    /// else the script id, else the creation index.
    /// </summary>
    public static AiProfile For(ScriptCharacter character, LevelWorld world)
    {
        var ai = character.Fighter.Setup.Ai;
        int id = character.Placement is { } p ? (int)p.Id : character.ScriptId ?? character.Index;
        int seed = unchecked(world.Data.Number * 1_000_003 + id);
        if (character.Placement is not { } placement)
            return new AiProfile(ai, CombatProfile.BuiltIn, DefaultAlert[0], DefaultAlert[1], DefaultAlert[2], DefaultAlert[3],
                DefaultPursuit, CharacterLostBehavior.ReturnToJob, 0, false, false, seed)
            {
                Melee = world.Data.MeleeProfiles.GetValueOrDefault(ai.DefaultMeleeId),
            };
        void Warn(string m) => world.Log.Report(new BslDiagnostic(BslSeverity.Warning, new SourcePos(character.Name, 0), m));
        var combat = world.Data.CombatProfile(placement.CombatId, Warn);
        float range = world.Data.Characters.Neutrals.TryGetValue(placement.NeutralId, out var neutral) ? neutral.EnemyRange : DefaultEnemyRange;
        return new AiProfile(ai, combat, placement.InitialAlert, placement.MinimumAlert, placement.JobStartAlert,
            placement.InvestigateAlert, placement.Pursuit, placement.LostContact, placement.AlarmGroups, placement.NonCombatant,
            placement.Omniscient, seed) { EnemyRange = range, Melee = world.Data.MeleeProfile(MeleeId(placement, ai, world.Data), Warn) };
    }

    /// <summary>
    /// The placement's melee id, except for a character created as another class than the placed one (R-Class): when the
    /// placement names its placed class's default melee id, the new class's default is used [L] (ai.md §1).
    /// </summary>
    public static int MeleeId(Formats.Domain.CharacterPlacement placement, OnccAi drawn, LevelData data)
    {
        if (!data.Setups.TryGetValue(placement.ClassName, out var placed) || ReferenceEquals(placed.Ai, drawn)) return placement.MeleeId;
        return placement.MeleeId == placed.Ai.DefaultMeleeId ? drawn.DefaultMeleeId : placement.MeleeId;
    }

    /// <summary>The pursuit mode for a contact of <paramref name="strength"/>; <paramref name="seen"/>: the AI is at least medium alert [L].</summary>
    public CharacterPursuit PursuitFor(ContactStrength strength, bool seen) =>
        Pursuit[(strength >= ContactStrength.Strong ? 0 : 1) + (seen ? 2 : 0)];
}
