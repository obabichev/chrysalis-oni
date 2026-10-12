using System.Numerics;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Simulation;

public class InputScriptTests
{
    [Fact]
    public void Steps_last_their_duration_and_combine_actions()
    {
        var script = InputScript.Parse("wait:1s, forward:0.5s,forward+jump:3t,jump,right+sprint:250ms");
        Assert.Equal(5, script.StepCount);
        Assert.Equal(60 + 30 + 3 + 1 + 15, script.TotalTicks);
        Assert.Equal(MovementIntent.None, script.At(59, 0));
        Assert.Equal(new MovementIntent(new Vector2(0, -1)), script.At(60, 0));
        Assert.Equal(new MovementIntent(new Vector2(0, -1), Jump: true), script.At(90, 0));
        Assert.Equal(new MovementIntent(Vector2.Zero, Jump: true), script.At(93, 0));
        var dash = script.At(94, 0);
        Assert.Equal(new Vector2(1, 0), dash.Direction);
        Assert.True(dash.Sprint);
        Assert.Equal(MovementIntent.None, script.At(109, 0));
    }

    [Fact]
    public void Directions_follow_the_camera_yaw()
    {
        var script = InputScript.Parse("forward:1t,back+left:1t");
        ControllerCoreTests.AssertClose(new Vector2(-1, 0), script.At(0, MathF.PI / 2).Direction);
        ControllerCoreTests.AssertClose(Vector2.Normalize(new Vector2(-1, 1)), script.At(1, 0).Direction);
    }

    [Fact]
    public void Opposite_directions_cancel_and_diagonals_are_not_faster()
    {
        var script = InputScript.Parse("forward+back:1t,left+right:1t,forward+right:1t");
        Assert.False(script.At(0, 0).Moving);
        Assert.False(script.At(1, 0).Moving);
        Assert.Equal(1, script.At(2, 0.7f).Direction.Length(), 4);
    }

    [Theory]
    [InlineData("fly:1s", "unknown action 'fly' in step 'fly:1s' (known: wait, forward, back, left, right, walk, sprint, jump, crouch)")]
    [InlineData("forward:3", "duration '3' in step 'forward:3' needs a unit: s, ms or t")]
    [InlineData("forward:xs", "bad duration 'xs' in step 'forward:xs'")]
    [InlineData("forward:1ms", "duration '1ms' in step 'forward:1ms' is shorter than one tick")]
    [InlineData("forward,,jump", "empty step in input script 'forward,,jump'")]
    public void Bad_scripts_name_the_step(string text, string message)
    {
        var ex = Assert.Throws<FormatException>(() => InputScript.Parse(text));
        Assert.Equal(message, ex.Message);
    }
}
