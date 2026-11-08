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
    public void Written_is_told_only_once_the_files_are_on_disk()
    {
        // The checkpoint message waits for this (fix round 1): a save that is only queued is no retry point yet.
        using var dir = new TempDir();
        var files = new SnapshotFiles(dir.Path, _ => { });
        int written = 0;
        files.Write(SnapshotKind.Rolling, 1, new byte[] { 1 }, Carry(), 3, () => written++);
        files.Flush();
        Assert.Equal(1, written);
        Assert.Single(files.Rolling());
    }

    [Fact]
    public void A_failed_write_never_tells_written()
    {
        // A full disk or an unwritable folder: no "Checkpoint saved" for a save that does not exist.
        using var dir = new TempDir();
        var warnings = new List<string>();
        var files = new SnapshotFiles(dir.Path, warnings.Add);
        files.Write(SnapshotKind.Rolling, 1, new byte[] { 1 }, Carry(), 3);
        files.Flush();
        Directory.CreateDirectory(Path.Combine(dir.Path, "auto-0002.snap"));   // the next save's name is taken by something it cannot replace
        int written = 0;
        files.Write(SnapshotKind.Rolling, 1, new byte[] { 2 }, Carry(), 3, () => written++);
        files.Flush();
        Assert.NotEmpty(warnings);
        Assert.Equal(0, written);
        // A folder that cannot be made at all: the same.
        string blocked = dir.Write("blocked", new byte[] { 0 });
        var nowhere = new SnapshotFiles(Path.Combine(blocked, "slot-1"), warnings.Add);
        nowhere.Write(SnapshotKind.Rolling, 1, new byte[] { 3 }, Carry(), 3, () => written++);
        nowhere.Flush();
        Assert.Equal(0, written);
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

    /// <summary>A corrupt carry file must cost the row its details, not the list: the snapshot may still load.</summary>
    [Theory]
    [InlineData("{ not json")]
    [InlineData("[1]")]
    [InlineData("{\"level\":8}")]
    public void A_corrupt_carry_record_lists_without_one_and_warns(string text)
    {
        using var dir = new TempDir();
        File.WriteAllBytes(Path.Combine(dir.Path, "auto-0004.snap"), new byte[] { 1 });
        string carry = Path.Combine(dir.Path, "auto-0004.carry.json");
        File.WriteAllText(carry, text);
        var warnings = new List<string>();
        var entry = Assert.Single(new SnapshotFiles(dir.Path, warnings.Add).List());
        Assert.Null(entry.Carry);
        Assert.Equal(4, entry.Sequence);
        Assert.Contains(warnings, w => w.Contains(carry));
        Assert.True(File.Exists(carry));   // kept for the player to report
    }

    /// <summary>Pruning the rolling saves must not touch a level's kept save or the suspend save: they sort after the rolling ones in <c>List</c>.</summary>
    [Fact]
    public void Pruning_rolling_saves_leaves_level_starts_and_the_suspend_save()
    {
        using var dir = new TempDir();
        var files = new SnapshotFiles(dir.Path, _ => { });
        files.Write(SnapshotKind.LevelStart, 8, new byte[] { 1 }, Carry(8), 3);
        files.Write(SnapshotKind.LevelStart, 9, new byte[] { 2 }, Carry(9), 3);
        files.Write(SnapshotKind.Suspend, 8, new byte[] { 3 }, Carry(8), 3);
        for (int i = 0; i < 5; i++) files.Write(SnapshotKind.Rolling, 8, new byte[] { 4 }, Carry(8), 3);
        files.Flush();
        Assert.Equal(new[] { 5, 4, 3 }, files.Rolling().Select(e => e.Sequence));   // the prune did run
        foreach (string name in new[] { "level-08", "level-09", "suspend", "auto-0005", "auto-0004", "auto-0003" })
        {
            Assert.True(File.Exists(Path.Combine(dir.Path, name + ".snap")), name);
            Assert.True(File.Exists(Path.Combine(dir.Path, name + ".carry.json")), name);
        }
        foreach (string name in new[] { "auto-0002", "auto-0001" })
        {
            Assert.False(File.Exists(Path.Combine(dir.Path, name + ".snap")), name);
            Assert.False(File.Exists(Path.Combine(dir.Path, name + ".carry.json")), name);
        }
    }

    [Fact]
    public void Cleaning_up_removes_only_temporaries()
    {
        using var dir = new TempDir();
        var files = new SnapshotFiles(dir.Path, _ => { });
        files.Write(SnapshotKind.Rolling, 1, new byte[] { 1 }, Carry(), 3);
        files.Flush();
        string temp = Path.Combine(dir.Path, "auto-0002.snap.abc.tmp");
        File.WriteAllBytes(temp, new byte[] { 1 });
        files.CleanUp();
        Assert.False(File.Exists(temp));
        Assert.True(File.Exists(Path.Combine(dir.Path, "auto-0001.snap")));
        Assert.True(File.Exists(Path.Combine(dir.Path, "auto-0001.carry.json")));
    }

    [Fact]
    public void Deleting_a_save_takes_its_carry_record_and_nothing_else()
    {
        using var dir = new TempDir();
        var files = new SnapshotFiles(dir.Path, _ => { });
        files.Write(SnapshotKind.Suspend, 8, new byte[] { 1 }, Carry(8), 3);
        files.Write(SnapshotKind.LevelStart, 8, new byte[] { 2 }, Carry(8), 3);
        files.Flush();
        files.Delete(files.List().Single(e => e.Kind == SnapshotKind.Suspend));
        Assert.False(File.Exists(Path.Combine(dir.Path, "suspend.snap")));
        Assert.False(File.Exists(Path.Combine(dir.Path, "suspend.carry.json")));
        Assert.True(File.Exists(Path.Combine(dir.Path, "level-08.snap")));
        Assert.True(File.Exists(Path.Combine(dir.Path, "level-08.carry.json")));
    }

    /// <summary>Only our three names are saves: a file that looks like one is left out of the list, so it is never tried or pruned.</summary>
    [Theory]
    [InlineData("levelx08")]
    [InlineData("level-")]
    [InlineData("level-08x")]
    [InlineData("level--8")]
    [InlineData("autox0003")]
    [InlineData("auto-")]
    [InlineData("auto-abc")]
    [InlineData("auto-+1")]
    [InlineData("autosave")]
    [InlineData("suspended")]
    [InlineData("other")]
    public void A_file_with_another_name_is_no_save(string name)
    {
        using var dir = new TempDir();
        File.WriteAllBytes(Path.Combine(dir.Path, name + ".snap"), new byte[] { 1 });
        Assert.Empty(new SnapshotFiles(dir.Path, _ => { }).List());
    }

    /// <summary>The menu runs' <c>damage</c> (Task 12): each way a file goes bad reads as the game must see it.</summary>
    [Fact]
    public void Each_damage_reads_as_it_should()
    {
        using var dir = new TempDir();
        var good = new OniNextgen.Simulation.Snapshot
        {
            GameVersion = "test", Level = 1, Edition = OniNextgen.Formats.Container.DataEdition.AnniversaryEdition, Tick = 5,
            Sections = new[] { ("ROWS", new byte[] { 1, 2 }), ("SCRP", new byte[] { 3, 4, 5 }) },
        }.ToBytes();
        string Fresh(string name)
        {
            string path = Path.Combine(dir.Path, name + ".snap");
            File.WriteAllBytes(path, good);
            File.WriteAllText(SnapshotDamages.CarryPath(path), Carry().ToJson());
            return path;
        }
        var garbage = Fresh("auto-0001");
        SnapshotDamages.Apply(garbage, SnapshotDamage.Garbage);
        Assert.Equal(SnapshotCondition.Damaged, SnapshotFiles.Examine(garbage));
        var section = Fresh("auto-0002");
        SnapshotDamages.Apply(section, SnapshotDamage.Section);
        Assert.Equal(SnapshotCondition.Good, SnapshotFiles.Examine(section));   // the container is good: the world refuses it
        Assert.Equal(new byte[] { 3, 4 }, OniNextgen.Simulation.Snapshot.Parse(File.ReadAllBytes(section)).Section("SCRP"));
        var older = Fresh("auto-0003");
        SnapshotDamages.Apply(older, SnapshotDamage.Older);
        Assert.Equal(SnapshotCondition.OlderVersion, SnapshotFiles.Examine(older));
        var other = Fresh("auto-0004");
        SnapshotDamages.Apply(other, SnapshotDamage.OtherLevel);
        Assert.Equal(2, OniNextgen.Simulation.Snapshot.Parse(File.ReadAllBytes(other)).Level);
        Assert.False(File.Exists(SnapshotDamages.CarryPath(other)));
        var carry = Fresh("auto-0005");
        SnapshotDamages.Apply(carry, SnapshotDamage.Carry);
        Assert.Equal(SnapshotCondition.Good, SnapshotFiles.Examine(carry));
        var listed = new SnapshotFiles(dir.Path, _ => { }).List();
        Assert.Null(listed.Single(e => e.Path == carry).Carry);
        Assert.Equal(0, listed.Single(e => e.Path == other).Level);   // a lost carry record lists as level 0
    }
}
