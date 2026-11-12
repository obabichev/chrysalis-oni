using System;
using System.Collections.Generic;
using System.Linq;
using OniNextgen.Scripting;

namespace OniNextgen.Game.Saves;

/// <summary>
/// What is tried, in order, when she comes back (plan Task 10, "What loads what"; spec §5.3, §6). A suspend save is never a retry
/// point. An entry of level 0 lost its carry record and may be of any level; the try finds out. Pure C# (no Godot types).
/// </summary>
/// <summary>What a level start that threw means (<see cref="RestoreChoice.OnFailure"/>).</summary>
public enum StartFailure
{
    /// <summary>A game's restore refused its file: Main passes it over and tries the next in its order, then the level's start.</summary>
    PassOver,

    /// <summary>saves-check's own restore in place failed: the check fails.</summary>
    CheckFailed,

    /// <summary>The level itself could not start: the error, and the main menu.</summary>
    LevelFailed,
}

public static class RestoreChoice
{
    /// <summary>
    /// Ours (Task 11): she is down (dead, or the level lost) this many ticks or fewer after a restore, so the file is taken as bad and the next in the order
    /// is tried (<see cref="AfterQuickDeath"/>, <see cref="BadRestore"/>). A world saved already lost, or a moment she cannot survive, would otherwise restore for ever with the pause
    /// refused. Her death is what counts, not the loss: the levels' die script loses the level 480 ticks after it.
    /// </summary>
    public const int QuickDeathTicks = 60;

    /// <summary>
    /// What a level start that threw <paramref name="error"/> means (final review I1). A game's restore (<paramref name="restoring"/>, not
    /// saves-check's <paramref name="inPlace"/>) passes its file over whatever it threw: a build skew can surface as any exception in a
    /// <c>VisitState</c> or a relink, and sending her to the main menu would leave the file first in line for every death and Continue.
    /// </summary>
    public static StartFailure OnFailure(Exception error, bool restoring, bool inPlace) =>
        inPlace ? error is SnapshotException ? StartFailure.CheckFailed : StartFailure.LevelFailed
        : restoring ? StartFailure.PassOver
        : StartFailure.LevelFailed;

    /// <summary>
    /// Ours (Task 11, fix round): the level lost this many ticks or fewer after a restore makes the file bad too, with her alive or not. A loss the saved
    /// world had already set going (a protected character's death, a die script) comes up to the levels' <c>you_lose</c> 480 ticks later; a death of hers
    /// after <see cref="QuickDeathTicks"/> loses later than this, so it stays hers.
    /// </summary>
    public const int ScheduledLossTicks = 480 + QuickDeathTicks;

    /// <summary>A death, and the pause menu's "Restart from last autosave": this level's rolling autosaves, newest first, then its first.</summary>
    /// <param name="passedOver">Files a bad restore passed over in this session (<see cref="AfterQuickDeath"/>): left out.</param>
    public static IReadOnlyList<SnapshotEntry> ForDeath(IReadOnlyList<SnapshotEntry> all, int level, IReadOnlySet<string>? passedOver = null) =>
        Without(Autosaves(all, level), passedOver).ToList();

    /// <summary>Continue: the suspend save of <paramref name="level"/> (or one whose level is unknown), then as a death. A suspend save of another level is stale (final review minor 4).</summary>
    public static IReadOnlyList<SnapshotEntry> ForContinue(IReadOnlyList<SnapshotEntry> all, int level, IReadOnlySet<string>? passedOver = null) =>
        Without(all.Where(e => e.Kind == SnapshotKind.Suspend && e.Level is 0 || e.Kind == SnapshotKind.Suspend && e.Level == level)
            .Concat(Autosaves(all, level)), passedOver).ToList();

    /// <summary>
    /// Whether this autosave of <paramref name="level"/> also becomes its first (<c>level-LL</c>, kept for Chapter Select): there is none yet, or the one
    /// there is of another format version (final review minor 1: it would ask about another version at every Chapter Select). A damaged one is never
    /// written over silently, and a good one stays.
    /// </summary>
    public static bool NeedsLevelStart(IReadOnlyList<SnapshotEntry> all, int level, Func<string, SnapshotCondition> examine) =>
        all.FirstOrDefault(e => e.Kind == SnapshotKind.LevelStart && e.Level == level) is not { } kept || examine(kept.Path) == SnapshotCondition.OlderVersion;

    /// <summary>
    /// A chosen Earlier autosave (<paramref name="chosen"/>) was restored: the rolling autosaves newer than it, of any level, which she chose to leave. Main
    /// deletes them, so the chosen one is her retry point (the user's ruling, 2026-11-12: modern convention; the original had no such menu).
    /// </summary>
    public static IReadOnlyList<SnapshotEntry> LeftBehind(IReadOnlyList<SnapshotEntry> all, SnapshotEntry chosen) =>
        chosen.Kind != SnapshotKind.Rolling ? Array.Empty<SnapshotEntry>()
            : all.Where(e => e.Kind == SnapshotKind.Rolling && e.Sequence > chosen.Sequence).ToList();

    public static IReadOnlyList<SnapshotEntry> ForChapter(IReadOnlyList<SnapshotEntry> all, int level) =>
        all.Where(e => e.Kind == SnapshotKind.LevelStart && e.Level == level).ToList();

    /// <summary>The first entry <paramref name="tryRestore"/> accepts; null: the caller starts the level. Refused files stay on disk.</summary>
    public static SnapshotEntry? FirstGood(IEnumerable<SnapshotEntry> order, Func<SnapshotEntry, bool> tryRestore) => order.FirstOrDefault(tryRestore);

    /// <summary>
    /// The restore of a save made at <paramref name="restoredTick"/> was a bad moment: she died at <paramref name="diedTick"/> (null: she lives) within
    /// <see cref="QuickDeathTicks"/>, or the level was lost at <paramref name="lostTick"/> within <see cref="ScheduledLossTicks"/>.
    /// </summary>
    public static bool BadRestore(int restoredTick, int? diedTick, int lostTick) =>
        diedTick is { } died && died >= restoredTick && died - restoredTick <= QuickDeathTicks
        || lostTick >= restoredTick && lostTick - restoredTick <= ScheduledLossTicks;

    /// <summary>
    /// After a bad restore (<see cref="BadRestore"/>) following the restore of <paramref name="restored"/>: the "Death" order past it, so each such death
    /// moves on and the last ends at the level's start. A restored file outside that order (the suspend save) leaves the whole order.
    /// </summary>
    public static IReadOnlyList<SnapshotEntry> AfterQuickDeath(IReadOnlyList<SnapshotEntry> all, int level, SnapshotEntry restored, IReadOnlySet<string>? passedOver = null)
    {
        var order = ForDeath(all, level, passedOver);
        int at = order.ToList().FindIndex(e => e.Path == restored.Path);
        return at < 0 ? order : order.Skip(at + 1).ToList();
    }

    private static IEnumerable<SnapshotEntry> Without(IEnumerable<SnapshotEntry> order, IReadOnlySet<string>? passedOver) =>
        passedOver is null ? order : order.Where(e => !passedOver.Contains(e.Path));

    private static IEnumerable<SnapshotEntry> Autosaves(IReadOnlyList<SnapshotEntry> all, int level) =>
        all.Where(e => e.Kind == SnapshotKind.Rolling && (e.Level == level || e.Level == 0)).OrderByDescending(e => e.Sequence)
            .Concat(all.Where(e => e.Kind == SnapshotKind.LevelStart && e.Level == level));
}
