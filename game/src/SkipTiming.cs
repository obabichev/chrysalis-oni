using System;
using System.Globalization;

namespace OniNextgen.Game;

/// <summary>
/// R-SKIP-BUDGET: how much wall time each rendered frame of a skip spends on unseen ticks, and where a skip's wall time went.
/// The budget is at least <see cref="MinBudgetMs"/>, and grows with the time the rest of the frame took (Godot drawing the
/// black, the physics server's step, a wait for the display) so that the ticks keep about <see cref="TickShare"/> of the
/// wall time, up to <see cref="MaxBudgetMs"/> (the window still reads its events and turns the note 10 times a second).
/// Per frame it is fed the milliseconds in the ticks and right after them (the views and the sound player catching up);
/// <see cref="Line"/> is the skip log line's tail, so a windowed run says where its time went. Pure C# so the tests pin it;
/// <c>PlayMode</c> feeds it.
/// </summary>
public sealed class SkipTiming
{
    /// <summary>The least wall time a frame spends on ticks (milliseconds; the note turns about 30 times a second).</summary>
    public const double MinBudgetMs = 30;

    /// <summary>The most (milliseconds): the window reads its events at least 10 times a second.</summary>
    public const double MaxBudgetMs = 100;

    /// <summary>The share of the wall time the ticks are given when the rest of the frame is slow.</summary>
    public const double TickShare = 0.9;

    private double _firstStartMs, _lastEndMs;

    /// <summary>Frames that ran ticks.</summary>
    public int Frames { get; private set; }

    /// <summary>Milliseconds inside the world's ticks.</summary>
    public double TickMs { get; private set; }

    /// <summary>Milliseconds right after them in the same frame.</summary>
    public double AfterMs { get; private set; }

    /// <summary>Milliseconds from the first frame's ticks to the end of the last frame's.</summary>
    public double WallMs { get; private set; }

    /// <summary>Milliseconds between frames (the rest of Godot's frames).</summary>
    public double OutsideMs => Math.Max(0, WallMs - TickMs - AfterMs);

    /// <summary>The last and the longest gap between one frame's ticks and the next's (milliseconds; 0 before the second frame).</summary>
    public double LastGapMs { get; private set; }

    public double LongestGapMs { get; private set; }

    /// <summary>
    /// The next frame's budget (milliseconds): <see cref="MinBudgetMs"/>, or enough that the ticks fill <see cref="TickShare"/>
    /// of a frame whose rest takes as long as the last gap and the last frame's after-time, at most <see cref="MaxBudgetMs"/>.
    /// </summary>
    public double BudgetMs { get; private set; } = MinBudgetMs;

    /// <summary>
    /// One frame's ticks: <paramref name="tickMs"/> in them, <paramref name="afterMs"/> right after them, ending
    /// <paramref name="endMs"/> on a clock that runs through the skip.
    /// </summary>
    public void Frame(double tickMs, double afterMs, double endMs)
    {
        double startMs = endMs - tickMs - afterMs;
        if (Frames == 0) _firstStartMs = startMs;
        else
        {
            LastGapMs = Math.Max(0, startMs - _lastEndMs);
            LongestGapMs = Math.Max(LongestGapMs, LastGapMs);
        }
        Frames++;
        TickMs += tickMs;
        AfterMs += afterMs;
        WallMs = endMs - _firstStartMs;
        _lastEndMs = endMs;
        double rest = LastGapMs + afterMs;
        BudgetMs = Math.Clamp(rest * TickShare / (1 - TickShare), MinBudgetMs, MaxBudgetMs);
    }

    /// <summary>The log line's tail: frames, ticks a frame, where the milliseconds went, the ticks a second while running.</summary>
    public string Line(int ticks)
    {
        double perFrame = Frames == 0 ? 0 : (double)ticks / Frames;
        double perTick = ticks == 0 ? 0 : TickMs / ticks;
        double rate = WallMs <= 0 ? 0 : ticks / (WallMs / 1000);
        return string.Create(CultureInfo.InvariantCulture,
            $"{Frames} frames, {perFrame:0.0} ticks a frame, {TickMs:0} ms in ticks ({perTick:0.000} ms a tick), {AfterMs:0} ms after them, " +
            $"{OutsideMs:0} ms between frames (longest gap {LongestGapMs:0.0} ms), {rate:0} ticks/s");
    }
}
