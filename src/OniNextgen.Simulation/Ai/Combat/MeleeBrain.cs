using System.Numerics;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Simulation;

/// <summary>
/// The duel check's AI partner (5b-3 Task 10; ruling "Duel check"): a melee body (<see cref="MeleeAi"/>) with the MELE
/// profile its class uses in the level (<see cref="ProfileFor"/>), fighting the nearest living hostile character within
/// <see cref="SightRange"/> (the sparring brain's rule) on the world's attack tokens, and blocking by its profile's block
/// roll. No perception and no scripts: it is a partner for the duel check (<c>--duel-ai</c>), not a scripted AI.
/// </summary>
public sealed class MeleeBrain : IBrain
{
    /// <summary>How far it looks for an opponent, in units (the sparring brain's default sight range).</summary>
    public const float SightRange = 300f;

    public MeleeBrain(MeleeKit? kit, int seed, MeleeSettings settings) => Melee = new MeleeAi(kit, settings, new SimRandom(seed));

    /// <summary>Its melee body. <see cref="MeleeAi.Ground"/> may be set by the owner (with navigation); else the level's collision only.</summary>
    public MeleeAi Melee { get; }

    public CombatIntent Think(CombatWorld world, Fighter self)
    {
        Melee.Tokens ??= world.MeleeTokens;
        Melee.Ground ??= new MeleeGround(world.Level, null);
        self.BlockFilter ??= attacker => Melee.BlockRoll(self, attacker);
        var opponent = world.Fighters
            .Where(f => f != self && f.Alive && Teams.Hostile(self.Team, f.Team) && Vector2.Distance(self.Ground, f.Ground) <= SightRange)
            .OrderBy(f => Vector2.Distance(self.Ground, f.Ground)).ThenBy(f => f.Id).FirstOrDefault();
        if (opponent is null)
        {
            Melee.Leave();
            return CombatIntent.None;
        }
        return Melee.Think(world, self, opponent);
    }

    /// <summary>
    /// The MELE profile a partner of <paramref name="className"/> fights with in <paramref name="level"/>: the id most of
    /// the class's placements name (ties: the lower id; −1 ignored), else the class's default MELE id (ONCC, ai.md §1);
    /// null when that names no profile.
    /// </summary>
    public static MeleeProfile? ProfileFor(LevelData level, string className)
    {
        int? placed = level.Placements.Where(p => !p.IsPlayer && p.ClassName == className && p.MeleeId >= 0)
            .GroupBy(p => p.MeleeId).OrderByDescending(g => g.Count()).ThenBy(g => g.Key).Select(g => (int?)g.Key).FirstOrDefault();
        int? id = placed ?? (level.Setups.TryGetValue(className, out var setup) ? setup.Ai.DefaultMeleeId : null);
        return id is { } known ? level.MeleeProfiles.GetValueOrDefault(known) : null;
    }
}
