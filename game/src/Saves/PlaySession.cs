using OniNextgen.Formats.Templates;

namespace OniNextgen.Game.Saves;

/// <summary>
/// What a level is played for: the story (with a save slot), the Training Room, a movie (a level's opening), a developer
/// run (<c>--level</c>, <c>--dev</c>), or a challenge (no slot, nothing written: challenge spec §4).
/// </summary>
public enum PlayModeKind { Story, Training, Movie, Developer, Challenge }

/// <summary>
/// One stretch of Play (milestone 6, the ruling "Slot updates beyond save points"): its kind, its save slot and its
/// difficulty (the slot's, fixed for it). Only a story session with a slot writes, and it counts the play time (real
/// seconds while Play runs, not paused) until the next write takes it (<see cref="TakePlaySeconds"/>). Quitting to the
/// menu abandons it: the time since the last write is dropped and nothing is written. Pure C# (no Godot types).
/// </summary>
public sealed class PlaySession(PlayModeKind kind, int? slotNumber, Difficulty difficulty)
{
    private double _pending;

    public PlayModeKind Kind { get; } = kind;

    public int? SlotNumber { get; } = slotNumber;

    public Difficulty Difficulty { get; } = difficulty;

    /// <summary>The session was abandoned (<see cref="Abandon"/>).</summary>
    public bool Ended { get; private set; }

    /// <summary>A story session with a slot that has not ended: its autosaves, story flags and won levels write the slot.</summary>
    public bool WritesSlot => Kind == PlayModeKind.Story && SlotNumber is not null && !Ended;

    /// <summary>A developer run (<c>--level</c>, <c>--dev</c>): no slot, nothing written.</summary>
    public static PlaySession Developer(Difficulty difficulty) => new(PlayModeKind.Developer, null, difficulty);

    /// <summary><paramref name="seconds"/> of real time passed; they count when <paramref name="counting"/> (Play runs, not paused) and the session writes.</summary>
    public void Tick(double seconds, bool counting)
    {
        if (counting && WritesSlot && seconds > 0 && double.IsFinite(seconds)) _pending += seconds;
    }

    /// <summary>The play time counted since the last write, not taken yet (the slot's play time now is its own plus this).</summary>
    public double PendingSeconds => _pending;

    /// <summary>The play time counted since the last call (added to the slot with each write).</summary>
    public double TakePlaySeconds()
    {
        double seconds = _pending;
        _pending = 0;
        return seconds;
    }

    /// <summary>Quit to the main menu: the pending play time is dropped and the session writes nothing any more.</summary>
    public void Abandon()
    {
        _pending = 0;
        Ended = true;
    }
}
