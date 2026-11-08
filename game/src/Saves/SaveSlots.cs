using System;
using System.Collections.Generic;
using System.Linq;

namespace OniNextgen.Game.Saves;

/// <summary>
/// The three save slots of a data set (spec §3.3, Done-when 3): independent of each other; Continue is the slot written
/// last among those that hold a game whose last level the data set can load (Review Focus 4). Pure C# (no Godot
/// types) so the tests can compile it.
/// </summary>
public sealed class SaveSlots
{
    public const int Count = 3;

    private readonly SaveSlot[] _slots;

    /// <exception cref="ArgumentException">Not exactly slots 1, 2 and 3, in order.</exception>
    public SaveSlots(IReadOnlyList<SaveSlot> slots)
    {
        if (slots.Count != Count || slots.Where((s, i) => s.Number != i + 1).Any())
            throw new ArgumentException("save slots must be numbers 1 to 3, in order", nameof(slots));
        _slots = slots.ToArray();
    }

    /// <summary>Three empty slots.</summary>
    public static SaveSlots None() => new(Enumerable.Range(1, Count).Select(SaveSlot.Empty).ToList());

    public IReadOnlyList<SaveSlot> All => _slots;

    /// <summary>Slot <paramref name="number"/> (1 to <see cref="Count"/>).</summary>
    public SaveSlot this[int number] => _slots[number - 1];

    /// <summary>Replaces the slot of the same number (a new game, a deleted slot).</summary>
    public void Set(SaveSlot slot) => _slots[slot.Number - 1] = slot;

    /// <summary>The slot Continue starts: the newest <see cref="SaveSlot.Written"/> among ready slots whose last level is in the data; null when none.</summary>
    public SaveSlot? ContinueSlot(IReadOnlyCollection<int> levelsInData) => _slots
        .Where(s => s.State == SlotState.Ready && s.Last is { } last && levelsInData.Contains(last))
        .OrderByDescending(s => s.Written).ThenBy(s => s.Number).FirstOrDefault();

    /// <summary>The main menu's Chapter Select: some slot is <see cref="Selectable"/> (rows greyed out as "not in this data set" do not count).</summary>
    public bool CanChapter(IReadOnlyCollection<int> levelsInData, bool unlockAll) => _slots.Any(s => Selectable(s, levelsInData, unlockAll));

    /// <summary>
    /// Chapter Select can use <paramref name="slot"/>: a ready slot with a level the data can load, or, with Unlock all levels (demo D3:
    /// it works from a fresh install), an empty one, where the chosen level starts a new game (New Game's difficulty first).
    /// </summary>
    public bool Selectable(SaveSlot slot, IReadOnlyCollection<int> levelsInData, bool unlockAll) => slot.State switch
    {
        SlotState.Ready => slot.ChapterList(levelsInData, unlockAll).Any(e => e.Available),
        SlotState.Empty => unlockAll && slot.ChapterList(levelsInData, unlockAll).Any(e => e.Available),
        _ => false,
    };

    /// <summary>Every level reached in any ready slot, in the game's order (Movies and the Training Room list them).</summary>
    public IEnumerable<int> LevelsReached => _slots.Where(s => s.State == SlotState.Ready)
        .SelectMany(s => s.Reached).Distinct().OrderBy(SaveSlot.Order);
}
