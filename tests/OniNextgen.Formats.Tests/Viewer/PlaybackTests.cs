using OniNextgen.Game;

namespace OniNextgen.Formats.Tests.Viewer;

public class PlaybackTests
{
    [Fact]
    public void Advancing_one_second_at_normal_speed_moves_60_frames()
    {
        var p = new Playback();
        p.Reset(100);
        p.Advance(1);
        Assert.Equal(60, p.Frame, 6);
        p.Speed = 0.5f;
        p.Advance(1);
        Assert.Equal(90, p.Frame, 6);
    }

    [Fact]
    public void Looping_keeps_counting_and_wraps_the_display_frame()
    {
        var p = new Playback();
        p.Reset(40);
        p.Advance(1);
        Assert.Equal(60, p.Frame, 6);
        Assert.Equal(20, p.DisplayFrame);
        Assert.True(p.Playing);
    }

    [Fact]
    public void Without_looping_playback_stops_on_the_last_frame()
    {
        var p = new Playback { Loop = false };
        p.Reset(40);
        p.Advance(1);
        Assert.Equal(39, p.Frame);
        Assert.False(p.Playing);
    }

    [Fact]
    public void Stepping_pauses_and_moves_whole_frames()
    {
        var p = new Playback();
        p.Reset(10);
        p.Advance(0.05);   // frame 3
        p.Step(1);
        Assert.False(p.Playing);
        Assert.Equal(4, p.Frame);
        p.Reset(10);
        p.Step(-1);
        Assert.Equal(9, p.DisplayFrame);   // looping wraps backwards
        var once = new Playback { Loop = false };
        once.Reset(10);
        once.Step(-1);
        Assert.Equal(0, once.Frame);
    }

    [Fact]
    public void Speed_is_clamped_to_the_spec_range()
    {
        var p = new Playback { Speed = 5 };
        Assert.Equal(Playback.MaxSpeed, p.Speed);
        p.Speed = 0;
        Assert.Equal(Playback.MinSpeed, p.Speed);
    }

    [Fact]
    public void Reset_without_looping_clamps_the_start_frame()
    {
        var p = new Playback { Loop = false };
        p.Reset(10, frame: 25);
        Assert.Equal(9, p.Frame);
    }

    [Fact]
    public void Reset_with_a_frame_starts_there_and_Reset_without_one_keeps_playing()
    {
        var p = new Playback();
        p.Reset(100, frame: 12);
        Assert.Equal(12, p.Frame);
        Assert.True(p.Playing);   // pausing at a requested frame is the caller's decision
    }
}
