using OniNextgen.Game.Menus;

namespace OniNextgen.Formats.Tests.Menus;

/// <summary>The Video tab's choices (the ruling "Video"): window sizes that fit the screen, frame-rate limits, the field of view.</summary>
public class VideoOptionsTests
{
    [Fact]
    public void Resolutions_fit_the_screen_and_include_native()
    {
        var sizes = VideoOptions.Resolutions(1920, 1080);
        Assert.All(sizes, s => Assert.True(s.Width <= 1920 && s.Height <= 1080, $"{s.Width}×{s.Height}"));
        Assert.Contains((1920, 1080), sizes);
        Assert.Contains((1280, 720), sizes);
        Assert.DoesNotContain((2560, 1440), sizes);
        // A screen size no list has (a MacBook's 1728 × 1117) is offered as it is.
        Assert.Contains((1728, 1117), VideoOptions.Resolutions(1728, 1117));
        Assert.DoesNotContain((1920, 1080), VideoOptions.Resolutions(1728, 1117));
    }

    [Fact]
    public void Resolutions_include_4_3_and_ultrawide_when_they_fit()
    {
        var wide = VideoOptions.Resolutions(3440, 1440);
        Assert.Contains((1024, 768), wide);
        Assert.Contains((1600, 1200), VideoOptions.Resolutions(2560, 1600));
        Assert.Contains((2560, 1080), wide);
        Assert.Contains((3440, 1440), wide);
        Assert.DoesNotContain((2560, 1080), VideoOptions.Resolutions(1920, 1200));
    }

    [Fact]
    public void Resolutions_are_sorted_without_duplicates()
    {
        foreach (var (w, h) in new[] { (1920, 1080), (2560, 1440), (1280, 720), (0, 0) })
        {
            var sizes = VideoOptions.Resolutions(w, h);
            Assert.Equal(sizes.Distinct().Count(), sizes.Count);
            Assert.Equal(sizes.OrderBy(s => s.Width).ThenBy(s => s.Height), sizes);
        }
        Assert.Single(VideoOptions.Resolutions(1280, 720), s => s == (1280, 720));   // native and listed: once
    }

    [Fact]
    public void Unknown_screen_size_offers_the_whole_list()
    {
        // Headless runs and a display server that reports nothing: no filter, no native entry.
        var sizes = VideoOptions.Resolutions(0, 0);
        Assert.Contains((3840, 2160), sizes);
        Assert.Contains((1024, 768), sizes);
        Assert.Contains((VideoOptions.DefaultWidth, VideoOptions.DefaultHeight), sizes);
    }

    [Fact]
    public void Fov_is_clamped_to_its_range()
    {
        Assert.Equal(VideoOptions.MinFov, VideoOptions.ClampFov(10));
        Assert.Equal(VideoOptions.MaxFov, VideoOptions.ClampFov(170));
        Assert.Equal(85, VideoOptions.ClampFov(85));
        Assert.Equal(VideoOptions.DefaultFov, VideoOptions.ClampFov(float.NaN));
        Assert.Equal(70, VideoOptions.DefaultFov);   // today's PlayCamera.GameplayFieldOfView
    }

    [Fact]
    public void Frame_rate_limits_start_with_unlimited()
    {
        Assert.Equal(new[] { 0, 60, 120, 144, 240 }, VideoOptions.FrameRateLimits);
        Assert.Equal(0, VideoOptions.FrameRateIndex(0));
        Assert.Equal(0, VideoOptions.FrameRateIndex(-5));
        Assert.Equal(2, VideoOptions.FrameRateIndex(120));
        Assert.Equal(1, VideoOptions.FrameRateIndex(75));    // a hand-edited value shows as the nearest limit
        Assert.Equal(4, VideoOptions.FrameRateIndex(1000));
    }

    [Fact]
    public void Window_mode_names_round_trip_and_unknown_is_windowed()
    {
        foreach (var mode in Enum.GetValues<WindowModeSetting>())
            Assert.Equal(mode, VideoOptions.ParseMode(VideoOptions.ModeName(mode)));
        Assert.Equal("borderless", VideoOptions.ModeName(WindowModeSetting.Borderless));
        Assert.Equal(WindowModeSetting.Fullscreen, VideoOptions.ParseMode(" Fullscreen "));
        Assert.Equal(WindowModeSetting.Windowed, VideoOptions.ParseMode("exclusive"));
        Assert.Equal(WindowModeSetting.Windowed, VideoOptions.ParseMode(""));
    }

    [Fact]
    public void Subtitle_size_is_clamped_to_its_range()
    {
        Assert.Equal(VideoOptions.MinSubtitleSize, VideoOptions.ClampSubtitleSize(0.2f));
        Assert.Equal(VideoOptions.MaxSubtitleSize, VideoOptions.ClampSubtitleSize(3));
        Assert.Equal(1.25f, VideoOptions.ClampSubtitleSize(1.25f));
        Assert.Equal(1, VideoOptions.ClampSubtitleSize(float.NaN));
    }

    [Theory]
    [InlineData(true, false, false, false, WindowModeSetting.Borderless)]   // a player of the exported build
    [InlineData(false, false, false, false, WindowModeSetting.Windowed)]    // the editor, godot-mono --path game
    [InlineData(true, true, false, false, WindowModeSetting.Windowed)]      // --batch
    [InlineData(true, false, true, false, WindowModeSetting.Windowed)]      // --settings=FILE (every check)
    [InlineData(true, false, false, true, WindowModeSetting.Windowed)]      // --headless
    [InlineData(false, true, true, true, WindowModeSetting.Windowed)]
    public void Default_mode_is_full_screen_only_for_a_player_of_an_exported_build(bool exported, bool batch, bool settingsFile, bool headless,
        WindowModeSetting expected) =>
        Assert.Equal(expected, VideoOptions.DefaultMode(exported, batch, settingsFile, headless));

    [Fact]
    public void Alt_enter_switches_a_window_to_borderless_and_any_full_screen_back()
    {
        Assert.Equal(WindowModeSetting.Borderless, VideoOptions.Toggled(WindowModeSetting.Windowed));
        Assert.Equal(WindowModeSetting.Windowed, VideoOptions.Toggled(WindowModeSetting.Borderless));
        Assert.Equal(WindowModeSetting.Windowed, VideoOptions.Toggled(WindowModeSetting.Fullscreen));
    }

    [Fact]
    public void Only_alt_enter_is_the_full_screen_key_and_only_its_press_switches()
    {
        Assert.True(VideoOptions.IsFullScreenKey(enter: true, alt: true, ctrl: false, meta: false));
        Assert.False(VideoOptions.IsFullScreenKey(enter: true, alt: false, ctrl: false, meta: false));   // Enter alone: menu accept, skip
        Assert.False(VideoOptions.IsFullScreenKey(enter: false, alt: true, ctrl: false, meta: false));   // Alt alone: walk
        Assert.False(VideoOptions.IsFullScreenKey(enter: true, alt: true, ctrl: true, meta: false));
        Assert.False(VideoOptions.IsFullScreenKey(enter: true, alt: true, ctrl: false, meta: true));
        Assert.True(VideoOptions.TogglesFullScreen(true, true, false, false, pressed: true, echo: false));
        Assert.False(VideoOptions.TogglesFullScreen(true, true, false, false, pressed: true, echo: true));
        Assert.False(VideoOptions.TogglesFullScreen(true, true, false, false, pressed: false, echo: false));
        Assert.False(VideoOptions.TogglesFullScreen(true, false, false, false, pressed: true, echo: false));
    }
}
