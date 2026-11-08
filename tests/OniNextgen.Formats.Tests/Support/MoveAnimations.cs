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
    /// <param name="speed">Forward root motion per frame (+Z, negative = backward).</param>
    /// <param name="side">Sideways root motion per frame (+X = to the character's left).</param>
    public static MoveAnimation Move(string name, T type, S from, S to, int frames, float speed = 0, float height = 9.32f,
        bool atomic = false, AnimationVarient varient = AnimationVarient.None, int weight = 100, int endInterpolation = 0,
        float side = 0, AnimationFlags flags = AnimationFlags.None, TramParticle[]? particles = null, params TramShortcut[] shortcuts) => new()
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
        Velocities = Enumerable.Repeat(new Vector2(side, speed), frames).ToArray(),
        Heights = Enumerable.Repeat(height, frames).ToArray(),
        Flags = flags,
        Particles = particles ?? Array.Empty<TramParticle>(),
    };

    public static TramShortcut Sc(S from, int length, bool replaceAtomic = false) => new(from, (ushort)length, replaceAtomic);

    private const AnimationVarient Sprint = AnimationVarient.Sprint;
    private const AnimationVarient Combat = AnimationVarient.Combat;

    /// <summary>Konoko's movement animations, simplified (see the class summary). Names are her TRAM names.</summary>
    public static List<MoveAnimation> KonokoAnimations() => new()
    {
        Move("KONOKOidle1", T.Stand, S.Standing, S.Standing, 70),
        Move("KONOKOidle2", T.Stand, S.Standing, S.Standing, 60),
        Move("KONCOMidle1", T.Stand, S.Standing, S.Standing, 60, varient: Combat, flags: AnimationFlags.BlockHigh),
        Move("KONPANidle1", T.Stand, S.Standing, S.Standing, 60, varient: AnimationVarient.Panic),
        Move("KONOKOturn_left", T.StandingTurnLeft, S.Standing, S.Standing, 30),
        Move("KONOKOturn_right", T.StandingTurnRight, S.Standing, S.Standing, 30),

        Move("KONOKOrun1stepa", T.RunStart, S.Standing, S.RunStart, 13, 2.3f / 13, atomic: true,
            shortcuts: new[] { Sc(S.RunningBackLeftDown, 10), Sc(S.RunningBackRightDown, 10) }),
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

        // Backward runs and sidesteps (the soft lock's S, A and D; movement.md §1.1, real frames and distances).
        Move("KONOKOrun_bk_1stepa", T.RunBackwardsStart, S.Standing, S.RunBackStart, 14, -2.9f / 14, atomic: true,
            shortcuts: new[] { Sc(S.RunningLeftDown, 12), Sc(S.RunningRightDown, 12) }),
        Move("KONOKOrun_bk_start", T.RunBackwards, S.RunBackStart, S.RunningBackRightDown, 14, -7.3f / 14),
        Move("KONOKOrun_bk_rt", T.RunBackwards, S.RunningBackRightDown, S.RunningBackLeftDown, 19, -15.4f / 19),
        Move("KONOKOrun_bk_lt", T.RunBackwards, S.RunningBackLeftDown, S.RunningBackRightDown, 19, -15.2f / 19),
        Move("KONOKOrun_bk_1stepb", T.OneStepStop, S.RunBackStart, S.Standing, 14, -5.6f / 14),
        Move("KONOKOrun_bk_stop", T.RunStop, S.None, S.Standing, 20, -3.7f / 20,
            shortcuts: new[] { Sc(S.RunningBackLeftDown, 8), Sc(S.RunningBackRightDown, 8) }),
        Move("KONOKOss_lt_1stepa", T.RunSidestepLeftStart, S.Standing, S.SidestepLeftStart, 10, side: 2.9f / 10, atomic: true,
            shortcuts: new[] { Sc(S.SidestepRightLeftDown, 10), Sc(S.SidestepRightRightDown, 10), Sc(S.SidestepRightStart, 8) }),
        Move("KONOKOss_lt_start", T.RunSidestepLeft, S.SidestepLeftStart, S.SidestepLeftLeftDown, 10, side: 5.3f / 10),
        Move("KONOKOss_lt_lt", T.RunSidestepLeft, S.SidestepLeftLeftDown, S.SidestepLeftRightDown, 19, side: 16.4f / 19),
        Move("KONOKOss_lt_rt", T.RunSidestepLeft, S.SidestepLeftRightDown, S.SidestepLeftLeftDown, 19, side: 15.5f / 19),
        Move("KONOKOss_lt_1stepb", T.OneStepStop, S.SidestepLeftStart, S.Standing, 17, side: 3.0f / 17, atomic: true),
        Move("KONOKOss_lt_stop", T.RunStop, S.None, S.Standing, 26, side: 10.2f / 26,
            shortcuts: new[] { Sc(S.SidestepLeftLeftDown, 10), Sc(S.SidestepLeftRightDown, 10) }),
        Move("KONOKOss_rt_1stepa", T.RunSidestepRightStart, S.Standing, S.SidestepRightStart, 10, side: -3.0f / 10, atomic: true,
            shortcuts: new[] { Sc(S.SidestepLeftLeftDown, 10), Sc(S.SidestepLeftRightDown, 10), Sc(S.SidestepLeftStart, 8) }),
        Move("KONOKOss_rt_start", T.RunSidestepRight, S.SidestepRightStart, S.SidestepRightRightDown, 10, side: -5.1f / 10),
        Move("KONOKOss_rt_lt", T.RunSidestepRight, S.SidestepRightLeftDown, S.SidestepRightRightDown, 19, side: -15.5f / 19),
        Move("KONOKOss_rt_rt", T.RunSidestepRight, S.SidestepRightRightDown, S.SidestepRightLeftDown, 19, side: -16.4f / 19),
        Move("KONOKOss_rt_1stepb", T.OneStepStop, S.SidestepRightStart, S.Standing, 17, side: -3.1f / 17, atomic: true),
        Move("KONOKOss_rt_stop", T.RunStop, S.None, S.Standing, 26, side: -9.4f / 26,
            shortcuts: new[] { Sc(S.SidestepRightLeftDown, 10), Sc(S.SidestepRightRightDown, 10) }),
        Move("KONOKOrun_ss_lt", T.RunSidestepLeft, S.None, S.SidestepLeftLeftDown, 22, 8.1f / 22, side: 9.0f / 22, atomic: true,
            shortcuts: new[] { Sc(S.RunningLeftDown, 8), Sc(S.RunningRightDown, 8) }),
        Move("KONOKOrun_bk_ss_lt", T.RunSidestepLeft, S.None, S.SidestepLeftLeftDown, 22, -6.0f / 22, side: 7.8f / 22, atomic: true,
            shortcuts: new[] { Sc(S.RunningBackLeftDown, 8), Sc(S.RunningBackRightDown, 8) }),
        Move("KONOKOss_lt_run", T.Run, S.None, S.RunningRightDown, 17, 8.7f / 17, side: 3.9f / 17,
            shortcuts: new[] { Sc(S.SidestepLeftLeftDown, 12), Sc(S.SidestepLeftRightDown, 12) }),
        Move("KONOKOjump_bk_start", T.JumpBackward, S.None, S.FlyingBack, 8, -5.5f / 8, atomic: true,
            shortcuts: new[] { Sc(S.RunningBackLeftDown, 6), Sc(S.RunningBackRightDown, 6), Sc(S.RunBackStart, 6, true) }),
        Move("KONOKOjump_bk_idle", T.Fly, S.FlyingBack, S.FallingBack, 101, height: 7.22f),
        Move("KONOKOjump_bk_land", T.Land, S.None, S.Standing, 20, atomic: true, shortcuts: new[] { Sc(S.FallingBack, 6), Sc(S.FlyingBack, 6) }),
        Move("KONCOMcrouch_bk", T.CrouchBack, S.Standing, S.Standing, 49, -33.7f / 49, height: 4f, atomic: true, varient: Combat,
            endInterpolation: 6, shortcuts: new[] { Sc(S.RunBackStart, 6, true) }),
    };

    public static MovementSet Konoko() => new(KonokoAnimations());

    /// <summary>A synthetic overlay (no decoded source): Overlay flag, bone masks and action frame (−1: none).</summary>
    public static MoveAnimation Overlay(string name, T type, S from, S to, int frames, AnimationVarient varient = AnimationVarient.None,
        BoneMask used = BoneMask.None, BoneMask replaced = BoneMask.None, int actionFrame = -1, int weight = 100,
        AnimationFlags flags = AnimationFlags.None) => new()
    {
        Name = "TRAM" + name,
        Type = type,
        FromState = from,
        ToState = to,
        Varient = varient,
        Weight = weight,
        FrameCount = frames,
        Velocities = new Vector2[frames],
        Heights = Enumerable.Repeat(9.32f, frames).ToArray(),
        Flags = flags | AnimationFlags.Overlay,
        UsedBones = used,
        ReplacedBones = replaced,
        ActionFrame = actionFrame,
    };

    private const AnimationVarient Pistol = AnimationVarient.RightPistol;
    private const AnimationVarient Rifle = AnimationVarient.RightRifle;
    private const BoneMask UpperBody = BoneMask.Mid | BoneMask.Head | BoneMask.LeftShoulder | BoneMask.LeftArm | BoneMask.LeftWrist
                                       | BoneMask.LeftFist | BoneMask.RightShoulder | BoneMask.RightArm | BoneMask.RightWrist | BoneMask.RightFist;

    /// <summary>
    /// Konoko's set plus her pistol and rifle stances and overlays with the real frame counts, varients, bone masks and
    /// action frames (docs/formats/weapons.md §3.1): recoil (Anything), reload (Standing → Anything), holster, draw and
    /// the bullet flinch (HitOverlay, Anything).
    /// </summary>
    public static List<MoveAnimation> KonokoArmedAnimations() => KonokoAnimations().Concat(new[]
    {
        Move("KONPISidle1", T.Stand, S.Standing, S.Standing, 70, varient: Pistol, flags: AnimationFlags.DoAim),
        Move("KONRIFidle1", T.Stand, S.Standing, S.Standing, 60, varient: Rifle, flags: AnimationFlags.DoAim),
        Move("KONPISrun_lt", T.Run, S.RunningLeftDown, S.RunningRightDown, 19, 16.8f / 19, varient: Pistol, flags: AnimationFlags.DoAim),
        Move("KONPISrun_rt", T.Run, S.RunningRightDown, S.RunningLeftDown, 19, 16.8f / 19, varient: Pistol, flags: AnimationFlags.DoAim),
        Overlay("KONPISrecoil_autopistol", T.AutopistolRecoil, S.Anything, S.Anything, 12, Pistol,
            used: BoneMask.RightArm | BoneMask.RightWrist | BoneMask.RightFist),
        Overlay("KONRIFrecoil_phase_rif", T.PhaseRifleRecoil, S.Anything, S.Anything, 16, Rifle,
            used: BoneMask.Mid | BoneMask.Chest | BoneMask.Head | BoneMask.RightArm | BoneMask.RightWrist | BoneMask.RightFist),
        Overlay("KONPISreload_autopis_o", T.ReloadPistol, S.Standing, S.Anything, 70, Pistol, BoneMask.Chest, UpperBody, actionFrame: 50),
        Overlay("KONRIFreload_scram_o", T.ReloadScramCannon, S.Anything, S.Anything, 100, Rifle, BoneMask.Chest, UpperBody, actionFrame: 80),
        Overlay("KONPISholster", T.Holster, S.Standing, S.Standing, 21, Pistol, BoneMask.Chest, UpperBody, actionFrame: 13,
            flags: AnimationFlags.Atomic),
        Overlay("KONOKOdraw_pis", T.DrawPistol, S.Standing, S.Standing, 25, used: BoneMask.Chest, replaced: UpperBody, actionFrame: 10,
            flags: AnimationFlags.Atomic),
        Overlay("KONOKObullet_chest1", T.HitOverlay, S.Anything, S.None, 27,
            used: BoneMask.Mid | BoneMask.Chest | BoneMask.Head | BoneMask.LeftShoulder | BoneMask.LeftArm | BoneMask.RightArm),
    }).ToList();

    public static MovementSet KonokoArmed() => new(KonokoArmedAnimations());
}
