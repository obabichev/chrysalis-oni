using System.Numerics;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using static OniNextgen.Formats.Tests.Support.ControllerDriver;
using S = OniNextgen.Formats.Templates.AnimationState;
using T = OniNextgen.Formats.Templates.AnimationType;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>What the combat rules ask of the controller: starts with interrupt rules, forced reactions, holds, pushes.</summary>
public class ControllerCombatHooksTests
{
    private static ControllerDriver Konoko(ICollisionWorld? world = null) => new(CombatAnimations.Konoko(), world);

    [Fact]
    public void TryStart_interrupts_only_after_the_end_outside_the_atomic_range_or_through_a_replace_atomic_shortcut()
    {
        var d = Konoko().Idle(3);
        Assert.Equal("KONCOMcomb_p", d.Controller.TryStart(T.Punch)!.Animation.ShortName);   // the idle is not atomic
        d.Idle(5);
        Assert.Null(d.Controller.TryStart(T.Kick));                                           // the jab is atomic
        Assert.Equal("KONCOMcomb_p", d.Controller.Animation.ShortName);
        d.Idle(11);
        Assert.Equal(16, d.Controller.Frame);                                                  // it has ended
        Assert.Equal("KONCOMcomb_p_p", d.Controller.TryStart(T.Punch2, blend: 2)!.Animation.ShortName);
        Assert.Equal(2, d.Controller.BlendLength);

        var step = Konoko().Run(Move(North), 3);
        Assert.Equal("KONOKOrun1stepa", step.Controller.Animation.ShortName);                  // atomic first step
        Assert.Equal("KONCOMpunch_fw", step.Controller.TryStart(T.PunchForward)!.Animation.ShortName);   // RunStart(A)
    }

    [Fact]
    public void A_forced_start_goes_through_atomic_ranges_and_may_look_up_from_another_state()
    {
        var d = Konoko().Idle(2);
        d.Controller.TryStart(T.Punch);
        d.Idle(4);
        Assert.Equal("KONCOMhit_head1", d.Controller.TryStart(T.HitHead, S.Standing, force: true)!.Animation.ShortName);

        var crouched = Konoko().Run(new MovementIntent(Vector2.Zero, Crouch: true), 30);
        Assert.Equal(S.Crouch, crouched.Controller.State);
        Assert.Null(crouched.Controller.TryStart(T.KnockdownHead, force: true));              // no knockdown from Crouch
        Assert.Equal("KONOKOknockdown1", crouched.Controller.TryStart(T.KnockdownHead, S.Standing, force: true)!.Animation.ShortName);
    }

    [Fact]
    public void Releasing_the_atomic_range_ends_the_hit_stun_so_a_move_interrupts_the_hit()
    {
        var d = Konoko().Idle(2);
        d.Controller.TryStart(T.HitHead, force: true);
        d.Controller.ReleaseAtomicAt(2);
        d.Run(Move(North), 3);
        Assert.Equal(new[] { "KONCOMhit_head1", "KONCOMhit_head1" }, d.Played.Skip(2).Take(2)); // frames 0 and 1: stunned
        Assert.Equal("KONOKOrun1stepa", d.Played[^1]);                                          // at frame 2 she is free

        var full = Konoko().Idle(2);
        full.Controller.TryStart(T.HitHead, force: true);
        full.Run(Move(North), 19);
        Assert.All(full.Played.Skip(2), name => Assert.Equal("KONCOMhit_head1", name));         // atomic for its 20 frames
    }

    [Fact]
    public void A_hold_plays_only_its_loop_with_no_movement_or_steering_and_ends_on_time()
    {
        var d = Konoko().Idle(2);
        d.Controller.TryStart(T.Block, force: true);
        d.Controller.Hold(20, T.Block);
        d.Run(Move(East), 20);
        Assert.Equal(new[] { "KONCOMblock1", "KONCOMblock1_id" }, d.Sequence().Skip(1));
        Assert.Equal(0f, d.Controller.Facing);
        Assert.True(MathF.Abs(d.Controller.Position.X) < 1, $"x {d.Controller.Position.X}");
        Assert.Equal(0, d.Controller.HoldTicks);
        d.Idle(8);
        Assert.Contains("KONCOMblock1_end", d.Played);                                          // the block ends by its own exit
    }

    [Fact]
    public void In_combat_mode_the_combat_idles_play()
    {
        var d = Konoko();
        d.Controller.InCombat = true;
        d.Idle(80);
        Assert.Equal("KONCOMidle1", d.Controller.Animation.ShortName);
        Assert.Equal(Formats.Templates.AnimationVarient.Combat, d.Controller.Varient);
    }

    [Fact]
    public void A_final_rotation_turns_her_when_the_animation_ends_and_the_poser_keeps_the_body_in_place()
    {
        var d = Konoko().Idle(2);
        var poser = new CharacterPoser(d.Controller);
        d.Controller.TryStart(T.KnockdownHead, S.Standing, force: true);
        for (int i = 0; i < 60; i++) Tick(d, poser);
        Assert.Equal(S.FallenBack, d.Controller.State);
        Assert.Equal("KONCOMgetup_kick_bk", d.Controller.TryStart(T.GetupKickBack)!.Animation.ShortName);
        for (int i = 0; i < 47; i++) Tick(d, poser);                                             // all 47 frames played
        Assert.Equal(0f, d.Controller.Facing);
        Tick(d, poser);                                                                           // the next animation starts: turned by π
        Assert.Equal(MathF.PI, MathF.Abs(d.Controller.Facing), 4);
        Assert.Equal(MathF.PI, MathF.Abs(d.Controller.TransitionTurn), 4);
        Assert.Equal(d.Controller.Facing, d.Controller.PreviousFacing);                          // no spin between ticks
        var expected = Quaternion.CreateFromAxisAngle(Vector3.UnitY, -d.Controller.TransitionTurn);
        Assert.True(MathF.Abs(Quaternion.Dot(expected, poser.Previous.Rotations[0])) > 0.999f,
            "the pose before the turn, seen in the turned frame, is turned back by the final rotation");
        Assert.True(MathF.Abs(Quaternion.Dot(expected, poser.Current.Rotations[0])) > 0.95f,
            "the blend into the next animation starts from that turned pose");

        static void Tick(ControllerDriver d, CharacterPoser p)
        {
            d.Idle(1);
            p.Update(d.Controller);
        }
    }

    [Fact]
    public void LandAs_replaces_the_next_landing()
    {
        var d = Konoko().Run(new MovementIntent(Vector2.Zero, Jump: true), 1);
        d.RunUntil(MovementIntent.None, c => !c.OnFloor);
        d.Controller.LandAs = (T.KnockdownHead, S.Standing);
        d.RunUntil(MovementIntent.None, c => c.OnFloor);
        d.Idle(1);
        Assert.Equal("KONOKOknockdown1", d.Controller.Animation.ShortName);
        Assert.Null(d.Controller.LandAs);
    }

    [Fact]
    public void A_push_slides_her_along_the_level_and_off_a_ledge_she_falls()
    {
        var world = BoxCollisionWorld.Flat().Add(new Vector3(10, 0, -50), new Vector3(20, 30, 50));
        var d = Konoko(world).Idle(1);
        d.Controller.Push(new Vector2(20, 0), world);
        Assert.Equal(6.5f, d.Controller.Position.X, 3);                                           // stopped by the wall
        Assert.True(d.Controller.OnFloor);

        var ledge = new BoxCollisionWorld().Add(new Vector3(-10, -10, -10), new Vector3(10, 0, 10));
        var e = Konoko(ledge).Idle(1);
        e.Controller.Push(new Vector2(0, 15), ledge);
        Assert.False(e.Controller.OnFloor);
        e.Idle(1);
        Assert.Equal("KONOKOjump_idle", e.Controller.Animation.ShortName);
    }

    /// <summary>A level whose sweep lets her slip into the walls (the real engine's can, by a little, in a corner).</summary>
    private sealed class SlipperyWorld(BoxCollisionWorld inner) : ICollisionWorld
    {
        public CollisionMove Move(Vector3 feet, Vector3 delta, CharacterShape shape) => new(feet + delta, false, false, false);
        public float? FindFloor(Vector3 feet, float above, float below) => inner.FindFloor(feet, above, below);
        public bool Fits(Vector3 feet, CharacterShape shape) => inner.Fits(feet, shape);
        public SurfaceHit? Cast(Vector3 from, Vector3 to) => inner.Cast(from, to);
    }

    [Fact]
    public void A_push_that_would_end_inside_the_level_stops_where_she_still_fits()
    {
        var world = new SlipperyWorld(BoxCollisionWorld.Flat().Add(new Vector3(10, 0, -50), new Vector3(20, 30, 50)));
        var d = Konoko(world).Idle(1);
        d.Controller.Push(new Vector2(8, 0), world);                                             // her edge would be 1.5 into the wall
        Assert.InRange(d.Controller.Position.X, 6.5f - 8f / 64, 6.5f);                         // stopped at the wall, within 1/64 of the push
        float x = d.Controller.Position.X;
        d.Controller.Push(new Vector2(-5, 0), world);                                            // away from the wall: all of it
        Assert.Equal(x - 5, d.Controller.Position.X, 3);
    }

    [Fact]
    public void Invulnerability_follows_the_current_frame()
    {
        var d = Konoko().Idle(2);
        Assert.False(d.Controller.Invulnerable);
        d.Controller.TryStart(T.Kick3Fw, force: true);                                           // invulnerable 1–16
        d.Idle(1);
        Assert.True(d.Controller.Invulnerable);
        d.Idle(16);
        Assert.False(d.Controller.Invulnerable);
    }
}
