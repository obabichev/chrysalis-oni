using System;
using System.Collections.Generic;
using System.Linq;

namespace OniNextgen.Game.Saves;

/// <summary>
/// What is tried, in order, when she comes back (plan Task 10, "What loads what"; spec §5.3, §6). A suspend save is never a retry
/// point. An entry of level 0 lost its carry record and may be of any level; the try finds out. Pure C# (no Godot types).
/// </summary>
public static class RestoreChoice
{
    /// <summary>
    /// Ours (Task 11): she is down (dead, or the level lost) this many ticks or fewer after a restore, so the file is taken as bad and the next in the order
    /// is tried (<see cref="AfterQuickDeath"/>, <see cref="BadRestore"/>). A world saved already lost, or a moment she cannot survive, would otherwise restore for ever with the pause
    /// refused. Her death is what counts, not the loss: the levels' die script loses the level 480 ticks after it.
    /// </summary>
    public const int QuickDeathTicks = 60;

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

    public static IReadOnlyList<SnapshotEntry> ForContinue(IReadOnlyList<SnapshotEntry> all, int level, IReadOnlySet<string>? passedOver = null) =>
        Without(all.Where(e => e.Kind == SnapshotKind.Suspend).Concat(Autosaves(all, level)), passedOver).ToList();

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
