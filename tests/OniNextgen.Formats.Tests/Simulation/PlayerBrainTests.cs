using System.Numerics;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>The player's brain and the soft lock (spec §1, §3.2).</summary>
public class PlayerBrainTests
{
    private static (CombatDriver D, Fighter Konoko, PlayerBrain Brain) Player()
    {
        var d = new CombatDriver();
        var k = d.Add(Vector3.Zero, 0);
        var brain = new PlayerBrain();
        k.Brain = brain;
        return (d, k, brain);
    }

    private static void AssertClose(Vector2 expected, Vector2 actual) =>
        Assert.True(Vector2.Distance(expected, actual) < 1e-3f, $"expected {expected}, got {actual}");

    [Fact]
    public void Without_an_opponent_in_range_the_controls_are_camera_relative()
    {
        var (d, k, brain) = Player();
        d.Add(new Vector3(0, 0, 60), MathF.PI, team: 1);                    // out of range
        brain.Input = new PlayerInput(Forward: 1, Right: 0, CameraYaw: MathF.PI / 2, Punch: true);
        var intent = brain.Think(d.World, k);
        Assert.Null(intent.Target);
        AssertClose(MovementIntent.FromCamera(1, 0, MathF.PI / 2), intent.Move.Direction);
        Assert.True(intent.Punch);
    }

    [Fact]
    public void Without_attacks_drops_the_held_punch_and_kick_and_keeps_the_rest()
    {
        // While the F10 panel frees the mouse, a click in the world must not attack (PlayMode.MouseFree).
        var held = new PlayerInput(1, -1, 0.5f, Walk: true, Sprint: true, Jump: true, Crouch: true, Punch: true, Kick: true);
        Assert.Equal(held with { Punch = false, Kick = false }, held.WithoutAttacks());

        var (d, k, brain) = Player();
        brain.Input = held.WithoutAttacks();
        var intent = brain.Think(d.World, k);
        Assert.False(intent.Punch);
        Assert.False(intent.Kick);
    }

    [Fact]
    public void An_opponent_in_front_and_in_range_is_locked_and_WASD_become_relative_to_it()
    {
        var (d, k, brain) = Player();
        var foe = d.Add(new Vector3(20, 0, 20), 0, team: 1);                // 45° to her left, 28 away
        brain.Input = new PlayerInput(1, 0, CameraYaw: 1.3f);              // the camera does not matter now
        var toward = brain.Think(d.World, k);
        Assert.Same(foe, toward.Target);
        AssertClose(Vector2.Normalize(new Vector2(1, 1)), toward.Move.Direction);
        brain.Input = new PlayerInput(-1, 0, 1.3f);
        AssertClose(-Vector2.Normalize(new Vector2(1, 1)), brain.Think(d.World, k).Move.Direction);
        brain.Input = new PlayerInput(0, 1, 1.3f);                          // D circles clockwise seen from above
        AssertClose(Vector2.Normalize(new Vector2(-1, 1)), brain.Think(d.World, k).Move.Direction);
    }

    [Fact]
    public void Opponents_behind_her_far_away_dead_or_on_her_team_are_not_locked_and_the_nearest_wins()
    {
        var (d, k, brain) = Player();
        d.Add(new Vector3(0, 0, -15), 0, team: 1);                          // behind
        d.Add(new Vector3(0, 0, 45), MathF.PI, team: 1);                    // beyond 40
        d.Add(new Vector3(5, 0, 15), MathF.PI, team: 0);                    // a teammate
        var dead = d.Add(new Vector3(0, 0, 10), MathF.PI, team: 1, health: 0);
        Assert.False(dead.Alive);
        Assert.Null(brain.Think(d.World, k).Target);

        var far = d.Add(new Vector3(-10, 0, 30), MathF.PI, team: 1);
        var near = d.Add(new Vector3(8, 0, 20), MathF.PI, team: 1);
        Assert.Same(near, brain.Think(d.World, k).Target);
        Assert.NotSame(far, brain.LockTarget);
    }

    [Fact]
    public void A_lock_is_kept_out_of_the_cone_and_for_a_moment_out_of_range_then_dropped()
    {
        var (d, k, brain) = Player();
        var foe = d.Add(new Vector3(0, 0, 30), MathF.PI, team: 1);
        Assert.Same(foe, brain.Think(d.World, k).Target);
        k.Controller.SetFacing(MathF.PI);                                   // turned away: still locked
        Assert.Same(foe, brain.Think(d.World, k).Target);

        d.Hold(foe, new CombatIntent(new MovementIntent(new Vector2(0, 1))));   // it runs away
        k.Brain = IdleBrain.Instance;
        int ticks = 0;
        while (Vector2.Distance(k.Ground, foe.Ground) <= 40) { d.Run(1); ticks++; }
        Assert.Same(foe, brain.Think(d.World, k).Target);                   // just out of range: kept
        bool dropped = false;
        for (int i = 0; i < 40 && !dropped; i++)
        {
            d.Run(1);
            dropped = brain.Think(d.World, k).Target is null;
        }
        Assert.True(dropped, "the lock should drop once the target is gone for a while");
    }

    [Fact]
    public void Locked_on_she_faces_the_target_and_S_backs_away_from_it()
    {
        var (d, k, brain) = Player();
        var foe = d.Add(new Vector3(20, 0, 20), MathF.PI, team: 1);
        brain.Input = new PlayerInput(-1, 0, 0);
        d.Run(30);
        Assert.Same(foe, brain.LockTarget);
        Assert.InRange(k.Facing, MathF.PI / 4 - 0.03f, MathF.PI / 4 + 0.03f);   // facing the foe at about 45° (the back run drifts a little)
        Assert.StartsWith("KONOKOrun_bk", k.Controller.Animation.ShortName);
        Assert.True(Vector2.Distance(k.Ground, foe.Ground) > 33);            // from 28, straight away from it
    }

    [Fact]
    public void A_target_removed_from_the_world_is_dropped_at_once()
    {
        var (d, k, brain) = Player();
        var foe = d.Add(new Vector3(0, 0, 20), MathF.PI, team: 1);
        Assert.Same(foe, brain.Think(d.World, k).Target);
        d.World.Remove(foe);                                                // cleared (X) while locked on
        Assert.Null(brain.Think(d.World, k).Target);
        Assert.Null(brain.LockTarget);
    }

    [Fact]
    public void The_lock_can_be_switched_off()
    {
        var (d, k, brain) = Player();
        d.Add(new Vector3(0, 0, 20), MathF.PI, team: 1);
        brain.Settings = new LockSettings { Enabled = false };
        Assert.Null(brain.Think(d.World, k).Target);
    }
}
