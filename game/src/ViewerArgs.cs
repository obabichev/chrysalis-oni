using System;

namespace OniNextgen.Game;

/// <summary>
/// User arguments after "--": --level=N loads that level at start; --exit-after-load quits after loading
/// (exit code 0 = no issues, 3 = issues, 2 = failure); --print-levels prints the level list and quits.
/// </summary>
public sealed record ViewerArgs(int? Level, bool ExitAfterLoad, bool PrintLevels)
{
    /// <summary>Running unattended: never open dialogs, quit with an exit code instead.</summary>
    public bool Batch => ExitAfterLoad || PrintLevels;

    public static ViewerArgs Parse(string[] args)
    {
        int? level = null;
        bool exitAfterLoad = false, printLevels = false;
        foreach (var arg in args)
        {
            if (arg.StartsWith("--level=", StringComparison.Ordinal) && int.TryParse(arg["--level=".Length..], out int n))
                level = n;
            else if (arg == "--exit-after-load")
                exitAfterLoad = true;
            else if (arg == "--print-levels")
                printLevels = true;
        }
        return new ViewerArgs(level, exitAfterLoad, printLevels);
    }
}
