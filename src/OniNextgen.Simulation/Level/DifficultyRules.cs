namespace OniNextgen.Simulation;

/// <summary>
/// R-Difficulty, the factors milestone 6 applies (the AI factors come with 5b): the player's health is multiplied by
/// <see cref="Formats.Templates.DifficultyFactors.PlayerHealth"/> when she is created, a character hostile to her
/// (<see cref="Teams.Hostile"/> from its team towards hers, RogueKonoko in levels 11, 13 and 14) by <see cref="Formats.Templates.DifficultyFactors.EnemyHealth"/>
/// when it is created; <c>restore_game</c>'s existing scaling then measures a continue against the scaled maximum.
/// </summary>
public static class DifficultyRules
{
    /// <summary><paramref name="health"/> × <paramref name="factor"/>, rounded half away from zero, at least 1; a factor of 1 changes nothing.</summary>
    public static int ScaleHealth(int health, float factor) =>
        factor == 1 ? health : Math.Max(1, (int)Math.Round(health * (double)factor, MidpointRounding.AwayFromZero));

    /// <summary>Whether a character of <paramref name="team"/> gets the enemy health factor against a player of <paramref name="playerTeam"/>.</summary>
    public static bool IsEnemy(int team, int playerTeam) => Teams.Hostile(team, playerTeam);
}
