using Godot;
using OniNextgen.Game.Menus;

namespace OniNextgen.Game;

/// <summary>
/// This build's version label (<see cref="VersionLabel"/>) and where its log is written (demo D1, for bug reports).
/// </summary>
public static class BuildInfo
{
    /// <summary>The stamp an export bakes in (a non-resource file: the export presets include it).</summary>
    public const string StampPath = "res://build_stamp.txt";

    private static string? _label;

    /// <summary>"v0.1.0 (1a2b3c4)" in an export, "v0.1.0 (dev)" from the project folder.</summary>
    public static string Label => _label ??= VersionLabel.Format(
        ProjectSettings.GetSetting("application/config/version", "").AsString(),
        FileAccess.FileExists(StampPath) ? FileAccess.GetFileAsString(StampPath) : null);

    /// <summary>The folder of Godot's log file (<c>user://logs</c>, made if missing), as an OS path.</summary>
    public static string LogFolder
    {
        get
        {
            DirAccess.MakeDirRecursiveAbsolute("user://logs");
            return ProjectSettings.GlobalizePath("user://logs");
        }
    }
}
