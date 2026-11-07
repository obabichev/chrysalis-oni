using System.Collections.Generic;
using System.Linq;

namespace OniNextgen.Game.Menus;

/// <summary>
/// The death screen's choices (developer runs only since mid-level saves spec §7: a story game's death brings her back) by their
/// string keys: retry from the last save point stored, restart the level, and in a game
/// from the menus quit to the main menu. The R key finds "Restart level" by its key (the final review), so a change of
/// order never makes R do something else. Pure C# (no Godot types) so the tests can compile it.
/// </summary>
public static class DeathChoices
{
    public const string Retry = "death.retry", Restart = "death.restart", Quit = "death.quit";

    public static IReadOnlyList<string> Keys(bool quit) => quit ? new[] { Retry, Restart, Quit } : new[] { Retry, Restart };

    /// <summary>The index of <see cref="Restart"/> in <paramref name="keys"/>, or −1.</summary>
    public static int RestartIndex(IReadOnlyList<string> keys) => keys.ToList().IndexOf(Restart);
}
