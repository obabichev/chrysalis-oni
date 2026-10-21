using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>The camera director: modes, busy, the ease curve and the <c>cm_*</c> commands (R-CAM-DIRECTOR, R-CAM-CMDS; cutscenes.md §3, §8).</summary>
public class CameraDirectorTests
{
    /// <summary>A camera spot at <paramref name="at"/> looking along −Z, one frame long.</summary>
    internal static ObjectAnimation Spot(string name, Vector3 at, Quaternion? rotation = null) =>
        new(new ObanRecord(name, ObanFlags.None, Matrix4x4.Identity, Matrix4x4.Identity, 1, 1, 0,
            new[] { new ObanKey(rotation ?? Quaternion.Identity, at, 0) }));

    /// <summary>A camera move of <paramref name="frames"/> frames from (0, 10, 0) along +X one unit per frame, turning a quarter turn about Y.</summary>
    internal static ObjectAnimation Move(string name, int frames) =>
        new(new ObanRecord(name, ObanFlags.None, Matrix4x4.Identity, Matrix4x4.Identity, 1, frames, 0, new[]
        {
            new ObanKey(Quaternion.Identity, new Vector3(0, 10, 0), 0),
            new ObanKey(Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2), new Vector3(frames - 1, 10, 0), frames - 1),
        }));

    private static readonly ObjectAnimation A = Spot("A", new Vector3(0, 20, 0));
    private static readonly ObjectAnimation B = Spot("B", new Vector3(100, 20, 40), Quaternion.CreateFromAxisAngle(Vector3.UnitY, -MathF.PI / 2));

    /// <summary>The player (facing +Z at the origin) and the camera OBANs; <c>main</c> runs <paramref name="main"/>; <c>dprint</c> lines with their tick. Started.</summary>
    private static (LevelWorld World, List<string> Log) World(string main, params ObjectAnimation[] animations)
    {
        var world = LevelWorlds.World(LevelWorlds.Data(new[] { $"func void main(void)\n{{\n{main}\n}}" },
            objects: LevelWorlds.Objects(animations: animations.Length > 0 ? animations : new[] { A, B, Move("M", 20) })));
        var log = new List<string>();
        world.DebugPrinted += line => log.Add($"{line} {world.Tick}");
        world.Start();
        return (world, log);
    }

    private static void Run(LevelWorld world, int ticks)
    {
        for (int i = 0; i < ticks; i++) world.Step();
    }

    private static void Near(Vector3 expected, Vector3 actual, float tolerance = 1e-3f) =>
        Assert.True(Vector3.Distance(expected, actual) < tolerance, $"expected {expected}, got {actual}");

    [Fact]
    public void A_cut_then_a_blocked_move_starts_the_move_next_tick_eases_through_half_and_ends_at_T_plus_n()
    {
        var (world, log) = World("sleep 10\ncm_interpolate A 0\ncm_interpolate_block B 40\ndprint(\"started\")\ncm_wait\ndprint(\"done\")");
        var camera = world.Camera;
        Run(world, 11);   // ticks 0–10: the cut on tick 10
        Assert.Equal(CameraMode.Interpolate, camera.Mode);
        Near(A.Camera(0).Location, camera.Pose.Location);
        Near(A.Camera(0).View, camera.Pose.View);
        Assert.True(camera.CutThisTick);
        Assert.Empty(log);   // the block form waits for A's one-tick blend
        Run(world, 1);   // tick 11: B starts, k = 1
        Assert.Equal(new[] { "started 11" }, log);
        Assert.False(camera.CutThisTick);
        Assert.True(camera.Busy);
        Run(world, 19);   // tick 30: k = 20 = n / 2
        Near(Vector3.Lerp(A.Camera(0).Location, B.Camera(0).Location, 0.5f), camera.Pose.Location);
        Run(world, 19);   // tick 49
        Assert.True(camera.Busy);
        Run(world, 1);   // tick 50 = T + n
        Assert.False(camera.Busy);
        Near(B.Camera(0).Location, camera.Pose.Location);
        Near(B.Camera(0).View, camera.Pose.View);
        Near(Vector3.UnitY, camera.Pose.Up);   // the up vector is rebuilt without roll
        Run(world, 1);
        Assert.Equal(new[] { "started 11", "done 51" }, log);
        Assert.Equal(0, world.Log.Errors);
    }

    [Fact]
    public void The_ease_weight_is_half_sine()
    {
        Assert.Equal(0f, CameraDirector.Ease(0, 40), 5);
        Assert.Equal(0.5f, CameraDirector.Ease(20, 40), 5);
        Assert.Equal(1f, CameraDirector.Ease(40, 40), 5);
        Assert.Equal((MathF.Sin(MathF.PI / 4 - MathF.PI / 2) + 1) / 2, CameraDirector.Ease(10, 40), 5);
    }

    [Fact]
    public void Interpolate_with_no_frames_is_a_cut_visible_the_same_tick()
    {
        var (world, _) = World("cm_interpolate B");
        var camera = world.Camera;
        Assert.True(camera.Busy);   // main ran before tick 0: the one-tick blend is pending
        Run(world, 1);
        Near(B.Camera(0).Location, camera.Pose.Location);
        Assert.True(camera.CutThisTick);
        Assert.False(camera.Busy);
        Assert.Equal(45f, camera.FieldOfView);
        Run(world, 1);
        Assert.False(camera.CutThisTick);
    }

    [Fact]
    public void Cm_anim_shows_frame_1_on_its_first_update_and_stays_busy_until_the_last_frame()
    {
        var move = Move("M", 20);
        var (world, log) = World("sleep 5\ncm_anim look M\ncm_wait\ndprint(\"free\")", move);
        var camera = world.Camera;
        Run(world, 6);   // tick 5: frame 1
        Assert.Equal(CameraMode.Animate, camera.Mode);
        Near(move.Camera(1).Location, camera.Pose.Location);
        Assert.True(camera.CutThisTick);
        for (int k = 2; k <= 19; k++)
        {
            Assert.True(camera.Busy);
            Run(world, 1);
            Near(move.Camera(k).Location, camera.Pose.Location);
            Near(move.Camera(k).View, camera.Pose.View);
            Near(move.Camera(k).Up, camera.Pose.Up);   // cm_anim keeps the animation's own up vector
        }
        Assert.False(camera.Busy);   // frame 19 = FrameCount − 1 at the end of tick 23
        Run(world, 2);
        Near(move.Camera(19).Location, camera.Pose.Location);   // it stays on the last frame
        Assert.Equal(new[] { "free 24" }, log);   // 19 ticks after the command
    }

    [Fact]
    public void Cm_anim_block_waits_for_the_running_move()
    {
        var (world, log) = World("cm_interpolate B 30\ncm_anim_block both M\ndprint(\"anim\")");
        Run(world, 31);
        Assert.Equal(new[] { "anim 30" }, log);
        Assert.Equal(CameraMode.Animate, world.Camera.Mode);
    }

    [Fact]
    public void Cm_reset_is_an_instant_cut_to_follow_and_frees_the_camera_at_once()
    {
        var (world, log) = World("sleep 2\ncm_interpolate B 100\ncm_reset\ncm_wait\ndprint(\"free\")");
        var camera = world.Camera;
        var follow = new CameraPose(new Vector3(1, 2, 3), -Vector3.UnitZ, Vector3.UnitY);
        camera.ReportFollowPose(follow);
        Assert.Null(camera.FieldOfView);
        Run(world, 3);
        Assert.Equal(new[] { "free 2" }, log);
        Assert.Equal(CameraMode.Follow, camera.Mode);
        Assert.False(camera.Busy);
        Assert.True(camera.CutThisTick);
        Assert.Equal(follow, camera.Pose);
        Assert.Null(camera.FieldOfView);
    }

    [Fact]
    public void A_blend_out_of_follow_starts_from_the_reported_follow_pose()
    {
        var (world, _) = World("sleep 1\ncm_interpolate B 10");
        var follow = new CameraPose(new Vector3(-50, 20, 0), -Vector3.UnitZ, Vector3.UnitY);
        world.Camera.ReportFollowPose(follow);
        Run(world, 2);   // tick 1: k = 1
        float s = CameraDirector.Ease(1, 10);
        Near(Vector3.Lerp(follow.Location, B.Camera(0).Location, s), world.Camera.Pose.Location);
        world.Camera.ReportFollowPose(new CameraPose(new Vector3(500, 0, 0), Vector3.UnitX, Vector3.UnitY));   // ignored outside follow
        Run(world, 9);
        Near(B.Camera(0).Location, world.Camera.Pose.Location);
    }

    [Fact]
    public void An_orbit_circles_the_star_from_its_facing_at_the_camera_distance_and_height()
    {
        var (world, _) = World("cm_orbit 10");
        var camera = world.Camera;
        Run(world, 1);   // angle 10°
        Assert.Equal(CameraMode.Orbit, camera.Mode);
        Assert.False(camera.Busy);
        float a = 10 * MathF.PI / 180;
        var offset = new Vector3(MathF.Sin(a), 0, MathF.Cos(a)) * 33 - new Vector3(0, CameraDirector.OrbitCanter, 0);
        var star = world.Player!.Position;
        Near(star - offset + new Vector3(0, 15, 0), camera.Pose.Location);
        Near(Vector3.Normalize(offset), camera.Pose.View);
        world.Scripts.Execute("cm_distance = 300");
        world.Scripts.Execute("cm_height = 0");
        Run(world, 1);   // 20°
        a = 20 * MathF.PI / 180;
        offset = new Vector3(MathF.Sin(a), 0, MathF.Cos(a)) * 300 - new Vector3(0, CameraDirector.OrbitCanter, 0);
        Near(star - offset, camera.Pose.Location);
    }

    [Fact]
    public void An_orbit_holds_at_its_stop_angle_and_a_stop_past_a_full_turn_holds_after_one_turn()
    {
        var (world, _) = World("cm_orbit 10 90");
        Run(world, 9);   // 90° reached
        var at90 = world.Camera.Pose;
        Run(world, 20);
        Near(at90.Location, world.Camera.Pose.Location);

        var (turn, _) = World("cm_orbit 10 720");
        Run(turn, 1);
        var first = turn.Camera.Pose;
        Run(turn, 34);   // 350°
        Assert.NotEqual(first.Location, turn.Camera.Pose.Location);
        Run(turn, 1);   // the wrap at 360° crosses 720° − 360°: it holds at the start angle [L]
        var held = turn.Camera.Pose;
        Run(turn, 50);
        Near(held.Location, turn.Camera.Pose.Location);
        float d = Vector3.Distance(turn.Player!.Position + new Vector3(0, 15 + CameraDirector.OrbitCanter, -33), held.Location);
        Assert.True(d < 1e-2f, $"held at {held.Location}");
    }

    [Fact]
    public void Cm_orbit_block_waits_and_the_orbit_follows_the_focused_star()
    {
        var (world, log) = World("cm_interpolate A 5\ncm_orbit_block 0\ndprint(\"orbit\")");
        Run(world, 6);
        Assert.Equal(new[] { "orbit 5" }, log);
        Assert.Equal(CameraMode.Orbit, world.Camera.Mode);
        world.Player!.Controller.Place(new Vector3(40, 0, 0), 0);
        Run(world, 1);
        Near(new Vector3(40, 15 + CameraDirector.OrbitCanter, -33), world.Camera.Pose.Location);
    }

    [Fact]
    public void Cm_detach_freezes_the_view_with_a_one_tick_blend()
    {
        var (world, log) = World("cm_interpolate B 0\nsleep 3\ncm_detach\ncm_wait\ndprint(\"free\")");
        Run(world, 3);
        var frozen = world.Camera.Pose;
        Run(world, 1);   // tick 3: detached
        Assert.Equal(CameraMode.Detached, world.Camera.Mode);
        Assert.Equal(45f, world.Camera.FieldOfView);
        Run(world, 1);
        Assert.Equal(new[] { "free 4" }, log);
        Near(frozen.Location, world.Camera.Pose.Location);
        Assert.False(world.Camera.Busy);
    }

    [Fact]
    public void A_missing_camera_animation_is_a_missing_object_and_changes_nothing()
    {
        var (world, log) = World("cm_interpolate nowhere 30\ncm_anim both nowhere2\ncm_wait\ndprint(\"after\")");
        Run(world, 1);
        Assert.Equal(new[] { "after 0" }, log);
        Assert.Equal(CameraMode.Follow, world.Camera.Mode);
        Assert.Equal(0, world.Log.Errors);
        Assert.Equal(2, world.Log.MissingObjects.Count);
    }

    [Fact]
    public void The_camera_state_is_hashed_but_the_reported_follow_pose_is_not()
    {
        var (one, _) = World("cm_interpolate B 30");
        var (two, _) = World("cm_interpolate B 30");
        two.Camera.ReportFollowPose(new CameraPose(new Vector3(9, 9, 9), Vector3.UnitX, Vector3.UnitY));
        Run(one, 5);
        Run(two, 5);
        Assert.Equal(one.StateHash(), two.StateHash());
        var (three, _) = World("cm_interpolate B 31");
        Run(three, 5);
        Assert.NotEqual(one.StateHash(), three.StateHash());
    }
}
