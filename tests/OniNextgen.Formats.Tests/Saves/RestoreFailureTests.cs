using System.Numerics;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Game.Saves;
using OniNextgen.Scripting;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Saves;

/// <summary>
/// Final review I1: a game's restore that throws anything, not only a snapshot error, must pass its file over (the next file, then the
/// level's start). Sent to the main menu instead, the file stayed first in line and every death and Continue failed: the slot was locked.
/// </summary>
public class RestoreFailureTests
{
    [Fact]
    public void A_game_restore_that_throws_something_else_passes_its_file_over()
    {
        // A real refusal of another kind: the world the file is restored into throws InvalidOperationException, as a VisitState's
        // IndexOutOfRange or a relink's NullReference would.
        var (world, _, _) = AiFights.Brawler(AiFights.Brawl, new Vector3(0, 0, 20));
        for (int i = 0; i < 60; i++) world.Step();
        var snapshot = Snapshot.Parse(world.Capture("test").ToBytes());
        var error = Record.Exception(() => world.Restore(snapshot));
        Assert.NotNull(error);
        Assert.IsNotType<SnapshotException>(error);
        Assert.Equal(StartFailure.PassOver, RestoreChoice.OnFailure(error, restoring: true, inPlace: false));
        foreach (var other in new Exception[] { new IndexOutOfRangeException(), new InvalidCastException(), new NullReferenceException() })
            Assert.Equal(StartFailure.PassOver, RestoreChoice.OnFailure(other, restoring: true, inPlace: false));
    }

    [Fact]
    public void A_damaged_file_still_passes_over_and_the_rest_is_as_before()
    {
        Assert.Equal(StartFailure.PassOver, RestoreChoice.OnFailure(new SnapshotException("bytes left"), restoring: true, inPlace: false));
        Assert.Equal(StartFailure.CheckFailed, RestoreChoice.OnFailure(new SnapshotException("bytes left"), restoring: true, inPlace: true));
        Assert.Equal(StartFailure.LevelFailed, RestoreChoice.OnFailure(new InvalidOperationException(), restoring: true, inPlace: true));
        Assert.Equal(StartFailure.LevelFailed, RestoreChoice.OnFailure(new InvalidOperationException("no player spawned"), restoring: false, inPlace: false));
    }

    [Fact]
    public void A_levels_first_autosave_of_another_version_is_replaced_but_a_damaged_one_never()
    {
        // Final review minor 1: Chapter Select's level-LL file of an older format asked about another version every time; the next first
        // autosave of that level now replaces it. A damaged one is still never written over silently; a good one stays.
        var entries = new[] { new SnapshotEntry(SnapshotKind.LevelStart, "/s/level-03.snap", null, 3, 0), new SnapshotEntry(SnapshotKind.Rolling, "/s/auto-0001.snap", null, 4, 1) };
        Assert.True(RestoreChoice.NeedsLevelStart(entries, 4, _ => SnapshotCondition.Good));   // none of level 4's yet
        Assert.True(RestoreChoice.NeedsLevelStart(entries, 3, _ => SnapshotCondition.OlderVersion));
        Assert.False(RestoreChoice.NeedsLevelStart(entries, 3, _ => SnapshotCondition.Good));
        Assert.False(RestoreChoice.NeedsLevelStart(entries, 3, _ => SnapshotCondition.Damaged));
    }

    [Fact]
    public void A_real_older_version_file_on_disk_is_replaced_by_the_next_first_autosave()
    {
        using var dir = new TempDir();
        var files = new SnapshotFiles(dir.Path, _ => { });
        var (world, _, _) = AiFights.Brawler(AiFights.Brawl, new Vector3(0, 0, 20));
        var bytes = world.Capture("test").ToBytes();
        var older = (byte[])bytes.Clone();
        BitConverter.TryWriteBytes(older.AsSpan(8), Snapshot.OldestReadable - 1);   // another format version, still a sound container
        var carry = new CarryRecord(world.Data.Number, 100, 200, 0, 0, 0, 0, 0, false, null, 0, "normal", 0, "old", Snapshot.OldestReadable - 1, 0, DateTimeOffset.UnixEpoch);
        files.Write(SnapshotKind.LevelStart, world.Data.Number, older, carry, 3);
        files.Flush();
        Assert.Equal(SnapshotCondition.OlderVersion, SnapshotFiles.Examine(files.List()[0].Path));
        Assert.True(RestoreChoice.NeedsLevelStart(files.List(), world.Data.Number, SnapshotFiles.Examine));
        files.Write(SnapshotKind.LevelStart, world.Data.Number, bytes, carry with { FormatVersion = Snapshot.FormatVersion }, 3);
        files.Flush();
        Assert.Equal(SnapshotCondition.Good, SnapshotFiles.Examine(Assert.Single(files.List()).Path));
        Assert.False(RestoreChoice.NeedsLevelStart(files.List(), world.Data.Number, SnapshotFiles.Examine));
    }
}
