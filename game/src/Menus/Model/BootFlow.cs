namespace OniNextgen.Game.Menus;

/// <summary>Where a run starts (the ruling "Boot flow and developer screens").</summary>
public enum StartScreen
{
    /// <summary>The player's main menu (no launch flag, or <c>--menu</c>).</summary>
    MainMenu,

    /// <summary><c>--dev</c>: the developer level picker, exactly as before milestone 6 (Esc in Play toggles it).</summary>
    DeveloperPicker,

    /// <summary>A level, the Characters mode or a batch run started by its flags, exactly as before milestone 6.</summary>
    Direct,
}

/// <summary>
/// The start of a run (milestone 6): <c>--level</c>, <c>--challenge</c>, <c>--character</c>, <c>--print-levels</c> and every batch flag
/// start directly as before (the checks never see a menu; <c>--menu</c> with <c>--level</c> opens that screen over
/// Play once it runs); otherwise <c>--menu</c> and <c>--menu-input</c> (the scripted menu run, a batch run) show the
/// menus, <c>--dev</c> the developer picker, and a plain start the main menu. The intro video plays once (<c>[play] intro_seen</c>), never in batch runs or with
/// <c>--no-intro</c>. Pure C# (no Godot types) so the tests can compile it.
/// </summary>
public static class BootFlow
{
    public static StartScreen Choose(ViewerArgs args)
    {
        if (args.Level is not null || args.Challenge is not null || args.Character is not null || args.PrintLevels) return StartScreen.Direct;
        if (args.Menu is not null || args.MenuInput is not null) return StartScreen.MainMenu;
        if (args.Dev) return StartScreen.DeveloperPicker;
        return args.Batch ? StartScreen.Direct : StartScreen.MainMenu;
    }

    public static bool PlaysIntro(ViewerArgs args, bool introSeen) => !args.Batch && !args.NoIntro && !introSeen;

    /// <summary>
    /// The developer tools (the debug overlay, Main's developer keys F2–F9 and 1–4, F11's AI overlay, Shift+F9's
    /// navigation grid) are on outside the menus (<c>--dev</c>, <c>--level</c>, every batch check, as before milestone 6)
    /// and in a game from the menus only with the Developer tools setting (<c>[dev] developer_tools</c>, on by default for now).
    /// </summary>
    public static bool DeveloperTools(bool menuGame, bool setting) => !menuGame || setting;

    /// <summary>The Developer tools setting's default: on for now (the user's decision: testers keep the tools).</summary>
    public const bool DeveloperToolsDefault = true;

    /// <summary>
    /// The Godot feature tag of a build shared with testers (<c>custom_features</c> of the presets in
    /// game/export_presets.cfg): its Unlock all levels setting starts on, so Chapter Select opens every level.
    /// </summary>
    public const string TesterBuildFeature = "tester_build";

    /// <summary>The Unlock all levels setting's default: on in a tester build (the user: "leave the ability to open any level"), off otherwise.</summary>
    public static bool UnlockAllLevelsDefault(bool testerBuild) => testerBuild;

    /// <summary>
    /// Where a level that fails to load or start goes (after a short message): a game from the menus ends at the main
    /// menu (its session abandoned, nothing written); a developer run shows the level picker, as before.
    /// </summary>
    public static StartScreen AfterLoadFailure(bool menuGame) => menuGame ? StartScreen.MainMenu : StartScreen.DeveloperPicker;
}
