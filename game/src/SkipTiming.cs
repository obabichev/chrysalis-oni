using System;
using System.Globalization;

namespace OniNextgen.Game;

/// <summary>
/// Where a skip's wall time went while its ticks ran unseen (R-SKIP-BUDGET): per rendered frame, the milliseconds in the
/// ticks and right after them (the views and the sound player catching up), and the gaps between frames (the rest of
/// Godot's frame: drawing the black, the physics server's step, a wait for the display). <see cref="Line"/> is the skip
/// log line's tail, so a windowed run says where its time went. Pure C# so the tests pin it; <c>PlayMode</c> feeds it.
/// </summary>
public sealed class SkipTiming
{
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
