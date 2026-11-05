using System;
using System.Collections.Generic;
using System.Linq;
using OniNextgen.Formats.Templates;
using OniNextgen.Simulation;

namespace OniNextgen.Game.Saves;

/// <summary>A save point of a level (save point 0 is the level's start).</summary>
public readonly record struct SavePointRef(int Level, int SavePoint);

/// <summary>A slot holds nothing, a game, or a file that could not be read (shown as damaged, never overwritten silently).</summary>
public enum SlotState { Empty, Ready, Damaged }

/// <summary>
/// One row of the Load screen: a save point reached in the slot; <paramref name="Available"/> false (with the string key
/// saying why) when the data set lacks the level (Review Focus 4).
/// </summary>
public sealed record LoadEntry(int Level, int SavePoint, bool Available, string? UnavailableKey);

/// <summary>One row of Chapter Select: a level reached in the slot; <paramref name="Available"/> false, with the string key saying why, when the data set lacks it (Review Focus 5).</summary>
public sealed record ChapterEntry(int Level, bool Available, string? UnavailableKey);

/// <summary>
/// A save slot (milestone 6, spec §3.3; the ruling "Slots are the checkpoint store"): its difficulty, fixed at New Game;
/// the save points reached in each level (save point 0 of every level entered); the last one reached (what Continue
/// starts); its continues (the 5a <see cref="MemoryCheckpointStore"/>, which the level world reads and writes through
/// <see cref="SlotCheckpointStore"/>); when it was created and last written and the play time. Times come from the
/// caller's clock (the Saves model never reads one). Pure C# (no Godot types) so the tests can compile it.
/// </summary>
public sealed class SaveSlot
{
    public const int Version = 1;

    private readonly SortedDictionary<int, SortedSet<int>> _reached = new();

    private SaveSlot(int number, SlotState state, string? damageReason, Difficulty difficulty, DateTimeOffset created)
    {
        Number = number;
        State = state;
        DamageReason = damageReason;
        Difficulty = difficulty;
        Created = created;
        Written = created;
    }

    /// <summary>1 to <see cref="SaveSlots.Count"/>.</summary>
    public int Number { get; }

    public SlotState State { get; }

    /// <summary>Why a damaged slot could not be read (for the log and the slot list).</summary>
    public string? DamageReason { get; }

    public Difficulty Difficulty { get; }

    public DateTimeOffset Created { get; }

    /// <summary>When the slot last changed (a save point, a level reached): what Continue compares.</summary>
    public DateTimeOffset Written { get; internal set; }

    public double PlaySeconds { get; internal set; }

    /// <summary>The save point reached last (Continue starts there); null before the first.</summary>
    public SavePointRef? Last { get; internal set; }

    /// <summary>The save points reached in each level, ascending.</summary>
    public IReadOnlyDictionary<int, IReadOnlySet<int>> Reached =>
        _reached.ToDictionary(kv => kv.Key, kv => (IReadOnlySet<int>)kv.Value);

    /// <summary>The slot's continues: one per level and save point, and each level's latest.</summary>
    public MemoryCheckpointStore Checkpoints { get; } = new();

    public static SaveSlot Empty(int number) => new(number, SlotState.Empty, null, Difficulty.Normal, default);

    public static SaveSlot Damaged(int number, string reason) => new(number, SlotState.Damaged, reason, Difficulty.Normal, default);

    /// <summary>A new game at <paramref name="difficulty"/>: nothing reached yet.</summary>
    public static SaveSlot New(int number, Difficulty difficulty, DateTimeOffset now) => new(number, SlotState.Ready, null, difficulty, now);

    /// <summary>The player reached <paramref name="savePoint"/> of <paramref name="level"/> (a won level reaches the next one's 0): it is the last point.</summary>
    public void Reach(int level, int savePoint, DateTimeOffset now)
    {
        MarkReached(level, savePoint);
        Last = new SavePointRef(level, savePoint);
        Written = now;
    }

    /// <summary>An autosave in <paramref name="level"/>: Chapter Select offers it. <see cref="Last"/> stays what it was.</summary>
    public void MarkLevelReached(int level, DateTimeOffset now)
    {
        MarkReached(level, 0);
        Written = now;
    }

    /// <summary><c>save_game</c> stored <paramref name="checkpoint"/>: the slot keeps it and its save point is reached.</summary>
    public void Record(Checkpoint checkpoint, DateTimeOffset now)
    {
        Checkpoints.Put(checkpoint);
        Reach(checkpoint.Level, checkpoint.SavePoint, now);
    }

    public void AddPlayTime(double seconds)
    {
        if (seconds > 0 && double.IsFinite(seconds)) PlaySeconds += seconds;
    }

    /// <summary>
    /// The Load screen's rows: every save point reached, level by level in the game's order (<see cref="LevelOrder"/>),
    /// save points ascending; <paramref name="unlockAll"/> (<c>--unlock-all</c>) adds the start of every level of the data
    /// set. A level missing from <paramref name="levelsInData"/> is listed but not available.
    /// </summary>
    public IReadOnlyList<LoadEntry> LoadList(IReadOnlyCollection<int> levelsInData, bool unlockAll)
    {
        var points = _reached.ToDictionary(kv => kv.Key, kv => new SortedSet<int>(kv.Value));
        if (unlockAll)
            foreach (int level in LevelOrder.Numbers.Where(levelsInData.Contains))
                if (!points.TryGetValue(level, out var set)) points[level] = new SortedSet<int> { 0 };
                else set.Add(0);
        return points.OrderBy(kv => Order(kv.Key))
            .SelectMany(kv => kv.Value.Select(point => levelsInData.Contains(kv.Key)
                ? new LoadEntry(kv.Key, point, true, null)
                : new LoadEntry(kv.Key, point, false, "load.missing_level")))
            .ToList();
    }

    /// <summary>Chapter Select's rows: every level reached, in the game's order; <paramref name="unlockAll"/> adds every level of the data set.</summary>
    public IReadOnlyList<ChapterEntry> ChapterList(IReadOnlyCollection<int> levelsInData, bool unlockAll)
    {
        var levels = new SortedSet<int>(_reached.Keys);
        if (unlockAll) levels.UnionWith(LevelOrder.Numbers.Where(levelsInData.Contains));
        return levels.OrderBy(Order)
            .Select(level => levelsInData.Contains(level) ? new ChapterEntry(level, true, null) : new ChapterEntry(level, false, "load.missing_level"))
            .ToList();
    }

    /// <summary>A level's place in <see cref="LevelOrder.Numbers"/> (levels outside it last, by number).</summary>
    internal static int Order(int level)
    {
        int i = LevelOrder.Numbers.ToList().IndexOf(level);
        return i >= 0 ? i : LevelOrder.Numbers.Count + level;
    }

    /// <summary>A save point and its level's start become reached (no other change: reading a slot back, the migration).</summary>
    internal void MarkReached(int level, int savePoint)
    {
        if (!_reached.TryGetValue(level, out var points)) _reached[level] = points = new SortedSet<int>();
        points.Add(0);
        points.Add(savePoint);
    }
}
