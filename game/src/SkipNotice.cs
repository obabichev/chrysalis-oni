using System;

namespace OniNextgen.Game;

/// <summary>
/// The note on the skip's black (ours, the modern convention; the original showed plain black): once the skipped ticks
/// have run for <see cref="AfterSeconds"/>, a small "Skipping…" with a spinning arc fades in at the bottom right, so a
/// long scene's skip does not look hung; a short skip ends before it shows. Its timing lives here, without Godot, so the
/// tests can pin it; <c>PlayMode</c> draws it.
/// </summary>
public static class SkipNotice
{
    /// <summary>The string key of the note.</summary>
    public const string MessageKey = "hud.skipping";

    /// <summary>The ticks have run unseen this long (wall time) before the note shows…</summary>
    public const double AfterSeconds = 0.4;

    /// <summary>…and it fades in over this long.</summary>
    public const double InSeconds = 0.25;

    /// <summary>The arc turns this many times a second.</summary>
    public const double TurnsPerSecond = 1.2;

    /// <summary>The note's opacity <paramref name="running"/> seconds after the unseen ticks began: 0, then up to 1.</summary>
    public static float Alpha(double running) => (float)Math.Clamp((running - AfterSeconds) / InSeconds, 0, 1);

    /// <summary>Where the arc starts, in turns (0 to 1).</summary>
    public static float Spin(double running)
    {
        double turns = Math.Max(0, running - AfterSeconds) * TurnsPerSecond;
        return (float)(turns - Math.Floor(turns));
    }
}
