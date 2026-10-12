using System;
using System.Globalization;

namespace OniNextgen.Game;

/// <summary>
/// User arguments after "--": --level=N loads that level at start; --exit-after-load quits after loading
/// (exit code 0 = no issues, 3 = issues, 2 = failure); --print-levels prints the level list and quits;
/// --camera=x,y,z,yaw,pitch sets the camera pose after the level is framed (metres, radians);
/// --screenshot=PATH saves a PNG of the shown level to PATH and quits (needs a window, not --headless).
/// </summary>
public sealed record ViewerArgs(int? Level, bool ExitAfterLoad, bool PrintLevels, float[]? Camera = null, string? Screenshot = null)
{
    /// <summary>Running unattended: never open dialogs, quit with an exit code instead.</summary>
    public bool Batch => ExitAfterLoad || PrintLevels || Screenshot is not null;

    public static ViewerArgs Parse(string[] args)
    {
        int? level = null;
        bool exitAfterLoad = false, printLevels = false;
        float[]? camera = null;
        string? screenshot = null;
        foreach (var arg in args)
        {
            if (arg.StartsWith("--level=", StringComparison.Ordinal) && int.TryParse(arg["--level=".Length..], out int n))
                level = n;
            else if (arg == "--exit-after-load")
                exitAfterLoad = true;
            else if (arg == "--print-levels")
                printLevels = true;
            else if (arg.StartsWith("--camera=", StringComparison.Ordinal) && ParsePose(arg["--camera=".Length..]) is { } pose)
                camera = pose;
            else if (arg.StartsWith("--screenshot=", StringComparison.Ordinal) && arg.Length > "--screenshot=".Length)
                screenshot = arg["--screenshot=".Length..];
        }
        return new ViewerArgs(level, exitAfterLoad, printLevels, camera, screenshot);
    }

    private static float[]? ParsePose(string text)
    {
        var parts = text.Split(',');
        if (parts.Length != 5) return null;
        var pose = new float[5];
        for (int i = 0; i < 5; i++)
            if (!float.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out pose[i])) return null;
        return pose;
    }
}
