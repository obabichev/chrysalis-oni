using OniNextgen.Game;

namespace OniNextgen.Formats.Tests.Viewer;

/// <summary>R-SKIP-BUDGET: a skip's log line says where its wall time went.</summary>
public class SkipTimingTests
{
    [Fact]
    public void The_line_says_where_the_wall_time_went()
    {
        var timing = new SkipTiming();
        timing.Frame(30, 1, 31);
        timing.Frame(30, 1, 31 + 9 + 31);
        Assert.Equal(2, timing.Frames);
        Assert.Equal(71, timing.WallMs, 6);
        Assert.Equal(9, timing.OutsideMs, 6);
        Assert.Equal(9, timing.LongestGapMs, 6);
        Assert.Equal("2 frames, 100.0 ticks a frame, 60 ms in ticks (0.300 ms a tick), 2 ms after them, 9 ms between frames (longest gap 9.0 ms), 2817 ticks/s",
            timing.Line(200));
    }
}
