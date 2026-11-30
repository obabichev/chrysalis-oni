using OniNextgen.Game;

namespace OniNextgen.Formats.Tests.Viewer;

/// <summary>R-SKIP-BUDGET: a skip's frames give the ticks most of the wall time, and its log line says where the time went.</summary>
public class SkipTimingTests
{
    [Fact]
    public void A_fast_frame_keeps_the_least_budget()
    {
        var timing = new SkipTiming();
        Assert.Equal(SkipTiming.MinBudgetMs, timing.BudgetMs);
        timing.Frame(30, 0.5, 30.5);
        timing.Frame(30, 0.5, 63);   // a 2 ms gap
        Assert.Equal(2, timing.LastGapMs, 6);
        Assert.Equal(SkipTiming.MinBudgetMs, timing.BudgetMs);
    }

    [Fact]
    public void A_frame_that_waits_for_the_display_raises_the_budget_so_the_ticks_keep_most_of_the_time()
    {
        var timing = new SkipTiming();
        timing.Frame(30, 0, 30);
        timing.Frame(30, 0, 30 + 6 + 30);   // the window took 6 ms between the two
        Assert.Equal(54, timing.BudgetMs, 6);   // 54 ms of ticks to 6 ms of the rest: 90 %
        timing.Frame(54, 0, 66 + 50 + 54);      // a 50 ms stall
        Assert.Equal(SkipTiming.MaxBudgetMs, timing.BudgetMs);
        timing.Frame(100, 0, 170 + 1 + 100);    // fast again
        Assert.Equal(SkipTiming.MinBudgetMs, timing.BudgetMs);
    }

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
