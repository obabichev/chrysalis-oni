using System.Numerics;
using OniNextgen.Simulation.Presentation;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>Review round 1: the marker's degenerate projections and the timer's last-second rounding.</summary>
public class HudEdgeCaseTests
{
    [Fact]
    public void A_non_finite_projection_puts_the_marker_at_the_bottom_with_an_arrow_down()
    {
        var screen = new Vector2(1000, 500);
        foreach (var bad in new[] { new Vector2(float.NaN, 3), new Vector2(float.PositiveInfinity, float.NegativeInfinity) })
        {
            var place = MarkerModel.Place(screen, bad, behind: false, 100, 30);
            Assert.False(place.OnScreen);
            Assert.True(float.IsFinite(place.Position.X) && float.IsFinite(place.Position.Y));
            Assert.Equal(new Vector2(500, 450), place.Position);
            Assert.Equal(MathF.PI / 2, place.ArrowAngle, 3);
        }
    }

    [Fact]
    public void A_target_straight_behind_the_centre_goes_to_the_bottom()
    {
        var place = MarkerModel.Place(new Vector2(1000, 500), new Vector2(500, 250), behind: true, 100, 30);
        Assert.Equal(new Vector2(500, 450), place.Position);
    }

    [Fact]
    public void The_last_tenth_above_ten_seconds_reads_as_minutes()
    {
        Assert.Equal("0:10", HudDial.Timer(599));
        Assert.Equal("0:10", HudDial.Timer(595));
        Assert.Equal("0:09.9", HudDial.Timer(594));
        Assert.Equal("12 m", MarkerModel.Metres(120));
        Assert.Same(MarkerModel.Metres(120), MarkerModel.Metres(121));   // cached
    }
}
