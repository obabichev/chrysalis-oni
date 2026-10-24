using OniNextgen.Game.Menus;

namespace OniNextgen.Formats.Tests.Menus;

/// <summary>
/// What Movies and the Training Room list (the rulings "Movies" and "Training Room"), and when a level opening shown as
/// a movie is over (<see cref="OpeningWatch"/>).
/// </summary>
public class MovieCatalogTests
{
    private static readonly int[] Ae = { 1, 2, 3, 4, 6, 8, 9, 10, 11, 12, 13, 14, 18, 19 };

    private static Func<string, bool> Videos(params string[] present) => name => present.Contains(name);

    private static OpeningState Playing(int tick, bool input = true, bool cutscene = false, bool letterbox = false, bool follow = true) =>
        new(tick, cutscene, letterbox, input, follow, Playing: true);

    [Fact]
    public void Intro_comes_first_when_the_file_exists()
    {
        var movies = MovieCatalog.Build(new[] { 1 }, Ae, Videos(MovieCatalog.Intro));
        Assert.Equal(new[] { "intro", "level1" }, movies.Select(m => m.Id));
        Assert.Equal(new MovieEntry("intro", MovieKind.Video, null, "intro.bik", "movies.intro"), movies[0]);
        Assert.Equal(new MovieEntry("level1", MovieKind.LevelOpening, 1, null, "movies.opening"), movies[1]);
        // AE has no intro.bik: the list starts with the openings.
        Assert.Equal(new[] { "level1" }, MovieCatalog.Build(new[] { 1 }, Ae, Videos()).Select(m => m.Id));
    }

    [Fact]
    public void Only_reached_levels_present_in_the_data_are_listed_in_level_order()
    {
        // Reached in some slot in any order (and a level the data set lacks, e.g. a copied slot): the game's order, the missing one left out.
        var movies = MovieCatalog.Build(new[] { 8, 1, 3, 2, 3 }, new[] { 1, 2, 8, 9 }, Videos(MovieCatalog.Intro));
        Assert.Equal(new[] { "intro", "level1", "level2", "level8" }, movies.Select(m => m.Id));
        Assert.Equal(new int?[] { null, 1, 2, 8 }, movies.Select(m => m.Level));
        Assert.All(movies.Skip(1), m => Assert.Equal(MovieKind.LevelOpening, m.Kind));
    }

    [Fact]
    public void Outro_needs_the_last_level_of_the_set_reached_and_its_file()
    {
        var all = Ae.Reverse();
        var movies = MovieCatalog.Build(all, Ae, Videos(MovieCatalog.Intro, MovieCatalog.Outro));
        Assert.Equal(16, movies.Count);
        Assert.Equal(new MovieEntry("outro", MovieKind.Video, null, "outro.bik", "movies.outro"), movies[^1]);
        Assert.Equal("level19", movies[^2].Id);
        // Level 18 reached but not 19: no outro yet; 19 reached without the file: none either.
        Assert.DoesNotContain(MovieCatalog.Build(Ae.Where(n => n != 19), Ae, Videos(MovieCatalog.Outro)), m => m.Id == "outro");
        Assert.DoesNotContain(MovieCatalog.Build(Ae, Ae, Videos()), m => m.Id == "outro");
        // A data set whose last level is 14 (a cut-down set): reaching 14 is the end of it.
        Assert.Equal("outro", MovieCatalog.Build(new[] { 1, 14 }, new[] { 1, 2, 14 }, Videos(MovieCatalog.Outro))[^1].Id);
    }

    [Fact]
    public void Nothing_reached_lists_only_the_videos()
    {
        Assert.Equal(new[] { "intro" }, MovieCatalog.Build(Array.Empty<int>(), Ae, Videos(MovieCatalog.Intro, MovieCatalog.Outro)).Select(m => m.Id));
        Assert.Empty(MovieCatalog.Build(Array.Empty<int>(), Ae, Videos()));   // AE without a game: the menu's Movies is disabled
    }

    [Fact]
    public void Training_lists_level_1_even_without_saves()
    {
        Assert.Equal(new[] { 1 }, TrainingRooms.Levels(Array.Empty<int>(), Ae));
        Assert.Equal(new[] { 1 }, TrainingRooms.Levels(new[] { 1 }, Ae));
    }

    [Fact]
    public void Training_lists_reached_levels_in_level_order()
    {
        Assert.Equal(new[] { 1, 2, 4, 19 }, TrainingRooms.Levels(new[] { 19, 4, 2, 4 }, Ae));
        Assert.Equal(new[] { 1, 2 }, TrainingRooms.Levels(new[] { 2, 12 }, new[] { 1, 2, 3 }));   // 12 is not in this data
    }

    [Fact]
    public void Opening_ends_when_her_control_returns_after_having_begun()
    {
        // Level 1 (measured): input off from tick 1, the camera back in follow mode at 1055, input back at 1309.
        var watch = new OpeningWatch();
        Assert.False(watch.Update(Playing(0)));
        Assert.False(watch.Begun);
        Assert.False(watch.Update(Playing(1, input: false, follow: false)));
        Assert.True(watch.Begun);
        Assert.False(watch.Update(Playing(1055, input: false)));
        Assert.True(watch.Update(Playing(1309)));
        Assert.Equal("cutscene", watch.EndedBy);
        Assert.False(watch.Update(Playing(1310)));   // once
        Assert.True(watch.Ended);
    }

    [Fact]
    public void A_cutscene_ends_only_with_its_bars_gone_and_the_camera_following()
    {
        // Level 2: begin_cutscene with the bars at tick 15, end_cutscene at 4667.
        var watch = new OpeningWatch();
        Assert.False(watch.Update(Playing(15, input: false, cutscene: true, letterbox: true)));
        Assert.False(watch.Update(Playing(4376, input: false, cutscene: true, letterbox: true)));   // the camera follows, still in the cutscene
        Assert.False(watch.Update(Playing(4400, input: true, cutscene: true, letterbox: false)));   // input back but end_cutscene not yet
        Assert.False(watch.Update(Playing(4500, input: true, letterbox: true)));                    // the bars still in
        // AE level 14: the cutscene ends at 3074 with the camera still moving; the opening ends when it follows her (3394).
        Assert.False(watch.Update(Playing(4600, follow: false)));
        Assert.True(watch.Update(Playing(4667)));
        Assert.Equal("cutscene", watch.EndedBy);
    }

    [Fact]
    public void Opening_ends_with_the_level_or_after_three_minutes()
    {
        var lost = new OpeningWatch();
        lost.Update(Playing(10, input: false));
        Assert.True(lost.Update(new OpeningState(500, false, false, false, false, Playing: false)));
        Assert.Equal("level", lost.EndedBy);

        var endless = new OpeningWatch();
        endless.Update(Playing(10, input: false, cutscene: true));
        Assert.False(endless.Update(Playing(OpeningWatch.MaxTicks - 1, input: false, cutscene: true)));
        Assert.True(endless.Update(Playing(OpeningWatch.MaxTicks, input: false, cutscene: true)));
        Assert.Equal("time", endless.EndedBy);
        Assert.Equal(3 * 60 * 60, OpeningWatch.MaxTicks);
    }

    [Fact]
    public void A_level_without_an_opening_ends_after_half_a_minute()
    {
        // AE level 12 and vanilla level 14 never take her control at save point 0; AE level 14's opening begins at tick 1091.
        var none = new OpeningWatch();
        Assert.False(none.Update(Playing(OpeningWatch.BeginWithin - 1)));
        Assert.True(none.Update(Playing(OpeningWatch.BeginWithin)));
        Assert.Equal("none", none.EndedBy);
        Assert.False(none.Begun);

        var late = new OpeningWatch();
        Assert.False(late.Update(Playing(1091, input: false, cutscene: true, letterbox: true)));
        Assert.False(late.Update(Playing(OpeningWatch.BeginWithin + 10, input: false, cutscene: true, letterbox: true)));
        Assert.Equal(1800, OpeningWatch.BeginWithin);
    }
}
