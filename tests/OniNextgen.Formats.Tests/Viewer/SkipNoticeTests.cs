using OniNextgen.Game;
using OniNextgen.Game.Localization;

namespace OniNextgen.Formats.Tests.Viewer;

/// <summary>The note on the skip's black: hidden for a short skip, then fading in with a turning arc; worded in both languages.</summary>
public class SkipNoticeTests
{
    [Fact]
    public void The_note_shows_only_once_the_unseen_ticks_have_run_a_while()
    {
        Assert.Equal(0f, SkipNotice.Alpha(0));
        Assert.Equal(0f, SkipNotice.Alpha(SkipNotice.AfterSeconds));
        Assert.Equal(0.5f, SkipNotice.Alpha(SkipNotice.AfterSeconds + SkipNotice.InSeconds / 2), 3);
        Assert.Equal(1f, SkipNotice.Alpha(SkipNotice.AfterSeconds + SkipNotice.InSeconds));
        Assert.Equal(1f, SkipNotice.Alpha(30));
        Assert.Equal(0f, SkipNotice.Spin(0));
        Assert.Equal(0.6f, SkipNotice.Spin(SkipNotice.AfterSeconds + 0.5), 3);
        Assert.InRange(SkipNotice.Spin(100), 0f, 1f);
    }

    [Fact]
    public void The_note_has_words_in_both_languages()
    {
        var table = StringTable.Parse(File.ReadAllText(RepoPath("game", "text", "strings.tsv")));
        Assert.Equal("Skipping…", table.Get(SkipNotice.MessageKey, Language.En));
        Assert.Equal("Пропуск…", table.Get(SkipNotice.MessageKey, Language.Ru));
    }

    private static string RepoPath(params string[] parts)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "OniNextgen.sln"))) dir = dir.Parent;
        return Path.Combine(new[] { dir!.FullName }.Concat(parts).ToArray());
    }
}
