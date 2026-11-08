using System.Runtime.CompilerServices;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Game.Localization;
using OniNextgen.Game.Saves;

namespace OniNextgen.Formats.Tests.Saves;

/// <summary>The checkpoint message and the autosaves' ages (the user's request of 2026-11-07: knowing the game was saved, and where a death goes back to).</summary>
public class SaveNoticeTests
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 7, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Only_a_retry_point_shows_the_message_never_the_suspend_save()
    {
        Assert.True(CheckpointNotice.ShowsFor(SnapshotKind.Rolling));
        Assert.False(CheckpointNotice.ShowsFor(SnapshotKind.Suspend));   // the quit's save: Continue spends it, a death never goes back to it
        Assert.False(CheckpointNotice.ShowsFor(SnapshotKind.LevelStart));   // written beside a rolling one: one message per autosave
        Assert.Equal(new[] { SnapshotKind.Rolling }, Enum.GetValues<SnapshotKind>().Where(CheckpointNotice.ShowsFor));
    }

    [Fact]
    public void The_message_fades_in_holds_about_3_seconds_and_fades_out()
    {
        Assert.False(CheckpointNotice.Shown(-0.01));
        Assert.Equal(0f, CheckpointNotice.Alpha(0));
        Assert.Equal(0.5f, CheckpointNotice.Alpha(CheckpointNotice.InSeconds / 2), 3);
        Assert.Equal(1f, CheckpointNotice.Alpha(1.0));
        Assert.Equal(1f, CheckpointNotice.Alpha(CheckpointNotice.HoldSeconds - CheckpointNotice.FadeSeconds));
        Assert.Equal(0.5f, CheckpointNotice.Alpha(CheckpointNotice.HoldSeconds - CheckpointNotice.FadeSeconds / 2), 3);
        Assert.True(CheckpointNotice.Shown(2.99));
        Assert.False(CheckpointNotice.Shown(3.0));
        Assert.Equal(0f, CheckpointNotice.Alpha(3.0));
        Assert.Equal(3.0, CheckpointNotice.HoldSeconds);
    }

    [Fact]
    public void The_ring_sweeps_round_spinning_then_holds_a_tick_after_one_pulse()
    {
        Assert.Equal(0f, CheckpointNotice.Sweep(0));
        Assert.Equal(0.5f, CheckpointNotice.Sweep(CheckpointNotice.SweepSeconds / 2), 3);
        Assert.Equal(1f, CheckpointNotice.Sweep(2));
        Assert.True(CheckpointNotice.Spin(0.3) > CheckpointNotice.Spin(0.1));   // it turns while it sweeps…
        Assert.Equal(CheckpointNotice.Spin(1.0), CheckpointNotice.Spin(2.0));   // …and stands still after
        Assert.False(CheckpointNotice.Ticked(CheckpointNotice.SweepSeconds - 0.01));
        Assert.True(CheckpointNotice.Ticked(CheckpointNotice.SweepSeconds));
        Assert.Equal(1f, CheckpointNotice.Pulse(0.2));
        Assert.Equal(1.25f, CheckpointNotice.Pulse(CheckpointNotice.SweepSeconds + CheckpointNotice.PulseSeconds / 2), 3);
        Assert.Equal(1f, CheckpointNotice.Pulse(2.0));
    }

    [Theory]
    [InlineData(0, "save.age_now", 0)]
    [InlineData(59.9, "save.age_now", 0)]
    [InlineData(-30, "save.age_now", 0)]       // a clock set back
    [InlineData(60, "save.age_minutes", 1)]
    [InlineData(150, "save.age_minutes", 2)]
    [InlineData(3599, "save.age_minutes", 59)]
    [InlineData(3600, "save.age_hours", 1)]
    [InlineData(86399, "save.age_hours", 23)]
    [InlineData(86400 * 3 + 5, "save.age_days", 3)]
    public void An_age_is_just_now_then_whole_minutes_hours_and_days(double seconds, string key, int count) =>
        Assert.Equal((key, count), SaveAge.Of(seconds));

    [Fact]
    public void An_age_is_counted_in_play_time_from_the_carry_record()
    {
        // Another level's save at 600 s of play, 754 s of play now: 2 minutes, whatever the wall clock says (a pause, a night away).
        var carry = Carry(playSeconds: 600, written: T0.AddDays(-2), level: 1, tick: 600);
        var entry = new SnapshotEntry(SnapshotKind.Rolling, "/nowhere/auto-0001.snap", carry, 1, 1);
        Assert.Equal(154, SaveAge.SecondsOf(entry, level: 2, tick: 0, 754, T0), 6);
        Assert.Equal((SaveAge.Minutes, 2), SaveAge.Of(SaveAge.SecondsOf(entry, level: 2, tick: 0, 754, T0)));
        // A carry record ahead of the slot's play time (time a quit dropped) falls back to its real age.
        Assert.Equal(2 * 86400, SaveAge.SecondsOf(entry, level: 2, tick: 0, 500, T0), 6);
    }

    [Fact]
    public void A_restored_autosave_is_just_now_however_long_she_played_before_dying()
    {
        // Fix round 1: saved at tick 18000 (10 min of play), she plays 5 more minutes, dies and is brought back to it. The slot's
        // play time never goes back, but the world's tick does: the save she stands on is "just now", and 2 minutes on it is 2 min.
        var carry = Carry(playSeconds: 600, written: T0.AddMinutes(-5), level: 1, tick: 18000);
        var entry = new SnapshotEntry(SnapshotKind.Rolling, "/nowhere/auto-0001.snap", carry, 1, 1);
        Assert.Equal(0, SaveAge.SecondsOf(entry, level: 1, tick: 18000, playSecondsNow: 900, T0));
        Assert.Equal((SaveAge.Now, 0), SaveAge.Of(SaveAge.SecondsOf(entry, 1, 18000, 900, T0)));
        Assert.Equal(120, SaveAge.SecondsOf(entry, level: 1, tick: 18000 + 120 * 60, playSecondsNow: 1020, T0), 6);
        // A world behind the save (the level started again from its start) is not on its timeline: play time, as for other levels.
        Assert.Equal(300, SaveAge.SecondsOf(entry, level: 1, tick: 600, playSecondsNow: 900, T0), 6);
    }

    [Fact]
    public void Without_a_carry_record_the_age_is_the_files_real_age()
    {
        using var dir = new TempDir();
        string path = dir.Write("auto-0001.snap", new byte[] { 1 });
        File.SetLastWriteTimeUtc(path, T0.AddMinutes(-5).UtcDateTime);
        var entry = new SnapshotEntry(SnapshotKind.Rolling, path, null, 0, 1);
        Assert.Equal(300, SaveAge.SecondsOf(entry, 1, 5000, 1000, T0), 0);
        Assert.Equal(0, SaveAge.SecondsOf(entry with { Path = Path.Combine(dir.Path, "gone.snap") }, 1, 5000, 1000, T0));
    }

    [Fact]
    public void The_message_and_the_ages_have_words_in_both_languages()
    {
        var table = StringTable.Parse(File.ReadAllText(RepoPath("game", "text", "strings.tsv")));
        foreach (string key in new[] { CheckpointNotice.MessageKey, SaveAge.Now, SaveAge.Minutes, SaveAge.Hours, SaveAge.Days })
        {
            Assert.True(table.Has(key), key);
            Assert.False(string.IsNullOrWhiteSpace(table.Get(key, Language.En)), key);
            Assert.False(string.IsNullOrWhiteSpace(table.Get(key, Language.Ru)), key);
            Assert.NotEqual(table.Get(key, Language.En), table.Get(key, Language.Ru));
        }
        Assert.Equal("Checkpoint saved", table.Get(CheckpointNotice.MessageKey, Language.En));
        Assert.Equal("2 min ago", table.Format(SaveAge.Minutes, Language.En, 2));
        Assert.Equal("2 мин назад", table.Format(SaveAge.Minutes, Language.Ru, 2));
        Assert.Equal("только что", table.Get(SaveAge.Now, Language.Ru));
        Assert.False(table.Has("hud.saving"));   // the old word went with the old mark
    }

    private static CarryRecord Carry(double playSeconds, DateTimeOffset written, int level = 1, int tick = 600) =>
        new(level, 100, 200, 0, 0, 0, 0, 0, false, null, 0, "normal", playSeconds, "v-test", OniNextgen.Simulation.Snapshot.FormatVersion, tick, written);

    private static string RepoPath(params string[] parts) =>
        Path.GetFullPath(Path.Combine(new[] { Here(), "..", "..", ".." }.Concat(parts).ToArray()));

    private static string Here([CallerFilePath] string file = "") => Path.GetDirectoryName(file)!;
}
