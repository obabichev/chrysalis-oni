using System;
using System.Collections.Generic;
using System.Linq;
using OniNextgen.Formats.Templates;
using OniNextgen.Simulation;

namespace OniNextgen.Game.Saves;

/// <summary>A slot holds nothing, a game, or a file that could not be read (shown as damaged, never overwritten silently).</summary>
public enum SlotState { Empty, Ready, Damaged }

/// <summary>
/// One row of Chapter Select: a level reached in the slot; <paramref name="Available"/> false, with the string key saying why, when the data set lacks it
/// (Review Focus 5). <paramref name="SavePoint"/> 0 is the level's row (its kept first autosave, else its start); above 0 the row always starts the level
/// afresh at that script save point (<see cref="Warehouse"/>).
/// </summary>
public sealed record ChapterEntry(int Level, bool Available, string? UnavailableKey, int SavePoint = 0)
{
    /// <summary>
    /// The original's load-menu entry "Syndicate Warehouse" (bsl.md §8.1): level 1's save point 1, there from the start and flagged "ignore restore"
    /// (<see cref="Checkpoint.BuiltIn"/>), skips the training; the level's script sets up the warehouse, plays its intro and autosaves (s1).
    /// </summary>
    public static ChapterEntry Warehouse(ChapterEntry level1) => level1 with { SavePoint = 1 };
}

/// <summary>
/// A save slot (milestone 6, spec §3.3; mid-level saves spec §7): its difficulty, fixed at New Game; the levels reached (each
/// level entered, Chapter Select's list); the level reached last (what Continue starts: its suspend save or autosaves, else its
/// start); its story flags (<see cref="IStoryFlags"/>: the level world reads and writes them, and the game writes the slot's file
/// when one changes, <see cref="FlagChanged"/>); when it was created and last written and the play time. Times come from the
/// caller's clock (the Saves model never reads one). The game itself lives in the slot's snapshot files
/// (<see cref="SnapshotFiles"/>). Pure C# (no Godot types) so the tests can compile it.
/// </summary>
public sealed class SaveSlot : IStoryFlags
{
    /// <summary>The slot file's format: 2 since the original save points went (spec §7); a version 1 file still reads (<see cref="SlotJson"/>).</summary>
    public const int Version = 2;

    private readonly SortedSet<int> _reached = new();
    private readonly SortedDictionary<string, int> _flags = new(StringComparer.Ordinal);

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

    /// <summary>When the slot last changed (an autosave, a level reached, a story flag): what Continue compares.</summary>
    public DateTimeOffset Written { get; internal set; }

    public double PlaySeconds { get; internal set; }

    /// <summary>
    /// R-Class's game seed (ai.md §1.3, <see cref="LevelWorldOptions.CostumeSeed"/>): drawn at New Game, so each game wears its own costumes, and the same
    /// for every level start of this game (Chapter Select, a level started again). 0: the fixed seed (a slot from before it, or an unattended run's game).
    /// </summary>
    public int CostumeSeed { get; internal set; }

    /// <summary>The level reached last (Continue starts there); null before the first.</summary>
    public int? Last { get; internal set; }

    /// <summary>The levels reached, ascending.</summary>
    public IReadOnlySet<int> Reached => _reached;

    /// <summary>Every story flag set, by name.</summary>
    public IReadOnlyDictionary<string, int> StoryFlags => _flags;

    /// <summary>Raised when <see cref="SetStoryFlag"/> changed a flag: the game writes the slot's file at once.</summary>
    public event Action<SaveSlot>? FlagChanged;

    public static SaveSlot Empty(int number) => new(number, SlotState.Empty, null, Difficulty.Normal, default);

    public static SaveSlot Damaged(int number, string reason) => new(number, SlotState.Damaged, reason, Difficulty.Normal, default);

    /// <summary>A new game at <paramref name="difficulty"/>: nothing reached yet; <paramref name="costumeSeed"/> is its <see cref="CostumeSeed"/>.</summary>
    public static SaveSlot New(int number, Difficulty difficulty, DateTimeOffset now, int costumeSeed = 0) =>
        new(number, SlotState.Ready, null, difficulty, now) { CostumeSeed = costumeSeed };

    /// <summary>
    /// The <see cref="CostumeSeed"/> of a New Game: <paramref name="given"/> (<c>--costume-seed</c>) if any; else 0, the fixed seed, for an unattended
    /// run (the menu and play-through checks stay deterministic); else a nonzero draw of <paramref name="random"/>, so every new game differs.
    /// </summary>
    public static int NewCostumeSeed(int? given, bool unattended, Random random) => given ?? (unattended ? 0 : random.Next(1, int.MaxValue));

    /// <summary>The player reached <paramref name="level"/> (a new game, a won level, an autosave or the suspend save in it): it is the last level, Chapter Select offers it.</summary>
    public void Reach(int level, DateTimeOffset now)
    {
        MarkReached(level);
        Last = level;
        Written = now;
    }

    public int StoryFlag(string name) => _flags.GetValueOrDefault(name);

    /// <summary>Sets a story flag; raises <see cref="FlagChanged"/> when its value changed.</summary>
    public void SetStoryFlag(string name, int value)
    {
        if (_flags.TryGetValue(name, out int old) && old == value) return;
        _flags[name] = value;
        FlagChanged?.Invoke(this);
    }

    public void AddPlayTime(double seconds)
    {
        if (seconds > 0 && double.IsFinite(seconds)) PlaySeconds += seconds;
    }

    /// <summary>
    /// Chapter Select's rows: every level reached, in the game's order, level 1 followed by its warehouse row (<see cref="ChapterEntry.Warehouse"/>);
    /// <paramref name="unlockAll"/> adds every level of the data set.
    /// </summary>
    public IReadOnlyList<ChapterEntry> ChapterList(IReadOnlyCollection<int> levelsInData, bool unlockAll)
    {
        var levels = new SortedSet<int>(_reached);
        if (unlockAll) levels.UnionWith(LevelOrder.Numbers.Where(levelsInData.Contains));
        return levels.OrderBy(Order)
            .Select(level => levelsInData.Contains(level) ? new ChapterEntry(level, true, null) : new ChapterEntry(level, false, "load.missing_level"))
            // Level 1 also offers the warehouse, right after it (the original's load menu): the same level, so available as it is.
            .SelectMany(entry => entry.Level == 1 ? new[] { entry, ChapterEntry.Warehouse(entry) } : new[] { entry })
            .ToList();
    }

    /// <summary>A level's place in <see cref="LevelOrder.Numbers"/> (levels outside it last, by number).</summary>
    internal static int Order(int level)
    {
        int i = LevelOrder.Numbers.ToList().IndexOf(level);
        return i >= 0 ? i : LevelOrder.Numbers.Count + level;
    }

    /// <summary>
    /// A restore (a death, Restart, a chosen Earlier autosave, Continue, Chapter Select's first autosave): the story flags become those the restored
    /// save recorded (<see cref="CarryRecord.StoryFlags"/>), so a flag set in the timeline she left is gone. No <see cref="FlagChanged"/>: the caller
    /// writes the slot. Returns whether anything changed.
    /// </summary>
    public bool RestoreStoryFlags(IReadOnlyDictionary<string, int> flags)
    {
        bool same = flags.Count == _flags.Count && flags.All(f => _flags.TryGetValue(f.Key, out int v) && v == f.Value);
        if (same) return false;
        _flags.Clear();
        foreach (var (name, value) in flags) _flags[name] = value;
        return true;
    }

    /// <summary>A level becomes reached (no other change: reading a slot back).</summary>
    internal void MarkReached(int level) => _reached.Add(level);

    /// <summary>A story flag read back from the file (no <see cref="FlagChanged"/>).</summary>
    internal void ReadStoryFlag(string name, int value) => _flags[name] = value;
}
