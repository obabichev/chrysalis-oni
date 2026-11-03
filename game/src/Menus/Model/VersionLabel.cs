namespace OniNextgen.Game.Menus;

/// <summary>
/// The build's version label (demo D1: shown in the main menu's corner and at the top of the log, so a bug report names
/// its build): the project's version (<c>application/config/version</c> in project.godot) and the stamp an export
/// bakes in (the git commit, written by <c>scripts/export-demo.sh</c> to <c>res://build_stamp.txt</c>, never
/// committed). A run from the project folder has no stamp and says <c>dev</c>. Pure C# (no Godot types).
/// </summary>
public static class VersionLabel
{
    /// <summary>"v0.1.0 (1a2b3c4)", or "v0.1.0 (dev)" without a stamp; only the stamp's first line counts.</summary>
    public static string Format(string? version, string? stamp)
    {
        string v = string.IsNullOrWhiteSpace(version) ? "0.0.0" : version.Trim();
        string s = string.IsNullOrWhiteSpace(stamp) ? "" : stamp.Trim().Split('\n')[0].Trim();
        return $"v{v} ({(s.Length > 0 ? s : "dev")})";
    }
}
