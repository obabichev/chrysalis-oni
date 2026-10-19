using System.Numerics;
using OniNextgen.Formats.Templates;
using OniNextgen.Simulation;
using F = OniNextgen.Formats.Templates.AnimationFlags;
using S = OniNextgen.Formats.Templates.AnimationState;
using T = OniNextgen.Formats.Templates.AnimationType;

namespace OniNextgen.Formats.Tests.Support;

/// <summary>
/// Handmade combat animations for the combat tests: Konoko's attacks, combos, reactions, get-ups, blocks and throws with
/// their real types, states, frame counts, atomic ranges, shortcuts, flags, pauses, attack parts, throw data and
/// self-damage (docs/formats/combat.md, throws-and-inputs.md §2 and §5.4), constant root motion (total travel / frames)
/// and constant heights. <see cref="Konoko"/> adds them to <see cref="MoveAnimations.KonokoAnimations"/>.
/// </summary>
public static class CombatAnimations
{
    public const BoneMask Fists = BoneMask.LeftWrist | BoneMask.LeftFist | BoneMask.RightWrist | BoneMask.RightFist;
    public const BoneMask Legs = BoneMask.LeftThigh | BoneMask.LeftCalf | BoneMask.LeftFoot | BoneMask.RightThigh
                                 | BoneMask.RightCalf | BoneMask.RightFoot;
    public const BoneMask Body = BoneMask.Pelvis | BoneMask.LeftThigh | BoneMask.RightThigh | BoneMask.Mid | BoneMask.Chest
                                 | BoneMask.LeftArm | BoneMask.RightArm;

    /// <summary>One attack part (knockback is always 0.4 × damage, R-Knockback).</summary>
    public static TramAttack Part(int start, int end, int damage, T hitType, int hitLength = 5, int stun = 8, int stagger = 0,
        AttackFlags flags = AttackFlags.None, BoneMask bones = Fists) =>
        new(bones, 0.4f * damage, flags, (ushort)damage, (ushort)start, (ushort)end, hitType, (ushort)hitLength, (ushort)stun,
            (ushort)stagger, 0, 0);

    /// <summary>A combat animation; <paramref name="travel"/> is the total root motion (x left, z forward) spread evenly.</summary>
    public static MoveAnimation Anim(string name, T type, S from, S to, int frames, Vector2 travel = default, float height = 8f,
        bool atomic = true, AnimationVarient varient = AnimationVarient.Combat, F flags = F.None, int endInterpolation = 0,
        TramAttack[]? attacks = null, int softPause = 0, string[]? links = null, int invulnerableStart = 0,
        int invulnerableEnd = 0, TramThrow? throwInfo = null, TramSelfDamage[]? selfDamage = null, float finalRotation = 0,
        float reach = 0, float[]? toeHeights = null, int actionFrame = -1, params TramShortcut[] shortcuts) => new()
    {
        Name = "TRAM" + name,
        Type = type,
        FromState = from,
        ToState = to,
        Varient = varient,
        FrameCount = frames,
        AtomicStart = atomic ? 0 : 1,
        AtomicEnd = atomic ? 0xFFFF : 0,
        EndInterpolation = endInterpolation,
        Shortcuts = shortcuts,
        Velocities = Enumerable.Repeat(travel / frames, frames).ToArray(),
        Heights = Enumerable.Repeat(height, frames).ToArray(),
        Flags = flags,
        Attacks = attacks ?? Array.Empty<TramAttack>(),
        SoftPause = softPause,
        DirectLinks = links ?? Array.Empty<string>(),
        InvulnerableStart = invulnerableStart,
        InvulnerableEnd = invulnerableEnd,
        Throw = throwInfo,
        SelfDamage = selfDamage ?? Array.Empty<TramSelfDamage>(),
        FinalRotation = finalRotation,
        MaxReach = reach,
        AttackRing = Enumerable.Repeat(reach, 36).ToArray(),
        ToeHeights = toeHeights ?? Array.Empty<float>(),
        ActionFrame = actionFrame,
    };

    private static TramShortcut Sc(S from, int length, bool replaceAtomic = false) => new(from, (ushort)length, replaceAtomic);
    private static Vector2 Fw(float z) => new(0, z);
    private const AnimationVarient Plain = AnimationVarient.None;

    public static List<MoveAnimation> KonokoCombat() => new()
    {
        // Combos and direction attacks (throws-and-inputs.md §2.1).
        Anim("KONCOMcomb_p", T.Punch, S.Standing, S.Standing, 16, Fw(3.5f), endInterpolation: 8, reach: 13.8f,
            attacks: new[] { Part(8, 11, 4, T.HitHead, hitLength: 2) }, links: new[] { "KONCOMcomb_p_p" }),
        Anim("KONCOMcomb_p_p", T.Punch2, S.Standing, S.Standing, 21, endInterpolation: 14, softPause: 12, reach: 12.9f,
            attacks: new[] { Part(7, 10, 6, T.HitHead, hitLength: 3) }, links: new[] { "KONCOMcomb_p_p_p", "KONCOMcomb_p_p_k" }),
        Anim("KONCOMcomb_p_p_p", T.Punch3, S.Standing, S.Standing, 42, softPause: 3, reach: 13.5f,
            attacks: new[] { Part(8, 13, 10, T.KnockdownHead, hitLength: 20, stun: 35) }),
        Anim("KONCOMcomb_p_p_k", T.PPK, S.Standing, S.Standing, 57, softPause: 4, reach: 22.2f,
            attacks: new[] { Part(20, 28, 20, T.KnockdownHead, hitLength: 10, stun: 10, bones: Legs) }),
        Anim("KONCOMcomb_k", T.Kick, S.Standing, S.Standing, 30, endInterpolation: 10, reach: 15.5f,
            attacks: new[] { Part(11, 13, 5, T.HitHead, hitLength: 2, bones: Legs) }, links: new[] { "KONCOMcomb_k_k" }),
        Anim("KONCOMcomb_k_k", T.Kick2, S.Standing, S.Standing, 33, endInterpolation: 10, softPause: 1, reach: 17.2f,
            attacks: new[] { Part(14, 16, 7, T.HitHead, hitLength: 3, bones: Legs) }, links: new[] { "KONCOMcomb_k_k_k" }),
        Anim("KONCOMcomb_k_k_k", T.Kick3, S.Standing, S.Standing, 48, softPause: 1, reach: 18f,
            attacks: new[] { Part(15, 20, 15, T.KnockdownHead, hitLength: 45, stun: 25, bones: Legs) }),
        Anim("KONCOMcomb_k_k_kfw", T.Kick3Fw, S.Standing, S.Standing, 52, invulnerableStart: 1, invulnerableEnd: 16, reach: 25.4f,
            attacks: new[] { Part(11, 16, 10, T.KnockdownHead, flags: AttackFlags.Unblockable, bones: Legs) }),
        Anim("KONCOMpunch_fw", T.PunchForward, S.Standing, S.Standing, 37, endInterpolation: 8, reach: 17.5f,
            attacks: new[] { Part(15, 20, 10, T.KnockdownHead, hitLength: 15, stun: 15) }, shortcuts: Sc(S.RunStart, 6, true)),
        Anim("KONCOMkick_fw", T.KickForward, S.Standing, S.Standing, 38, endInterpolation: 8, reach: 18.6f,
            attacks: new[] { Part(13, 20, 8, T.HitHead, hitLength: 61, stun: 4, bones: Legs) }, shortcuts: Sc(S.RunStart, 6, true)),
        Anim("KONCOMpunch_bk", T.PunchBack, S.Standing, S.Standing, 35, endInterpolation: 6, reach: 10.6f,
            attacks: new[] { Part(9, 15, 10, T.KnockdownHead) }, shortcuts: Sc(S.RunBackStart, 6, true)),
        Anim("KONCOMkick_bk", T.KickBack, S.Standing, S.Standing, 36, endInterpolation: 8, reach: 14f,
            attacks: new[] { Part(10, 16, 10, T.KnockdownHead, bones: Legs) }, shortcuts: Sc(S.RunBackStart, 6, true)),
        Anim("KONCOMpunch_lt", T.PunchLeft, S.Standing, S.Standing, 27, flags: F.NoTurn, endInterpolation: 8, reach: 11f,
            attacks: new[] { Part(11, 15, 10, T.KnockdownHead) }),
        Anim("KONCOMpunch_rt", T.PunchRight, S.Standing, S.Standing, 29, flags: F.NoTurn, endInterpolation: 6, reach: 11.8f,
            attacks: new[] { Part(11, 15, 10, T.KnockdownHead) }),
        Anim("KONCOMkick_lt", T.KickLeft, S.Standing, S.Standing, 38, flags: F.NoTurn, endInterpolation: 8, reach: 10.9f,
            attacks: new[] { Part(13, 15, 10, T.KnockdownHead, bones: Legs) }),
        Anim("KONCOMkick_rt", T.KickRight, S.Standing, S.Standing, 38, flags: F.NoTurn, endInterpolation: 12, reach: 11.4f,
            attacks: new[] { Part(13, 15, 10, T.KnockdownHead, bones: Legs) }),
        Anim("KONCOMkick_low1", T.KickLow, S.Standing, S.Standing, 47, reach: 13.7f,
            attacks: new[] { Part(22, 30, 5, T.HitFoot, hitLength: 21, flags: AttackFlags.Low, bones: Legs) }),
        Anim("KONCOMpunch_lowa", T.PunchLow, S.Standing, S.PunchLow, 30, softPause: 13, reach: 22.6f,
            attacks: new[] { Part(21, 25, 11, T.KnockdownFoot, flags: AttackFlags.Low) }, shortcuts: Sc(S.CrouchStart, 6, true)),
        Anim("KONCOMpunch_lowb", T.Stand, S.PunchLow, S.Standing, 20),
        Anim("KONCOMpunch_heavy", T.Punch, S.None, S.Standing, 80, softPause: 18, invulnerableStart: 1, invulnerableEnd: 28, reach: 25.9f,
            attacks: new[]
            {
                Part(5, 15, 20, T.KnockdownBody, hitLength: 10, stun: 10, flags: AttackFlags.HalfDamage),
                Part(36, 48, 20, T.KnockdownBody, hitLength: 10, stun: 10, flags: AttackFlags.HalfDamage),
            }, shortcuts: Sc(S.CrouchStart, 6)),
        Anim("KONCOMkick_heavy", T.Kick, S.None, S.Standing, 80, flags: F.Invulnerable, softPause: 3, reach: 16.3f,
            attacks: new[]
            {
                Part(13, 27, 10, T.KnockdownHead, flags: AttackFlags.Unblockable, bones: Legs),
                Part(28, 40, 10, T.KnockdownBody, bones: Legs),
            }, shortcuts: Sc(S.CrouchStart, 6)),
        Anim("KONCOMbk_fw_kick", T.KickForward, S.RunBackStart, S.Standing, 62, reach: 18.8f,
            attacks: new[] { Part(30, 36, 10, T.HitJewels, bones: Legs) }),
        Anim("KONCOMlt_fw_kick", T.KickForward, S.SidestepLeftStart, S.Standing, 83, invulnerableStart: 0, invulnerableEnd: 19, reach: 21.1f,
            attacks: new[] { Part(27, 37, 20, T.KnockdownHead, hitLength: 10, stun: 10, bones: Legs) }),

        // Crouched, moving and air attacks (§2.2–2.4).
        Anim("KONCOMcrouch_punch1", T.PunchLow, S.Crouch, S.Crouch, 25, height: 5f, softPause: 3, reach: 13f,
            attacks: new[] { Part(5, 7, 6, T.HitBody, hitLength: 3, flags: AttackFlags.Low) }),
        Anim("KONCOMcrouch_kick1", T.KickLow, S.Crouch, S.Crouch, 46, height: 5f, softPause: 1, reach: 18.7f,
            attacks: new[] { Part(14, 20, 8, T.KnockdownFoot, hitLength: 4, flags: AttackFlags.Low, bones: Legs) }),
        Anim("KONCOMcrouch_punch_fw", T.PunchForward, S.Crouch, S.Crouch, 39, height: 5f, reach: 22.2f,
            attacks: new[] { Part(10, 16, 10, T.KnockdownFoot, flags: AttackFlags.Low) },
            shortcuts: new[] { Sc(S.CrouchWalk, 6), Sc(S.CrouchRunLeft, 6), Sc(S.CrouchRunRight, 6) }),
        Anim("KONOKOrun_punch", T.RunPunch, S.None, S.RunningLeftDown, 48, Fw(30f), reach: 30f,
            attacks: new[] { Part(19, 26, 10, T.KnockdownBody) },
            shortcuts: new[] { Sc(S.RunningLeftDown, 6), Sc(S.RunningRightDown, 6), Sc(S.RunStart, 6) }),
        Anim("KONOKOrun_kick", T.RunKick, S.None, S.RunningLeftDown, 56, Fw(30f), varient: Plain, reach: 32.5f,
            attacks: new[] { Part(20, 28, 10, T.KnockdownHead, stagger: 21, bones: Legs) },
            shortcuts: new[] { Sc(S.RunningLeftDown, 5), Sc(S.RunningRightDown, 5) }),
        Anim("KONOKOrun_bk_punch", T.RunBackPunch, S.None, S.RunningBackRightDown, 48, Fw(-26.2f), reach: 21.3f,
            attacks: new[] { Part(9, 25, 10, T.HitBody) },
            shortcuts: new[] { Sc(S.RunningBackLeftDown, 5), Sc(S.RunningBackRightDown, 5) }),
        Anim("KONOKOss_lt_punch", T.SidestepLeftPunch, S.None, S.SidestepLeftLeftDown, 46, new Vector2(38.1f, 0), varient: Plain, reach: 30.5f,
            attacks: new[] { Part(9, 25, 10, T.HitBody) },
            shortcuts: new[] { Sc(S.SidestepLeftLeftDown, 6), Sc(S.SidestepLeftRightDown, 6) }),
        Anim("KONOKOjump_fw_punch", T.Punch, S.None, S.FlyingForward, 55, varient: Plain, endInterpolation: 6, reach: 10.7f,
            attacks: new[] { Part(14, 24, 10, T.KnockdownHead, flags: AttackFlags.High) },
            shortcuts: new[] { Sc(S.FallingForward, 6), Sc(S.FallingBack, 6) }),
        Anim("KONOKOjump_fw_kick", T.Kick, S.None, S.FlyingForward, 100, varient: Plain, endInterpolation: 6, reach: 10.4f,
            attacks: new[] { Part(15, 40, 10, T.KnockdownHead, flags: AttackFlags.High, bones: Legs) },
            shortcuts: new[] { Sc(S.FallingForward, 6), Sc(S.FallingBack, 6) }),
        Anim("KONOKOjump_bk_punch", T.PunchBack, S.None, S.FlyingForward, 55, varient: Plain, endInterpolation: 6, reach: 8.6f,
            finalRotation: MathF.PI, attacks: new[] { Part(14, 24, 10, T.KnockdownHead, flags: AttackFlags.High) },
            shortcuts: new[] { Sc(S.FallingBack, 6), Sc(S.FallingForward, 6) }),
        Anim("KONOKOjump_fw_crouch", T.Flip, S.None, S.FlyingForward, 112, height: 9.62f, varient: Plain, endInterpolation: 6, reach: 9f,
            toeHeights: Enumerable.Range(0, 112).Select(f => f is >= 8 and <= 30 ? 8.7f : 0.5f).ToArray(),
            attacks: new[] { Part(27, 112, 10, T.KnockdownHead, flags: AttackFlags.High, bones: Legs) },
            shortcuts: Sc(S.FallingForward, 6)),

        // Reactions (combat.md §4.1): hits are atomic for their whole length, Konoko's knockdowns are invulnerable.
        Anim("KONCOMhit_head1", T.HitHead, S.Standing, S.Standing, 20, Fw(-3.4f), varient: Plain),
        Anim("KONCOMhit_body1", T.HitBody, S.Standing, S.Standing, 25, Fw(-3.4f)),
        Anim("KONCOMhit_foot1", T.HitFoot, S.Standing, S.Standing, 30, Fw(-3.4f), varient: Plain),
        Anim("KONCOMhit_head_bk1", T.HitHeadBehind, S.Standing, S.Standing, 20, Fw(2.6f), varient: Plain),
        Anim("KONCOMhit_body_bk1", T.HitBodyBehind, S.Standing, S.Standing, 20, Fw(2.6f), varient: Plain),
        Anim("KONCOMhit_foot_bk1", T.HitFootBehind, S.Standing, S.Standing, 30, Fw(4.3f), varient: Plain),
        Anim("KONCOMhit_jewels", T.HitJewels, S.Standing, S.Standing, 71, varient: Plain, endInterpolation: 9),
        Anim("KONCOMhit_crouch1", T.HitCrouch, S.Crouch, S.Crouch, 30, Fw(-3f), height: 4.86f, varient: Plain),
        Anim("KONCOMhit_fallen1", T.HitFallen, S.FallenBack, S.FallenBack, 40, Fw(-5.1f), height: 1.16f),
        Anim("KONCOMhit_fallenfront1", T.HitFallen, S.FallenFront, S.FallenFront, 40, Fw(6.6f), height: 1.22f),
        Anim("KONCOMstagger1", T.Stagger, S.Standing, S.Standing, 60, Fw(-7.8f), atomic: false, flags: F.NoTurn, endInterpolation: 8),
        Anim("KONCOMstagger_bk1", T.StaggerBehind, S.Standing, S.Standing, 55, Fw(17.8f), atomic: false, flags: F.NoTurn, endInterpolation: 8),

        // Shot reactions (particles.md §6.2): the stun loop entered through its shortcuts, the blow-ups, the bullet flinch.
        Anim("KONCOMstun2", T.Stun, S.Stunned, S.Stunned, 120, atomic: false, flags: F.NoTurn,
            shortcuts: new[] { Sc(S.Standing, 6), Sc(S.Crouch, 6) }),
        Anim("KONOKOblownup1", T.Blownup, S.Standing, S.FallenBack, 76, Fw(-30f), varient: Plain, flags: F.DropWeapon),
        Anim("KONOKOblownup_bk1", T.BlownupBehind, S.Standing, S.FallenFront, 85, Fw(30f), varient: Plain, flags: F.DropWeapon),
        MoveAnimations.Overlay("KONOKObullet_chest2", T.HitOverlay, S.Anything, S.None, 27,
            used: BoneMask.Mid | BoneMask.Chest | BoneMask.Head | BoneMask.LeftShoulder | BoneMask.LeftArm | BoneMask.RightArm),
        Anim("KONOKOknockdown1", T.KnockdownHead, S.Standing, S.FallenBack, 43, Fw(-13.5f), varient: Plain, flags: F.Invulnerable | F.DropWeapon),
        Anim("KONOKOknockdown2", T.KnockdownBody, S.Standing, S.FallenBack, 43, Fw(-19.4f), varient: Plain, flags: F.Invulnerable | F.DropWeapon),
        Anim("KONOKOknockdown_foot1", T.KnockdownFoot, S.Standing, S.FallenBack, 50, Fw(-3.6f), varient: Plain, flags: F.Invulnerable | F.DropWeapon),
        Anim("KONOKOknockdown_bk1", T.KnockdownHeadBehind, S.Standing, S.FallenFront, 65, Fw(26.6f), flags: F.Invulnerable | F.DropWeapon),
        Anim("KONOKOknockdown_bk2", T.KnockdownBodyBehind, S.Standing, S.FallenFront, 65, Fw(26.6f), flags: F.Invulnerable | F.DropWeapon),
        Anim("KONOKOknockdown_foot_bk", T.KnockdownFootBehind, S.Standing, S.FallenBack, 50, Fw(-3.6f), varient: Plain,
            flags: F.Invulnerable | F.DropWeapon),
        Anim("KONCOMfallen_back", T.Stand, S.FallenBack, S.FallenBack, 6, height: 1.16f, atomic: false),
        Anim("KONCOMfallen_front", T.Stand, S.FallenFront, S.FallenFront, 10, height: 1.22f, atomic: false),
        Anim("KONCOMland_dead", T.LandDead, S.None, S.FallenFront, 49, Fw(8.7f), endInterpolation: 6,
            shortcuts: new[] { Sc(S.Falling, 4), Sc(S.Flying, 4), Sc(S.FallingForward, 4), Sc(S.FlyingForward, 4) }),

        // Get-ups (§2.5): plain ones reuse movement types; all are invulnerable.
        Anim("KONCOMgetup_fw", T.Run, S.FallenBack, S.Standing, 42, Fw(5.8f), height: 1.11f, flags: F.Invulnerable),
        Anim("KONCOMgetup_bk", T.RunBackwards, S.FallenBack, S.Standing, 42, Fw(-16.1f), height: 1.11f, flags: F.Invulnerable),
        Anim("KONCOMgetup_lt", T.StandingTurnLeft, S.FallenBack, S.Standing, 34, new Vector2(10.7f, 2.9f), height: 1.11f, flags: F.Invulnerable),
        Anim("KONCOMgetup_rt", T.StandingTurnRight, S.FallenBack, S.Standing, 34, new Vector2(-9.3f, 2.9f), height: 1.11f, flags: F.Invulnerable),
        Anim("KONCOMgetup_kick_fw", T.Kick, S.FallenBack, S.Standing, 50, Fw(9.8f), height: 1.16f, flags: F.Invulnerable,
            endInterpolation: 6, reach: 16.7f, attacks: new[] { Part(23, 25, 10, T.KnockdownHead, bones: Legs) }),
        Anim("KONCOMgetup_kick_fw2", T.Punch, S.FallenBack, S.Standing, 50, Fw(10.4f), height: 1.11f, flags: F.Invulnerable,
            endInterpolation: 6, reach: 15.8f, attacks: new[] { Part(24, 26, 10, T.KnockdownHead, bones: Legs) }),
        Anim("KONCOMgetup_kick_bk", T.GetupKickBack, S.FallenBack, S.Standing, 47, Fw(-6.2f), height: 1.16f, flags: F.Invulnerable,
            endInterpolation: 6, finalRotation: MathF.PI, reach: 13.5f, attacks: new[] { Part(24, 30, 10, T.KnockdownHead, bones: Legs) }),
        Anim("KONCOMgetupfront_fw", T.Run, S.FallenFront, S.Standing, 40, Fw(13.8f), height: 1.22f, flags: F.Invulnerable),
        Anim("KONCOMgetupfront_k_fw", T.Kick, S.FallenFront, S.Standing, 54, Fw(19.4f), height: 1.22f, flags: F.Invulnerable,
            reach: 27.5f, attacks: new[] { Part(41, 45, 10, T.KnockdownHead, bones: Legs) }),

        // Blocks and block-stance animations (§5): the plain idles have no block flag, the combat idles do.
        Anim("KONCOMblock1", T.Block, S.Standing, S.Blocking1, 6, varient: Plain, flags: F.BlockHigh,
            shortcuts: new[] { Sc(S.RunBackStart, 4, true), Sc(S.RunningBackLeftDown, 4), Sc(S.RunningBackRightDown, 4), Sc(S.CrouchStart, 6) }),
        Anim("KONCOMblock1_id", T.Block, S.Blocking1, S.Blocking1, 6, atomic: false, varient: Plain, flags: F.BlockHigh),
        Anim("KONCOMblock1_end", T.Stand, S.Blocking1, S.Standing, 2, atomic: false, varient: Plain, flags: F.BlockHigh, endInterpolation: 8),
        Anim("KONCOMcr_block1", T.Block, S.Crouch, S.CrouchBlocking1, 6, height: 4.86f, atomic: false, flags: F.BlockLow,
            shortcuts: Sc(S.CrouchStart, 6)),
        Anim("KONCOMcr_block1_id", T.Block, S.CrouchBlocking1, S.CrouchBlocking1, 6, height: 5.35f, atomic: false, flags: F.BlockLow),
        Anim("KONCOMcr_block1_end", T.Crouch, S.CrouchBlocking1, S.Crouch, 2, height: 5.35f, atomic: false, flags: F.BlockLow, endInterpolation: 8),
        Anim("KONCOMtaunt1", T.Taunt, S.Standing, S.Standing, 80, atomic: false, flags: F.BlockHigh),

        // Throws and their targets (§5.4).
        Anim("KONCOMthrow_fw_p", T.ThrowForwardPunch, S.Standing, S.Standing, 98, Fw(13f), flags: F.Invulnerable | F.ThrowSource,
            endInterpolation: 6, throwInfo: new TramThrow(new Vector3(-0.67f, 1.41f, 9.76f), MathF.PI, 12, T.Thrown1),
            shortcuts: Sc(S.RunStart, 6, true)),
        Anim("KONCOMthrow_fw_p_tgt", T.Thrown1, S.Standing, S.FallenFront, 140, Fw(-41.5f), flags: F.ThrowTarget,
            invulnerableStart: 0, invulnerableEnd: 103, selfDamage: new[] { new TramSelfDamage(20, 42) },
            attacks: new[] { Part(60, 96, 10, T.KnockdownHead, flags: AttackFlags.Unblockable, bones: Body) },
            shortcuts: new[] { Sc(S.Crouch, 10, true), Sc(S.Stunned, 6, true) }),
        Anim("KONCOMthrow_fw_k", T.ThrowForwardKick, S.Standing, S.Standing, 87, Fw(-15f), flags: F.Invulnerable | F.ThrowSource,
            endInterpolation: 6, throwInfo: new TramThrow(new Vector3(-1.01f, 1.45f, 9.68f), MathF.PI, 15, T.Thrown2),
            shortcuts: Sc(S.RunStart, 6, true)),
        Anim("KONCOMthrow_fw_k_tgt", T.Thrown2, S.Standing, S.FallenBack, 115, Fw(52.4f), flags: F.Invulnerable | F.ThrowTarget | F.DropWeapon,
            selfDamage: new[] { new TramSelfDamage(20, 41) }, shortcuts: new[] { Sc(S.Crouch, 10, true), Sc(S.Stunned, 6, true) }),
        Anim("KONCOMthrow_bk", T.ThrowBackwardPunch, S.Standing, S.Standing, 160, Fw(5f), flags: F.Invulnerable | F.ThrowSource,
            endInterpolation: 6, throwInfo: new TramThrow(new Vector3(-0.12f, 1.41f, 8.98f), 0, 10, T.Thrown3),
            shortcuts: Sc(S.RunStart, 6, true)),
        Anim("KONCOMthrow_bk_tgt", T.Thrown3, S.Standing, S.FallenFront, 160, Fw(-23.6f), flags: F.Invulnerable | F.ThrowTarget | F.DropWeapon,
            selfDamage: new[] { new TramSelfDamage(30, 70) },
            shortcuts: new[] { Sc(S.Crouch, 10, true), Sc(S.WalkingLeftDown, 6, true), Sc(S.WalkingRightDown, 6, true), Sc(S.Stunned, 6, true) }),
        Anim("KONCOMrun_thw_fw_k", T.RunThrowForwardKick, S.None, S.RunningLeftDown, 104, Fw(47.6f), flags: F.Invulnerable | F.ThrowSource,
            throwInfo: new TramThrow(new Vector3(-0.67f, 1.45f, 15.9f), MathF.PI, 15, T.Thrown6),
            shortcuts: new[] { Sc(S.RunningLeftDown, 6), Sc(S.RunningRightDown, 6) }),
        Anim("KONCOMrun_thw_fw_k_tgt", T.Thrown6, S.Standing, S.FallenFront, 150, Fw(-59.5f), flags: F.ThrowTarget | F.DropWeapon, endInterpolation: 5,
            selfDamage: new[] { new TramSelfDamage(10, 27) },
            shortcuts: new[] { Sc(S.RunningLeftDown, 6), Sc(S.RunningRightDown, 6), Sc(S.WalkingLeftDown, 6, true), Sc(S.WalkingRightDown, 6, true) }),
        Anim("KONCOMrun_tkl_bk_p", T.RunThrowBackwardPunch, S.None, S.Standing, 80, Fw(20.5f), flags: F.Invulnerable | F.ThrowSource,
            endInterpolation: 6, throwInfo: new TramThrow(new Vector3(-0.13f, 1.01f, 11.86f), 0, 20, T.Thrown10),
            shortcuts: new[] { Sc(S.RunningLeftDown, 6), Sc(S.RunningRightDown, 6) }),
        Anim("KONCOMrun_tkl_bk_p_tgt", T.Thrown10, S.None, S.FallenFront, 80, Fw(29.3f), flags: F.Invulnerable | F.ThrowTarget,
            selfDamage: new[] { new TramSelfDamage(10, 34) }, shortcuts: new[] { Sc(S.RunningLeftDown, 9), Sc(S.RunningRightDown, 9) }),
    };

    /// <summary>Konoko's movement set (<see cref="MoveAnimations"/>) plus her combat set.</summary>
    public static MovementSet Konoko() => new(MoveAnimations.KonokoAnimations().Concat(KonokoCombat()));

    private const BoneMask RifleArms = BoneMask.Mid | BoneMask.Head | BoneMask.LeftShoulder | BoneMask.LeftArm | BoneMask.LeftWrist
                                       | BoneMask.LeftFist | BoneMask.RightShoulder | BoneMask.RightArm | BoneMask.RightWrist | BoneMask.RightFist;

    /// <summary>
    /// The armed animations the weapon tests need beyond <see cref="MoveAnimations.KonokoArmedAnimations"/> (weapons.md
    /// §3.1, frames and action frames as in Konoko's set): the mercury bow's recoil (30 frames, from Anything) and reload
    /// (100 frames, action frame 75, from Standing); the weapon pickups (unarmed, atomic, standing ones end crouched),
    /// the power-up pickups (unarmed and with the pistol), the rifle's holster and draw overlays, the rifle-butt
    /// strike PunchRifle (frames 18–24, 15 damage, KnockdownHead), and the forward pistol disarm (weapons.md §4: the
    /// Combat thrower reaches 15, theft at its action frame 97; the RightPistol target takes 20 at frame 80 and ends
    /// FallenBack).
    /// </summary>
    public static List<MoveAnimation> KonokoArmedCombat() => new()
    {
        Anim("KONPISthrow_fw_p", T.ThrowForwardPunch, S.Standing, S.Standing, 150, new Vector2(-1.57f, 17.58f),
            flags: F.Invulnerable | F.ThrowSource, endInterpolation: 6, actionFrame: 97,
            throwInfo: new TramThrow(new Vector3(-1.00f, 2.06f, 11.66f), MathF.PI, 15, T.Thrown11), shortcuts: Sc(S.RunStart, 6, true)),
        Anim("KONPISthrow_fw_p_tgt", T.Thrown11, S.Standing, S.FallenBack, 175, new Vector2(-1.27f, -37.66f),
            varient: AnimationVarient.RightPistol, flags: F.Invulnerable | F.ThrowTarget, selfDamage: new[] { new TramSelfDamage(20, 80) },
            shortcuts: new[] { Sc(S.Crouch, 10, true), Sc(S.Stunned, 6, true) }),
        Anim("KONPISpickup_pis_stand", T.PickupPistol, S.Standing, S.Crouch, 39, varient: Plain, actionFrame: 15),
        Anim("KONPISpickup_pis_cr", T.PickupPistol, S.Crouch, S.Crouch, 30, height: 5f, varient: Plain, actionFrame: 9),
        Anim("KONRIFpickup_rif_stand", T.PickupRifle, S.Standing, S.Crouch, 39, varient: Plain, actionFrame: 15),
        Anim("KONPISpickup_mid", T.PickupPistolMid, S.Standing, S.Standing, 35, varient: Plain, actionFrame: 15),
        Anim("KONOKOpickup_stand", T.PickupObject, S.Standing, S.Crouch, 45, varient: Plain, actionFrame: 20),
        Anim("KONPISpickup_stand", T.PickupObject, S.Standing, S.Crouch, 45, varient: AnimationVarient.RightPistol, actionFrame: 19),
        MoveAnimations.Overlay("KONRIFholster", T.Holster, S.Standing, S.Standing, 22, AnimationVarient.RightRifle, BoneMask.Chest,
            RifleArms, actionFrame: 15, flags: F.Atomic),
        MoveAnimations.Overlay("KONOKOdraw_rif", T.DrawRifle, S.Standing, S.Standing, 25, used: BoneMask.Chest, replaced: RifleArms,
            actionFrame: 8, flags: F.Atomic),
        Anim("KONRIFcomb_p", T.PunchRifle, S.Standing, S.Standing, 55, varient: AnimationVarient.RightRifle, reach: 14f,
            attacks: new[] { Part(18, 24, 15, T.KnockdownHead, hitLength: 10) }),
        MoveAnimations.Overlay("KONRIFrecoil_mercury", T.MercuryBowRecoil, S.Anything, S.Anything, 30, AnimationVarient.RightRifle,
            used: BoneMask.Mid | BoneMask.Chest | BoneMask.Head | BoneMask.RightArm | BoneMask.RightWrist | BoneMask.RightFist),
        MoveAnimations.Overlay("KONRIFreload_merc_o", T.ReloadMercuryBow, S.Standing, S.Anything, 100, AnimationVarient.RightRifle,
            BoneMask.Chest, RifleArms, actionFrame: 75),
    };

    /// <summary>Konoko's movement and combat sets with her pistol and rifle stances and overlays.</summary>
    public static MovementSet KonokoArmed() =>
        new(MoveAnimations.KonokoArmedAnimations().Concat(KonokoCombat()).Concat(KonokoArmedCombat()));
}
