using System;
using OniNextgen.Simulation;

namespace OniNextgen.Game.Saves;

/// <summary>
/// The continues of story Play (the ruling "Slots are the checkpoint store"): <see cref="LevelWorldOptions.Checkpoints"/>
/// reads and writes the slot's store, and every <see cref="Put"/> (<c>save_game</c>, on the same tick as in 5a) records
/// the checkpoint in the slot (reached, last, written at the <paramref name="clock"/>'s time) and raises
/// <see cref="Changed"/>, on which the game writes the slot's file. Pure C# (no Godot types) so the tests can compile it.
/// </summary>
public sealed class SlotCheckpointStore(SaveSlot slot, Func<DateTimeOffset> clock) : ICheckpointStore
{
    public SaveSlot Slot { get; } = slot;

    /// <summary>Raised once per stored continue, after the slot has recorded it.</summary>
    public event Action<SaveSlot>? Changed;

    public Checkpoint? Get(int level, int savePoint) => Slot.Checkpoints.Get(level, savePoint);

    public void Put(Checkpoint checkpoint)
    {
        Slot.Record(checkpoint, clock());
        Changed?.Invoke(Slot);
    }

    public int? Latest(int level) => Slot.Checkpoints.Latest(level);

    public void Clear(int level) => Slot.Checkpoints.Clear(level);

    public int StoryFlag(string name) => Slot.Checkpoints.StoryFlag(name);

    /// <summary>Records a story flag in the slot and raises <see cref="Changed"/> (the slot's file is written) when it changed.</summary>
    public void SetStoryFlag(string name, int value)
    {
        if (Slot.Checkpoints.StoryFlags.TryGetValue(name, out int old) && old == value) return;
        Slot.Checkpoints.SetStoryFlag(name, value);
        Changed?.Invoke(Slot);
    }
}
