using System.Numerics;
using OniNextgen.Simulation.Presentation;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>The dial geometry, the objective marker and the enemy bars against docs/formats/hud.md §6.</summary>
public class HudPresentationTests
{
    [Fact]
    public void The_magazine_arc_fills_clockwise_from_fifteen_degrees()
    {
        Assert.Equal(new ArcSpan(15, 246), HudDial.Rounds(7, 10));
        Assert.Equal(new ArcSpan(15, 345), HudDial.Rounds(12, 10));
        Assert.True(HudDial.Rounds(0, 10).Empty);
        Assert.True(HudDial.Rounds(3, 0).Empty);
    }

    [Fact]
    public void The_health_arcs_run_counter_clockwise()
    {
        Assert.Equal(new ArcSpan(180, 18), HudDial.Health(0.6f));
        Assert.Equal(new ArcSpan(180, -90), HudDial.Health(1.4f));
        Assert.Equal(new ArcSpan(-90, -130), HudDial.Overhealth(1.5f));
        Assert.True(HudDial.Overhealth(0.9f).Empty);
        Assert.Equal(new ArcSpan(-90, -170), HudDial.Overhealth(3f));

        // A shadow from 0.5 to 1.25: the main arc from 0.5 to the end, the over arc's first quarter.
        var (main, over) = HudDial.Between(1.25f, 0.5f);
        Assert.Equal(new ArcSpan(45, -90), main);
        Assert.Equal(new ArcSpan(-90, -110), over);
    }

    [Fact]
    public void Spare_marks_go_up_for_clips_and_down_for_cells()
    {
        Assert.Equal(new ArcSpan(180, 195), HudDial.Spare(0, cells: false));
        Assert.Equal(new ArcSpan(255, 270), HudDial.Spare(5, cells: false));
        Assert.Equal(new ArcSpan(180, 165), HudDial.Spare(0, cells: true));
        Assert.Equal(new ArcSpan(105, 90), HudDial.Spare(5, cells: true));
        Assert.Equal(6, HudDial.HypoSegments.Count);
    }

    [Fact]
    public void The_compass_widens_as_she_nears()
    {
        Assert.Equal(67.5f, HudDial.CompassHalfWidth(50, 100, 30), 3);
        Assert.Equal(20, HudDial.CompassHalfWidth(150, 100, 30));
        Assert.Equal(180, HudDial.CompassHalfWidth(29, 100, 30));
        Assert.Equal(20, HudDial.CompassHalfWidth(95, 100, 30));   // never narrower than far away
    }

    [Fact]
    public void Flash_and_hit_fades_follow_the_original_timing()
    {
        Assert.Equal(104, (int)MathF.Round(255 * HudDial.FlashAlpha(30)));
        Assert.Equal(1, HudDial.FlashAlpha(60));
        Assert.Equal(255, HudDial.HitAlpha(0));
        Assert.Equal(0, HudDial.HitAlpha(85));
        Assert.Equal(3, HudDial.HitAlpha(84));
    }

    [Fact]
    public void Hit_quadrants_put_an_attacker_ahead_at_the_top()
    {
        Assert.Equal(3, HudDial.HitQuadrant(0));      // ahead: up
        Assert.Equal(0, HudDial.HitQuadrant(90));     // right
        Assert.Equal(1, HudDial.HitQuadrant(180));    // behind: down
        Assert.Equal(2, HudDial.HitQuadrant(-90));    // left
    }

    [Fact]
    public void Low_health_pulses_only_below_thirty_percent()
    {
        Assert.Equal(1, HudDial.LowHealthAlpha(0.5f, 20));
        Assert.Equal(0.5f, HudDial.LowHealthAlpha(0.0001f, 20), 2);   // the middle of the 40-tick dip at full depth
        Assert.Equal(1, HudDial.LowHealthAlpha(0.0001f, 0));
    }

    [Fact]
    public void The_timer_shows_tenths_under_ten_seconds_and_blinks()
    {
        Assert.Equal("1:05", HudDial.Timer(65 * 60));
        Assert.Equal("0:09.5", HudDial.Timer(570));
        Assert.Equal("0:00.0", HudDial.Timer(0));
        Assert.True(HudDial.TimerShown(1300, 7));
        Assert.False(HudDial.TimerShown(1100, 15));
        Assert.False(HudDial.TimerShown(0, 4));
    }

    [Fact]
    public void Health_meter_shadows_drain_and_foreshadow_the_hypo()
    {
        var meter = new HealthMeter();
        meter.Update(0, 100, 100, 0);
        meter.Update(0, 40, 100, 0);
        Assert.Equal((0.4f, 1f), (meter.Value, meter.Shadow));
        meter.Update(90, 40, 100, 0);
        Assert.Equal(0.5f, meter.Shadow, 3);
        meter.Update(400, 40, 100, 25);
        Assert.Equal((0.4f, 0.65f), (meter.Shadow, meter.Fore));
    }

    [Fact]
    public void The_marker_shows_metres_and_fades_near_the_target()
    {
        Assert.Equal("12 m", MarkerModel.Metres(120));
        Assert.Equal(1, MarkerModel.Alpha(60, 30));
        Assert.Equal(0.5f, MarkerModel.Alpha(45, 30));
        Assert.Equal(0, MarkerModel.Alpha(30, 30));
        Assert.Equal(0, MarkerModel.Alpha(10, 30));
        Assert.Equal(0.5f, MarkerModel.Alpha(45, 0));   // no distance given: 30
        Assert.Equal(1.3f, MarkerModel.PulseAt(0.25f), 3);
        Assert.Equal(1, MarkerModel.PulseAt(1.6f));
    }

    [Fact]
    public void The_marker_sits_on_the_target_or_on_the_inset_ellipse()
    {
        var screen = new Vector2(1000, 500);
        var on = MarkerModel.Place(screen, new Vector2(600, 200), behind: false, 100, 30);
        Assert.True(on.OnScreen);
        Assert.Equal(new Vector2(600, 200), on.Position);

        // Far to the right: clamped to the ellipse's right end (half width 500 − 80), the arrow pointing right.
        var right = MarkerModel.Place(screen, new Vector2(5000, 250), behind: false, 100, 30);
        Assert.False(right.OnScreen);
        Assert.Equal(920, right.Position.X, 2);
        Assert.Equal(250, right.Position.Y, 2);
        Assert.Equal(0, right.ArrowAngle, 3);

        // Behind and projected to the upper left: mirrored to the lower right.
        var behind = MarkerModel.Place(screen, new Vector2(400, 150), behind: true, 100, 30);
        Assert.False(behind.OnScreen);
        Assert.True(behind.Position.X > 500 && behind.Position.Y > 250);
    }
}
