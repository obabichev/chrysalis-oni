using System.Text;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Game.Saves;
using static OniNextgen.Formats.Tests.Saves.SaveSlotTests;

namespace OniNextgen.Formats.Tests.Saves;

/// <summary>The slot files: folders per data set, atomic writes, temporary files, damaged files set aside, delete (the ruling "Damaged slots").</summary>
public class SaveSlotFilesTests
{
    private static SaveSlot Played(int number, Difficulty difficulty = Difficulty.Normal)
    {
        var slot = SaveSlot.New(number, difficulty, T0);
        slot.Record(Point(1, 2), T0.AddMinutes(number));
        return slot;
    }

    [Fact]
    public void Write_is_atomic_and_leaves_no_temp_file()
    {
        using var dir = new TempDir();
        var files = new SaveSlotFiles(dir.Path, DataEdition.AnniversaryEdition, _ => { });
        files.Write(Played(2));
        var again = Played(2, Difficulty.Hard);
        files.Write(again);   // over the existing file
        Assert.Equal(new[] { "slot-2.json" }, Directory.GetFiles(files.Folder).Select(Path.GetFileName));
        Assert.Equal(SlotJson.Write(again), File.ReadAllText(Path.Combine(files.Folder, "slot-2.json")));
        Assert.Equal(Difficulty.Hard, files.LoadAll(T0)[2].Difficulty);
        Assert.Throws<InvalidOperationException>(() => files.Write(SaveSlot.Empty(3)));
    }

    [Fact]
    public void Leftover_temp_files_are_ignored_and_removed()
    {
        // Review Focus 1: a crash between writing the temporary file and moving it leaves it behind.
        using var dir = new TempDir();
        var files = new SaveSlotFiles(dir.Path, DataEdition.AnniversaryEdition, _ => { });
        files.Write(Played(1));
        string temp = Path.Combine(files.Folder, "slot-1.json.0123456789abcdef0123456789abcdef.tmp");
        File.WriteAllText(temp, "{\"version\":1,\"diffi");
        File.WriteAllText(Path.Combine(files.Folder, "slot-3.json.ffff.tmp"), SlotJson.Write(Played(3)));
        var slots = files.LoadAll(T0);
        Assert.Equal(SlotState.Ready, slots[1].State);
        Assert.Equal(SlotState.Empty, slots[3].State);   // a finished temporary file is not a slot either
        Assert.Empty(Directory.GetFiles(files.Folder, "*.tmp"));
    }

    [Fact]
    public void A_damaged_slot_is_never_overwritten_until_set_aside()
    {
        // Review Focus 1: a truncated slot-3.json shows as damaged; writing over it throws until it is set aside.
        using var dir = new TempDir();
        var files = new SaveSlotFiles(dir.Path, DataEdition.AnniversaryEdition, _ => { });
        string json = SlotJson.Write(Played(3));
        string path = Path.Combine(files.Folder, "slot-3.json");
        Directory.CreateDirectory(files.Folder);
        File.WriteAllText(path, json[..(json.Length / 2)]);
        var slots = files.LoadAll(T0);
        Assert.Equal(SlotState.Damaged, slots[3].State);
        Assert.Contains("JSON", slots[3].DamageReason);
        Assert.Throws<InvalidOperationException>(() => files.Write(SaveSlot.New(3, Difficulty.Easy, T0)));
        Assert.Equal(json[..(json.Length / 2)], File.ReadAllText(path));
        files.SetAsideDamaged(3, T0);
        files.Write(SaveSlot.New(3, Difficulty.Easy, T0));
        Assert.Equal(Difficulty.Easy, files.LoadAll(T0)[3].Difficulty);
    }

    [Fact]
    public void Set_aside_keeps_the_damaged_bytes()
    {
        using var dir = new TempDir();
        var files = new SaveSlotFiles(dir.Path, DataEdition.Vanilla, _ => { });
        Directory.CreateDirectory(files.Folder);
        byte[] garbage = Encoding.UTF8.GetBytes("{\"version\":7}");
        File.WriteAllBytes(Path.Combine(files.Folder, "slot-2.json"), garbage);
        Assert.Equal(SlotState.Damaged, files.LoadAll(T0)[2].State);
        files.SetAsideDamaged(2, T0);
        string aside = Path.Combine(files.Folder, "slot-2.damaged-20261024-093000.json");
        Assert.Equal(garbage, File.ReadAllBytes(aside));
        Assert.False(File.Exists(Path.Combine(files.Folder, "slot-2.json")));
        Assert.Equal(SlotState.Empty, files.LoadAll(T0)[2].State);
        // A second damaged file in the same second does not replace the first one set aside.
        File.WriteAllBytes(Path.Combine(files.Folder, "slot-2.json"), Encoding.UTF8.GetBytes("x"));
        files.SetAsideDamaged(2, T0);
        Assert.Equal(garbage, File.ReadAllBytes(aside));
        Assert.Equal("x", File.ReadAllText(Path.Combine(files.Folder, "slot-2.damaged-20261024-093000-2.json")));
    }

    [Fact]
    public void Delete_removes_only_that_slot()
    {
        using var dir = new TempDir();
        var files = new SaveSlotFiles(dir.Path, DataEdition.AnniversaryEdition, _ => { });
        foreach (int n in new[] { 1, 2, 3 }) files.Write(Played(n));
        files.Delete(2);
        files.Delete(2);   // nothing there any more: no error
        var slots = files.LoadAll(T0);
        Assert.Equal(new[] { SlotState.Ready, SlotState.Empty, SlotState.Ready }, slots.All.Select(s => s.State));
    }

    [Fact]
    public void Data_sets_use_separate_folders()
    {
        using var dir = new TempDir();
        var ae = new SaveSlotFiles(dir.Path, DataEdition.AnniversaryEdition, _ => { });
        var vanilla = new SaveSlotFiles(dir.Path, DataEdition.Vanilla, _ => { });
        Assert.Equal(Path.Combine(dir.Path, "saves-ae"), ae.Folder);
        Assert.Equal(Path.Combine(dir.Path, "saves-vanilla"), vanilla.Folder);
        Assert.Equal(Path.Combine(dir.Path, "checkpoints-ae.json"), ae.LegacyPath);
        Assert.Equal(Path.Combine(dir.Path, "checkpoints-vanilla.json"), vanilla.LegacyPath);
        ae.Write(Played(1, Difficulty.Hard));
        Assert.Equal(SlotState.Ready, ae.LoadAll(T0)[1].State);
        Assert.Equal(SlotState.Empty, vanilla.LoadAll(T0)[1].State);
    }

    [Fact]
    public void A_slots_snapshots_live_in_its_own_folder_and_go_with_it()
    {
        using var dir = new TempDir();
        var files = new SaveSlotFiles(dir.Path, DataEdition.Vanilla, _ => { });
        files.Write(Played(1));
        files.Write(Played(2));
        Assert.Equal(Path.Combine(files.Folder, "slot-1"), files.SnapshotFolder(1));
        foreach (int n in new[] { 1, 2 })
        {
            Directory.CreateDirectory(files.SnapshotFolder(n));
            File.WriteAllBytes(Path.Combine(files.SnapshotFolder(n), "auto-0001.snap"), new byte[] { 1 });
        }
        files.Delete(1);
        Assert.False(Directory.Exists(files.SnapshotFolder(1)));
        Assert.True(File.Exists(Path.Combine(files.SnapshotFolder(2), "auto-0001.snap")));
        files.Delete(1);   // nothing there any more: no error
    }

    /// <summary>A new game over a used slot must not die back into the old game: its saves go, its slot file is replaced.</summary>
    [Fact]
    public void Deleting_only_the_snapshots_keeps_the_slot_file()
    {
        using var dir = new TempDir();
        var files = new SaveSlotFiles(dir.Path, DataEdition.AnniversaryEdition, _ => { });
        files.Write(Played(3));
        Directory.CreateDirectory(files.SnapshotFolder(3));
        File.WriteAllBytes(Path.Combine(files.SnapshotFolder(3), "level-01.snap"), new byte[] { 1 });
        files.DeleteSnapshots(3);
        Assert.False(Directory.Exists(files.SnapshotFolder(3)));
        Assert.True(File.Exists(files.PathOf(3)));
        files.DeleteSnapshots(3);   // nothing there any more: no error
    }
}
