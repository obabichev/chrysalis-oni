using System.Runtime.CompilerServices;
using OniNextgen.Game.Localization;
using OniNextgen.Game.Menus;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Menus;

/// <summary>The Challenges list and the results' wording (challenge spec §4).</summary>
public class ChallengeCatalogTests
{
    [Fact]
    public void The_list_is_the_arena_then_the_range_and_each_has_its_level_file()
    {
        Assert.Equal(new[] { "arena", "range" }, ChallengeCatalog.All.Select(e => e.Id));
        foreach (var e in ChallengeCatalog.All) Assert.True(File.Exists(RepoPath("game", "challenges", e.Id + ".level")), e.Id);
    }

    [Fact]
    public void Every_key_has_english_and_russian_words()
    {
        var table = StringTable.Parse(File.ReadAllText(RepoPath("game", "text", "strings.tsv")));
        var keys = ChallengeCatalog.All.SelectMany(e => new[] { e.TitleKey, e.DetailKey })
            .Concat(Enum.GetValues<ChallengeEnd>().Where(e => e != ChallengeEnd.Playing).Select(ChallengeCatalog.ResultKey));
        foreach (string key in keys)
        {
            Assert.True(table.Has(key), key);
            Assert.False(string.IsNullOrWhiteSpace(table.Get(key, Language.Ru)), key);
        }
        Assert.Equal("Испытания", table.Get("menu.main.challenges", Language.Ru));
        Assert.Equal("Арена", table.Get("challenge.arena", Language.Ru));
        Assert.Equal("Тир", table.Get("challenge.range", Language.Ru));
        Assert.Equal("Shooting Range", table.Get("challenge.range", Language.En));
    }

    [Theory]
    [InlineData(0, "0:00")]
    [InlineData(59, "0:00")]
    [InlineData(60 * 67, "1:07")]
    [InlineData(60 * 3600, "60:00")]
    [InlineData(-5, "0:00")]
    public void Time_is_minutes_and_seconds_of_ticks(int ticks, string expected) => Assert.Equal(expected, ChallengeCatalog.Time(ticks));

    private static string RepoPath(params string[] parts) =>
        Path.GetFullPath(Path.Combine(new[] { Here(), "..", "..", ".." }.Concat(parts).ToArray()));

    private static string Here([CallerFilePath] string file = "") => Path.GetDirectoryName(file)!;
}
