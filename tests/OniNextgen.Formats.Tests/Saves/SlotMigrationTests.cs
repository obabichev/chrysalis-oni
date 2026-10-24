using System.Text;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Game.Saves;
using OniNextgen.Simulation;
using static OniNextgen.Formats.Tests.Saves.SaveSlotTests;

namespace OniNextgen.Formats.Tests.Saves;

/// <summary>The 5a continue files become slot 1 once (the ruling "Migration"; spec Done-when 3).</summary>
public class SlotMigrationTests
{
    private static readonly DateTimeOffset FileTime = new(2026, 10, 20, 18, 0, 0, TimeSpan.Zero);

    private static JsonCheckpointStore Legacy(params Checkpoint[] points)
    {
        var store = new JsonCheckpointStore();
        foreach (var p in points) store.Put(p);
        return store;
    }

    /// <summary>A save root holding a 5a continue file for <paramref name="edition"/>, written at <see cref="FileTime"/>.</summary>
    private static string WriteLegacy(TempDir dir, JsonCheckpointStore store, DataEdition edition = DataEdition.AnniversaryEdition)
    {
        string path = Path.Combine(dir.Path, JsonCheckpointStore.FileName(edition));
        store.Save(path);
        File.SetLastWriteTimeUtc(path, FileTime.UtcDateTime);
        return path;
    }

    [Fact]
    public void Legacy_file_becomes_slot_1_with_normal_difficulty()
    {
        var slot = SlotMigration.FromLegacy(Legacy(Point(1, 2), Point(1, 5), Point(2, 1)), FileTime)!;
        Assert.Equal(1, slot.Number);
        Assert.Equal(SlotState.Ready, slot.State);
        Assert.Equal(Difficulty.Normal, slot.Difficulty);
        Assert.Equal(FileTime, slot.Created);
        Assert.Equal(FileTime, slot.Written);
        Assert.Equal(0, slot.PlaySeconds);
        Assert.Equal(new[] { 0, 2, 5 }, slot.Reached[1].Order());
        Assert.Equal(new[] { 0, 1 }, slot.Reached[2].Order());
        Assert.Equal(5, slot.Checkpoints.Latest(1));
        Assert.Equal(Point(1, 2), slot.Checkpoints.Get(1, 2));
        Assert.Null(SlotMigration.FromLegacy(new JsonCheckpointStore(), FileTime));
    }

    [Fact]
    public void Last_point_is_the_latest_of_the_furthest_level_in_level_order()
    {
        // Level 4 comes after level 2 in the game's order; its latest point (2, stored after 6) is the last.
        var store = Legacy(Point(4, 6), Point(2, 7), Point(4, 2), Point(1, 1));
        Assert.Equal(new SavePointRef(4, 2), SlotMigration.FromLegacy(store, FileTime)!.Last);
        var back = JsonCheckpointStore.Parse(store.ToJson());   // the latest points survive the file
        Assert.Equal(new SavePointRef(4, 2), SlotMigration.FromLegacy(back, FileTime)!.Last);
    }

    [Fact]
    public void Existing_slot_1_is_not_replaced()
    {
        using var dir = new TempDir();
        WriteLegacy(dir, Legacy(Point(2, 3)));
        var files = new SaveSlotFiles(dir.Path, DataEdition.AnniversaryEdition, _ => { });
        Directory.CreateDirectory(files.Folder);
        var mine = SaveSlot.New(1, Difficulty.Hard, T0);
        mine.Reach(1, 0, T0);
        files.Write(mine);
        var slots = files.LoadAll(T0);
        Assert.Equal(Difficulty.Hard, slots[1].Difficulty);
        Assert.Equal(new SavePointRef(1, 0), slots[1].Last);
        Assert.Equal(SlotState.Empty, slots[2].State);
        Assert.True(File.Exists(Path.Combine(files.Folder, SlotMigration.MarkerName)));
    }

    [Fact]
    public void Marker_stops_a_second_migration_after_slot_1_is_deleted()
    {
        using var dir = new TempDir();
        WriteLegacy(dir, Legacy(Point(1, 2)));
        var files = new SaveSlotFiles(dir.Path, DataEdition.AnniversaryEdition, _ => { });
        var first = files.LoadAll(T0);
        Assert.Equal(SlotState.Ready, first[1].State);
        Assert.Equal(new SavePointRef(1, 2), first[1].Last);
        Assert.True(File.Exists(Path.Combine(files.Folder, "slot-1.json")));
        files.Delete(1);
        Assert.Equal(SlotState.Empty, files.LoadAll(T0)[1].State);
    }

    [Fact]
    public void Corrupt_legacy_file_migrates_nothing_and_warns()
    {
        using var dir = new TempDir();
        dir.Write(JsonCheckpointStore.FileName(DataEdition.Vanilla), Encoding.UTF8.GetBytes("{\"version\":1,\"latest\":{"));
        var warnings = new List<string>();
        var files = new SaveSlotFiles(dir.Path, DataEdition.Vanilla, warnings.Add);
        Assert.All(files.LoadAll(T0).All, s => Assert.Equal(SlotState.Empty, s.State));
        Assert.Single(warnings);
        Assert.True(File.Exists(Path.Combine(files.Folder, SlotMigration.MarkerName)));
        files.LoadAll(T0);
        Assert.Single(warnings);   // the marker: the corrupt file is not read again
        // No legacy file at all: nothing to migrate, no warning, the marker all the same.
        using var empty = new TempDir();
        var none = new SaveSlotFiles(empty.Path, DataEdition.Vanilla, warnings.Add);
        Assert.All(none.LoadAll(T0).All, s => Assert.Equal(SlotState.Empty, s.State));
        Assert.Single(warnings);
        Assert.True(File.Exists(Path.Combine(none.Folder, SlotMigration.MarkerName)));
    }

    [Fact]
    public void Legacy_file_is_left_in_place_byte_for_byte()
    {
        using var dir = new TempDir();
        string path = WriteLegacy(dir, Legacy(Point(1, 2), Point(3, 1)));
        byte[] before = File.ReadAllBytes(path);
        var files = new SaveSlotFiles(dir.Path, DataEdition.AnniversaryEdition, _ => { });
        var slots = files.LoadAll(T0);
        Assert.Equal(new SavePointRef(3, 1), slots[1].Last);
        Assert.Equal(FileTime, slots[1].Written);
        Assert.Equal(before, File.ReadAllBytes(path));
        Assert.Equal(FileTime.UtcDateTime, File.GetLastWriteTimeUtc(path));
        // The other data set's folder has its own marker and nothing migrated from this file.
        var vanilla = new SaveSlotFiles(dir.Path, DataEdition.Vanilla, _ => { });
        Assert.Equal(SlotState.Empty, vanilla.LoadAll(T0)[1].State);
    }
}
