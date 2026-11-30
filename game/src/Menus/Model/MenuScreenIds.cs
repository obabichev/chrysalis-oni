using System;

namespace OniNextgen.Game.Menus;

/// <summary>The menu screens (<c>--menu</c> names in <see cref="MenuScreenIds"/>).</summary>
public enum MenuScreenId { Main, NewGame, Slots, Earlier, Chapter, Movies, Training, Settings, Pause, PauseItems, PauseWeapons, PauseDiary, PauseMoves, Help, Confirm, Test, Loading, Challenges, ChallengeResults }

/// <summary>
/// The <c>--menu=SCREEN</c> names (screenshots and debugging): <c>main</c>, <c>new-game</c>, <c>slots</c>, <c>earlier</c> (the pause menu's Earlier autosave, over Play), <c>chapter</c>,
/// <c>movies</c>, <c>training</c>, <c>settings-controls</c> / <c>-audio</c> / <c>-gameplay</c> / <c>-video</c> (the
/// tab), <c>pause</c>, <c>pause-items</c>, <c>pause-weapons</c>, <c>pause-diary</c>, <c>pause-moves</c> (its pages over Play), <c>help</c>, <c>confirm-delete</c>, <c>test</c> (every widget) and <c>loading</c> (the loading
/// screen with a fixed line and bar; milestone 6 Task 12, for <c>scripts/menu-shots.sh</c>), <c>challenges</c> (the Challenges list) and
/// <c>challenge-results</c> (a challenge's results; only after a challenge played to its end). Pure C# (no Godot types).
/// </summary>
public static class MenuScreenIds
{
    /// <summary>The settings screen's tabs, in order (<see cref="MenuScreenId.Settings"/>'s tab index).</summary>
    public static readonly string[] SettingsTabs = { "controls", "audio", "gameplay", "video" };

    public static bool TryParse(string name, out MenuScreenId id, out int tab)
    {
        tab = 0;
        if (name.StartsWith("settings-", StringComparison.Ordinal))
        {
            tab = Array.IndexOf(SettingsTabs, name["settings-".Length..]);
            id = MenuScreenId.Settings;
            if (tab >= 0) return true;
            tab = 0;
            return false;
        }
        (bool ok, id) = name switch
        {
            "main" => (true, MenuScreenId.Main),
            "new-game" => (true, MenuScreenId.NewGame),
            "slots" => (true, MenuScreenId.Slots),
            "earlier" => (true, MenuScreenId.Earlier),
            "chapter" => (true, MenuScreenId.Chapter),
            "movies" => (true, MenuScreenId.Movies),
            "training" => (true, MenuScreenId.Training),
            "pause" => (true, MenuScreenId.Pause),
            "pause-items" => (true, MenuScreenId.PauseItems),
            "pause-weapons" => (true, MenuScreenId.PauseWeapons),
            "pause-diary" => (true, MenuScreenId.PauseDiary),
            "pause-moves" => (true, MenuScreenId.PauseMoves),
            "help" => (true, MenuScreenId.Help),
            "confirm-delete" => (true, MenuScreenId.Confirm),
            "test" => (true, MenuScreenId.Test),
            "loading" => (true, MenuScreenId.Loading),
            "challenges" => (true, MenuScreenId.Challenges),
            "challenge-results" => (true, MenuScreenId.ChallengeResults),
            _ => (false, MenuScreenId.Main),
        };
        return ok;
    }

    public static string Name(MenuScreenId id, int tab = 0) => id switch
    {
        MenuScreenId.Main => "main",
        MenuScreenId.NewGame => "new-game",
        MenuScreenId.Slots => "slots",
        MenuScreenId.Earlier => "earlier",
        MenuScreenId.Chapter => "chapter",
        MenuScreenId.Movies => "movies",
        MenuScreenId.Training => "training",
        MenuScreenId.Settings => "settings-" + SettingsTabs[Math.Clamp(tab, 0, SettingsTabs.Length - 1)],
        MenuScreenId.Pause => "pause",
        MenuScreenId.PauseItems => "pause-items",
        MenuScreenId.PauseWeapons => "pause-weapons",
        MenuScreenId.PauseDiary => "pause-diary",
        MenuScreenId.PauseMoves => "pause-moves",
        MenuScreenId.Help => "help",
        MenuScreenId.Confirm => "confirm-delete",
        MenuScreenId.Loading => "loading",
        MenuScreenId.Challenges => "challenges",
        MenuScreenId.ChallengeResults => "challenge-results",
        _ => "test",
    };
}
