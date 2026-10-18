using System.Numerics;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using static OniNextgen.Formats.Tests.Support.ControllerDriver;
using S = OniNextgen.Formats.Templates.AnimationState;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>The jump flip (throws-and-inputs.md §6, R-FlipPhysics).</summary>
public class FlipTests
{
    /// <summary>Runs 40 ticks, jumps (tap), and presses crouch <paramref name="crouchAfter"/> ticks later (null: no flip).</summary>
    private static ControllerDriver RunningJump(ICollisionWorld? world = null, int? crouchAfter = 8, ControllerSettings? settings = null,
        bool holdJump = false)
    {
        var d = new ControllerDriver(CombatAnimations.Konoko(), world, settings: settings);
        d.Run(Move(North), 40);
        d.Run(Move(North, jump: true), 1);
        for (int i = 1; i <= 120; i++)
            d.Run(Move(North, jump: holdJump && i <= 20, crouch: crouchAfter == i), 1);
        return d;
    }

    [Fact]
    public void Crouch_in_the_air_is_the_flip_once_the_fly_animation_has_started()
    {
        var d = RunningJump(crouchAfter: 3);   // pressed during the jump start (Flying*): buffered until the Fly starts
        var sequence = d.Sequence();
        Assert.Equal(new[] { "KONOKOjump_fw_start", "KONOKOjump_fw_idle", "KONOKOjump_fw_crouch" },
            sequence.SkipWhile(n => n != "KONOKOjump_fw_start").Take(3));
        Assert.Equal(S.FallingForward, CombatAnimations.Konoko().Animations.First(a => a.ShortName == "KONOKOjump_fw_idle").ToState);

        var late = RunningJump(crouchAfter: null);
        Assert.DoesNotContain("KONOKOjump_fw_crouch", late.Sequence());
    }

    [Fact]
    public void The_flip_tucks_the_feet_and_raises_the_capsule_bottom_while_airborne()
    {
        var d = new ControllerDriver(CombatAnimations.Konoko());
        d.Run(Move(North), 40).Run(Move(North, jump: true), 1).Run(Move(North), 8).Run(Move(North, crouch: true), 1);
        Assert.Equal("KONOKOjump_fw_crouch", d.Controller.Animation.ShortName);
        d.Run(Move(North), 10);                                      // flip frames 8–30 tuck the feet 8.7 up
        Assert.Equal(8.7f, d.Controller.Shape.Bottom, 3);
        Assert.True(d.Controller.Shape.Top >= 8.7f + 7f);
        d.RunUntil(Move(North), c => c.OnFloor);
        d.Idle(1);
        Assert.Equal(4f, d.Controller.Shape.Bottom);                // on the ground the capsule floats at the step height again
    }

    [Fact]
    public void A_flip_clears_a_ledge_about_five_units_higher_than_a_plain_jump()
    {
        static BoxCollisionWorld Ledge(float height) =>
            BoxCollisionWorld.Flat().Add(new Vector3(-50, 0, 44), new Vector3(50, height, 1000));
        Assert.Equal(14f, RunningJump(Ledge(14), crouchAfter: null).Controller.Position.Y);   // a tap jump clears 14
        Assert.Equal(0f, RunningJump(Ledge(17), crouchAfter: null).Controller.Position.Y);    // but not 17
        var flip = RunningJump(Ledge(17));
        Assert.Equal(17f, flip.Controller.Position.Y);                                       // the flip lands on top
        Assert.True(flip.Controller.OnFloor);
    }

    [Fact]
    public void FlipLift_is_off_by_default_and_restarts_the_jump_hold_once_when_on()
    {
        float Apex(ControllerSettings? settings)
        {
            var d = new ControllerDriver(CombatAnimations.Konoko(), settings: settings);
            d.Run(Move(North), 40).Run(Move(North, jump: true), 1);
            float apex = 0;
            for (int i = 1; i <= 120; i++)
            {
                d.Run(Move(North, jump: i <= 45, crouch: i == 26), 1);   // jump held throughout; the flip after the hold's 20 ticks
                apex = MathF.Max(apex, d.Controller.Position.Y);
            }
            return apex;
        }
        float plain = Apex(null), lifted = Apex(new ControllerSettings { FlipLift = true });
        Assert.False(new ControllerSettings().FlipLift);
        Assert.Equal(18.64f, plain, 1);                                   // the held jump's peak (movement.md §5.2)
        Assert.True(lifted > plain + 1.5f, $"apex {plain:0.0} without, {lifted:0.0} with the lift");
    }
}
