using OniNextgen.Formats.Tests.Support;
using OniNextgen.Game.Saves;

namespace OniNextgen.Formats.Tests.Saves;

/// <summary>Spec §4.4 and Review Focus 2 and 3: atomic, rolling, and a bad disk costs nothing but a warning.</summary>
public class SnapshotFilesTests
{
    private static CarryRecord Carry(int level = 1) => new(level, 100, 200, 0, 0, 0, 0, 0, false, null, 0, "normal", 0, "test", 1, 10, DateTimeOffset.UnixEpoch);

    [Fact]
    public void Rolling_autosaves_keep_the_last_three()
    {
        using var dir = new TempDir();
        var files = new SnapshotFiles(dir.Path, _ => { });
        for (int i = 1; i <= 5; i++) files.Write(SnapshotKind.Rolling, 1, new[] { (byte)i }, Carry(), keepRolling: 3);
        files.Flush();
        var rolling = files.Rolling();
        Assert.Equal(new[] { 5, 4, 3 }, rolling.Select(e => e.Sequence));
        Assert.Equal(new byte[] { 5 }, File.ReadAllBytes(rolling[0].Path));
    }

    [Fact]
    public void A_level_start_save_and_a_suspend_save_do_not_count_as_rolling()
    {
        using var dir = new TempDir();
        var files = new SnapshotFiles(dir.Path, _ => { });
        files.Write(SnapshotKind.LevelStart, 8, new byte[] { 1 }, Carry(8), 3);
        files.Write(SnapshotKind.Suspend, 8, new byte[] { 2 }, Carry(8), 3);
        files.Flush();
        Assert.Empty(files.Rolling());
        Assert.Contains(files.List(), e => e is { Kind: SnapshotKind.LevelStart, Level: 8 });
        Assert.Contains(files.List(), e => e is { Kind: SnapshotKind.Suspend });
    }

    [Fact]
    public void A_failed_write_keeps_the_older_autosaves_and_does_not_throw()
    {
        using var dir = new TempDir();
        var warnings = new List<string>();
        var files = new SnapshotFiles(dir.Path, warnings.Add);
        files.Write(SnapshotKind.Rolling, 1, new byte[] { 1 }, Carry(), 3);
        files.Flush();
        Directory.CreateDirectory(Path.Combine(dir.Path, "auto-0002.snap"));   // the next save's name is taken by something it cannot replace
        files.Write(SnapshotKind.Rolling, 1, new byte[] { 2 }, Carry(), 3);
        files.Flush();
        Assert.NotEmpty(warnings);
        Assert.Equal(new byte[] { 1 }, File.ReadAllBytes(Assert.Single(files.Rolling()).Path));
        Assert.Empty(Directory.GetFiles(dir.Path, "*.tmp"));
    }

    [Fact]
    public void A_missing_folder_is_no_autosaves()
    {
        using var dir = new TempDir();
        Assert.Empty(new SnapshotFiles(Path.Combine(dir.Path, "never"), _ => { }).List());
    }

    [Fact]
    public void Temporaries_of_an_interrupted_write_are_removed()
    {
        using var dir = new TempDir();
        string temp = Path.Combine(dir.Path, "auto-0001.snap.abc.tmp");
        File.WriteAllBytes(temp, new byte[] { 1 });
        new SnapshotFiles(dir.Path, _ => { }).CleanUp();
        Assert.False(File.Exists(temp));
    }

    [Fact]
    public void A_snapshot_without_a_carry_record_still_lists()
    {
        using var dir = new TempDir();
        File.WriteAllBytes(Path.Combine(dir.Path, "auto-0004.snap"), new byte[] { 1 });
        var entry = Assert.Single(new SnapshotFiles(dir.Path, _ => { }).Rolling());
        Assert.Equal(4, entry.Sequence);
        Assert.Null(entry.Carry);
    }

    [Fact]
    public void Quitting_waits_for_a_write_in_progress()
    {
        using var dir = new TempDir();
        var files = new SnapshotFiles(dir.Path, _ => { });
        files.Write(SnapshotKind.Rolling, 1, new byte[1024 * 1024], Carry(), 3);
        files.Flush();
        Assert.Equal(1024 * 1024, new FileInfo(Assert.Single(files.Rolling()).Path).Length);
    }

    /// <summary>Passing it over is <c>RestoreChoice</c>'s, Task 11: <c>A_damaged_autosave_is_passed_over_and_kept_on_disk</c>.</summary>
    [Fact]
    public void A_damaged_autosave_stays_listed_and_on_disk()
    {
        using var dir = new TempDir();
        string path = Path.Combine(dir.Path, "auto-0002.snap");
        File.WriteAllBytes(path, new byte[] { 9, 9, 9 });
        var entry = Assert.Single(new SnapshotFiles(dir.Path, _ => { }).Rolling());
        Assert.Throws<OniNextgen.Scripting.SnapshotException>(() => OniNextgen.Simulation.Snapshot.Parse(File.ReadAllBytes(entry.Path)));
        Assert.True(File.Exists(path));
    }

    /// <summary>The pause menu's "Earlier autosave" (spec §6): the rolling saves but the newest.</summary>
    [Fact]
    public void Earlier_lists_the_other_two_newest_first()
    {
        using var dir = new TempDir();
        var files = new SnapshotFiles(dir.Path, _ => { });
        Assert.Empty(files.Earlier());
        files.Write(SnapshotKind.Rolling, 1, new byte[] { 1 }, Carry(), 3);
        files.Flush();
        Assert.Empty(files.Earlier());   // one save: nothing earlier
        for (int i = 0; i < 3; i++) files.Write(SnapshotKind.Rolling, 1, new byte[] { 1 }, Carry(), 3);
        files.Flush();
        Assert.Equal(new[] { 3, 2 }, files.Earlier().Select(e => e.Sequence));
    }

    /// <summary>"Earlier autosave" greys out a damaged file, but a good file of another format is §6.1's, not damaged.</summary>
    [Fact]
    public void Examine_tells_a_good_file_from_a_damaged_one_and_from_another_version()
    {
        using var dir = new TempDir();
        var world = LevelWorlds.World(LevelWorlds.Data());
        world.Start();
        byte[] good = world.Capture("test").ToBytes();
        string Write(string name, byte[] bytes)
        {
            string path = Path.Combine(dir.Path, name);
            File.WriteAllBytes(path, bytes);
            return path;
        }
        Assert.Equal(SnapshotCondition.Good, SnapshotFiles.Examine(Write("a.snap", good)));
        var flipped = (byte[])good.Clone();
        flipped[good.Length / 2] ^= 1;
        Assert.Equal(SnapshotCondition.Damaged, SnapshotFiles.Examine(Write("b.snap", flipped)));
        var older = (byte[])good.Clone();
        older[8] ^= 0x40;   // the format version, after the 8-byte magic
        Assert.Equal(SnapshotCondition.OlderVersion, SnapshotFiles.Examine(Write("c.snap", older)));
        Assert.Equal(SnapshotCondition.Damaged, SnapshotFiles.Examine(Path.Combine(dir.Path, "gone.snap")));
    }
}
