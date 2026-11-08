using System.Numerics;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>
/// The walk mode of the level completion harness (<c>drive walk</c>, <see cref="ObjectiveDriver.Walk"/>, <see cref="HarnessWalker"/>):
/// on <see cref="ObjectiveDriverTests.World(string, CharacterPlacement[])"/>, volume <c>hall</c> (x 0…20, z 30…50) activates
/// console 7 (z −60), whose use wins.
/// </summary>
public class HarnessWalkerTests
{
    [Fact]
    public void She_walks_into_the_volume_and_to_the_console_with_her_controls_and_ends_the_level()
    {
        var world = ObjectiveDriverTests.World();
        var start = world.Player!.Position;
        var run = ObjectiveDriverTests.Drive(world, step: "drive walk within 15000");
        var driver = run.Driver!;
        Assert.True(driver.Walk);
        Assert.Equal(LevelOutcome.Won, world.Outcome);
        Assert.Equal((1, 1), (driver.Volumes, driver.ConsolesUsed));
        Assert.Equal(2, driver.Walked);
        Assert.Empty(driver.Gaps);
        // She ended at the console (z −60), behind where she started, having walked there.
        Assert.InRange(world.Player!.Position.Z, -70, -50);
        Assert.True(Vector3.Distance(start, world.Player.Position) > 50);
        var lines = driver.WalkLines;
        Assert.StartsWith("walk start 1 ? entry=new: ok=yes ", lines[0]);
        Assert.Contains(" floor=yes fits=yes deadly=- room=8/8 grid=- camera=- ", lines[0]);
        Assert.EndsWith("walk level 1 ? start=0: walked=2 recovered=0 gaps=0 kinds=- turned=0", lines[^1]);
    }

    [Fact]
    public void A_wall_she_cannot_pass_is_a_gap_and_she_is_moved_on_so_the_level_still_ends()
    {
        // A wall 100 units high across the whole floor between her start (z 0) and the hall (z 30…50); the console is on her side.
        var walled = BoxCollisionWorld.Flat().Add(new Vector3(-5000, 0, 15), new Vector3(5000, 100, 18));
        var world = ObjectiveDriverTests.World("", walled);
        var run = ObjectiveDriverTests.Drive(world, step: "drive walk within 15000");
        var driver = run.Driver!;
        Assert.Equal(LevelOutcome.Won, world.Outcome);
        // The hall: no way through the wall, so a gap, then she was moved into it; the console is beyond the wall from there: a gap too.
        Assert.Equal(new[] { "volume hall", "console 7" }, driver.Gaps.Select(g => g.Target));
        Assert.All(driver.Gaps, g => Assert.Equal(WalkGapKind.Stuck, g.Kind));
        Assert.Contains(driver.WalkLines, l => l.StartsWith("walk gap 1 ? tick=", StringComparison.Ordinal) && l.Contains(" kind=stuck target=volume_hall ", StringComparison.Ordinal));
        Assert.Contains(" gaps=2 kinds=stuck:2 ", driver.WalkLines[^1]);
    }

    [Fact]
    public void The_yaw_turns_the_camera_so_forward_is_the_way()
    {
        foreach (var way in new[] { new Vector2(1, 0), new Vector2(0, 1), new Vector2(-1, -1), new Vector2(0.3f, -2) })
        {
            var forward = MovementIntent.FromCamera(1, 0, HarnessWalker.YawOf(way));
            var expected = Vector2.Normalize(way);
            Assert.InRange(Vector2.Distance(forward, expected), 0, 1e-5f);
        }
    }
}
