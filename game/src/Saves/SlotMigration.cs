using System;
using System.Linq;
using OniNextgen.Formats.Templates;
using OniNextgen.Simulation;

namespace OniNextgen.Game.Saves;

/// <summary>
/// The 5a continue file becomes save slot 1 (the ruling "Migration", spec Done-when 3): difficulty Normal; reached =
/// every stored save point plus the start of each level stored; last = the latest save point of the stored level that
/// comes last in <see cref="LevelOrder.Numbers"/>; created and written = the legacy file's time; no play time. Continues
/// naming a level or save point a slot cannot hold are left out. <see cref="SaveSlotFiles.LoadAll"/> runs it once per
/// data set (the <see cref="MarkerName"/> file) and never changes the legacy file. Pure C# (no Godot types).
/// </summary>
public static class SlotMigration
{
    /// <summary>The file in <see cref="SaveSlotFiles.Folder"/> that says the migration has run.</summary>
    public const string MarkerName = "migrated";

    /// <summary>Slot 1 made of <paramref name="legacy"/>'s continues; null when it holds none a slot can keep.</summary>
    public static SaveSlot? FromLegacy(JsonCheckpointStore legacy, DateTimeOffset fileTime)
    {
        var stored = legacy.All.Where(c => SlotJson.IsValid(c.Level, c.SavePoint)).ToList();
        if (stored.Count == 0) return null;
        var slot = SaveSlot.New(1, Difficulty.Normal, fileTime);
        foreach (var checkpoint in stored)
        {
            slot.Checkpoints.Put(checkpoint);
            slot.MarkReached(checkpoint.Level, checkpoint.SavePoint);
        }
        foreach (var (level, point) in legacy.LatestByLevel)
            if (SlotJson.IsValid(level, point) && slot.Checkpoints.Get(level, point) is not null) slot.Checkpoints.SetLatest(level, point);
        int furthest = stored.Select(c => c.Level).MaxBy(SaveSlot.Order);
        slot.Last = new SavePointRef(furthest, slot.Checkpoints.Latest(furthest) ?? 0);
        return slot;
    }
}
