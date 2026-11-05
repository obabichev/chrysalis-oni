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
    /// is tried (<see cref="AfterQuickDeath"/>). A world saved already lost, or a moment she cannot survive, would otherwise restore for ever with the pause
    /// refused. Her death is what counts, not the loss: the levels' die script loses the level 480 ticks after it.
    /// </summary>
    public const int QuickDeathTicks = 60;

    /// <summary>A death, and the pause menu's "Restart from last autosave": this level's rolling autosaves, newest first, then its first.</summary>
    public static IReadOnlyList<SnapshotEntry> ForDeath(IReadOnlyList<SnapshotEntry> all, int level) => Autosaves(all, level).ToList();

    public static IReadOnlyList<SnapshotEntry> ForContinue(IReadOnlyList<SnapshotEntry> all, int level) =>
        all.Where(e => e.Kind == SnapshotKind.Suspend).Concat(Autosaves(all, level)).ToList();

    public static IReadOnlyList<SnapshotEntry> ForChapter(IReadOnlyList<SnapshotEntry> all, int level) =>
        all.Where(e => e.Kind == SnapshotKind.LevelStart && e.Level == level).ToList();

    /// <summary>The first entry <paramref name="tryRestore"/> accepts; null: the caller starts the level. Refused files stay on disk.</summary>
    public static SnapshotEntry? FirstGood(IEnumerable<SnapshotEntry> order, Func<SnapshotEntry, bool> tryRestore) => order.FirstOrDefault(tryRestore);

    /// <summary>She was down at <paramref name="downTick"/>, within <see cref="QuickDeathTicks"/> of the restore of a save made at <paramref name="restoredTick"/>.</summary>
    public static bool QuickDeath(int restoredTick, int downTick) => downTick >= restoredTick && downTick - restoredTick <= QuickDeathTicks;

    /// <summary>
    /// After a quick death (<see cref="QuickDeath"/>) following the restore of <paramref name="restored"/>: the "Death" order past it, so each such death
    /// moves on and the last ends at the level's start. A restored file outside that order (the suspend save) leaves the whole order.
    /// </summary>
    public static IReadOnlyList<SnapshotEntry> AfterQuickDeath(IReadOnlyList<SnapshotEntry> all, int level, SnapshotEntry restored)
    {
        var order = ForDeath(all, level);
        int at = order.ToList().FindIndex(e => e.Path == restored.Path);
        return at < 0 ? order : order.Skip(at + 1).ToList();
    }

    private static IEnumerable<SnapshotEntry> Autosaves(IReadOnlyList<SnapshotEntry> all, int level) =>
        all.Where(e => e.Kind == SnapshotKind.Rolling && (e.Level == level || e.Level == 0)).OrderByDescending(e => e.Sequence)
            .Concat(all.Where(e => e.Kind == SnapshotKind.LevelStart && e.Level == level));
}
