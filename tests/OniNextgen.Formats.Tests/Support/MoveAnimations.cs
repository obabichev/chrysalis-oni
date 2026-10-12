using System.Numerics;
using OniNextgen.Formats.Templates;
using OniNextgen.Simulation;
using S = OniNextgen.Formats.Templates.AnimationState;
using T = OniNextgen.Formats.Templates.AnimationType;

namespace OniNextgen.Formats.Tests.Support;

/// <summary>
/// Handmade movement animations for the controller tests. <see cref="Konoko"/> mirrors Konoko's movement set
/// (docs/formats/movement.md §2): same types, states, frame counts, atomic ranges, shortcuts and end interpolations, with
/// constant forward speeds (distance / frames) and constant heights instead of the real curves.
/// </summary>
public static class MoveAnimations
{
    public static MoveAnimation Move(string name, T type, S from, S to, int frames, float speed = 0, float height = 9.32f,
        bool atomic = false, AnimationVarient varient = AnimationVarient.None, int weight = 100, int endInterpolation = 0,
        params TramShortcut[] shortcuts) => new()
    {
        Name = "TRAM" + name,
        Type = type,
        FromState = from,
        ToState = to,
        Varient = varient,
        Weight = weight,
        FrameCount = frames,
        AtomicStart = atomic ? 0 : 1,
        AtomicEnd = atomic ? 0xFFFF : 0,
        EndInterpolation = endInterpolation,
        Shortcuts = shortcuts,
        Velocities = Enumerable.Repeat(new Vector2(0, speed), frames).ToArray(),
        Heights = Enumerable.Repeat(height, frames).ToArray(),
    };

    public static TramShortcut Sc(S from, int length, bool replaceAtomic = false) => new(from, (ushort)length, replaceAtomic);

    private const AnimationVarient Sprint = AnimationVarient.Sprint;
    private const AnimationVarient Combat = AnimationVarient.Combat;

    /// <summary>Konoko's movement animations, simplified (see the class summary). Names are her TRAM names.</summary>
    public static List<MoveAnimation> KonokoAnimations() => new()
    {
        Move("KONOKOidle1", T.Stand, S.Standing, S.Standing, 70),
        Move("KONOKOidle2", T.Stand, S.Standing, S.Standing, 60),
        Move("KONCOMidle1", T.Stand, S.Standing, S.Standing, 60, varient: Combat),
        Move("KONPANidle1", T.Stand, S.Standing, S.Standing, 60, varient: AnimationVarient.Panic),
        Move("KONOKOturn_left", T.StandingTurnLeft, S.Standing, S.Standing, 30),
        Move("KONOKOturn_right", T.StandingTurnRight, S.Standing, S.Standing, 30),

        Move("KONOKOrun1stepa", T.RunStart, S.Standing, S.RunStart, 13, 2.3f / 13, atomic: true),
        Move("KONOKOrunstart", T.Run, S.RunStart, S.RunningRightDown, 17, 11.2f / 17, shortcuts: new[] { Sc(S.CrouchRunLeft, 8), Sc(S.CrouchRunRight, 8) }),
        Move("KONOKOrun_lt", T.Run, S.RunningLeftDown, S.RunningRightDown, 19, 16.8f / 19, shortcuts: new[] { Sc(S.WalkingLeftDown, 15, true) }),
        Move("KONOKOrun_rt", T.Run, S.RunningRightDown, S.RunningLeftDown, 19, 16.8f / 19, shortcuts: new[] { Sc(S.WalkingRightDown, 15, true) }),
        Move("KONSPRrun_lt", T.Run, S.RunningLeftDown, S.RunningRightDown, 16, 20.9f / 16, varient: Sprint),
        Move("KONSPRrun_rt", T.Run, S.RunningRightDown, S.RunningLeftDown, 16, 20.9f / 16, varient: Sprint),
        Move("KONOKOrunstop", T.RunStop, S.None, S.Standing, 20, 7.0f / 20, shortcuts: new[] { Sc(S.RunningLeftDown, 10), Sc(S.RunningRightDown, 10) }),
        Move("KONOKOrun1stepb", T.OneStepStop, S.RunStart, S.Standing, 17, 5.7f / 17),

        Move("KONOKOwalk_start_lt", T.WalkStart, S.Standing, S.WalkingLeftDown, 25, 4.3f / 25, atomic: true),
        Move("KONOKOwalk_start_rt", T.WalkStart, S.Standing, S.WalkingRightDown, 25, 4.3f / 25, atomic: true),
        Move("KONOKOwalk_lt", T.Walk, S.WalkingLeftDown, S.WalkingRightDown, 30, 6.7f / 30, atomic: true, shortcuts: new[] { Sc(S.RunningLeftDown, 15) }),
        Move("KONOKOwalk_rt", T.Walk, S.WalkingRightDown, S.WalkingLeftDown, 30, 6.8f / 30, atomic: true, shortcuts: new[] { Sc(S.RunningRightDown, 15) }),
        Move("KONOKOwalk_stop_lt", T.WalkStop, S.WalkingLeftDown, S.Standing, 20, 3.0f / 20, atomic: true),
        Move("KONOKOwalk_stop_rt", T.WalkStop, S.WalkingRightDown, S.Standing, 18, 4.2f / 18, atomic: true),

        Move("KONOKOjump_start", T.Jump, S.Standing, S.Flying, 7, 0.12f, atomic: true),
        Move("KONOKOjump_fw_start", T.Jump, S.None, S.FlyingForward, 7, 0.12f, atomic: true,
            shortcuts: new[] { Sc(S.RunningLeftDown, 6), Sc(S.RunningRightDown, 6), Sc(S.RunStart, 6, true) }),
        Move("KONOKOjump_idle", T.Fly, S.Flying, S.Falling, 110, height: 10.14f, shortcuts: new[] { Sc(S.Anything, 6) }),
        Move("KONOKOjump_fw_idle", T.Fly, S.FlyingForward, S.FallingForward, 110, height: 9.62f),
        Move("KONOKOjump_flail", T.FallingFlail, S.None, S.Falling, 70, height: 10.21f,
            shortcuts: new[] { Sc(S.Falling, 6), Sc(S.FallingForward, 6), Sc(S.Flying, 6), Sc(S.FlyingForward, 6) }),
        Move("KONOKOjump_land", T.Land, S.None, S.Standing, 20, atomic: true, shortcuts: new[] { Sc(S.Falling, 6), Sc(S.Flying, 6) }),
        Move("KONOKOjump_fw_land", T.Land, S.None, S.Standing, 20, 5.7f / 20, atomic: true, shortcuts: new[] { Sc(S.FallingForward, 6), Sc(S.FlyingForward, 6) }),
        Move("KONOKOjump_land_fw", T.LandForward, S.None, S.RunningLeftDown, 17, 8.4f / 17, atomic: true, shortcuts: new[] { Sc(S.Falling, 6), Sc(S.Flying, 6) }),
        Move("KONOKOjump_fw_land_fw", T.LandForward, S.None, S.RunningLeftDown, 17, 11.9f / 17, atomic: true,
            shortcuts: new[] { Sc(S.FallingForward, 6), Sc(S.FlyingForward, 6) }),
        Move("KONCOMjump_land_hd", T.LandHard, S.None, S.Standing, 27, atomic: true, endInterpolation: 6,
            shortcuts: new[] { Sc(S.Falling, 8), Sc(S.FallingForward, 6), Sc(S.FallingLeft, 6), Sc(S.FallingRight, 6) }),

        Move("KONOKOidle2croucha", T.Crouch, S.Standing, S.CrouchStart, 6, height: 7.54f),
        Move("KONOKOidle2crouchb", T.Crouch, S.CrouchStart, S.Crouch, 6, height: 5.4f),
        Move("KONOKOcrouch_idle", T.Crouch, S.Crouch, S.Crouch, 49, height: 5.04f, shortcuts: new[] { Sc(S.CrouchRunLeft, 12), Sc(S.CrouchRunRight, 12) }),
        Move("KONOKOcrouch2idleb", T.Stand, S.Crouch, S.CrouchStart, 6, height: 5.4f),
        Move("KONOKOcrouch2idlea", T.Stand, S.CrouchStart, S.Standing, 6, height: 7.54f),
        Move("KONOKOcrouch_walk", T.CrouchWalk, S.CrouchWalk, S.CrouchWalk, 42, 9.8f / 42, height: 5.5f,
            shortcuts: new[] { Sc(S.CrouchRunLeft, 8), Sc(S.CrouchRunRight, 8), Sc(S.Crouch, 8) }),
        Move("KONOKOcrouch_run_lt", T.CrouchRun, S.CrouchRunLeft, S.CrouchRunRight, 26, 9.9f / 26, height: 6f,
            shortcuts: new[] { Sc(S.Crouch, 8), Sc(S.RunningLeftDown, 15), Sc(S.CrouchWalk, 12) }),
        Move("KONOKOcrouch_run_rt", T.CrouchRun, S.CrouchRunRight, S.CrouchRunLeft, 26, 9.9f / 26, height: 6f,
            shortcuts: new[] { Sc(S.RunningRightDown, 15), Sc(S.CrouchWalk, 12) }),
        Move("KONOKOcrouch_turn_lt", T.CrouchTurnLeft, S.Crouch, S.Crouch, 30, height: 5.04f),
        Move("KONOKOcrouch_turn_rt", T.CrouchTurnRight, S.Crouch, S.Crouch, 30, height: 5.04f),

        Move("KONOKOrun_slide", T.CrouchForward, S.None, S.RunSlide, 41, 38.3f / 41, height: 2f, atomic: true, varient: Sprint | Combat,
            shortcuts: new[] { Sc(S.RunningLeftDown, 6), Sc(S.RunningRightDown, 6) }),
        Move("KONOKOrun_slide_getup", T.Stand, S.RunSlide, S.Standing, 30, 6.0f / 30, atomic: true),
        Move("KONOKOrun_slide_crouch", T.Crouch, S.RunSlide, S.Crouch, 24, height: 5.04f, atomic: true),
        Move("KONOKOrun_slide_run", T.Run, S.RunSlide, S.RunningLeftDown, 29, 19.7f / 29, atomic: true, varient: Combat),
        Move("KONCOMcrouch_fw", T.CrouchForward, S.Standing, S.Standing, 46, 30.8f / 46, height: 4f, atomic: true, varient: Combat,
            endInterpolation: 6, shortcuts: new[] { Sc(S.RunningLeftDown, 6), Sc(S.RunningRightDown, 6), Sc(S.RunStart, 6, true) }),
    };

    public static MovementSet Konoko() => new(KonokoAnimations());
}
