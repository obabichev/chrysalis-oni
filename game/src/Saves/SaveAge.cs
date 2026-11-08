using System;
using System.IO;

namespace OniNextgen.Game.Saves;

/// <summary>
/// How long ago an autosave was taken, for the pause menu's "Restart from last autosave" and the Earlier autosave list,
/// in **play time on her timeline**: for a save of the level she is in, the world's ticks since the save's tick (a restore
/// puts the tick back, so the save she was just brought back to is "just now"); for another level's, the slot's play
/// seconds now less those its carry record holds (a pause, a quit or a night away does not age it). A save whose carry
/// record does not read falls back to the file's real age. Shown coarsely, with our own words: "just now" under a minute,
/// then whole minutes, hours, days ("2 min ago"; abbreviations, so Russian needs no plural forms). Pure C# (no Godot types).
/// </summary>
public static class SaveAge
{
    public const string Now = "save.age_now", Minutes = "save.age_minutes", Hours = "save.age_hours", Days = "save.age_days";

    /// <summary>The string key and the number to fill in for an age of <paramref name="seconds"/> (a negative age, a clock set back, is "just now").</summary>
    public static (string Key, int Count) Of(double seconds) => seconds switch
    {
        < 60 or double.NaN => (Now, 0),
        < 3600 => (Minutes, (int)(seconds / 60)),
        < 86400 => (Hours, (int)(seconds / 3600)),
        _ => (Days, (int)Math.Min(seconds / 86400, int.MaxValue)),
    };

    /// <summary>The world's ticks per second.</summary>
    public const double TicksPerSecond = 60;

    /// <summary>
    /// The age of <paramref name="entry"/> in seconds: for a save of <paramref name="level"/> at a tick not after the world's
    /// <paramref name="tick"/>, the ticks between them; else play time from its carry record when that reads and is not ahead
    /// of <paramref name="playSecondsNow"/>; else real time from its file's last write to <paramref name="now"/>.
    /// </summary>
    public static double SecondsOf(SnapshotEntry entry, int level, int tick, double playSecondsNow, DateTimeOffset now)
    {
        if (entry.Carry is { } own && own.Level == level && own.Tick <= tick) return (tick - own.Tick) / TicksPerSecond;
        if (entry.Carry is { } carry && carry.PlaySeconds <= playSecondsNow) return playSecondsNow - carry.PlaySeconds;
        var written = entry.Carry?.Written ?? (File.Exists(entry.Path)
            ? new DateTimeOffset(File.GetLastWriteTimeUtc(entry.Path), TimeSpan.Zero)
            : now);
        return Math.Max(0, (now - written).TotalSeconds);
    }
}
