using System.Numerics;
using OniNextgen.Game.Controls;

namespace OniNextgen.Formats.Tests.Controls;

/// <summary>The right stick turning the camera (the ruling "Mouse and pad look"): a radial dead zone, then radians per second at full deflection.</summary>
public class PadLookMathTests
{
    private const float Speed = 2.5f, Frame = 1 / 60f;

    [Fact]
    public void Dead_zone_ignores_small_deflection()
    {
        Assert.Equal(0.15f, PadLookMath.DeadZone);
        Assert.Equal(Vector2.Zero, PadLookMath.Turn(Vector2.Zero, Speed, invertY: false, Frame));
        Assert.Equal(Vector2.Zero, PadLookMath.Turn(new Vector2(0.1f, 0.1f), Speed, invertY: false, Frame));   // length 0.141: inside
        Assert.Equal(Vector2.Zero, PadLookMath.Turn(new Vector2(0, -0.15f), Speed, invertY: true, Frame));
        Assert.Equal(Vector2.Zero, PadLookMath.Turn(new Vector2(1, 0), Speed, invertY: false, 0));             // no time, no turn
        Assert.NotEqual(Vector2.Zero, PadLookMath.Turn(new Vector2(0.12f, 0.12f), Speed, invertY: false, Frame));   // length 0.170: outside
    }

    [Fact]
    public void Full_deflection_turns_the_sensitivity_per_second()
    {
        var right = PadLookMath.Turn(new Vector2(1, 0), Speed, invertY: false, 1);
        Assert.Equal(2.5f, right.X, 5);
        Assert.Equal(0, right.Y, 5);
        var down = PadLookMath.Turn(new Vector2(0, 1), 4, invertY: false, 0.5f);
        Assert.Equal(0, down.X, 5);
        Assert.Equal(2, down.Y, 5);
        // A diagonal at full travel turns at the same speed along its direction (radial, not per axis).
        var diagonal = PadLookMath.Turn(Vector2.Normalize(new Vector2(1, -1)), Speed, invertY: false, 1);
        Assert.Equal(2.5f, diagonal.Length(), 4);
        // A stick reporting more than full travel (a corner of a square gate) is not faster.
        Assert.Equal(2.5f, PadLookMath.Turn(new Vector2(1, 1), Speed, invertY: false, 1).Length(), 4);
        // One frame at 60 Hz: a 60th of it.
        Assert.Equal(2.5f / 60, PadLookMath.Turn(new Vector2(-1, 0), Speed, invertY: false, Frame).Length(), 5);
    }

    [Fact]
    public void Deflection_is_rescaled_past_the_dead_zone()
    {
        // Half way between the dead zone's edge and full travel: half the speed, so the turn starts from zero.
        float half = PadLookMath.DeadZone + (1 - PadLookMath.DeadZone) / 2;
        Assert.Equal(1.25f, PadLookMath.Turn(new Vector2(half, 0), Speed, invertY: false, 1).X, 4);
        float justOut = PadLookMath.DeadZone + 0.0085f;
        Assert.Equal(0.025f, PadLookMath.Turn(new Vector2(0, justOut), Speed, invertY: false, 1).Y, 3);
        // Linear past the dead zone: 0.15 + 0.85 × k gives k of the speed.
        Assert.Equal(0.25f * Speed, PadLookMath.Turn(new Vector2(-(0.15f + 0.85f * 0.25f), 0), Speed, invertY: false, 1).Length(), 4);
    }

    [Fact]
    public void Invert_y_flips_pitch_only()
    {
        var stick = new Vector2(0.6f, -0.7f);
        var normal = PadLookMath.Turn(stick, Speed, invertY: false, Frame);
        var inverted = PadLookMath.Turn(stick, Speed, invertY: true, Frame);
        Assert.Equal(normal.X, inverted.X);
        Assert.Equal(-normal.Y, inverted.Y);
        Assert.True(normal.Y < 0);   // the stick pushed up turns up, like the mouse moved up
    }
}
