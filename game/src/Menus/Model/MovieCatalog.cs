using System;
using System.Collections.Generic;
using System.Linq;
using OniNextgen.Simulation;

namespace OniNextgen.Game.Menus;

/// <summary>What a Movies entry plays: one of the data's videos, or a level's opening on the game engine.</summary>
public enum MovieKind { Video, LevelOpening }

/// <summary>
/// One entry of the Movies list: its item id (<c>intro</c>, <c>outro</c>, <c>level8</c>), what it plays (the video's file
/// name in the data folder, or the level) and the string key of its title (ours: <c>movies.intro</c>, <c>movies.outro</c>,
/// <c>movies.opening</c> with the level's own title of ours).
/// </summary>
public sealed record MovieEntry(string Id, MovieKind Kind, int? Level, string? Video, string TitleKey);

/// <summary>
/// The Movies list (milestone 6, spec Done-when 6; the ruling "Movies"): the intro video when the data has it (vanilla's
/// <c>intro.bik</c>), the opening of every level reached in any slot that the data set has, in the game's order
/// (<see cref="LevelOrder"/>), then the outro video once the data set's last level has been reached and the file exists.
/// Mid-level cutscenes are not listed (they depend on the state the scripts built on the way). Pure C# (no Godot types).
/// </summary>
public static class MovieCatalog
{
    public const string Intro = "intro.bik", Outro = "outro.bik";

    public static IReadOnlyList<MovieEntry> Build(IEnumerable<int> levelsReached, IReadOnlyCollection<int> levelsInData, Func<string, bool> videoExists)
    {
        var reached = levelsReached.ToHashSet();
        var movies = new List<MovieEntry>();
        if (videoExists(Intro)) movies.Add(new MovieEntry("intro", MovieKind.Video, null, Intro, "movies.intro"));
        foreach (int level in LevelOrder.Numbers.Where(n => reached.Contains(n) && levelsInData.Contains(n)))
            movies.Add(new MovieEntry("level" + level, MovieKind.LevelOpening, level, null, "movies.opening"));
        // The end of the game: the last level of the data set (in the game's order) reached.
        if (LevelOrder.Numbers.Where(levelsInData.Contains).Select(n => (int?)n).LastOrDefault() is { } last && reached.Contains(last)
            && videoExists(Outro))
            movies.Add(new MovieEntry("outro", MovieKind.Video, null, Outro, "movies.outro"));
        return movies;
    }
}

/// <summary>
/// The Training Room's levels (the ruling "Training Room"): level 1 always, and every level reached in any slot that the
/// data set has, in the game's order. Pure C# (no Godot types).
/// </summary>
public static class TrainingRooms
{
    public static IReadOnlyList<int> Levels(IEnumerable<int> levelsReached, IReadOnlyCollection<int> levelsInData)
    {
        var reached = levelsReached.ToHashSet();
        reached.Add(LevelOrder.Numbers[0]);
        return LevelOrder.Numbers.Where(n => reached.Contains(n) && levelsInData.Contains(n)).ToList();
    }
}

/// <summary>
/// What a level opening shows after a world tick (<see cref="OpeningWatch"/>): the cutscene state (<c>begin_cutscene</c>
/// … <c>end_cutscene</c>), the letterbox bars told in, the player's input on, the camera following her, the level still
/// being played.
/// </summary>
public readonly record struct OpeningState(int Tick, bool InCutscene, bool Letterbox, bool InputEnabled, bool CameraFollows, bool Playing);

/// <summary>
/// When a level opening played as a movie is over (the ruling "Movies"): the opening begins with the scripts taking her
/// control (input off, a cutscene or the bars; level 1's has no <c>begin_cutscene</c>, only input off and the camera
/// moving) and ends on the first tick after that with her input back, no cutscene, no bars and the camera following her
/// (<c>cutscene</c>); or when the level ends (<c>level</c>), after <see cref="MaxTicks"/> (<c>time</c>), or, when nothing has
/// begun within <see cref="BeginWithin"/> ticks, as a level without an opening (<c>none</c>). Measured at save point 0:
/// level 1 ends at tick 1309, level 2 at 4667 (AE) / 4665 (vanilla), level 13, the longest, at 10117; AE level 12 and
/// vanilla level 14 never take her control (AE level 14 does at tick 1091). Pure C# (no Godot types).
/// </summary>
public sealed class OpeningWatch
{
    /// <summary>Three minutes of game time at 60 ticks a second.</summary>
    public const int MaxTicks = 10800;

    /// <summary>Half a minute: an opening that has not begun by then is none.</summary>
    public const int BeginWithin = 1800;

    /// <summary>The scripts have taken her control since the start.</summary>
    public bool Begun { get; private set; }

    /// <summary>Why the opening is over (<c>cutscene</c>, <c>level</c>, <c>time</c>, <c>none</c>), or null while it runs.</summary>
    public string? EndedBy { get; private set; }

    public bool Ended => EndedBy is not null;

    /// <summary>The state after a tick; true on the one tick the opening ends.</summary>
    public bool Update(OpeningState state)
    {
        if (Ended) return false;
        bool running = state.InCutscene || state.Letterbox || !state.InputEnabled;
        Begun |= running;
        EndedBy = !state.Playing ? "level"
            : Begun && !running && state.CameraFollows ? "cutscene"
            : state.Tick >= MaxTicks ? "time"
            : !Begun && state.Tick >= BeginWithin ? "none"
            : null;
        return Ended;
    }
}
