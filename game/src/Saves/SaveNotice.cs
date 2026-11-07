using System;
using System.IO;

namespace OniNextgen.Game.Saves;

/// <summary>
/// The checkpoint message (ours, the modern convention; the user's request of 2026-11-07: "it will be clear where I will
/// return if I die"): each autosave that becomes a retry point shows "Checkpoint saved" in the top-right corner, larger
/// than the old "Saving" word, with a small ring that sweeps round and then shows a tick. Its timing lives here, without
/// Godot, so the tests can pin it; <c>HudLayer</c> draws it. The suspend save on quit is not a retry point (Continue spends
/// it), so it shows nothing.
/// </summary>
public static class CheckpointNotice
{
    /// <summary>The string key of the message.</summary>
    public const string MessageKey = "hud.checkpoint";

    /// <summary>Ours: it fades in over this long…</summary>
    public const double InSeconds = 0.2;

    /// <summary>…the ring sweeps round (spinning) over this long, then the tick shows and the ring pulses once over <see cref="PulseSeconds"/>…</summary>
    public const double SweepSeconds = 0.7, PulseSeconds = 0.3;

    /// <summary>…and the whole message is gone after this long, fading out over its last <see cref="FadeSeconds"/>.</summary>
    public const double HoldSeconds = 3.0, FadeSeconds = 0.6;

    /// <summary>The message shows for a save of this kind: a rolling autosave (the retry point a death goes back to). Not the suspend save; a level's first is written beside a rolling one and counts once.</summary>
    public static bool ShowsFor(SnapshotKind kind) => kind == SnapshotKind.Rolling;

    /// <summary>Whether the message is on screen <paramref name="age"/> seconds after the save.</summary>
    public static bool Shown(double age) => age >= 0 && age < HoldSeconds;

    /// <summary>Its opacity: up over <see cref="InSeconds"/>, 1, down over the last <see cref="FadeSeconds"/>; 0 outside.</summary>
    public static float Alpha(double age) =>
        !Shown(age) ? 0f : (float)Math.Min(1, Math.Min(age / InSeconds, (HoldSeconds - age) / FadeSeconds));

    /// <summary>How much of the ring is drawn, 0 to 1.</summary>
    public static float Sweep(double age) => (float)Math.Clamp(age / SweepSeconds, 0, 1);

    /// <summary>Where the ring's arc starts, in turns, while it sweeps (it spins once and a half), then still.</summary>
    public static float Spin(double age) => (float)(1.5 * Math.Clamp(age, 0, SweepSeconds) / SweepSeconds);

    /// <summary>The tick inside the ring shows once the sweep is complete.</summary>
    public static bool Ticked(double age) => age >= SweepSeconds;

    /// <summary>The ring's scale: one pulse up to 1.25 just after the sweep, else 1.</summary>
    public static float Pulse(double age)
    {
        double t = (age - SweepSeconds) / PulseSeconds;
        return t is < 0 or > 1 ? 1f : 1f + 0.25f * (float)Math.Sin(t * Math.PI);
    }
}

/// <summary>
/// How long ago an autosave was taken, for the pause menu's "Restart from last autosave" and the Earlier autosave list:
/// in **play time** (the slot's play seconds now, less those its carry record holds), so a long pause, a quit or a night
/// away does not age it; a save whose carry record does not read falls back to the file's real age. Shown coarsely, with
/// our own words: "just now" under a minute, then whole minutes, hours, days ("2 min ago"; abbreviations, so Russian needs
/// no plural forms). Pure C# (no Godot types).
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

    /// <summary>
    /// The age of <paramref name="entry"/> in seconds: play time from its carry record when that reads and is not ahead of
    /// <paramref name="playSecondsNow"/>, else real time from its file's last write to <paramref name="now"/>.
    /// </summary>
    public static double SecondsOf(SnapshotEntry entry, double playSecondsNow, DateTimeOffset now)
    {
        if (entry.Carry is { } carry && carry.PlaySeconds <= playSecondsNow) return playSecondsNow - carry.PlaySeconds;
        var written = entry.Carry?.Written ?? (File.Exists(entry.Path)
            ? new DateTimeOffset(File.GetLastWriteTimeUtc(entry.Path), TimeSpan.Zero)
            : now);
        return Math.Max(0, (now - written).TotalSeconds);
    }
}
