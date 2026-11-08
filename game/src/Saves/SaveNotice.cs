using System;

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
