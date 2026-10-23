using System.Numerics;
using OniNextgen.Formats.Tests.Support;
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
    public void Controls_give_the_axes_and_buttons_of_each_step_for_the_player_brain()
    {
        var script = InputScript.Parse("wait:2t,forward+punch:1t,back+left+kick:1t,crouch+jump+sprint+walk:1t,fire+fire2+reload+swap+drop:1t");
        Assert.Equal(new PlayerInput(0, 0, 0.5f), script.Controls(1, 0.5f));
        Assert.Equal(new PlayerInput(1, 0, 0.5f, Punch: true), script.Controls(2, 0.5f));
        Assert.Equal(new PlayerInput(-1, -1, 0.5f, Kick: true), script.Controls(3, 0.5f));
        Assert.Equal(new PlayerInput(0, 0, 0.5f, Walk: true, Sprint: true, Jump: true, Crouch: true), script.Controls(4, 0.5f));
        Assert.Equal(new PlayerInput(0, 0, 0.5f, Fire: true, AltFire: true, Reload: true, Swap: true, DropWeapon: true),
            script.Controls(5, 0.5f));
        Assert.Equal(new PlayerInput(0, 0, 0.5f), script.Controls(6, 0.5f));
    }

    [Fact]
    public void Use_and_hypo_are_buttons_the_player_brain_passes_on()
    {
        var script = InputScript.Parse("use:2t,hypo+use:1t");
        Assert.Equal(new PlayerInput(0, 0, 0, Use: true), script.Controls(1, 0));
        Assert.Equal(new PlayerInput(0, 0, 0, Use: true, Hypo: true), script.Controls(2, 0));
        var brain = new PlayerBrain { Input = script.Controls(2, 0) };
        var d = new CombatDriver();
        var intent = brain.Think(d.World, d.Add(Vector3.Zero, 0));
        Assert.Equal((true, true), (intent.Use, intent.Hypo));
    }

    [Fact]
    public void Skip_asks_the_host_for_a_cutscene_skip_and_presses_no_button()
    {
        var script = InputScript.Parse("wait:2t,skip,forward+skip:2t");
        Assert.Equal((false, false, true, true, true, false), (script.Skips(0), script.Skips(1), script.Skips(2), script.Skips(3),
            script.Skips(4), script.Skips(5)));
        Assert.Equal(new PlayerInput(0, 0, 0), script.Controls(2, 0));
        Assert.Equal(new PlayerInput(1, 0, 0), script.Controls(3, 0));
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
    [InlineData("fly:1s", "unknown action 'fly' in step 'fly:1s' (known: wait, forward, back, left, right, walk, sprint, jump, crouch, punch, kick, fire, fire2, reload, swap, drop, use, hypo, skip, objective)")]
    [InlineData("forward:3", "duration '3' in step 'forward:3' needs a unit: s, ms or t")]
    [InlineData("forward:xs", "bad duration 'xs' in step 'forward:xs'")]
    [InlineData("forward:1ms", "duration '1ms' in step 'forward:1ms' is shorter than one tick")]
    [InlineData("forward,,jump", "empty step in input script 'forward,,jump'")]
    public void Bad_scripts_name_the_step(string text, string message)
    {
        var ex = Assert.Throws<FormatException>(() => InputScript.Parse(text));
        Assert.Equal(message, ex.Message);
    }

    [Fact]
    public void A_walk_check_passes_on_open_ground_and_counts_overlaps_and_endings()
    {
        var d = new ControllerDriver(MoveAnimations.Konoko());
        var check = new WalkCheck();
        var script = InputScript.Parse("wait:1s,forward:3s,forward+jump:20t,forward:40t,wait:3s");
        for (int t = 0; t < script.TotalTicks; t++)
        {
            d.Run(script.At(t, MathF.PI), 1);   // camera yaw π looks along +Z, her facing
            check.Record(d.Controller, d.World);
        }
        Assert.Empty(check.Failures(d.Controller.OnFloor, 120));
        Assert.Equal(script.TotalTicks, check.Ticks);
        Assert.True(check.AirTicks > 40);
        Assert.True(check.Travel > 150);
        Assert.Equal(0f, check.Climb);
        Assert.StartsWith("ok · ", check.Summary(true, null));
        Assert.Contains("fps n/a", check.Summary(true, null));

        Assert.Equal(new[] { "did not end on a floor", "59 FPS" }, check.Failures(false, 59));

        var kerb = new ControllerDriver(MoveAnimations.Konoko(), BoxCollisionWorld.Flat().Add(new Vector3(-50, 0, 20), new Vector3(50, 3.5f, 500)));
        var up = new WalkCheck();
        for (int t = 0; t < 120; t++)
        {
            kerb.Run(new MovementIntent(new Vector2(0, 1)), 1);
            up.Record(kerb.Controller, kerb.World);
        }
        Assert.Equal(3.5f, up.Climb);
        Assert.Contains("climbed 3.5", up.Summary(true, null));

        var inside = new WalkCheck();
        var wall = BoxCollisionWorld.Flat().Add(new Vector3(-2, 0, -2), new Vector3(2, 30, 2));   // a pillar right where she stands
        inside.Record(d.Controller, wall);
        var c = new CharacterController(MoveAnimations.Konoko(), Vector3.Zero, 0);
        inside.Record(c, wall);
        Assert.Equal(1, inside.InsideTicks);
    }

    [Fact]
    public void A_walk_check_fails_a_run_that_never_moves_or_never_jumps()
    {
        var still = new ControllerDriver(MoveAnimations.Konoko());
        var check = new WalkCheck();
        for (int t = 0; t < 300; t++)
        {
            still.Idle(1);
            check.Record(still.Controller, still.World);
        }
        var failures = check.Failures(true, null);
        Assert.Contains("did not move: travelled 0.0 units, needs 30", failures);
        Assert.Contains("did not jump: 0 ticks in the air, needs 20", failures);

        var run = new ControllerDriver(MoveAnimations.Konoko());
        var noJump = new WalkCheck();
        for (int t = 0; t < 240; t++)
        {
            run.Run(new MovementIntent(new Vector2(0, 1)), 1);
            noJump.Record(run.Controller, run.World);
        }
        Assert.Equal(new[] { "did not jump: 0 ticks in the air, needs 20" }, noJump.Failures(true, null));
        Assert.DoesNotContain(new WalkCheck(expectJump: false).Failures(true, null), f => f.StartsWith("did not jump"));
    }
}
