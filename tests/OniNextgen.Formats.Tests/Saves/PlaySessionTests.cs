using OniNextgen.Formats.Templates;
using OniNextgen.Game.Saves;

namespace OniNextgen.Formats.Tests.Saves;

/// <summary>What a Play session writes and how it counts play time (the ruling "Slot updates beyond save points"; milestone 6 Task 6).</summary>
public class PlaySessionTests
{
    [Fact]
    public void Only_story_sessions_with_a_slot_write()
    {
        Assert.True(new PlaySession(PlayModeKind.Story, 2, Difficulty.Hard).WritesSlot);
        Assert.False(new PlaySession(PlayModeKind.Story, null, Difficulty.Normal).WritesSlot);
        Assert.False(new PlaySession(PlayModeKind.Training, 1, Difficulty.Normal).WritesSlot);
        Assert.False(new PlaySession(PlayModeKind.Movie, 1, Difficulty.Normal).WritesSlot);
        Assert.False(new PlaySession(PlayModeKind.Challenge, 1, Difficulty.Hard).WritesSlot);   // even handed a slot number, a challenge writes none
        var developer = PlaySession.Developer(Difficulty.Easy);
        Assert.Equal((PlayModeKind.Developer, (int?)null, Difficulty.Easy), (developer.Kind, developer.SlotNumber, developer.Difficulty));
        Assert.False(developer.WritesSlot);
    }

    [Fact]
    public void Play_time_counts_only_while_counting()
    {
        var session = new PlaySession(PlayModeKind.Story, 1, Difficulty.Normal);
        session.Tick(1 / 60.0, counting: true);
        session.Tick(5, counting: false);   // paused, a menu, loading
        session.Tick(2.5, counting: true);
        session.Tick(-1, counting: true);
        session.Tick(double.NaN, counting: true);
        Assert.Equal(2.5 + 1 / 60.0, session.TakePlaySeconds(), 9);
        var training = new PlaySession(PlayModeKind.Training, null, Difficulty.Normal);
        training.Tick(10, counting: true);
        Assert.Equal(0, training.TakePlaySeconds());   // nothing to write it into
    }

    [Fact]
    public void Taking_play_time_resets_it()
    {
        var session = new PlaySession(PlayModeKind.Story, 3, Difficulty.Easy);
        session.Tick(30, counting: true);
        Assert.Equal(30, session.TakePlaySeconds());
        Assert.Equal(0, session.TakePlaySeconds());
        session.Tick(4, counting: true);
        Assert.Equal(4, session.TakePlaySeconds());
    }

    [Fact]
    public void Quitting_to_the_menu_writes_nothing()
    {
        // Review Focus 3: a quit (from the pause menu, the death screen, during a cutscene) drops the time since the
        // last write and the session asks for no write any more: the slot keeps the game up to its last save point.
        var session = new PlaySession(PlayModeKind.Story, 1, Difficulty.Normal);
        session.Tick(42, counting: true);
        session.Abandon();
        Assert.True(session.Ended);
        Assert.False(session.WritesSlot);
        Assert.Equal(0, session.TakePlaySeconds());
        session.Tick(10, counting: true);
        Assert.Equal(0, session.TakePlaySeconds());
    }
}
