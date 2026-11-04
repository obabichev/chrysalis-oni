using OniNextgen.Game;

namespace OniNextgen.Formats.Tests.Viewer;

public class FrameStatsTests
{
    private static FrameSample Frame(double ms, int particles = 0) => new(ms, 1, 2, particles, 10);

    [Fact]
    public void The_settle_frames_are_not_measured_and_the_span_ends_on_real_time()
    {
        var stats = new FrameStats(3, 1);
        for (int i = 0; i < 3; i++) Assert.False(stats.Frame(Frame(5000)));   // long loading frames never count
        for (int i = 0; i < 99; i++) Assert.False(stats.Frame(Frame(10)));
        Assert.True(stats.Frame(Frame(10)));
        Assert.StartsWith("frame-stats seconds=1.0 frames=100 fps=100.0 ", stats.Summary());
    }

    [Fact]
    public void A_single_long_frame_shows_as_the_worst_though_the_average_hides_it()
    {
        var stats = new FrameStats(0, 2);
        for (int i = 0; i < 150; i++) stats.Frame(Frame(10, i));
        stats.Frame(Frame(100));
        for (int i = 0; i < 100; i++) stats.Frame(Frame(10));
        string summary = stats.Summary();
        Assert.Contains("med=10.0", summary);
        Assert.Contains("worst=100.0 over16.7=1 ", summary);
        Assert.Contains("particles=149", summary);
        Assert.Contains("worstsecond=91@", summary);
    }

    [Fact]
    public void A_window_line_comes_every_five_seconds_once()
    {
        var stats = new FrameStats(0, 60);
        for (int i = 0; i < 499; i++) stats.Frame(Frame(10));
        Assert.Null(stats.TakeWindowLine());
        stats.Frame(Frame(10));
        Assert.Contains(" t=5", stats.TakeWindowLine());
        Assert.Null(stats.TakeWindowLine());
    }

    [Fact]
    public void The_flag_is_parsed_and_makes_the_run_unattended()
    {
        var args = ViewerArgs.Parse(new[] { "--level=1", "--frame-stats=12.5" });
        Assert.Equal(12.5, args.FrameStats);
        Assert.True(args.Batch);
        Assert.Null(ViewerArgs.Parse(new[] { "--level=1" }).FrameStats);
    }
}
